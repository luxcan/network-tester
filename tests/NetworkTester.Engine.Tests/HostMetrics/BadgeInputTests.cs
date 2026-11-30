using NetworkTester.Domain.Badges;
using NetworkTester.Domain.HostMetrics;
using NetworkTester.Domain.Profiles;
using NetworkTester.Domain.Runs;
using NetworkTester.Domain.Specs;
using NetworkTester.Domain.Throughput;
using NetworkTester.Engine.HostMetrics;
using NetworkTester.Engine.Tests.Support.Echo;
using NetworkTester.Tests.Shared;

namespace NetworkTester.Engine.Tests.HostMetrics;

/// <summary>
/// Each MVP host trigger of M-16, fed through the coordinator's input builder (<see cref="HostBadgeInputs"/>) and judged
/// by PRP 04's evaluator: the host series, ex-pacing, minimised / locked, the floor and the responder's count.
/// </summary>
public sealed class BadgeInputTests
{
    private static readonly DateTimeOffset s_start = TestTimes.Start;

    private static readonly PhaseSpan s_forward = new(
        PhaseKind.ThroughputForward, "HQ → Branch-02", s_start, s_start + TimeSpan.FromSeconds(12), TestDirection.InitiatorToResponder, 400);

    private static readonly PhaseSpan s_latency = new(PhaseKind.Latency, "Latency", s_start, s_start + TimeSpan.FromSeconds(30), null, 0);

    [Fact]
    public void BusiestCore90For4s_CpuBoundAmber()
    {
        var badges = Evaluate(local: Series(12, s => s with { BusiestCorePct = 90 }, from: 3, count: 4));

        badges.Should().ContainSingle(b => b.Kind == BadgeKind.CpuBound)
            .Which.Should().Be(new TrustBadge(BadgeKind.CpuBound, Level.Amber, "Sender CPU-bound (one core 90 %)", BadgeSide.Local));
    }

    [Fact]
    public void BusiestCore97For3s_CpuBoundRed()
    {
        var badges = Evaluate(local: Series(12, s => s with { BusiestCorePct = 97 }, from: 2, count: 3));

        badges.Should().ContainSingle(b => b.Kind == BadgeKind.CpuBound).Which.Level.Should().Be(Level.Red);
    }

    [Fact]
    public void BusiestCore99ButPacingThread95_NotCpuBound()
    {
        var badges = Evaluate(local: Series(12, s => s with { BusiestCorePct = 99, CpuTotalPct = 30, PacingCpuPct = 95 }));

        badges.Should().NotContain(b => b.Kind == BadgeKind.CpuBound, "G5: the spinning pacing thread is the tool's own load, not the PC's limit");
    }

    [Fact]
    public void BusiestCore99PacingUnknown_CpuBound()
    {
        var badges = Evaluate(local: Series(12, s => s with { BusiestCorePct = 99, CpuTotalPct = 30, PacingCpuPct = null }));

        badges.Should().Contain(b => b.Kind == BadgeKind.CpuBound, "a null pacing figure (an older peer) counts as 0 %");
    }

    [Fact]
    public void BusiestCore90For2s_NotCpuBound()
    {
        var badges = Evaluate(local: Series(12, s => s with { BusiestCorePct = 90 }, from: 4, count: 2));

        badges.Should().NotContain(b => b.Kind == BadgeKind.CpuBound, "the badge needs at least 3 s");
    }

    [Fact]
    public void PeerSideCpuBound_BadgeOnPeerSide()
    {
        var badges = Evaluate(peer: Series(12, s => s with { BusiestCorePct = 92 }, from: 2, count: 5));

        badges.Should().ContainSingle(b => b.Kind == BadgeKind.CpuBound)
            .Which.Should().Be(new TrustBadge(BadgeKind.CpuBound, Level.Amber, "Receiver CPU-bound (one core 92 %)", BadgeSide.Peer));
    }

