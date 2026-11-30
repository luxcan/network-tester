using NetworkTester.Domain;
using NetworkTester.Domain.Devices;
using NetworkTester.Domain.Limits;
using NetworkTester.Domain.Profiles;
using NetworkTester.Domain.Specs;
using NetworkTester.Engine.Monitoring;
using NetworkTester.Engine.Runners.UdpEcho;
using NetworkTester.Tests.Shared;

namespace NetworkTester.Engine.Tests.Monitoring;

/// <summary>The small pure rules of PRP 14: the pseudo-run id, the metered pre-tick, the segment plan, the responder's grant rule.</summary>
public sealed class MonitoringRulesTests
{
    private static readonly DeviceId s_peer = new(Guid.Parse("33333333-3333-3333-3333-333333333333"));

    [Fact]
    public void MonitoringPseudoRun_IdFor_IsStablePerPeer()
    {
        var other = new DeviceId(Guid.Parse("44444444-4444-4444-4444-444444444444"));

        MonitoringPseudoRun.IdFor(s_peer).Should().Be(MonitoringPseudoRun.IdFor(new DeviceId(s_peer.Value)), "the same id on every start (G8)");
        MonitoringPseudoRun.IdFor(other).Should().NotBe(MonitoringPseudoRun.IdFor(s_peer));
        var run = MonitoringPseudoRun.Create(s_peer, "HQ", TestTimes.Start);
        run.Profile.Should().Be(ProfileKind.Monitoring, "PRP 05 G15: never listed");
        run.Outcome.State.Should().Be(Domain.Runs.RunState.Completed, "orphan recovery never sees it");
        MonitoringPseudoRun.HourlyChunkIndex(TestTimes.Start).Should().Be((int)(TestTimes.Start - DateTimeOffset.UnixEpoch).TotalHours);
    }

    [Fact]
    public void MeteredPreTick_WindowsTurnsMetered_TicksOnceAndRespectsOperatorUntick()
    {
        var link = LinkSettings.DefaultFor(s_peer);

        var ticked = MeteredPreTick.Apply(link, windowsSaysMetered: true);
        ticked.Should().NotBeNull();
        ticked!.Metered.Should().BeTrue("Windows turned metered: pre-ticked");
        ticked.MeteredReportedByWindows.Should().BeTrue();

        var unticked = ticked with { Metered = false };
        MeteredPreTick.Apply(unticked, windowsSaysMetered: true).Should().BeNull("the operator unticked it and Windows still says the same");

        var cleared = MeteredPreTick.Apply(unticked, windowsSaysMetered: false);
        cleared!.Metered.Should().BeFalse();
        cleared.MeteredReportedByWindows.Should().BeFalse();
        MeteredPreTick.Apply(cleared, windowsSaysMetered: true)!.Metered.Should().BeTrue("a new false → true change ticks it again");
    }

    [Fact]
    public void MonitoringService_SegmentBoundary_NoMissingProbe()
    {
        var phase = TimeSpan.FromMilliseconds(37);
        var first = MonitoringSegmentPlanner.FirstStart(TestTimes.Start.AddSeconds(20), phase);
        var firstEnd = MonitoringSegmentPlanner.SegmentEnd(first, phase);
        var second = firstEnd;
        var secondEnd = MonitoringSegmentPlanner.SegmentEnd(second, phase);

        first.Should().Be(TestTimes.Start.AddMinutes(1) + phase, "the next minute boundary plus the pair's phase");
        firstEnd.Should().Be(new DateTimeOffset(2026, 1, 15, 10, 0, 0, TimeSpan.Zero) + phase, "segments end on the whole hour");
        (secondEnd - second).Should().Be(TimeSpan.FromHours(1));
        var a = MonitoringSegmentPlanner.SpecFor(10, first, firstEnd, firstSegment: true);
        var b = MonitoringSegmentPlanner.SpecFor(10, second, secondEnd, firstSegment: false);

        // The boundary minute 10:00 holds A's probes up to 10:00 + phase and B's from there: 600 at 10 pps, none missing.
        var sends = Sends(first, a).Concat(Sends(second, b)).ToList();
        var boundary = new DateTimeOffset(2026, 1, 15, 10, 0, 0, TimeSpan.Zero);
        sends.Count(t => t >= boundary && t < boundary.AddMinutes(1)).Should().Be(600);
        sends.Count(t => t >= boundary.AddMinutes(-1) && t < boundary).Should().Be(600);
        (second - Sends(first, a).Last()).Should().Be(TimeSpan.FromMilliseconds(100), "B's first probe follows A's last by exactly one interval");
        b.WarmupProbes.Should().Be(0, "warm-up on the first segment only");
        a.WarmupProbes.Should().Be(NetworkTesterDefaults.EchoWarmupProbes);
        a.LargeEvery.Should().Be(0, "small probes only (M-22)");
        a.SmallPayloadBytes.Should().Be(72);
    }

