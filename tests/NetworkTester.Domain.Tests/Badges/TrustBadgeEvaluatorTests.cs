using NetworkTester.Domain.Badges;
using NetworkTester.Domain.HostMetrics;
using NetworkTester.Domain.Profiles;
using NetworkTester.Domain.Runs;
using NetworkTester.Domain.Specs;
using NetworkTester.Domain.Tests.Support;
using NetworkTester.Domain.Throughput;
using static NetworkTester.Domain.Tests.Support.Summaries;

namespace NetworkTester.Domain.Tests.Badges;

public class TrustBadgeEvaluatorTests
{
    public static TheoryData<long, Level?, string?> DriftCases => new()
    {
        { 40, Level.Amber, "Schedule drift: 4 % sent late" },
        { 110, Level.Red, "Schedule drift: 11 % sent late" },
        { 5, null, null },
        { 10, null, null },
    };

    [Fact]
    public void CpuBound_ThreeSecondsAt88_Amber_SenderText()
    {
        var inputs = Throughputs(local: HostSeries.Steady(Start, 12).WithBusiest(3, 3, 88).Build());

        var badge = TrustBadgeEvaluator.Evaluate(inputs).Should().ContainSingle().Subject;

        badge.Should().Be(new TrustBadge(BadgeKind.CpuBound, Level.Amber, "Sender CPU-bound (one core 88 %)", BadgeSide.Local));
        badge.MarksNotAMeasureOfTheLink.Should().BeFalse();
    }

    [Fact]
    public void CpuBound_PeakAt97_Red()
    {
        var inputs = Throughputs(local: HostSeries.Steady(Start, 12).WithBusiest(3, 3, 90).WithBusiest(4, 1, 97).Build());

        var badge = TrustBadgeEvaluator.Evaluate(inputs).Should().ContainSingle().Subject;

        badge.Level.Should().Be(Level.Red);
        badge.Text.Should().Be("Sender CPU-bound (one core 97 %)");
        badge.MarksNotAMeasureOfTheLink.Should().BeTrue();
    }

    [Fact]
    public void CpuBound_PeerReceivingForward_ReceiverText()
    {
        var inputs = Throughputs(peer: HostSeries.Steady(Start, 12).WithBusiest(2, 5, 86).Build());

        TrustBadgeEvaluator.Evaluate(inputs).Should().ContainSingle()
            .Which.Should().Be(new TrustBadge(BadgeKind.CpuBound, Level.Amber, "Receiver CPU-bound (one core 86 %)", BadgeSide.Peer));
    }

    [Fact]
    public void CpuBound_TwoSecondsOnly_NoBadge()
    {
        var inputs = Throughputs(local: HostSeries.Steady(Start, 12).WithBusiest(3, 2, 99).Build());

        TrustBadgeEvaluator.Evaluate(inputs).Should().BeEmpty();
    }

    [Fact]
    public void CpuBound_OutsideMeasuringSpan_NoBadge()
    {
        var inputs = Throughputs(local: HostSeries.Steady(Start, 12).WithBusiest(0, 12, 99).Build())
            with
        { MeasuringSpans = [ForwardSpan(Start + TimeSpan.FromSeconds(30))] };

        TrustBadgeEvaluator.Evaluate(inputs).Should().BeEmpty();
    }

    [Fact]
    public void CpuBound_PeerDuringLatency_NamesPeer()
    {
        var inputs = Base() with { PeerHost = HostSeries.Steady(Start, 60).WithBusiest(10, 4, 90).Build() };

        TrustBadgeEvaluator.Evaluate(inputs).Should().ContainSingle()
            .Which.Should().Be(new TrustBadge(BadgeKind.CpuBound, Level.Amber, "Branch-02 CPU-bound (one core 90 %)", BadgeSide.Peer));
    }

