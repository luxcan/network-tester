using NetworkTester.Domain.Badges;
using NetworkTester.Domain.Findings;
using NetworkTester.Domain.Latency;
using NetworkTester.Domain.Profiles;
using NetworkTester.Domain.Runs;
using NetworkTester.Domain.Specs;
using NetworkTester.Domain.Tests.Support;
using NetworkTester.Domain.Throughput;
using static NetworkTester.Domain.Tests.Support.Summaries;

namespace NetworkTester.Domain.Tests.Findings;

public class FindingsEngineTests
{
    private const string NeitherPc = "Neither PC was the limit: busiest core under 50 %, network card under 50 %, no drops.";
    private static readonly PhaseKind[] s_allPhases = Enum.GetValues<PhaseKind>();

    [Fact]
    public void RunDetailMockup_CommissionRunning_ThreeFindingsWordForWord()
    {
        var findings = FindingsEngine.Evaluate(CommissionRunning());

        findings.Should().Equal(
            new Finding(FindingCode.CallsVerdict, Level.Green, "Idle latency is good for calls so far."),
            new Finding(FindingCode.PathMtu, Level.Green, "Large packets pass both ways (path MTU 1,400 B)."),
            new Finding(FindingCode.Bufferbloat, Level.Amber, "Latency under load is +6 ms so far; final verdict when the load ends."));
    }

    [Fact]
    public void RunDetailMockup_CommissionCompleted_WordForWord()
    {
        var findings = FindingsEngine.Evaluate(CommissionCompleted());

        // The mockup's five lines in order; M-14 adds the overhead guess after the MTU line (PRP 04 Deviations).
        findings.Should().Equal(
            new Finding(FindingCode.CallsVerdict, Level.Green, "Good for calls when idle: p95 14.1 ms, 1 of 2,900 lost, no gap over 20 ms."),
            new Finding(FindingCode.PathMtu, Level.Green, "Large packets pass both ways (path MTU 1,400 B): no tunnel fragmentation problem."),
            new Finding(FindingCode.PathMtu, Level.Green, "Path MTU 1400 (IPv4), about 100 B tunnel overhead likely."),
            new Finding(FindingCode.Bufferbloat, Level.Green, "Latency rises only 6 ms under load: no bufferbloat."),
            new Finding(FindingCode.ThroughputReachedRate, Level.Green,
                "Throughput reached the chosen 400 Mbit/s both ways, all 4 streams even: no bad link member."),
            new Finding(FindingCode.HostLimit, Level.Green, NeitherPc));
        CoverageLine.NotTested(ProfileKind.CommissionLink).Should().Be("Not tested: QoS classes, other times of day (see monitoring).");
    }

    [Fact]
    public void RunDetailMockup_LatencyCompleted_WordForWord()
    {
        var findings = FindingsEngine.Evaluate(LatencyCompleted());

        findings.Should().Equal(
            new Finding(FindingCode.CallsVerdict, Level.Green, "Good for calls when idle: p95 14.1 ms, 1 of 2,900 lost, no gap over 20 ms."),
            new Finding(FindingCode.SteadyHour, Level.Green, "Steady for the whole hour: no step in RTT, no loss burst."),
            new Finding(FindingCode.HostLimit, Level.Green, NeitherPc));
    }

    [Fact]
    public void RunDetailMockup_ThroughputCompleted_WordForWord()
    {
        var findings = FindingsEngine.Evaluate(ThroughputCompleted());

        findings.Should().Equal(
            new Finding(FindingCode.ThroughputReachedRate, Level.Green,
                "Throughput reached the chosen 400 Mbit/s both ways, all 4 streams even: no bad link member."),
            new Finding(FindingCode.HostLimit, Level.Green, NeitherPc));
    }

    [Fact]
    public void EveryText_EndsWithOnePeriod()
    {
        var inputs = new[]
        {
            CommissionRunning(),
            CommissionCompleted(),
            LatencyCompleted(),
            ThroughputCompleted(),
            LatencyCompleted() with
            {
                Summary = new RunSummary
                {
                    Latency = LatencyResult() with { Small = Rtt(pdv: 72), MtuHint = true, SmallLoss = Loss(bursts: Bursts(5)) },
                    Connect = Connect(timedOut: 2, synRetransmitted: 1),
                },
                Outcome = RunOutcome.StoppedAppClosed(Peer),
            },
            QuickCheck(LatencyResult() with { NoEchoes = true }) with { PeerNotRunning = true },
        };

        var texts = inputs.SelectMany(FindingsEngine.Evaluate).Select(f => f.Text).ToArray();

        texts.Should().NotBeEmpty();
        texts.Should().OnlyContain(t => t.EndsWith('.') && !t.EndsWith("..", StringComparison.Ordinal));
    }

