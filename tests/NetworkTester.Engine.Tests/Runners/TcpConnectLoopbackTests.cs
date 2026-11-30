using System.Net;
using System.Net.Sockets;
using Microsoft.Extensions.Logging.Abstractions;
using NetworkTester.Domain.Runs;
using NetworkTester.Domain.Samples;
using NetworkTester.Domain.Specs;
using NetworkTester.Engine.Runners.TcpConnect;
using NetworkTester.Engine.Runs;
using NetworkTester.Engine.Tests.Support.Echo;
using NetworkTester.Engine.Tests.Support.Fakes;
using NetworkTester.Engine.Timing;

namespace NetworkTester.Engine.Tests.Runners;

public sealed class TcpConnectLoopbackTests
{
    private static readonly TcpConnectSpec s_spec = new(10, TimeSpan.FromMilliseconds(100), TimeSpan.FromSeconds(10));

    [Fact]
    public async Task RunAsync_TenAttempts_AllConnectedAndPositive()
    {
        await using var tcp = TcpLoopback.Start();

        var (output, report, progress) = await RunAsync(tcp, new FakeTcpSettingsInfo());

        output.Attempts.Should().HaveCount(10);
        output.Attempts.Should().AllSatisfy(a =>
        {
            a.Outcome.Should().Be(ConnectOutcome.Connected);
            a.DurationNs.Should().BePositive();
            a.SynRetransmitted.Should().BeFalse();
        });
        progress.Samples.OfType<RunSample.ConnectDone>().Should().HaveCount(10, "one report per attempt");
        report.Received.Should().Be(10, "the responder saw every attempt");
        output.ApplyTo(RunSummary.Empty, report).Connect!.Completed.Should().Be(10);
        output.FinalChunks(new RunId(Guid.NewGuid()), DateTimeOffset.UnixEpoch).Should().ContainSingle()
            .Which.Kind.Should().Be(SampleChunkKind.Connect);
    }

    [Fact]
    public async Task RunAsync_InitialRtoTiny_EveryAttemptLabelledSynRetransmitted()
    {
        await using var tcp = TcpLoopback.Start();

        var (output, _, _) = await RunAsync(tcp, new FakeTcpSettingsInfo { InitialRto = TimeSpan.FromTicks(1) });

        output.Attempts.Should().HaveCount(10).And.AllSatisfy(a => a.SynRetransmitted.Should().BeTrue("duration ≥ InitialRto (M-12)"));
        output.ApplyTo(RunSummary.Empty, null).Connect!.SynRetransmitted.Should().Be(10);
    }

    [Fact]
    public async Task RunAsync_ResponderNeverClosesFirst()
    {
        await using var tcp = TcpLoopback.Start();
        tcp.Arm(s_spec);
        using var client = tcp.Connect();

        client.Poll(1_000_000, SelectMode.SelectRead).Should().BeFalse("no FIN, RST or data from the responder for 1 s (G15)");

        client.LingerState = new LingerOption(true, 0);
    }

    [Fact]
    public async Task RunAsync_NothingListening_Refused()
    {
        using var closed = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        closed.Bind(new IPEndPoint(IPAddress.Loopback, 0));
        var port = ((IPEndPoint)closed.LocalEndPoint!).Port;
        closed.Dispose();
        var runner = new TcpConnectRunner(new FakeTcpSettingsInfo(), TimeProvider.System, NullLogger<TcpConnectRunner>.Instance);
        var session = new TestEchoSession(default, new byte[32], new IPEndPoint(IPAddress.Loopback, port), new TimeProviderMonotonicClock(TimeProvider.System));

        var output = (TcpConnectRunnerOutput)await runner.RunAsync(s_spec with { Attempts = 1 }, session, new RecordingProgress(), CancellationToken.None);

        output.Attempts.Should().ContainSingle().Which.Outcome.Should().Be(ConnectOutcome.Refused);
        output.Attempts[0].DurationNs.Should().BeNull("only a connected attempt has a duration");
    }

    private static async Task<(TcpConnectRunnerOutput Output, ResponderReport Report, RecordingProgress Progress)> RunAsync(TcpLoopback tcp, FakeTcpSettingsInfo settings)
    {
        var (armed, token, key) = tcp.Arm(s_spec);
        var clock = new TimeProviderMonotonicClock(TimeProvider.System);
        var responder = new TcpConnectResponder(tcp.DataPort, NullLogger<TcpConnectResponder>.Instance);
        var serve = responder.ServeAsync(s_spec, new TestResponderSession(armed, clock), CancellationToken.None);
        var runner = new TcpConnectRunner(settings, TimeProvider.System, NullLogger<TcpConnectRunner>.Instance);
        var progress = new RecordingProgress();
        var session = new TestEchoSession(token, key, tcp.EndPoint, clock);

        var output = (TcpConnectRunnerOutput)await runner.RunAsync(s_spec, session, progress, CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(30));
        try
        {
            var report = await serve.WaitAsync(TimeSpan.FromSeconds(5));
            return (output, report, progress);
        }
        catch (TimeoutException ex)
        {
            // Seen once in a full run (PRP 09 Deviation 37): say what the data port saw, so a recurrence names its cause.
            var tally = tcp.DataPort.TallyFor(armed);
            throw new TimeoutException(
                $"The connect responder did not end: tally accepted {tally.Accepted}, closed {tally.Closed}; refused {tcp.DataPort.Refused}, "
                + $"backstops {tcp.DataPort.Backstops}, bad hellos {tcp.DataPort.BadHellos}; attempts "
                + string.Join(", ", output.Attempts.Select(a => $"{a.Outcome} {a.DurationNs} ns"))
                + "; log: " + string.Join(" | ", tcp.Logs.Lines),
                ex);
        }
    }
}
