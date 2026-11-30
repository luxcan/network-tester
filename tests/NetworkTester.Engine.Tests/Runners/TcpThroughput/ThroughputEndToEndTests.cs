using NetworkTester.Domain.Badges;
using NetworkTester.Domain.Profiles;
using NetworkTester.Domain.Runs;
using NetworkTester.Domain.Specs;
using NetworkTester.Engine.Tests.Support.Fakes;
using NetworkTester.Engine.Tests.Support.Loopback;
using NetworkTester.Engine.Tests.Timing;
using NetworkTester.Tests.Shared;
using Xunit.Abstractions;

namespace NetworkTester.Engine.Tests.Runners.TcpThroughput;

/// <summary>Two in-process engines with the REAL echo, connect and throughput plug-ins, through PRP 08's coordinator.</summary>
[Collection(MeasurementModeCollection.Name)]
public sealed class ThroughputEndToEndTests(ITestOutputHelper output)
{
    private static readonly TimeSpan s_perDirection = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan s_late = TimeSpan.FromMilliseconds(500);

    [Fact]
    [Trait("Category", "Timing")]
    public async Task ThroughputProfile_TwoLoopbackEngines_StoresBothDirectionsAndBadgeInputs()
    {
        await using var pair = await LoopbackPair.StartAsync(new LoopbackOptions { Runners = [], Responders = [] });

        var session = await AsyncAssert.CompletesAsync(pair.Initiator.Coordinator.StartAsync(Request(pair, ProfileKind.Throughput), CancellationToken.None));
        var run = await AsyncAssert.CompletesAsync(session.Completion, TimeSpan.FromSeconds(60));

        output.WriteLine($"{run.Outcome.DisplayText}; {run.Summary.Throughput?.Forward?.GoodputMbps:0.000} / {run.Summary.Throughput?.Reverse?.GoodputMbps:0.000} Mbit/s");
        run.Outcome.State.Should().Be(RunState.Completed);
        var forward = run.Summary.Throughput!.Forward!;
        var reverse = run.Summary.Throughput.Reverse!;
        forward.Direction.Should().Be(TestDirection.InitiatorToResponder);
        reverse.Direction.Should().Be(TestDirection.ResponderToInitiator);
        forward.GoodputMbps.Should().BeApproximately(5, 0.5);
        reverse.GoodputMbps.Should().BeApproximately(5, 0.5);
        forward.StreamRatio.Should().NotBeNull("every stream received bytes, so the ECMP input is there");
        reverse.StreamRatio.Should().NotBeNull();
        forward.StreamStats.Should().HaveCount(4, "the initiator's own sender stats");
        reverse.StreamStats.Should().HaveCount(4, "the responder's sender stats from its Result");
        forward.ReachedRate.Should().BeTrue();
        run.Phases.Select(p => p.DisplayName).Should().Contain(["HQ → Branch-02", "Branch-02 → HQ"], "directions are labelled with device names");
        run.Badges.Should().NotContain(b => b.Kind == BadgeKind.TcpStatsUnavailable);
        pair.Initiator.Runs.Chunks.Should().Contain(c => c.RunId == run.Id && c.Kind == SampleChunkKind.ThroughputIntervals);
        pair.Initiator.Runs.Chunks.Where(c => c.RunId == run.Id && c.Kind == SampleChunkKind.ThroughputStreams).Should().HaveCount(2, "one sender-stats chunk per direction");
        var copy = await AsyncAssert.CompletesAsync(pair.Responder.Runs.WaitForAsync(r => r.Id == run.Id && r.Outcome.State == RunState.Completed));
        copy.IsInitiator.Should().BeFalse("both ends store the run");
    }

    [Fact]
    [Trait("Category", "Timing")]
    public async Task CommissionLink_TwoLoopbackEngines_StoresUnderLoadSummary()
    {
        // Find MTU is PRP 11's: its phase runs on the instant fakes; everything else is real.
        var options = new LoopbackOptions { Runners = [new FakeTestRunner(TestKind.PathMtu)], Responders = [new FakeTestResponder(TestKind.PathMtu)] };
        await using var pair = await LoopbackPair.StartAsync(options);

        var session = await AsyncAssert.CompletesAsync(
            pair.Initiator.Coordinator.StartPlannedAsync(Request(pair, ProfileKind.CommissionLink), Shorten, CancellationToken.None));
        var run = await AsyncAssert.CompletesAsync(session.Completion, TimeSpan.FromSeconds(90));

        output.WriteLine($"{run.Outcome.DisplayText}; phases {string.Join(", ", run.Phases.Select(p => p.Kind + ":" + p.State))}");
        var underLoad = run.Summary.UnderLoad;
        output.WriteLine($"idle {underLoad?.IdleP50Ms:0.000} ms; loaded {underLoad?.ForwardLoadedP50Ms:0.000} / {underLoad?.ReverseLoadedP50Ms:0.000} ms; after {underLoad?.AfterLoadP50Ms:0.000} ms");
        run.Outcome.State.Should().Be(RunState.Completed);
        underLoad.Should().NotBeNull();
        underLoad!.ForwardLoadedP50Ms.Should().NotBeNull();
        underLoad.ReverseLoadedP50Ms.Should().NotBeNull();
        underLoad.AfterLoadP50Ms.Should().NotBeNull("Latency after load is the plain echo after the loaded phases");
        underLoad.ForwardGrade.Should().NotBeNull();
        run.Summary.Throughput!.Forward.Should().NotBeNull();
        run.Summary.Throughput.Reverse.Should().NotBeNull();
        var stored = await AsyncAssert.CompletesAsync(pair.Initiator.Queries.LoadSnapshotAsync(run.Id, CancellationToken.None));
        stored!.LoadedSpans.Select(s => s.Direction).Should().Equal(
            [TestDirection.InitiatorToResponder, TestDirection.ResponderToInitiator], "the loaded spans are stored and read back");
        stored.LoadedSpans.Should().OnlyContain(s => s.ToNs - s.FromNs >= 4_000_000_000, "each span is the direction after its warm-up");
    }

    private static RunRequest Request(LoopbackPair pair, ProfileKind profile) =>
        new(pair.Responder.Id, profile, null, 5, s_perDirection, new ReportedUser("a.lee", pair.Initiator.Name));

    /// <summary>The shortest phases that still measure: 5 s idle latency, 3 connect attempts, a 0.5 s late threshold.</summary>
    private static RunPlan Shorten(RunPlan plan) => plan with
    {
        Phases = [.. plan.Phases.Select(phase => phase with { Specs = [.. phase.Specs.Select(spec => Shorten(phase.Kind, spec))] })],
    };

    private static TestSpec Shorten(PhaseKind phase, TestSpec spec) => spec switch
    {
        UdpEchoSpec echo => echo with
        {
            LateThreshold = s_late,
            Duration = phase == PhaseKind.Latency ? TimeSpan.FromSeconds(5) : echo.Duration,
        },
        TcpConnectSpec connect => connect with { Attempts = 3 },
        _ => spec,
    };
}