    [Fact]
    public void OnlyTestsTheProfileRan()
    {
        var input = ThroughputCompleted() with
        {
            Summary = ThroughputCompleted().Summary with
            {
                Latency = LatencyResult() with { MtuHint = true, Small = Rtt(pdv: 90) },
                Mtu = MtuResult(1_200, 1_200),
                Connect = Connect(timedOut: 3),
                UnderLoad = UnderLoad(240, 250),
            },
        };

        var codes = FindingsEngine.Evaluate(input).Select(f => f.Code).ToArray();

        codes.Should().NotContain(new[]
        {
            FindingCode.CallsVerdict, FindingCode.PathMtu, FindingCode.LargePacketsLost, FindingCode.Bufferbloat, FindingCode.ConnectFailures,
        });
        codes.Should().Contain(FindingCode.ThroughputReachedRate);
    }

    [Fact]
    public void NoEchoes_UnreachableOnly_NoHundredPercentLoss()
    {
        var latency = LatencyResult() with
        {
            NoEchoes = true,
            Small = Rtt(null, null, null, null),
            SmallLoss = Loss(lost: 2_900, gapMs: 58_000, lostForward: 2_900, lostReverse: 0, bursts: Bursts(1)),
        };

        FindingsEngine.Evaluate(QuickCheck(latency)).Should().Equal(
            new Finding(FindingCode.Unreachable, Level.Red, "Responder unreachable on UDP 47201 (firewall?)."));
    }

    [Fact]
    public void ReturnPathBlocked_Wording()
    {
        var latency = LatencyResult() with { NoEchoes = true, ReturnPathBlocked = true };

        FindingsEngine.Evaluate(QuickCheck(latency)).Should().Equal(
            new Finding(FindingCode.Unreachable, Level.Red, "Probes reached Branch-02 but no echo came back: the return path is blocked."));
    }

    [Fact]
    public void PeerNotRunning_Wording()
    {
        var input = QuickCheck(null) with { PeerNotRunning = true, Summary = RunSummary.Empty, Outcome = RunOutcome.Failed("Network Tester is not running there") };

        FindingsEngine.Evaluate(input).Should().Equal(
            new Finding(FindingCode.NotRunning, Level.Red, "Network Tester is not running there."));
    }

    [Fact]
    public void StoppedAppClosed_Wording()
    {
        var input = QuickCheck(LatencyResult()) with { Outcome = RunOutcome.StoppedAppClosed(Peer) };

        FindingsEngine.Evaluate(input).Should().ContainSingle(f => f.Code == FindingCode.StoppedAppClosed)
            .Which.Should().Be(new Finding(FindingCode.StoppedAppClosed, Level.Amber, "Stopped: app closed at Branch-02."));
    }

    [Fact]
    public void StoppedByUser_NoAppClosedFinding()
    {
        var input = QuickCheck(LatencyResult()) with { Outcome = RunOutcome.StoppedByUser("a.lee", TimeSpan.FromSeconds(14)) };

        FindingsEngine.Evaluate(input).Should().NotContain(f => f.Code == FindingCode.StoppedAppClosed);
    }

    [Fact]
    public void LossBurst_WallClockInZone()
    {
        // 01:14:20 UTC is 09:14:20 in the computing device's UTC+8 zone.
        var zone = TimeZoneInfo.CreateCustomTimeZone("Test+8", TimeSpan.FromHours(8), "Test+8", "Test+8");
        var burst = new LossEpisode(At(1, 14, 20), At(1, 14, 23), 150, 3_000, null);
        var input = QuickCheck(LatencyResult() with { SmallLoss = Loss(lost: 150, gapMs: 3_000, bursts: [burst]) }) with { TimeZone = zone };

        FindingsEngine.Evaluate(input).Should().ContainSingle(f => f.Code == FindingCode.LossBurst)
            .Which.Should().Be(new Finding(FindingCode.LossBurst, Level.Red, "Loss burst 09:14:20-09:14:23, 3 s."));
    }

