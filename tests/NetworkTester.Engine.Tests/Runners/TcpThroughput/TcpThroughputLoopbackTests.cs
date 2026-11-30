using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using NetworkTester.Domain.Specs;
using NetworkTester.Domain.Throughput;
using NetworkTester.Engine.Tests.Support.Echo;
using NetworkTester.Engine.Tests.Support.Throughput;
using NetworkTester.Engine.Tests.Timing;
using NetworkTester.Protocol.Probes;
using NetworkTester.Tests.Shared;
using Xunit.Abstractions;

namespace NetworkTester.Engine.Tests.Runners.TcpThroughput;

/// <summary>The real throughput runner against the real responder on loopback, at low rates a loaded box still holds (PRP 10 §6).</summary>
[Collection(MeasurementModeCollection.Name)]
public sealed class TcpThroughputLoopbackTests(ITestOutputHelper output)
{
    [Fact]
    [Trait("Category", "Timing")]
    public async Task Forward_10Mbps5s_GoodputWithinFivePercentOfRate()
    {
        await using var loopback = ThroughputLoopback.Start();

        var run = await loopback.RunAsync(ThroughputLoopback.Spec(TestDirection.InitiatorToResponder));

        output.WriteLine($"forward goodput {run.GoodputMbps:0.000} Mbit/s over {run.Output.SpanAfterOmitNs / 1e9:0.000} s, {run.Seconds.Count} seconds");
        run.GoodputMbps.Should().BeApproximately(10, 0.5, "receiver goodput after the warm-up (M-13)");
        run.Output.SenderStats.Should().HaveCount(4, "SIO_TCP_INFO works on loopback (Spike § 5)");
        run.Output.SenderStats.Should().OnlyContain(s => s.BytesSent > 0 && s.CongestionControl == "CUBIC");
    }

    [Fact]
    [Trait("Category", "Timing")]
    public async Task Reverse_10Mbps5s_GoodputWithinFivePercentOfRate()
    {
        await using var loopback = ThroughputLoopback.Start();

        var run = await loopback.RunAsync(ThroughputLoopback.Spec(TestDirection.ResponderToInitiator));

        output.WriteLine($"reverse goodput {run.GoodputMbps:0.000} Mbit/s over {run.Output.SpanAfterOmitNs / 1e9:0.000} s");
        run.GoodputMbps.Should().BeApproximately(10, 0.5, "measured at the initiator, the receiver (G9)");
        run.Report.TcpStreams.Should().HaveCount(4, "the responder is the sender in reverse mode and reports its stats");
        run.Output.SenderStats.Should().HaveCount(4);
    }

    [Fact]
    public async Task Reverse_InitiatorOpensNoListener()
    {
        await using var loopback = ThroughputLoopback.Start();
        var dataPort = loopback.Tcp.EndPoint.Port;
        var spec = ThroughputLoopback.Spec(TestDirection.ResponderToInitiator, rateMbps: 5, seconds: 1, omitSeconds: 0, streams: 2);
        var (armed, token, key) = loopback.Tcp.Arm(spec);
        var relay = new RelayTestSession(token, key, loopback.Tcp.EndPoint, loopback.Clock);
        var before = LoopbackListeners();
        using var stop = new CancellationTokenSource();
        var serve = loopback.Responder.ServeAsync(spec, relay.ResponderSide(armed), stop.Token);
        var running = loopback.CreateRunner().RunAsync(spec, relay, new RecordingProgress(), stop.Token);

        var toDataPort = await AsyncAssert.CompletesAsync(WaitForConnectionsAsync(dataPort, 2));
        var during = LoopbackListeners();
        var initiatorPorts = toDataPort.Select(c => c.LocalEndPoint.Port).ToHashSet();
        var involvingInitiator = LoopbackConnections()
            .Where(c => initiatorPorts.Contains(c.LocalEndPoint.Port) || initiatorPorts.Contains(c.RemoteEndPoint.Port))
            .ToList();
        await AsyncAssert.CompletesAsync(running, TimeSpan.FromSeconds(20));
        await AsyncAssert.CompletesAsync(serve, TimeSpan.FromSeconds(10));

        during.Except(before).Should().BeEmpty("reverse mode opens no listener anywhere: the responder never dials the initiator (G8)");
        during.Should().Contain(l => l.Port == dataPort, "only the responder's data port listens");
        initiatorPorts.Should().NotContain(dataPort);
        involvingInitiator.Should().HaveCount(4, "each of the 2 streams shows from both ends, and nothing else touches the initiator's ports")
            .And.OnlyContain(c => (initiatorPorts.Contains(c.LocalEndPoint.Port) && c.RemoteEndPoint.Port == dataPort)
                || (c.LocalEndPoint.Port == dataPort && initiatorPorts.Contains(c.RemoteEndPoint.Port)),
                "every connection is the initiator's ephemeral port to the responder's data port");
    }