    [Fact]
    public void MonitoringSegmentPlanner_FirstBoundaryTooClose_TakesTheNextOne()
    {
        var start = MonitoringSegmentPlanner.FirstStart(TestTimes.Start.AddSeconds(55), TimeSpan.Zero);

        start.Should().Be(TestTimes.Start.AddMinutes(2), "5 s is too short for the TestRequest and Start before it");
    }

    [Fact]
    public void MonitoringGrantRule_ResponderUnticked_RefusesDisabled()
    {
        var link = LinkSettings.DefaultFor(s_peer) with { MonitoringEnabled = false };

        var decision = MonitoringGrantRule.Apply(Spec(10), link, "Branch-02");

        decision.Reject.Should().Be(TestRejectReason.Disabled);
        decision.RejectDetail.Should().Be("Branch-02 has turned monitoring off for this pair");
    }

    [Fact]
    public void MonitoringGrantRule_ResponderMetered_ClampsToOnePps()
    {
        var link = LinkSettings.DefaultFor(s_peer) with { Metered = true };

        var decision = MonitoringGrantRule.Apply(Spec(10), link, "Branch-02");

        decision.Spec!.RatePps.Should().Be(1);
        decision.Reason.Should().Be("Branch-02 marks this link metered, so monitoring runs at 1 pps");
    }

    [Fact]
    public void MonitoringGrantRule_NotTheMonitoringShape_Refused()
    {
        var link = LinkSettings.DefaultFor(s_peer);

        MonitoringGrantRule.Apply(Spec(50), link, "Branch-02").Reject.Should().Be(TestRejectReason.NotAllowed, "no heavier echo under the monitoring profile");
        MonitoringGrantRule.Apply(Spec(10) with { LargeEvery = 10 }, link, "Branch-02").Reject.Should().Be(TestRejectReason.NotAllowed);
        MonitoringGrantRule.Apply(Spec(10) with { Duration = TimeSpan.FromHours(3) }, link, "Branch-02").Reject.Should().Be(TestRejectReason.NotAllowed);
        MonitoringGrantRule.Apply(Spec(10), link, "Branch-02").Spec.Should().Be(Spec(10));
    }

    /// <summary>The send slots of a fixed-schedule segment: one interval apart from its start (PRP 09's scheduler).</summary>
    private static IEnumerable<DateTimeOffset> Sends(DateTimeOffset start, UdpEchoSpec spec)
    {
        var count = UdpEchoRunner.ProbeCount(spec);
        for (long i = 0; i < count; i++)
        {
            yield return start + TimeSpan.FromTicks(i * TimeSpan.TicksPerSecond / spec.RatePps);
        }
    }

    private static UdpEchoSpec Spec(int rate) =>
        MonitoringSegmentPlanner.SpecFor(rate, TestTimes.Start, TestTimes.Start.AddHours(1), firstSegment: false);
}