    [Fact]
    public void FourBursts_ThreeListedPlusMore()
    {
        var four = FindingsEngine.Evaluate(QuickCheck(LatencyResult() with { SmallLoss = Loss(lost: 200, gapMs: 3_000, bursts: Bursts(4)) }))
            .Where(f => f.Code == FindingCode.LossBurst).ToArray();
        var five = FindingsEngine.Evaluate(QuickCheck(LatencyResult() with { SmallLoss = Loss(lost: 250, gapMs: 3_000, bursts: Bursts(5)) }))
            .Where(f => f.Code == FindingCode.LossBurst).ToArray();

        four.Select(f => f.Level).Should().Equal(Level.Red, Level.Red, Level.Red, Level.Amber);
        four[0].Text.Should().Be("Loss burst 09:20:00-09:20:03, 3 s.");
        four[3].Text.Should().Be("1 more loss burst (see the chart).");
        five[3].Text.Should().Be("2 more loss bursts (see the chart).");
    }

    [Fact]
    public void LossDirection_ReverseOnly()
    {
        var input = QuickCheck(LatencyResult() with { SmallLoss = Loss(sent: 3_000, lost: 12, lostForward: 0, lostReverse: 12) });

        FindingsEngine.Evaluate(input).Should().ContainSingle(f => f.Code == FindingCode.LossDirection)
            .Which.Should().Be(new Finding(FindingCode.LossDirection, Level.Amber, "Lost on Branch-02 → HQ only: 12 of 3,000."));
    }

    [Fact]
    public void LossDirection_BothWays_NoFinding()
    {
        var input = QuickCheck(LatencyResult() with { SmallLoss = Loss(sent: 3_000, lost: 12, lostForward: 2, lostReverse: 10) });

        FindingsEngine.Evaluate(input).Should().NotContain(f => f.Code == FindingCode.LossDirection);
    }

    [Fact]
    public void DirectionalRise_OtherSteady()
    {
        var steady = QuickCheck(LatencyResult() with { Directional = Directional(reverseRise: 40, reverseRiseAt: At(9, 14, 30)) });
        var both = QuickCheck(LatencyResult() with
        {
            Directional = Directional(forwardRise: 15, forwardRiseAt: At(9, 13), reverseRise: 40, reverseRiseAt: At(9, 14, 30)),
        });

        Rise(steady).Should().Be(new Finding(FindingCode.DirectionalDelayRise, Level.Amber,
            "Branch-02 → HQ delay rose 40 ms at 09:14, HQ → Branch-02 steady."));
        Rise(both).Text.Should().Be("Branch-02 → HQ delay rose 40 ms at 09:14, HQ → Branch-02 rose 15 ms.");

        static Finding Rise(FindingsInput input) =>
            FindingsEngine.Evaluate(input).Single(f => f.Code == FindingCode.DirectionalDelayRise);
    }

    [Fact]
    public void LevelShift_Wording()
    {
        var input = LatencyCompleted() with
        {
            Summary = new RunSummary { Latency = LatencyResult(TimeSpan.FromHours(1)) with { LevelShift = new LevelShift(12, 19, At(9, 31)) } },
        };

        var findings = FindingsEngine.Evaluate(input);

        findings.Should().ContainSingle(f => f.Code == FindingCode.LevelShift).Which.Should().Be(new Finding(FindingCode.LevelShift, Level.Amber,
            "RTT stepped from 12 ms to 19 ms at 09:31 and stayed: the path probably changed (failover or reroute)."));
        findings.Should().NotContain(f => f.Code == FindingCode.SteadyHour);
    }

    [Fact]
    public void SteadyHour_ShortRunOrBurst_NotClaimed()
    {
        var shortRun = LatencyCompleted() with { Summary = new RunSummary { Latency = LatencyResult(TimeSpan.FromMinutes(59)) with { LevelShiftEvaluated = true } } };
        var burst = LatencyCompleted() with
        {
            Summary = new RunSummary { Latency = LatencyResult(TimeSpan.FromHours(1)) with { SmallLoss = Loss(lost: 150, gapMs: 3_000, bursts: Bursts(1)) } },
        };

        FindingsEngine.Evaluate(shortRun).Should().NotContain(f => f.Code == FindingCode.SteadyHour);
        FindingsEngine.Evaluate(burst).Should().NotContain(f => f.Code == FindingCode.SteadyHour);
    }