    [Fact]
    [Trait("Category", "Timing")]
    public async Task Forward_OmitTwoSeconds_FirstTwoIntervalsFlaggedOmit()
    {
        await using var loopback = ThroughputLoopback.Start();

        var run = await loopback.RunAsync(ThroughputLoopback.Spec(TestDirection.InitiatorToResponder, rateMbps: 5, seconds: 3));

        run.Seconds.Where(s => s.Second < 2).Should().HaveCount(2).And.OnlyContain(s => s.IsOmit);
        run.Seconds.Where(s => s.Second >= 2).Should().NotBeEmpty().And.OnlyContain(s => !s.IsOmit);
        run.Output.BytesAfterOmit.Should().Be(run.Seconds.Where(s => !s.IsOmit).Sum(s => s.ReceivedBytes), "the omit seconds are excluded from the summary");
        var summary = ThroughputAnalyzer.AnalyzeDirection(run.Output.ToRaw(), null);
        summary.GoodputMbps.Should().BeApproximately(5, 0.5);
    }

    [Fact]
    [Trait("Category", "Timing")]
    public async Task Forward_FourStreams_PerStreamBytesReported()
    {
        await using var loopback = ThroughputLoopback.Start();

        var run = await loopback.RunAsync(ThroughputLoopback.Spec(TestDirection.InitiatorToResponder, rateMbps: 8, seconds: 2, omitSeconds: 1));

        run.Seconds.Should().NotBeEmpty().And.OnlyContain(s => s.StreamBytes.Count == 4);
        run.Seconds.Where(s => !s.IsOmit).Should().OnlyContain(s => s.StreamBytes.Sum() == s.ReceivedBytes);
        run.Seconds.Where(s => !s.IsOmit).SelectMany(s => s.StreamBytes).Should().OnlyContain(b => b > 0, "the pacer writes to every stream in turn");
    }

    [Fact]
    [Trait("Category", "Timing")]
    public async Task Stop_DuringForward_BothEndsStopSendingWithinOneSecond()
    {
        await using var loopback = ThroughputLoopback.Start();
        var spec = ThroughputLoopback.Spec(TestDirection.InitiatorToResponder, seconds: 30);
        var stopAt = TimeSpan.FromSeconds(3);
        var startedNs = loopback.Clock.NowNs();

        var run = await loopback.RunAsync(spec, stopAfter: stopAt);

        var stopNs = startedNs + (stopAt.Ticks * TimeSpan.NanosecondsPerTick);
        var runnerMs = (run.RunnerEndedNs - stopNs) / 1e6;
        var responderMs = (run.ResponderEndedNs - stopNs) / 1e6;
        output.WriteLine($"after Stop: runner {runnerMs:0} ms, responder {responderMs:0} ms; {run.Seconds.Count} seconds received");
        runnerMs.Should().BeLessThan(1_000, "Stop ends sending within 1 s (FEATURES 2.3.3)");
        responderMs.Should().BeLessThan(1_000, "the responder's sockets are reset at once (G7)");
        run.Seconds.Should().OnlyContain(s => s.Second <= 4, "no second is received after Stop + 1 s");
    }

    [Fact]
    [Trait("Category", "Timing")]
    public async Task Stop_DuringForward_InitiatorStreamsSeeReset()
    {
        await using var loopback = ThroughputLoopback.Start();
        using var farEnd = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        farEnd.Bind(new IPEndPoint(IPAddress.Loopback, 0));
        farEnd.Listen();
        var spec = ThroughputLoopback.Spec(TestDirection.InitiatorToResponder, rateMbps: 5, seconds: 30, omitSeconds: 0, streams: 2);
        var (_, token, key) = loopback.Tcp.Arm(spec);
        var relay = new RelayTestSession(token, key, (IPEndPoint)farEnd.LocalEndPoint!, loopback.Clock);
        using var stop = new CancellationTokenSource();

        var running = loopback.CreateRunner().RunAsync(spec, relay, new RecordingProgress(), stop.Token);
        using var first = await AsyncAssert.CompletesAsync(farEnd.AcceptAsync());
        using var second = await AsyncAssert.CompletesAsync(farEnd.AcceptAsync());
        stop.CancelAfter(TimeSpan.FromSeconds(1));
        var reset = await Task.WhenAll(
            Task.Run(() => TcpLoopback.ObservedReset(first, TimeSpan.FromSeconds(3))),
            Task.Run(() => TcpLoopback.ObservedReset(second, TimeSpan.FromSeconds(3))));
        await AsyncAssert.CompletesAsync(running, TimeSpan.FromSeconds(10));

        reset.Should().Equal([true, true], "Stop resets the initiator's sockets (linger 0), never a graceful close (G7)");
    }