    [Fact]
    public void NicLimit_GoodputAt95PercentOf1Gbps_Red()
    {
        var inputs = Throughputs(forward: Direction(TestDirection.InitiatorToResponder, 950, rateMbps: 1_000));

        TrustBadgeEvaluator.Evaluate(inputs).Should().ContainSingle()
            .Which.Should().Be(new TrustBadge(BadgeKind.LocalNicLimit, Level.Red, "Limited by local NIC (1 Gbit/s)", BadgeSide.Local));
    }

    [Fact]
    public void NicLimit_PeerCardSmaller_NamesPeer()
    {
        var inputs = Throughputs(
            forward: Direction(TestDirection.InitiatorToResponder, 95, rateMbps: 100),
            peer: HostSeries.Steady(Start, 12).All(s => s with { NicSpeedBps = 100_000_000, InBps = 95_000_000 }).Build());

        TrustBadgeEvaluator.Evaluate(inputs).Should().ContainSingle()
            .Which.Should().Be(new TrustBadge(BadgeKind.LocalNicLimit, Level.Red, "Limited by Branch-02's NIC (100 Mbit/s)", BadgeSide.Peer));
    }

    [Fact]
    public void NicLimit_GoodputAt90Percent_NoBadge()
    {
        var inputs = Throughputs(forward: Direction(TestDirection.InitiatorToResponder, 900, rateMbps: 1_000));

        TrustBadgeEvaluator.Evaluate(inputs).Should().BeEmpty();
    }

    [Fact]
    public void NicLimit_ZeroNicSpeed_Skipped()
    {
        var virtualCard = HostSeries.Steady(Start, 12).All(s => s with { NicSpeedBps = 0 }).Build();
        var inputs = Throughputs(forward: Direction(TestDirection.InitiatorToResponder, 950, rateMbps: 1_000), local: virtualCard)
            with
        { PeerHost = virtualCard };

        TrustBadgeEvaluator.Evaluate(inputs).Should().BeEmpty();
    }

    [Fact]
    public void Adapter_WiFiAndVpn_TwoAmberBadges()
    {
        var inputs = Base() with
        {
            LocalHost = HostSeries.Steady(Start, 60).With(5, 1, s => s with { Connection = ConnectionKind.WiFi, VpnAdapterInPath = true }).Build(),
        };

        TrustBadgeEvaluator.Evaluate(inputs).Should().Equal(
            new TrustBadge(BadgeKind.AdapterType, Level.Amber, "Wi-Fi in path", BadgeSide.Local),
            new TrustBadge(BadgeKind.AdapterType, Level.Amber, "Client VPN adapter in path", BadgeSide.Local));
    }

    [Fact]
    public void Adapter_Wired_NoBadge()
    {
        var inputs = Base() with { LocalHost = HostSeries.Steady(Start, 60).Build(), PeerHost = HostSeries.Steady(Start, 60).Build() };

        TrustBadgeEvaluator.Evaluate(inputs).Should().BeEmpty();
    }

    [Theory]
    [MemberData(nameof(DriftCases))]
    public void Drift_4Percent_Amber_11Percent_Red_HalfPercent_None(long late, Level? level, string? text)
    {
        var badges = TrustBadgeEvaluator.Evaluate(Base() with { PacketsScheduled = 1_000, PacketsSentLate = late });

        if (level is null)
        {
            badges.Should().BeEmpty();
        }
        else
        {
            badges.Should().ContainSingle().Which.Should().Be(new TrustBadge(BadgeKind.ScheduleDrift, level.Value, text!, BadgeSide.Local));
        }
    }

    [Fact]
    public void TooFewSamples_P99_Amber()
    {
        var inputs = Base() with { Summary = new RunSummary { Latency = LatencyResult() with { Small = Rtt(p99: null, pdv: null) } } };

        TrustBadgeEvaluator.Evaluate(inputs).Should().ContainSingle()
            .Which.Should().Be(new TrustBadge(BadgeKind.TooFewSamples, Level.Amber, "Too few samples for p99", BadgeSide.Run));
    }

    [Fact]
    public void TooFewSamples_P95Short_NamesTheLowestPercentile()
    {
        var inputs = Base() with { Summary = new RunSummary { Latency = LatencyResult() with { Small = Rtt(p95: null, p99: null) } } };

        TrustBadgeEvaluator.Evaluate(inputs).Should().ContainSingle().Which.Text.Should().Be("Too few samples for p95");
    }