    [Fact]
    public void LargePacketsLost_QuickCheck_Wording()
    {
        var lost = QuickCheck(LatencyResult() with { MtuHint = true });
        var refused = QuickCheck(LatencyResult() with { MtuHint = true, LargeSendFailures = 5, LocalPmtuCacheBytes = 1_400 });

        FindingsEngine.Evaluate(lost).Should().ContainSingle(f => f.Code == FindingCode.LargePacketsLost).Which.Should().Be(new Finding(
            FindingCode.LargePacketsLost, Level.Amber,
            "Large packets lost, small fine: MTU or fragmentation likely. Run Find MTU (part of Commission link)."));
        FindingsEngine.Evaluate(refused).Single(f => f.Code == FindingCode.LargePacketsLost).Text.Should().Be(
            "Large packets refused by this PC: local PMTU cache says 1,400 B. Run Find MTU (part of Commission link).");
    }

    [Fact]
    public void LargePacketsLost_NotInCommissionLink()
    {
        var input = CommissionCompleted() with { Summary = CommissionCompleted().Summary with { Latency = LatencyResult() with { MtuHint = true } } };

        FindingsEngine.Evaluate(input).Should().NotContain(f => f.Code == FindingCode.LargePacketsLost);
    }

    [Fact]
    public void PathMtu1400_OverheadLine()
    {
        FindingsEngine.Evaluate(CommissionCompleted()).Should().Contain(
            new Finding(FindingCode.PathMtu, Level.Green, "Path MTU 1400 (IPv4), about 100 B tunnel overhead likely."));
    }

    [Fact]
    public void PathMtu1500_NoOverheadLine()
    {
        var input = CommissionCompleted() with { Summary = CommissionCompleted().Summary with { Mtu = MtuResult(1_500, 1_500) } };

        FindingsEngine.Evaluate(input).Where(f => f.Code == FindingCode.PathMtu).Select(f => f.Text).Should().Equal(
            "Large packets pass both ways (path MTU 1,500 B): no tunnel fragmentation problem.");
    }

    [Fact]
    public void PathMtuFailsLargeProbe_Red()
    {
        var input = CommissionCompleted() with { Summary = CommissionCompleted().Summary with { Mtu = MtuResult(1_200, 1_400) } };

        FindingsEngine.Evaluate(input).Where(f => f.Code == FindingCode.PathMtu).Should().Equal(
            new Finding(FindingCode.PathMtu, Level.Green, "Path MTU 1200 (IPv4), about 300 B tunnel overhead likely."),
            new Finding(FindingCode.PathMtu, Level.Red,
                "Large packets fail HQ → Branch-02 (path MTU 1,200 B): TCP may work while large UDP/VPN frames fail."));
    }

    [Fact]
    public void Bufferbloat_PoorForward_Wording()
    {
        var poor = CommissionCompleted() with { Summary = CommissionCompleted().Summary with { UnderLoad = UnderLoad(240, 5.8) } };
        var fair = CommissionCompleted() with { Summary = CommissionCompleted().Summary with { UnderLoad = UnderLoad(180, 5.8) } };

        FindingsEngine.Evaluate(poor).Where(f => f.Code == FindingCode.Bufferbloat).Should().Equal(
            new Finding(FindingCode.Bufferbloat, Level.Red, "+240 ms while loading HQ → Branch-02 (Poor): bufferbloat in that direction."));
        FindingsEngine.Evaluate(fair).Where(f => f.Code == FindingCode.Bufferbloat).Should().Equal(
            new Finding(FindingCode.Bufferbloat, Level.Amber, "+180 ms while loading HQ → Branch-02 (Fair): bufferbloat in that direction."));
    }

    [Fact]
    public void Bufferbloat_LossUnderLoad_TailDrop()
    {
        var input = CommissionCompleted() with
        {
            Summary = CommissionCompleted().Summary with { UnderLoad = UnderLoad(reverseLoss: Loss(sent: 160, lost: 3)) },
        };

        FindingsEngine.Evaluate(input).Where(f => f.Code == FindingCode.Bufferbloat).Should().Equal(
            new Finding(FindingCode.Bufferbloat, Level.Green, "Latency rises only 6 ms under load: no bufferbloat."),
            new Finding(FindingCode.Bufferbloat, Level.Amber, "3 of 160 probes lost while loading Branch-02 → HQ: likely tail drop."));
    }