    [Fact]
    [Trait("Category", "Timing")]
    public async Task Stop_DuringForward_ResponderStreamsSeeReset()
    {
        await using var loopback = ThroughputLoopback.Start();
        var spec = ThroughputLoopback.Spec(TestDirection.InitiatorToResponder, rateMbps: 5, seconds: 30, omitSeconds: 0, streams: 1);
        var (armed, token, key) = loopback.Tcp.Arm(spec);
        var relay = new RelayTestSession(token, key, loopback.Tcp.EndPoint, loopback.Clock);
        using var stop = new CancellationTokenSource();
        var serve = loopback.Responder.ServeAsync(spec, relay.ResponderSide(armed), stop.Token);

        using var client = loopback.Tcp.Connect();
        await client.SendAsync(Hello(token, key, 0));
        await client.SendAsync(new byte[64 * 1024]);
        await AsyncAssert.CompletesAsync(WaitForFirstSecondAsync(relay));
        await stop.CancelAsync();
        var reset = await Task.Run(() => TcpLoopback.ObservedReset(client, TimeSpan.FromSeconds(1)));
        await AsyncAssert.CompletesAsync(serve, TimeSpan.FromSeconds(10));

        reset.Should().BeTrue("Stop resets the responder's sockets within 1 s (linger 0), never a graceful close (G7)");
    }

    [Fact]
    [Trait("Category", "Timing")]
    public async Task InitiatorFallsSilent_ResponderDeadManResetsAtGrantPlusFive()
    {
        await using var loopback = ThroughputLoopback.Start();
        var spec = ThroughputLoopback.Spec(TestDirection.InitiatorToResponder, rateMbps: 5, seconds: 1, omitSeconds: 2, streams: 1);
        var (armed, token, key) = loopback.Tcp.Arm(spec);
        var relay = new RelayTestSession(token, key, loopback.Tcp.EndPoint, loopback.Clock);
        using var deadMan = new CancellationTokenSource(TimeSpan.FromSeconds(3 + 5));
        var startedNs = loopback.Clock.NowNs();
        var serve = loopback.Responder.ServeAsync(spec, relay.ResponderSide(armed), deadMan.Token);

        // A silent initiator: it connects and says hello, then sends nothing and never resets.
        using var client = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        await client.ConnectAsync(loopback.Tcp.EndPoint);
        await client.SendAsync(Hello(token, key, 0));
        var closed = await Task.Run(() => TcpLoopback.ObservedReset(client, TimeSpan.FromSeconds(12)));
        var closedAfter = (loopback.Clock.NowNs() - startedNs) / 1e9;
        await AsyncAssert.CompletesAsync(serve);

        output.WriteLine($"silent stream reset after {closedAfter:0.00} s (granted 3 s)");
        closed.Should().BeTrue("the responder never waits on a silent initiator beyond granted + 5 s (P-12.5)");
        closedAfter.Should().BeLessThanOrEqualTo(8.5, "reset by its own end (granted + 1 s, no data) or at the dead-man at the latest");
    }

    private static async Task WaitForFirstSecondAsync(RelayTestSession relay)
    {
        while (true)
        {
            lock (relay.Sent)
            {
                if (relay.Sent.Any(p => p.Throughput is not null))
                {
                    return;
                }
            }

            await Task.Delay(20);
        }
    }

    private static byte[] Hello(SessionToken token, byte[] key, uint index)
    {
        var hello = new byte[32];
        using var mac = new ProbeMac(key);
        Engine.Runners.TcpConnect.StreamHello.Write(hello, token, index, Engine.Runners.TcpConnect.StreamHello.PurposeThroughputForward, mac);
        return hello;
    }

    /// <summary>Listeners a loopback dial-back could use (this test's run is on 127.0.0.1): loopback and wildcard addresses.</summary>
    private static HashSet<IPEndPoint> LoopbackListeners() =>
        [.. IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners()
            .Where(l => IPAddress.IsLoopback(l.Address) || l.Address.Equals(IPAddress.Any) || l.Address.Equals(IPAddress.IPv6Any))];

    private static List<TcpConnectionInformation> LoopbackConnections() =>
        [.. IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpConnections()
            .Where(c => c.State == TcpState.Established && IPAddress.IsLoopback(c.LocalEndPoint.Address))];

    private static async Task<List<TcpConnectionInformation>> WaitForConnectionsAsync(int dataPort, int count)
    {
        while (true)
        {
            var connections = LoopbackConnections()
                .Where(c => c.RemoteEndPoint.Port == dataPort)
                .ToList();
            if (connections.Count >= count)
            {
                return connections;
            }

            await Task.Delay(20);
        }
    }
}