    [Fact]
    public void TooFewSamples_ConnectP95_DoesNotTrigger()
    {
        var inputs = Base() with { Summary = new RunSummary { Latency = LatencyResult(), Connect = Connect() } };

        inputs.Summary.Connect!.P95Ms.TooFewSamples.Should().BeTrue();
        TrustBadgeEvaluator.Evaluate(inputs).Should().BeEmpty();
    }

    [Fact]
    public void ResponderBusy_Amber()
    {
        TrustBadgeEvaluator.Evaluate(Base() with { ResponderReportedBusy = true }).Should().ContainSingle()
            .Which.Should().Be(new TrustBadge(BadgeKind.ResponderBusy, Level.Amber, "Responder busy", BadgeSide.Peer));
        TrustBadgeEvaluator.Evaluate(Base() with { ResponderReportedBusy = true, LocalIsInitiator = false }).Single().Side
            .Should().Be(BadgeSide.Local);
    }

    [Fact]
    public void HostReceiveDrops_FromSamples_AndFromResponderCountAboveSent()
    {
        var fromSamples = Base() with { LocalHost = HostSeries.Steady(Start, 60).With(20, 1, s => s with { UdpReceiveDrops = 3 }).Build() };
        var fromCounts = Base() with { ResponderReceived = 1_001, InitiatorSent = 1_000 };
        var equalCounts = Base() with { ResponderReceived = 1_000, InitiatorSent = 1_000 };

        TrustBadgeEvaluator.Evaluate(fromSamples).Should().ContainSingle()
            .Which.Should().Be(new TrustBadge(BadgeKind.HostReceiveDrops, Level.Amber, "Host receive drops", BadgeSide.Local));
        TrustBadgeEvaluator.Evaluate(fromCounts).Should().ContainSingle()
            .Which.Should().Be(new TrustBadge(BadgeKind.HostReceiveDrops, Level.Amber, "Host receive drops", BadgeSide.Peer));
        TrustBadgeEvaluator.Evaluate(equalCounts).Should().BeEmpty();
    }

    [Fact]
    public void NearFloor_JitterWithinTwiceFloor_Amber()
    {
        var near = Base() with { InstrumentFloorMs = 0.05, Summary = new RunSummary { Latency = LatencyResult() with { Jitter = Jitter(0.09) } } };
        var clear = near with { Summary = new RunSummary { Latency = LatencyResult() with { Jitter = Jitter(0.11) } } };

        TrustBadgeEvaluator.Evaluate(near).Should().ContainSingle()
            .Which.Should().Be(new TrustBadge(BadgeKind.NearInstrumentFloor, Level.Amber, "Near instrument floor", BadgeSide.Local));
        TrustBadgeEvaluator.Evaluate(clear).Should().BeEmpty();
    }

    [Fact]
    public void AboveLinkSpeed_Amber_AboveNic_Red()
    {
        var above = Throughputs(forward: Direction(TestDirection.InitiatorToResponder, 120, rateMbps: 100)) with { LinkSpeedMbps = 100 };
        var aboveNic = above with
        {
            PeerHost = HostSeries.Steady(Start, 12).All(s => s with { NicSpeedBps = 100_000_000 }).Build(),
        };
        var within = above with { LinkSpeedMbps = 200 };

        TrustBadgeEvaluator.Evaluate(above).Should().ContainSingle()
            .Which.Should().Be(new TrustBadge(BadgeKind.AboveLinkSpeed, Level.Amber, "Above contract: burst allowance or compression", BadgeSide.Run));
        TrustBadgeEvaluator.Evaluate(aboveNic).Should().Contain(
            new TrustBadge(BadgeKind.AboveLinkSpeed, Level.Red, "Above contract: burst allowance or compression", BadgeSide.Run));
        TrustBadgeEvaluator.Evaluate(within).Should().BeEmpty();
    }