    [Fact]
    public void Bufferbloat_StoppedBeforeReverseLoad_NoBothWaysClaim()
    {
        var good = StoppedDuringReverseLoad(UnderLoad(reverseIncrease: null));
        var poor = StoppedDuringReverseLoad(UnderLoad(240, reverseIncrease: null));

        FindingsEngine.Evaluate(good).Where(f => f.Code == FindingCode.Bufferbloat).Should().BeEmpty();
        FindingsEngine.Evaluate(poor).Where(f => f.Code == FindingCode.Bufferbloat).Should().Equal(
            new Finding(FindingCode.Bufferbloat, Level.Red, "+240 ms while loading HQ → Branch-02 (Poor): bufferbloat in that direction."));
    }

    [Fact]
    public void Bufferbloat_StoppedDuringReverseLoad_PartialReverseGradeNotWorded()
    {
        var input = StoppedDuringReverseLoad(UnderLoad(6, 240));

        FindingsEngine.Evaluate(input).Where(f => f.Code == FindingCode.Bufferbloat).Should().BeEmpty();
    }

    [Fact]
    public void PathMtu_StoppedDuringFindMtu_NoMtuClaim()
    {
        var input = CommissionCompleted() with
        {
            Summary = CommissionCompleted().Summary with { Mtu = MtuResult(1_400, null), UnderLoad = null, Throughput = null },
            CompletedPhases = [PhaseKind.Connecting, PhaseKind.ConnectTime, PhaseKind.Latency],
            Outcome = RunOutcome.StoppedByUser("a.lee", TimeSpan.FromSeconds(65)),
        };

        FindingsEngine.Evaluate(input).Where(f => f.Code == FindingCode.PathMtu).Should().BeEmpty();
    }

    [Fact]
    public void Throughput_NotReached_PairAndWindowLimited()
    {
        var plain = ThroughputCompleted() with
        {
            Summary = new RunSummary
            {
                Throughput = new ThroughputSummary(
                    Direction(TestDirection.InitiatorToResponder, 300, reached: false),
                    Direction(TestDirection.ResponderToInitiator, 398)),
            },
        };
        var window = plain with
        {
            Summary = new RunSummary
            {
                Throughput = new ThroughputSummary(
                    Direction(TestDirection.InitiatorToResponder, 300, reached: false, windowLimited: true),
                    Direction(TestDirection.ResponderToInitiator, 398, streamRatio: 2.6)),
            },
        };

        FindingsEngine.Evaluate(plain).Where(f => f.Code != FindingCode.HostLimit).Should().Equal(
            new Finding(FindingCode.ThroughputReachedRate, Level.Amber, "Throughput reached 300 / 398 Mbit/s of the chosen 400 Mbit/s."),
            new Finding(FindingCode.StreamsEven, Level.Green, "All 4 streams even: no bad link member."));
        FindingsEngine.Evaluate(window).Where(f => f.Code != FindingCode.HostLimit).Should().Equal(
            new Finding(FindingCode.WindowLimited, Level.Amber, "Window-limited: HQ → Branch-02 reached 300 Mbit/s of 400 Mbit/s."),
            new Finding(FindingCode.EcmpSuspect, Level.Amber, "Possible ECMP/LAG hashing onto a bad member."));
    }

    [Fact]
    public void Throughput_Reached_Uneven_SeparateLines_AndAboveContract()
    {
        var above = new TrustBadge(BadgeKind.AboveLinkSpeed, Level.Amber, "Above contract: burst allowance or compression", BadgeSide.Run);
        var input = ThroughputCompleted() with
        {
            Summary = new RunSummary
            {
                Throughput = new ThroughputSummary(
                    Direction(TestDirection.InitiatorToResponder, 399, anyStreamEmpty: true, streamRatio: null),
                    Direction(TestDirection.ResponderToInitiator, 398)),
            },
            Badges = [above],
        };

        FindingsEngine.Evaluate(input).Where(f => f.Code != FindingCode.HostLimit).Should().Equal(
            new Finding(FindingCode.ThroughputReachedRate, Level.Green, "Throughput reached the chosen 400 Mbit/s both ways."),
            new Finding(FindingCode.EcmpSuspect, Level.Amber, "Possible ECMP/LAG hashing onto a bad member."),
            new Finding(FindingCode.AboveContract, Level.Amber, "Above contract: burst allowance or compression."));
    }

