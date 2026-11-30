using NetworkTester.Domain.Formatting;
using NetworkTester.Domain.HostMetrics;
using NetworkTester.Domain.Runs;
using NetworkTester.Domain.Specs;
using NetworkTester.Domain.Throughput;

namespace NetworkTester.Domain.Badges;

/// <summary>
/// The MVP trust badges (M-16, FEATURES 2.3.7): pure, computed at test time from both ends' inputs and stored, never
/// recomputed later. A badge about the peer always names the peer, never "this PC".
/// </summary>
public static class TrustBadgeEvaluator
{
    public const double CpuAmberPct = 85;
    public const double CpuRedPct = 95;
    public const double NicLimitFraction = 0.94;
    public const double DriftAmberFraction = 0.01;
    public const double DriftRedFraction = 0.10;
    public const double FloorMultiplier = 2.0;
    public const double ImpossibleNicFraction = 1.05;
    public const double EcmpStreamRatio = 2;
    public const string AllGreen = "All green";

    public static readonly TimeSpan CpuMinDuration = TimeSpan.FromSeconds(3);

    private const double BitsPerMegabit = 1e6;
    private const double PercentPerUnit = 100;

    /// <summary>Every badge that applies, ordered Red, Amber, Green; within a level in the M-16 table order.</summary>
    public static IReadOnlyList<TrustBadge> Evaluate(BadgeInputs inputs)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        ArgumentException.ThrowIfNullOrWhiteSpace(inputs.LocalName);
        ArgumentException.ThrowIfNullOrWhiteSpace(inputs.PeerName);
        ArgumentNullException.ThrowIfNull(inputs.Summary);
        ArgumentNullException.ThrowIfNull(inputs.MeasuringSpans);
        ArgumentNullException.ThrowIfNull(inputs.LocalHost);
        ArgumentNullException.ThrowIfNull(inputs.PeerHost);
        ArgumentOutOfRangeException.ThrowIfNegative(inputs.PacketsScheduled);
        ArgumentOutOfRangeException.ThrowIfNegative(inputs.PacketsSentLate);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(inputs.PacketsSentLate, inputs.PacketsScheduled);
        if (inputs.LinkSpeedMbps is { } linkSpeed)
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(linkSpeed, nameof(inputs.LinkSpeedMbps));
        }

        var badges = new List<TrustBadge>();
        CpuBound(inputs, BadgeSide.Local, badges);
        CpuBound(inputs, BadgeSide.Peer, badges);
        NicLimit(inputs, badges);
        Adapter(inputs, BadgeSide.Local, badges);
        Adapter(inputs, BadgeSide.Peer, badges);
        ScheduleDrift(inputs, badges);
        TooFewSamples(inputs, badges);
        ResponderBusy(inputs, badges);
        HostReceiveDrops(inputs, badges);
        NearInstrumentFloor(inputs, badges);
        AboveLinkSpeed(inputs, badges);
        EcmpLag(inputs, badges);
        if (inputs.TimeStepDuringRun)
        {
            badges.Add(new TrustBadge(BadgeKind.TimeStep, Level.Red, "Clock stepped during the run", BadgeSide.Run));
        }

        MinimisedOrLocked(inputs, badges);
        if (inputs.SenderStatsMissing)
        {
            badges.Add(new TrustBadge(BadgeKind.TcpStatsUnavailable, Level.Amber, "TCP stats unavailable", BadgeSide.Run));
        }

        ImpossibleNumbers(inputs, badges);

        // OrderByDescending is stable: within a level the table order above is kept.
        return [.. badges.OrderByDescending(b => b.Level)];
    }

    /// <summary>("All green", Green) with no badge or only green ones; otherwise the first badge of the worst level.</summary>
    public static (string Text, Level Level) TrustText(IReadOnlyList<TrustBadge> badges)
    {
        ArgumentNullException.ThrowIfNull(badges);
        var worst = badges.Count == 0 ? Level.Green : badges.Max(b => b.Level);
        if (worst == Level.Green)
        {
            return (AllGreen, Level.Green);
        }

        var first = badges.First(b => b.Level == worst);
        return (first.Text, first.Level);
    }

    private static IReadOnlyList<HostMetricsSample> Host(BadgeInputs inputs, BadgeSide side) =>
        side == BadgeSide.Local ? inputs.LocalHost : inputs.PeerHost;

    internal static int CpuMinSeconds => (int)CpuMinDuration.TotalSeconds;

    private static string Name(BadgeInputs inputs, BadgeSide side) => side == BadgeSide.Local ? inputs.LocalName : inputs.PeerName;

    private static BadgeSide ResponderSide(BadgeInputs inputs) => inputs.LocalIsInitiator ? BadgeSide.Peer : BadgeSide.Local;

    private static IEnumerable<DirectionThroughput> Directions(RunSummary summary) =>
        new[] { summary.Throughput?.Forward, summary.Throughput?.Reverse }.OfType<DirectionThroughput>();

    private static void CpuBound(BadgeInputs inputs, BadgeSide side, List<TrustBadge> badges)
    {
        var stretch = HostSampleScan.WorstCpuStretch(Host(inputs, side), inputs.MeasuringSpans, CpuMinSeconds, CpuAmberPct);
        if (stretch is null)
        {
            return;
        }

        var who = stretch.Span.LoadDirection is { } direction
            ? (IsSender(inputs, side, direction) ? "Sender" : "Receiver")
            : Name(inputs, side);
        var level = stretch.PeakPct >= CpuRedPct ? Level.Red : Level.Amber;
        badges.Add(new TrustBadge(BadgeKind.CpuBound, level, who + " CPU-bound (one core " + DisplayText.Percent(stretch.PeakPct) + ")", side));
    }

    /// <summary>Forward data is sent by the initiator, reverse data by the responder.</summary>
    private static bool IsSender(BadgeInputs inputs, BadgeSide side, TestDirection direction)
    {
        var sideIsInitiator = (side == BadgeSide.Local) == inputs.LocalIsInitiator;
        return sideIsInitiator == (direction == TestDirection.InitiatorToResponder);
    }

    private static (long Bps, BadgeSide Side)? SmallerNic(BadgeInputs inputs)
    {
        var local = HostSampleScan.NicSpeedBps(inputs.LocalHost);
        var peer = HostSampleScan.NicSpeedBps(inputs.PeerHost);
        return (local, peer) switch
        {
            ( <= 0, <= 0) => null,
            ( > 0, <= 0) => (local, BadgeSide.Local),
            ( <= 0, _) => (peer, BadgeSide.Peer),
            _ => local <= peer ? (local, BadgeSide.Local) : (peer, BadgeSide.Peer),
        };
    }

    /// <summary>The faster card, only when both cards' speeds are known (0 otherwise): the badge names both cards.</summary>
    private static long LargerNicBps(BadgeInputs inputs)
    {
        var local = HostSampleScan.NicSpeedBps(inputs.LocalHost);
        var peer = HostSampleScan.NicSpeedBps(inputs.PeerHost);
        return local > 0 && peer > 0 ? Math.Max(local, peer) : 0;
    }

    private static void NicLimit(BadgeInputs inputs, List<TrustBadge> badges)
    {
        if (SmallerNic(inputs) is not { } nic
            || !Directions(inputs.Summary).Any(d => d.GoodputMbps * BitsPerMegabit >= NicLimitFraction * nic.Bps))
        {
            return;
        }

        var speed = DisplayText.LinkSpeed(nic.Bps);
        var text = nic.Side == BadgeSide.Local
            ? "Limited by local NIC (" + speed + ")"
            : "Limited by " + inputs.PeerName + "'s NIC (" + speed + ")";
        badges.Add(new TrustBadge(BadgeKind.LocalNicLimit, Level.Red, text, nic.Side));
    }

    private static void Adapter(BadgeInputs inputs, BadgeSide side, List<TrustBadge> badges)
    {
        var samples = Host(inputs, side);
        if (samples.Any(s => s.Connection == ConnectionKind.WiFi))
        {
            badges.Add(new TrustBadge(BadgeKind.AdapterType, Level.Amber, "Wi-Fi in path", side));
        }

        if (samples.Any(s => s.VpnAdapterInPath || s.Connection == ConnectionKind.Vpn))
        {
            badges.Add(new TrustBadge(BadgeKind.AdapterType, Level.Amber, "Client VPN adapter in path", side));
        }
    }

    private static void ScheduleDrift(BadgeInputs inputs, List<TrustBadge> badges)
    {
        if (inputs.PacketsScheduled == 0)
        {
            return;
        }

        var fraction = (double)inputs.PacketsSentLate / inputs.PacketsScheduled;
        if (fraction <= DriftAmberFraction)
        {
            return;
        }

        var level = fraction > DriftRedFraction ? Level.Red : Level.Amber;
        badges.Add(new TrustBadge(
            BadgeKind.ScheduleDrift, level, "Schedule drift: " + DisplayText.PercentShort(fraction * PercentPerUnit) + " sent late", BadgeSide.Local));
    }

    /// <summary>One badge naming the lowest short percentile; connect p95 is excluded (M-12 shows min / p50 / max).</summary>
    private static void TooFewSamples(BadgeInputs inputs, List<TrustBadge> badges)
    {
        if (inputs.Summary.Latency is not { } latency)
        {
            return;
        }

        var named = latency.Small.P95Ms.TooFewSamples ? "p95"
            : latency.Small.P99Ms.TooFewSamples ? "p99"
            : latency.Small.PdvMs.TooFewSamples ? "PDV"
            : null;
        if (named is not null)
        {
            badges.Add(new TrustBadge(BadgeKind.TooFewSamples, Level.Amber, "Too few samples for " + named, BadgeSide.Run));
        }
    }

    private static void ResponderBusy(BadgeInputs inputs, List<TrustBadge> badges)
    {
        if (inputs.ResponderReportedBusy)
        {
            badges.Add(new TrustBadge(BadgeKind.ResponderBusy, Level.Amber, "Responder busy", ResponderSide(inputs)));
        }
    }

    private static void HostReceiveDrops(BadgeInputs inputs, List<TrustBadge> badges)
    {
        var responderOverCount = inputs.ResponderReceived is { } received && inputs.InitiatorSent is { } sent && received > sent;
        foreach (var side in new[] { BadgeSide.Local, BadgeSide.Peer })
        {
            var drops = HostSampleScan.Measuring(Host(inputs, side), inputs.MeasuringSpans).Any(s => s.UdpReceiveDrops > 0);
            if (drops || (responderOverCount && side == ResponderSide(inputs)))
            {
                badges.Add(new TrustBadge(BadgeKind.HostReceiveDrops, Level.Amber, "Host receive drops", side));
            }
        }
    }

    private static void NearInstrumentFloor(BadgeInputs inputs, List<TrustBadge> badges)
    {
        if (inputs.Summary.Latency?.Jitter.MeanMs is { } jitter
            && inputs.InstrumentFloorMs is { } floor
            && jitter <= FloorMultiplier * floor)
        {
            badges.Add(new TrustBadge(BadgeKind.NearInstrumentFloor, Level.Amber, "Near instrument floor", BadgeSide.Local));
        }
    }

    private static void AboveLinkSpeed(BadgeInputs inputs, List<TrustBadge> badges)
    {
        if (inputs.LinkSpeedMbps is not { } linkSpeed)
        {
            return;
        }

        var above = Directions(inputs.Summary).Where(d => d.GoodputMbps > linkSpeed).ToArray();
        if (above.Length == 0)
        {
            return;
        }

        var aboveNic = SmallerNic(inputs) is { } nic && above.Any(d => d.GoodputMbps * BitsPerMegabit > nic.Bps);
        badges.Add(new TrustBadge(
            BadgeKind.AboveLinkSpeed, aboveNic ? Level.Red : Level.Amber, "Above contract: burst allowance or compression", BadgeSide.Run));
    }

    private static void EcmpLag(BadgeInputs inputs, List<TrustBadge> badges)
    {
        if (Directions(inputs.Summary).Any(IsUneven))
        {
            badges.Add(new TrustBadge(BadgeKind.EcmpLag, Level.Amber, "Possible ECMP/LAG hashing onto a bad member", BadgeSide.Run));
        }
    }

    /// <summary>Stream ratio above 2, or a stream that got nothing (M-13).</summary>
    internal static bool IsUneven(DirectionThroughput direction) =>
        direction.AnyStreamEmpty || direction.StreamRatio > EcmpStreamRatio;

    private static void MinimisedOrLocked(BadgeInputs inputs, List<TrustBadge> badges)
    {
        var text = (inputs.WindowWasMinimised, inputs.SessionWasLocked) switch
        {
            (true, true) => "Window was minimised / system was locked during the run",
            (true, false) => "Window was minimised during the run",
            (false, true) => "System was locked during the run",
            _ => null,
        };
        if (text is not null)
        {
            badges.Add(new TrustBadge(BadgeKind.MinimisedOrLocked, Level.Green, text, BadgeSide.Local));
        }
    }

    private static void ImpossibleNumbers(BadgeInputs inputs, List<TrustBadge> badges)
    {
        if (inputs.Summary.Latency is { DiscardedSamples: > 0 } latency)
        {
            badges.Add(new TrustBadge(
                BadgeKind.ImpossibleNumbers,
                Level.Red,
                "Impossible numbers: " + DisplayText.Count(latency.DiscardedSamples) + " samples discarded",
                BadgeSide.Run));
        }

        var larger = LargerNicBps(inputs);
        if (larger > 0 && Directions(inputs.Summary).Any(d => d.GoodputMbps * BitsPerMegabit > ImpossibleNicFraction * larger))
        {
            badges.Add(new TrustBadge(
                BadgeKind.ImpossibleNumbers, Level.Red, "Impossible numbers: throughput above both network cards", BadgeSide.Run));
        }
    }
}