    [Fact]
    public void Goodput95PercentOfNic_LocalNicLimitRed()
    {
        var summary = RunSummary.Empty with { Throughput = new ThroughputSummary(Forward(950), null) };

        var badges = Evaluate(summary: summary);

        badges.Should().ContainSingle(b => b.Kind == BadgeKind.LocalNicLimit)
            .Which.Should().Be(new TrustBadge(BadgeKind.LocalNicLimit, Level.Red, "Limited by local NIC (1 Gbit/s)", BadgeSide.Local));
    }

    [Fact]
    public void WifiAdapter_AdapterTypeAmber()
    {
        var badges = Evaluate(local: Series(12, s => s with { Connection = ConnectionKind.WiFi, WifiSignalPct = 72 }));

        badges.Should().ContainSingle(b => b.Kind == BadgeKind.AdapterType)
            .Which.Should().Be(new TrustBadge(BadgeKind.AdapterType, Level.Amber, "Wi-Fi in path", BadgeSide.Local));
    }

    [Fact]
    public void WifiAdapter_VpnAdapter_AdapterTypeAmber()
    {
        var badges = Evaluate(peer: Series(12, s => s with { Connection = ConnectionKind.Vpn, VpnAdapterInPath = true }));

        badges.Should().ContainSingle(b => b.Kind == BadgeKind.AdapterType)
            .Which.Should().Be(new TrustBadge(BadgeKind.AdapterType, Level.Amber, "Client VPN adapter in path", BadgeSide.Peer));
    }

    [Fact]
    public void UdpReceiveDropsRose_HostReceiveDrops()
    {
        var badges = Evaluate(local: Series(12, s => s with { UdpReceiveDrops = 14 }, from: 5, count: 1));

        badges.Should().ContainSingle(b => b.Kind == BadgeKind.HostReceiveDrops)
            .Which.Should().Be(new TrustBadge(BadgeKind.HostReceiveDrops, Level.Amber, "Host receive drops", BadgeSide.Local));
    }

    [Fact]
    public void ResponderReceivedMoreThanInitiatorSent_HostReceiveDrops()
    {
        var echo = EchoOutputs.Steady(10);
        var inputs = echo.ContributeTo(Inputs());
        var report = EchoOutputs.Report(echo) with { Received = 11 };

        var badges = TrustBadgeEvaluator.Evaluate(HostBadgeInputs.Fill(
            HostBadgeInputs.WithResponderReceived(inputs, report), Series(12), Series(12), false, false, null));

        badges.Should().ContainSingle(b => b.Kind == BadgeKind.HostReceiveDrops)
            .Which.Side.Should().Be(BadgeSide.Peer, "the responder (the peer of this initiator) counted more than was sent");
    }

    [Fact]
    public void JitterWithinTwiceFloor_NearInstrumentFloor()
    {
        var summary = LatencySummaryWithJitter(swingNs: 20_000);
        var floor = summary.Latency!.Jitter.MeanMs!.Value;

        var badges = Evaluate(summary: summary, floorMs: floor);

        badges.Should().ContainSingle(b => b.Kind == BadgeKind.NearInstrumentFloor)
            .Which.Should().Be(new TrustBadge(BadgeKind.NearInstrumentFloor, Level.Amber, "Near instrument floor", BadgeSide.Local));
    }

    [Fact]
    public void NoSelfTestYet_NearFloorNotJudged()
    {
        var summary = LatencySummaryWithJitter(swingNs: 0);

        var badges = Evaluate(summary: summary, floorMs: null);

        badges.Should().NotContain(b => b.Kind == BadgeKind.NearInstrumentFloor);
    }

    [Fact]
    public void MinimisedDuringRun_InformationalGreen()
    {
        var tracker = new InteractiveStateTracker(new Support.Timing.FakeClock());
        tracker.ReportMinimised(true);
        tracker.ReportMinimised(false);
        tracker.WasMinimisedOrLockedSince(0, out var minimised, out var locked);

        var badges = Evaluate(minimised: minimised, locked: locked);

        badges.Should().ContainSingle(b => b.Kind == BadgeKind.MinimisedOrLocked)
            .Which.Should().Be(new TrustBadge(BadgeKind.MinimisedOrLocked, Level.Green, "Window was minimised during the run", BadgeSide.Local));
    }