    [Fact]
    public void HostLimit_PeerCpuRed_Wording()
    {
        var input = WithBadges(ThroughputCompleted() with
        {
            PeerHost = HostSeries.Steady(Start, 30).WithBusiest(18, 4, 98).Build(),
        });

        var finding = FindingsEngine.Evaluate(input).Should().ContainSingle(f => f.Code == FindingCode.HostLimit).Subject;

        finding.Should().Be(new Finding(FindingCode.HostLimit, Level.Red,
            "Branch-02 was the limit: one core at 98 % during Branch-02 → HQ, so this is not a measure of the link."));
    }

    [Fact]
    public void HostLimit_LocalCpuAmber_TreatWithCare()
    {
        var input = WithBadges(ThroughputCompleted() with { LocalHost = HostSeries.Steady(Start, 30).WithBusiest(3, 3, 88).Build() });

        FindingsEngine.Evaluate(input).Single(f => f.Code == FindingCode.HostLimit).Should().Be(new Finding(FindingCode.HostLimit, Level.Amber,
            "HQ was the limit: one core at 88 % during HQ → Branch-02, so treat this result with care."));
    }

    [Fact]
    public void HostLimit_NicLimitAndDrops_FromBadges()
    {
        var input = ThroughputCompleted() with
        {
            Badges =
            [
                new TrustBadge(BadgeKind.LocalNicLimit, Level.Red, "Limited by local NIC (1 Gbit/s)", BadgeSide.Local),
                new TrustBadge(BadgeKind.HostReceiveDrops, Level.Amber, "Host receive drops", BadgeSide.Peer),
            ],
        };

        FindingsEngine.Evaluate(input).Where(f => f.Code == FindingCode.HostLimit).Should().Equal(
            new Finding(FindingCode.HostLimit, Level.Red, "Limited by local NIC (1 Gbit/s)."),
            new Finding(FindingCode.HostLimit, Level.Amber, "Branch-02 dropped received UDP packets during the run."));
    }

    [Fact]
    public void HostLimit_Neither_RequiresAllUnder50AndNoDrops()
    {
        var baseline = ThroughputCompleted();
        var cardError = baseline with { LocalHost = HostSeries.Steady(Start, 30).With(20, 1, s => s with { NicErrors = 1 }).Build() };
        var cardBusy = baseline with { PeerHost = HostSeries.Steady(Start, 30).With(5, 1, s => s with { InBps = 600_000_000 }).Build() };
        var noPeerSamples = baseline with { PeerHost = [] };
        var live = baseline with { IsFinal = false, CompletedPhases = s_allPhases };

        FindingsEngine.Evaluate(baseline).Should().Contain(f => f.Code == FindingCode.HostLimit && f.Text == NeitherPc);
        FindingsEngine.Evaluate(cardError).Should().NotContain(f => f.Code == FindingCode.HostLimit);
        FindingsEngine.Evaluate(cardBusy).Should().NotContain(f => f.Code == FindingCode.HostLimit);
        FindingsEngine.Evaluate(noPeerSamples).Should().NotContain(f => f.Code == FindingCode.HostLimit);
        FindingsEngine.Evaluate(live).Should().NotContain(f => f.Code == FindingCode.HostLimit);
    }

    [Fact]
    public void HostLimit_Core60_NoFinding()
    {
        var input = WithBadges(ThroughputCompleted() with { LocalHost = HostSeries.Steady(Start, 30, busiest: 60).Build() });

        input.Badges.Should().BeEmpty();
        FindingsEngine.Evaluate(input).Should().NotContain(f => f.Code == FindingCode.HostLimit);
    }

    [Fact]
    public void OtherTraffic_120Mbps_Wording()
    {
        var busy = ThroughputCompleted() with
        {
            LocalHost = HostSeries.Steady(Start, 30).With(0, 13, s => s with { OtherTrafficBps = 120_000_000 }).Build(),
        };
        var light = ThroughputCompleted() with
        {
            LocalHost = HostSeries.Steady(Start, 30).All(s => s with { OtherTrafficBps = 30_000_000 }).Build(),
        };

        FindingsEngine.Evaluate(busy).Should().ContainSingle(f => f.Code == FindingCode.OtherTraffic).Which.Should().Be(new Finding(
            FindingCode.OtherTraffic, Level.Amber, "HQ also carried 120 Mbit/s of other traffic during HQ → Branch-02."));
        FindingsEngine.Evaluate(light).Should().NotContain(f => f.Code == FindingCode.OtherTraffic);
    }

