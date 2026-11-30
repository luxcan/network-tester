using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using NetworkTester.Engine.HostMetrics;
using NetworkTester.Engine.Runners.UdpEcho;
using NetworkTester.Engine.Sessions;
using NetworkTester.Engine.Tests.Support.Echo;
using NetworkTester.Engine.Tests.Support.Fakes;
using NetworkTester.Engine.Tests.Support.Timing;
using NetworkTester.Engine.Tests.Timing;
using NetworkTester.Engine.Timing;
using NetworkTester.Platform.Windows.Counters;
using NetworkTester.Platform.Windows.Network;
using NetworkTester.Protocol.Probes;

namespace NetworkTester.Engine.Tests.Runners;

/// <summary>
/// Zero heap allocations per packet in steady state (CLAUDE.md § Measurement), counted with
/// <see cref="GC.GetAllocatedBytesForCurrentThread"/> ON the thread that does the work: the send and receive threads
/// of the runner (through a channel that reads the counter on calls 200 and 2,200) and the data port's receive thread
/// (through a handler that wraps the echo responder). The clock is frozen, so no once-per-second report falls in the window.
/// "Steady state" includes the JIT: each test first runs the same path and pauses, so tiered compilation has promoted it —
/// a tier-up during the window costs 48 B once on the thread that next calls the method (seen on <c>Socket.SendTo</c>; gone
/// with <c>DOTNET_TieredCompilation=0</c>), which is not a per-packet allocation.
/// </summary>
[Collection(MeasurementModeCollection.Name)]
public sealed class HotPathAllocationTests
{
    [Fact]
    [Trait("Category", "Timing")]
    public async Task SendLoop_SteadyState_AllocatesZeroBytes()
    {
        var channel = await RunReflectedAsync();

        channel.SendAllocatedBytes.Should().Be(0, "2,000 packets after a 200-packet warm-up");
    }

    [Fact]
    [Trait("Category", "Timing")]
    public async Task ReceiveLoop_SteadyState_AllocatesZeroBytes()
    {
        var channel = await RunReflectedAsync();

        channel.ReceiveAllocatedBytes.Should().Be(0, "2,000 echoes after a 200-echo warm-up, with no per-second report in the window");
    }

    [Fact]
    [Trait("Category", "Timing")]
    public async Task ResponderEchoPath_SteadyState_AllocatesZeroBytes()
    {
        await using var echo = await EchoLoopback.StartAsync(proxy: false);
        var armed = echo.Arm(EchoLoopback.Spec(TimeSpan.FromMinutes(1), ratePps: 100_000));
        var spy = new AllocationSpy((IUdpProbeHandler)echo.Responder);
        echo.DataPort.RegisterHandler(spy);
        using var client = ProbeBuilder.Client();
        client.SendBufferSize = 4 * 1024 * 1024;
        var probes = Enumerable.Range(0, AllocationSpy.From + AllocationSpy.Packets + 100).Select(i => ProbeBuilder.Echo(armed.Token, armed.Key, (uint)i)).ToList();

        for (var i = 0; i < probes.Count; i++)
        {
            client.SendTo(probes[i], echo.DataEndPoint);
            if (i % 50 == 49)
            {
                Thread.Sleep(1);   // the test's own sender, not the measured path: keeps the kernel from dropping any
            }

            if (i is 599 or 1_199)
            {
                await Task.Delay(500);   // JIT warm-up rounds: tiered compilation promotes the path while it is idle
            }
        }

        await spy.Measured.Task.WaitAsync(TimeSpan.FromSeconds(10));
        spy.AllocatedBytes.Should().Be(0, "2,000 probes after 1,300 of warm-up: receive, P-12.2 admission, record, reply and send on the data port's thread");
    }

    /// <summary>A warm-up run of the same runner (so the JIT has promoted its loops), a pause, then the measured run.</summary>
    private static async Task<ReflectingChannel> RunReflectedAsync()
    {
        await RunReflectedOnceAsync();
        await Task.Delay(500);
        return await RunReflectedOnceAsync();
    }

    private static async Task<ReflectingChannel> RunReflectedOnceAsync()
    {
        var clock = new FakeClock();
        var waiters = new FakePreciseWaiterFactory(clock) { AdvancesClock = false };
        var timing = new FakeProcessTimingPolicy();
        var key = new byte[ProbeMac.KeyLength];
        Random.Shared.NextBytes(key);
        var channel = new ReflectingChannel(key);
        var runner = new UdpEchoRunner(
            new WindowsUdpSocketOptions(), waiters, timing, new MeasurementModeScope.Factory(timing, new FakeKeepAwake()), new TestTrafficMeter(), new PacingCpuMeter(new ThreadCpuTime(), clock), TimeProvider.System,
            NullLogger<UdpEchoRunner>.Instance, _ => channel);
        var session = new TestEchoSession(SessionToken.NewRandom(), key, new IPEndPoint(IPAddress.Loopback, 9), clock);
        using var stop = new CancellationTokenSource();
        var run = runner.RunAsync(EchoLoopback.Spec(TimeSpan.FromSeconds(10), ratePps: 1_000), session, new RecordingProgress(), stop.Token);

        await channel.Measured.Task.WaitAsync(TimeSpan.FromSeconds(30));
        await stop.CancelAsync();
        await run.WaitAsync(TimeSpan.FromSeconds(5));
        return channel;
    }

    /// <summary>Reads the data port thread's allocation counter around the echo responder, on calls 1,300 and 3,300.</summary>
    private sealed class AllocationSpy(IUdpProbeHandler inner) : IUdpProbeHandler
    {
        public const int From = 1_300;
        public const int Packets = 2_000;
        private long _mark;

        public ProbeType Type => inner.Type;

        public int Calls { get; private set; }

        public long? AllocatedBytes { get; private set; }

        public TaskCompletionSource Measured { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public void OnProbe(Span<byte> datagram, in ProbeHeader header, ArmedSession session, SocketAddress from, long receiveNs)
        {
            Calls++;
            if (Calls == From)
            {
                _mark = GC.GetAllocatedBytesForCurrentThread();
            }
            else if (Calls == From + Packets)
            {
                AllocatedBytes = GC.GetAllocatedBytesForCurrentThread() - _mark;
                Measured.TrySetResult();
            }

            inner.OnProbe(datagram, header, session, from, receiveNs);
        }

        public void OnTick(long nowNs) => inner.OnTick(nowNs);
    }
}
