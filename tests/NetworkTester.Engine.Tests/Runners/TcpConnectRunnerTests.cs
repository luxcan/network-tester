using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using NetworkTester.Domain;
using NetworkTester.Domain.Runs;
using NetworkTester.Domain.Samples;
using NetworkTester.Domain.Specs;
using NetworkTester.Engine.Runners.TcpConnect;
using NetworkTester.Engine.Tests.Support.Echo;
using NetworkTester.Engine.Tests.Support.Fakes;
using NetworkTester.Engine.Timing;

namespace NetworkTester.Engine.Tests.Runners;

public sealed class TcpConnectRunnerTests
{
    [Fact]
    public async Task RunAsync_ConnectorTimesOut_OutcomeTimedOutAfterRtoTimes3Plus1()
    {
        var connector = new TimingOutConnector();
        var settings = new FakeTcpSettingsInfo { InitialRto = TimeSpan.FromSeconds(1) };
        var runner = new TcpConnectRunner(settings, TimeProvider.System, NullLogger<TcpConnectRunner>.Instance, connector);
        var session = new TestEchoSession(default, new byte[32], new IPEndPoint(IPAddress.Loopback, 9), new TimeProviderMonotonicClock(TimeProvider.System));
        var spec = TcpConnectSpec.Default(NetworkTesterDefaults.DefaultInitialRto) with { Attempts = 2, Interval = TimeSpan.FromMilliseconds(10) };

        var output = (TcpConnectRunnerOutput)await runner.RunAsync(spec, session, new RecordingProgress(), CancellationToken.None);

        connector.Timeouts.Should().AllBeEquivalentTo(TimeSpan.FromSeconds(4), "InitialRto × 3 + 1 s, below the granted 10 s (M-12)");
        output.Attempts.Should().HaveCount(2).And.AllSatisfy(a =>
        {
            a.Outcome.Should().Be(ConnectOutcome.TimedOut);
            a.DurationNs.Should().BeNull();
        });
        output.ApplyTo(RunSummary.Empty, null).Connect!.TimedOut.Should().Be(2);
    }

    [Fact]
    public void TimeoutFor_GrantedSpecShorter_UsesTheGrantedOne()
    {
        var spec = new TcpConnectSpec(10, TimeSpan.FromMilliseconds(500), TimeSpan.FromSeconds(2));

        TcpConnectRunner.TimeoutFor(spec, TimeSpan.FromSeconds(3)).Should().Be(TimeSpan.FromSeconds(2));
        TcpConnectRunner.TimeoutFor(spec with { Timeout = TimeSpan.FromSeconds(60) }, TimeSpan.FromSeconds(3)).Should().Be(TimeSpan.FromSeconds(10));
    }

    [Fact]
    public async Task RunAsync_Stopped_EndsBetweenAttempts()
    {
        var connector = new TimingOutConnector();
        var runner = new TcpConnectRunner(new FakeTcpSettingsInfo(), TimeProvider.System, NullLogger<TcpConnectRunner>.Instance, connector);
        var session = new TestEchoSession(default, new byte[32], new IPEndPoint(IPAddress.Loopback, 9), new TimeProviderMonotonicClock(TimeProvider.System));
        using var stop = new CancellationTokenSource(TimeSpan.FromMilliseconds(300));
        var spec = new TcpConnectSpec(10, TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(10));

        var output = (TcpConnectRunnerOutput)await runner.RunAsync(spec, session, new RecordingProgress(), stop.Token).WaitAsync(TimeSpan.FromSeconds(2));

        output.Attempts.Should().ContainSingle("Stop ends the 5 s wait between attempts at once");
    }

    private sealed class TimingOutConnector : ITcpConnector
    {
        public List<TimeSpan> Timeouts { get; } = [];

        public TcpConnectResult Connect(IPEndPoint peer, TimeSpan timeout, IMonotonicClock clock)
        {
            Timeouts.Add(timeout);
            return new TcpConnectResult(ConnectOutcome.TimedOut, (long)(timeout.TotalMilliseconds * 1_000_000));
        }
    }
}