    [Fact]
    public void AdapterInPath_NamesTheDevice()
    {
        var input = ThroughputCompleted() with { Badges = [new TrustBadge(BadgeKind.AdapterType, Level.Amber, "Wi-Fi in path", BadgeSide.Peer)] };

        FindingsEngine.Evaluate(input).Should().ContainSingle(f => f.Code == FindingCode.AdapterInPath)
            .Which.Should().Be(new Finding(FindingCode.AdapterInPath, Level.Amber, "Wi-Fi in path at Branch-02."));
    }

    [Fact]
    public void ConnectFailures_TimedOut_Wording()
    {
        var some = QuickCheck(LatencyResult()) with { Summary = new RunSummary { Latency = LatencyResult(), Connect = Connect(timedOut: 2, synRetransmitted: 1) } };
        var all = QuickCheck(LatencyResult()) with { Summary = new RunSummary { Latency = LatencyResult(), Connect = Connect(refused: 4, timedOut: 5, reset: 1) } };

        FindingsEngine.Evaluate(some).Where(f => f.Code is FindingCode.ConnectFailures or FindingCode.SynRetransmitted).Should().Equal(
            new Finding(FindingCode.ConnectFailures, Level.Amber, "TCP handshake failures 2/10 (timed out)."),
            new Finding(FindingCode.SynRetransmitted, Level.Amber, "SYN retransmitted on 1 of 10 connects."));
        FindingsEngine.Evaluate(all).Single(f => f.Code == FindingCode.ConnectFailures).Should().Be(
            new Finding(FindingCode.ConnectFailures, Level.Red, "TCP handshake failures 10/10 (refused, timed out, reset)."));
    }

    [Fact]
    public void BadgeEcho_RestatesDriftFloorTooFew()
    {
        var input = ThroughputCompleted() with
        {
            Badges =
            [
                new TrustBadge(BadgeKind.ScheduleDrift, Level.Red, "Schedule drift: 11 % sent late", BadgeSide.Local),
                new TrustBadge(BadgeKind.TooFewSamples, Level.Amber, "Too few samples for p99", BadgeSide.Run),
                new TrustBadge(BadgeKind.NearInstrumentFloor, Level.Amber, "Near instrument floor", BadgeSide.Local),
                new TrustBadge(BadgeKind.ResponderBusy, Level.Amber, "Responder busy", BadgeSide.Peer),
            ],
        };

        FindingsEngine.Evaluate(input).Where(f => f.Code == FindingCode.BadgeEcho).Should().Equal(
            new Finding(FindingCode.BadgeEcho, Level.Red, "Schedule drift: 11 % sent late."),
            new Finding(FindingCode.BadgeEcho, Level.Amber, "Too few samples for p99."),
            new Finding(FindingCode.BadgeEcho, Level.Amber, "Near instrument floor."));
    }

    [Fact]
    public void Live_PhaseNotCompleted_NoFinding()
    {
        var input = QuickCheck(LatencyResult() with { Small = Rtt(pdv: 90), MtuHint = true }) with
        {
            Summary = new RunSummary { Latency = LatencyResult() with { Small = Rtt(pdv: 90) }, Connect = Connect(timedOut: 3) },
            IsFinal = false,
            CompletedPhases = [PhaseKind.Connecting],
            Outcome = RunOutcome.Running,
        };

        FindingsEngine.Evaluate(input).Should().BeEmpty();
    }

    [Fact]
    public void Live_LatencyDoneButNotGood_SoFarWithVerdictLevel()
    {
        var input = QuickCheck(LatencyResult() with { Small = Rtt(pdv: 72) }) with
        {
            IsFinal = false,
            CompletedPhases = [PhaseKind.Connecting, PhaseKind.ConnectTime, PhaseKind.Latency],
            Outcome = RunOutcome.Running,
        };

        FindingsEngine.Evaluate(input).Should().ContainSingle(f => f.Code == FindingCode.CallsVerdict)
            .Which.Should().Be(new Finding(FindingCode.CallsVerdict, Level.Red, "Not good for calls: PDV 72 ms, limit 50 so far."));
    }

    [Fact]
    public void ForwardIsNamedFromTheInitiator_WhenLocalResponds()
    {
        var input = QuickCheck(LatencyResult() with { SmallLoss = Loss(sent: 3_000, lost: 12, lostForward: 12, lostReverse: 0) })
            with
        { LocalIsInitiator = false };

        FindingsEngine.Evaluate(input).Single(f => f.Code == FindingCode.LossDirection).Text
            .Should().Be("Lost on Branch-02 → HQ only: 12 of 3,000.");
    }