    [Fact]
    public void Ecmp_Ratio2Point5_Amber_Ratio2_None_EmptyStream_Amber()
    {
        var ecmp = new TrustBadge(BadgeKind.EcmpLag, Level.Amber, "Possible ECMP/LAG hashing onto a bad member", BadgeSide.Run);

        TrustBadgeEvaluator.Evaluate(Throughputs(forward: Direction(TestDirection.InitiatorToResponder, 399, streamRatio: 2.5)))
            .Should().Equal(ecmp);
        TrustBadgeEvaluator.Evaluate(Throughputs(forward: Direction(TestDirection.InitiatorToResponder, 399, streamRatio: 2)))
            .Should().BeEmpty();
        TrustBadgeEvaluator.Evaluate(Throughputs(forward: Direction(TestDirection.InitiatorToResponder, 399, streamRatio: null, anyStreamEmpty: true)))
            .Should().Equal(ecmp);
    }

    [Fact]
    public void TimeStep_Red_MarksNotAMeasure()
    {
        var badge = TrustBadgeEvaluator.Evaluate(Base() with { TimeStepDuringRun = true }).Should().ContainSingle().Subject;

        badge.Should().Be(new TrustBadge(BadgeKind.TimeStep, Level.Red, "Clock stepped during the run", BadgeSide.Run));
        badge.MarksNotAMeasureOfTheLink.Should().BeTrue();
    }

    [Fact]
    public void MinimisedAndLocked_GreenCombinedText()
    {
        TrustBadgeEvaluator.Evaluate(Base() with { WindowWasMinimised = true, SessionWasLocked = true }).Should().ContainSingle()
            .Which.Should().Be(new TrustBadge(
                BadgeKind.MinimisedOrLocked, Level.Green, "Window was minimised / system was locked during the run", BadgeSide.Local));
        TrustBadgeEvaluator.Evaluate(Base() with { WindowWasMinimised = true }).Single().Text
            .Should().Be("Window was minimised during the run");
        TrustBadgeEvaluator.Evaluate(Base() with { SessionWasLocked = true }).Single().Text
            .Should().Be("System was locked during the run");
    }

    [Fact]
    public void TcpStatsUnavailable_Amber()
    {
        TrustBadgeEvaluator.Evaluate(Base() with { SenderStatsMissing = true }).Should().ContainSingle()
            .Which.Should().Be(new TrustBadge(BadgeKind.TcpStatsUnavailable, Level.Amber, "TCP stats unavailable", BadgeSide.Run));
    }

    [Fact]
    public void ImpossibleNumbers_DiscardedSamples_Red()
    {
        var inputs = Base() with { Summary = new RunSummary { Latency = LatencyResult() with { DiscardedSamples = 3 } } };

        TrustBadgeEvaluator.Evaluate(inputs).Should().ContainSingle()
            .Which.Should().Be(new TrustBadge(BadgeKind.ImpossibleNumbers, Level.Red, "Impossible numbers: 3 samples discarded", BadgeSide.Run));
    }

    [Fact]
    public void ImpossibleNumbers_ThroughputAboveBothCards_Red()
    {
        var inputs = Throughputs(forward: Direction(TestDirection.InitiatorToResponder, 1_100, rateMbps: 1_000));

        TrustBadgeEvaluator.Evaluate(inputs).Should().Contain(
            new TrustBadge(BadgeKind.ImpossibleNumbers, Level.Red, "Impossible numbers: throughput above both network cards", BadgeSide.Run));
    }

    [Fact]
    public void ImpossibleNumbers_OneCardUnknown_NotClaimedForBoth()
    {
        var inputs = Throughputs(
            forward: Direction(TestDirection.InitiatorToResponder, 1_100, rateMbps: 1_000),
            peer: HostSeries.Steady(Start, 12).All(s => s with { NicSpeedBps = 0 }).Build());

        TrustBadgeEvaluator.Evaluate(inputs).Should().NotContain(b => b.Kind == BadgeKind.ImpossibleNumbers);
    }

