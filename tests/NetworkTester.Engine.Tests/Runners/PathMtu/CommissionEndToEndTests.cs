using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using NetworkTester.Domain.Profiles;
using NetworkTester.Domain.Runs;
using NetworkTester.Domain.Specs;
using NetworkTester.Engine.Runners.PathMtu;
using NetworkTester.Engine.Runs;
using NetworkTester.Engine.Tests.Support.Impairment;
using NetworkTester.Engine.Tests.Support.Loopback;
using NetworkTester.Engine.Tests.Support.PathMtu;
using NetworkTester.Engine.Tests.Timing;
using NetworkTester.Engine.Timing;
using NetworkTester.Platform.Windows.Network;
using NetworkTester.Platform.Windows.Timing;
using NetworkTester.Tests.Shared;
using Xunit.Abstractions;

namespace NetworkTester.Engine.Tests.Runners.PathMtu;

/// <summary>
/// Commission link between two loopback engines with every REAL plug-in, Find MTU's probes going through the impairment
/// proxy capped at 1,372 B payload each way (a tunnel with about 100 B of overhead), on PRP 10's shortened plan.
/// </summary>
[Collection(MeasurementModeCollection.Name)]
public sealed class CommissionEndToEndTests(ITestOutputHelper output)
{
    private static readonly TimeSpan s_perDirection = TimeSpan.FromSeconds(5);

    [Fact]
    [Trait("Category", "Timing")]
    public async Task CommissionLink_ProxyCap1372_SummaryMtu1400BothDirections()
    {
        var clock = new TimeProviderMonotonicClock(TimeProvider.System);
        var mtu = new RedirectedMtuRunner(new PathMtuRunner(
            new WindowsUdpSocketOptions(),
            new WaitableTimerPreciseWaiterFactory(clock, NullLogger<WaitableTimerPreciseWaiterFactory>.Instance),
            TimeProvider.System,
            NullLogger<PathMtuRunner>.Instance));
        await using var pair = await LoopbackPair.StartAsync(new LoopbackOptions { Runners = [mtu], Responders = [] });
        await using var tunnel = new ImpairmentProxy(
            new IPEndPoint(IPAddress.Loopback, pair.Responder.DataPort), MtuLoopback.Cap(1372), MtuLoopback.Cap(1372), seed: 5);
        mtu.Target = tunnel.ListenEndPoint;
        var request = new RunRequest(pair.Responder.Id, ProfileKind.CommissionLink, null, 5, s_perDirection, new ReportedUser("a.lee", pair.Initiator.Name));

        var session = await AsyncAssert.CompletesAsync(pair.Initiator.Coordinator.StartPlannedAsync(request, Shorten, CancellationToken.None));
        var run = await AsyncAssert.CompletesAsync(session.Completion, TimeSpan.FromSeconds(120));

        output.WriteLine($"{run.Outcome.DisplayText}; phases {string.Join(", ", run.Phases.Select(p => p.Kind + ":" + p.State + " " + p.ValueText))}");
        // The tries, so a failure shows the search: "1472:lost … 548:ok 1010:ok …" (n = the non-DF probe).
        foreach (var chunk in pair.Initiator.Runs.Chunks.Where(c => c.RunId == run.Id && c.Kind == SampleChunkKind.Mtu))
        {
            output.WriteLine(string.Join(" ", SampleChunkCodec.DecodeMtu(chunk.Payload).Select(s => $"{s.SizeBytes}{(s.NoDf ? "n" : string.Empty)}:{(s.Acked ? "ok" : s.LocalMessageSize ? "local" : "lost")}")));
        }

        run.Outcome.State.Should().Be(RunState.Completed);
        var summary = run.Summary.Mtu;
        summary.Should().NotBeNull();
        summary!.ForwardPathMtu.Should().Be(1400);
        summary.ReversePathMtu.Should().Be(1400);
        summary.OverheadGuessBytes.Should().Be(100, "about 100 B tunnel overhead likely (FEATURES 2.3.8)");
        summary.IcmpReturnedForward.Should().BeFalse("the tunnel blackholes oversized probes");
        summary.FragmentsPass.Should().BeFalse("the proxy drops the oversized non-DF probe too");
        run.Granted.OfType<PathMtuSpec>().Should().HaveCount(2).And.OnlyContain(s => s.PerTryTimeout == TimeSpan.FromMilliseconds(300),
            "3 × a sub-millisecond loopback p50 is below the 300 ms floor");
        run.Phases.Single(p => p.Kind == PhaseKind.FindMtu).ValueText.Should().Be("1,400 B");
        pair.Initiator.Runs.Chunks.Where(c => c.RunId == run.Id && c.Kind == SampleChunkKind.Mtu).Should().HaveCount(2, "one chunk of tries per direction");
        var copy = await AsyncAssert.CompletesAsync(pair.Responder.Runs.WaitForAsync(r => r.Id == run.Id && r.Outcome.State == RunState.Completed));
        copy.Summary.Mtu!.ReversePathMtu.Should().Be(1400, "the responder keeps what its own search found");
        var reverseTries = pair.Responder.Runs.Chunks.Where(c => c.RunId == run.Id && c.Kind == SampleChunkKind.Mtu).Should().ContainSingle(
            "the responder's copy keeps the raw tries of the search it ran").Which;
        reverseTries.ChunkIndex.Should().Be(1, "index 1 is the reverse direction");
        SampleChunkCodec.DecodeMtu(reverseTries.Payload).Should().Contain(s => !s.Acked && s.SizeBytes > 1372, "the raw search shows the blackholed sizes");
    }

    /// <summary>PRP 10 §8 Q5: 5 s idle latency, 3 connect attempts, a 0.5 s late threshold; Find MTU as planned.</summary>
    private static RunPlan Shorten(RunPlan plan) => plan with
    {
        Phases = [.. plan.Phases.Select(phase => phase with { Specs = [.. phase.Specs.Select(spec => Shorten(phase.Kind, spec))] })],
    };

    private static TestSpec Shorten(PhaseKind phase, TestSpec spec) => spec switch
    {
        UdpEchoSpec echo => echo with
        {
            LateThreshold = TimeSpan.FromMilliseconds(500),
            Duration = phase == PhaseKind.Latency ? TimeSpan.FromSeconds(5) : echo.Duration,
        },
        TcpConnectSpec connect => connect with { Attempts = 3 },
        _ => spec,
    };
}