    [Fact]
    public void MinimisedDuringRun_LockedDuringRun_InformationalGreen()
    {
        var clock = new Support.Timing.FakeClock();
        var tracker = new InteractiveStateTracker(clock);
        tracker.PollLocked(true, clock.NowNs());
        clock.AdvanceNs(1_000_000_000);
        tracker.PollLocked(false, clock.NowNs());
        tracker.WasMinimisedOrLockedSince(0, out var minimised, out var locked);

        var badges = Evaluate(minimised: minimised, locked: locked);

        badges.Should().ContainSingle(b => b.Kind == BadgeKind.MinimisedOrLocked)
            .Which.Should().Be(new TrustBadge(BadgeKind.MinimisedOrLocked, Level.Green, "System was locked during the run", BadgeSide.Local));
    }

    [Fact]
    public void QuietHosts_NoHostBadge()
    {
        var badges = Evaluate();

        BadgeKind[] host = [BadgeKind.CpuBound, BadgeKind.LocalNicLimit, BadgeKind.AdapterType, BadgeKind.HostReceiveDrops, BadgeKind.NearInstrumentFloor, BadgeKind.MinimisedOrLocked];
        badges.Select(b => b.Kind).Should().NotIntersectWith(host);
    }

    private static IReadOnlyList<TrustBadge> Evaluate(
        IReadOnlyList<HostMetricsSample>? local = null,
        IReadOnlyList<HostMetricsSample>? peer = null,
        RunSummary? summary = null,
        double? floorMs = null,
        bool minimised = false,
        bool locked = false) =>
        TrustBadgeEvaluator.Evaluate(HostBadgeInputs.Fill(
            Inputs() with { Summary = summary ?? RunSummary.Empty }, local ?? Series(12), peer ?? Series(12), minimised, locked, floorMs));

    private static BadgeInputs Inputs() => new()
    {
        LocalName = "HQ",
        PeerName = "Branch-02",
        LocalIsInitiator = true,
        Profile = ProfileKind.CommissionLink,
        Summary = RunSummary.Empty,
        MeasuringSpans = [s_forward, s_latency],
        LinkSpeedMbps = 1_000,
    };

    /// <summary>A quiet wired PC, one sample a second from the run start; <paramref name="change"/> applies to [from, from + count).</summary>
    private static IReadOnlyList<HostMetricsSample> Series(int seconds, Func<HostMetricsSample, HostMetricsSample>? change = null, int from = 0, int? count = null) =>
        [.. Enumerable.Range(0, seconds).Select(i =>
        {
            var sample = new HostMetricsSample(
                (s_start + TimeSpan.FromSeconds(i)).UtcTicks, 15, 30, 2, "Ethernet", 1_000_000_000, true, 1_000_000, 1_000_000, 0, 0, 0, 0, 0,
                ConnectionKind.Wired, null, false, "Synced ±0.8 ms", 0);
            return change is not null && i >= from && i < from + (count ?? seconds) ? change(sample) : sample;
        })];

    private static DirectionThroughput Forward(double goodputMbps) => new(
        TestDirection.InitiatorToResponder, goodputMbps, goodputMbps, goodputMbps, [goodputMbps / 4, goodputMbps / 4, goodputMbps / 4, goodputMbps / 4], [],
        0, 1, "CUBIC", null, 1.0, 1_000, true, false, false);

    private static RunSummary LatencySummaryWithJitter(long swingNs)
    {
        var echo = EchoOutputs.Steady(1_000, ratePps: 100, rttNs: 10_000_000, swingNs: swingNs);
        return echo.ApplyTo(RunSummary.Empty, EchoOutputs.Report(echo));
    }
}