    [Fact]
    public void CpuBound_BusySamplesSecondsApart_NoBadge()
    {
        HostMetricsSample[] sparse = [.. HostSeries.Steady(Start, 12).WithBusiest(0, 12, 90).Build().Where((_, i) => i % 4 == 1)];

        TrustBadgeEvaluator.Evaluate(Throughputs(local: sparse)).Should().BeEmpty();
    }

    [Fact]
    public void Drift_MoreLateThanScheduled_Throws()
    {
        var evaluate = () => TrustBadgeEvaluator.Evaluate(Base() with { PacketsScheduled = 100, PacketsSentLate = 150 });

        evaluate.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void LinkSpeed_ZeroOrNegative_Throws()
    {
        var evaluate = () => TrustBadgeEvaluator.Evaluate(Base() with { LinkSpeedMbps = 0 });

        evaluate.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void Order_RedThenAmberThenGreen()
    {
        var inputs = Base() with { WindowWasMinimised = true, PacketsScheduled = 100, PacketsSentLate = 5, TimeStepDuringRun = true, ResponderReportedBusy = true };

        TrustBadgeEvaluator.Evaluate(inputs).Select(b => b.Kind).Should().Equal(
            BadgeKind.TimeStep, BadgeKind.ScheduleDrift, BadgeKind.ResponderBusy, BadgeKind.MinimisedOrLocked);
    }

    [Fact]
    public void TrustText_NoBadges_AllGreen_WorstFirst()
    {
        var minimised = new TrustBadge(BadgeKind.MinimisedOrLocked, Level.Green, "Window was minimised during the run", BadgeSide.Local);
        var drift = new TrustBadge(BadgeKind.ScheduleDrift, Level.Amber, "Schedule drift: 4 % sent late", BadgeSide.Local);
        var cpu = new TrustBadge(BadgeKind.CpuBound, Level.Red, "Sender CPU-bound (one core 97 %)", BadgeSide.Peer);

        TrustBadgeEvaluator.TrustText([]).Should().Be(("All green", Level.Green));
        TrustBadgeEvaluator.TrustText([minimised]).Should().Be(("All green", Level.Green));
        TrustBadgeEvaluator.TrustText([drift, minimised]).Should().Be(("Schedule drift: 4 % sent late", Level.Amber));
        TrustBadgeEvaluator.TrustText([drift, cpu]).Should().Be(("Sender CPU-bound (one core 97 %)", Level.Red));
    }

    [Fact]
    public void TrustText_LinkDetailScenario_SenderCpuBound()
    {
        // LinkDetail Runs table: Branch-02 sending Branch-02 → HQ with one core at 97 %.
        var inputs = Throughputs(peer: HostSeries.Steady(Start, 12).WithBusiest(4, 4, 97).Build())
            with
        { MeasuringSpans = [ReverseSpan()] };

        TrustBadgeEvaluator.TrustText(TrustBadgeEvaluator.Evaluate(inputs)).Text.Should().Be("Sender CPU-bound (one core 97 %)");
    }

    private static BadgeInputs Base() => new()
    {
        LocalName = Local,
        PeerName = Peer,
        LocalIsInitiator = true,
        Profile = ProfileKind.Latency,
        Summary = new RunSummary { Latency = LatencyResult() },
        MeasuringSpans = [LatencySpan()],
    };

    /// <summary>A forward throughput span with both hosts quiet unless given.</summary>
    private static BadgeInputs Throughputs(
        DirectionThroughput? forward = null,
        IReadOnlyList<HostMetricsSample>? local = null,
        IReadOnlyList<HostMetricsSample>? peer = null) => Base() with
        {
            Profile = ProfileKind.Throughput,
            Summary = new RunSummary { Throughput = new ThroughputSummary(forward ?? Direction(TestDirection.InitiatorToResponder, 399), null) },
            MeasuringSpans = [ForwardSpan()],
            LocalHost = local ?? HostSeries.Steady(Start, 12).Build(),
            PeerHost = peer ?? HostSeries.Steady(Start, 12).Build(),
        };
}