    private static FindingsInput Input(ProfileKind profile, RunSummary summary, IReadOnlyList<PhaseSpan> spans, int hostSeconds) => new()
    {
        Profile = profile,
        LocalName = Local,
        PeerName = Peer,
        Summary = summary,
        Badges = [],
        MeasuringSpans = spans,
        CompletedPhases = s_allPhases,
        Outcome = RunOutcome.Completed,
        Thresholds = Calls,
        LocalHost = HostSeries.Steady(Start, hostSeconds).Build(),
        PeerHost = HostSeries.Steady(Start, hostSeconds).Build(),
        DataPort = NetworkTesterDefaults.DataPort,
        TimeZone = Zone,
        IsFinal = true,
    };

    /// <summary>A finished Quick check with no host samples (the finding under test stands alone).</summary>
    private static FindingsInput QuickCheck(LatencySummary? latency) =>
        Input(ProfileKind.QuickCheck, new RunSummary { Latency = latency, Connect = Connect() }, [LatencySpan(TimeSpan.FromSeconds(30))], 0);

    private static FindingsInput LatencyCompleted() =>
        Input(ProfileKind.Latency, new RunSummary { Latency = LatencyResult(TimeSpan.FromHours(1)), Connect = Connect() },
            [LatencySpan(TimeSpan.FromHours(1))], 60);

    private static FindingsInput ThroughputCompleted() =>
        Input(ProfileKind.Throughput, new RunSummary { Throughput = ThroughputResult() },
            [ForwardSpan(), ReverseSpan(Start + TimeSpan.FromSeconds(15))], 30);

    private static FindingsInput CommissionCompleted() =>
        Input(
            ProfileKind.CommissionLink,
            new RunSummary { Latency = LatencyResult(), Connect = Connect(), Mtu = MtuResult(), UnderLoad = UnderLoad(), Throughput = ThroughputResult() },
            [LatencySpan(), ForwardSpan(Start + TimeSpan.FromSeconds(70)), ReverseSpan(Start + TimeSpan.FromSeconds(85))],
            100);

    /// <summary>The mockup's running Commission link: loading HQ → Branch-02, 6 of 10 s.</summary>
    private static FindingsInput CommissionRunning() => CommissionCompleted() with
    {
        Summary = new RunSummary { Latency = LatencyResult(), Connect = Connect(), Mtu = MtuResult(), UnderLoad = UnderLoad(reverseIncrease: null) },
        CompletedPhases = [PhaseKind.Connecting, PhaseKind.ConnectTime, PhaseKind.Latency, PhaseKind.FindMtu],
        Outcome = RunOutcome.Running,
        IsFinal = false,
    };

    /// <summary>A final Commission link stopped while loading Branch-02 → HQ: the reverse load never finished.</summary>
    private static FindingsInput StoppedDuringReverseLoad(LoadedLatencySummary underLoad) => CommissionCompleted() with
    {
        Summary = CommissionCompleted().Summary with { UnderLoad = underLoad },
        CompletedPhases = [PhaseKind.Connecting, PhaseKind.ConnectTime, PhaseKind.Latency, PhaseKind.FindMtu, PhaseKind.ThroughputForward],
        Outcome = RunOutcome.StoppedByUser("a.lee", TimeSpan.FromSeconds(90)),
    };

    /// <summary>The badges the evaluator gives the same run, as the engine stores them at test time.</summary>
    private static FindingsInput WithBadges(FindingsInput input) => input with
    {
        Badges = TrustBadgeEvaluator.Evaluate(new BadgeInputs
        {
            LocalName = input.LocalName,
            PeerName = input.PeerName,
            LocalIsInitiator = input.LocalIsInitiator,
            Profile = input.Profile,
            Summary = input.Summary,
            MeasuringSpans = input.MeasuringSpans,
            LocalHost = input.LocalHost,
            PeerHost = input.PeerHost,
        }),
    };

    /// <summary><paramref name="count"/> 3 s bursts, one a minute from 09:20:00.</summary>
    private static IReadOnlyList<LossEpisode> Bursts(int count) =>
        [.. Enumerable.Range(0, count).Select(i => new LossEpisode(At(9, 20 + i), At(9, 20 + i, 3), 150, 3_000, null))];
}
