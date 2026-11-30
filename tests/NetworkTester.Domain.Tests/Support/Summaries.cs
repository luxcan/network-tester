using NetworkTester.Domain.Latency;
using NetworkTester.Domain.Mtu;
using NetworkTester.Domain.Profiles;
using NetworkTester.Domain.Runs;
using NetworkTester.Domain.Specs;
using NetworkTester.Domain.Statistics;
using NetworkTester.Domain.Throughput;
using NetworkTester.Domain.Verdicts;
using NetworkTester.Tests.Shared;

namespace NetworkTester.Domain.Tests.Support;

/// <summary>
/// Builders for the summaries PRP 04 judges, so a test reads as the mockup scenario it reproduces: HQ (this PC, the
/// initiator) testing Branch-02, a healthy link by default; vary a member with <c>with</c>.
/// </summary>
internal static class Summaries
{
    public const string Local = "HQ";
    public const string Peer = "Branch-02";
    public const long GigabitBps = 1_000_000_000;

    public static TimeZoneInfo Zone => TimeZoneInfo.Utc;

    public static DateTimeOffset Start => TestTimes.Start;

    public static DateTimeOffset At(int hour, int minute, int second = 0) => new(2026, 1, 15, hour, minute, second, TimeSpan.Zero);

    /// <summary>The RunDetail mockup's idle latency: 12.4 ms p50, 14.1 ms p95.</summary>
    public static RttStats Rtt(double? p50 = 12.4, double? p95 = 14.1, double? p99 = 16.2, double? pdv = 4.1) => new(
        11.9,
        p50,
        12.6,
        p95 is { } a ? PercentileValue.Of(a) : PercentileValue.TooFew,
        p99 is { } b ? PercentileValue.Of(b) : PercentileValue.TooFew,
        19.0,
        pdv is { } c ? PercentileValue.Of(c) : PercentileValue.TooFew,
        2_900,
        12.7);

    /// <summary>1 of 2,900 lost, longest gap 20 ms (the mockup's pass line).</summary>
    public static LossSummary Loss(
        long sent = 2_900,
        long lost = 1,
        double gapMs = 20,
        long? lostForward = null,
        long? lostReverse = null,
        IReadOnlyList<LossEpisode>? bursts = null) =>
        new(sent, sent - lost, lost, 0, 0, 0, 0, 0, lost > 0 ? 1 : 0, lost > 0 ? 1 : 0, gapMs, lostForward, lostReverse, bursts ?? []);

    public static DirectionalDelaySummary Directional(
        double? forwardJitter = 1.2,
        double? reverseJitter = 1.1,
        double? forwardRise = null,
        DateTimeOffset? forwardRiseAt = null,
        double? reverseRise = null,
        DateTimeOffset? reverseRiseAt = null) =>
        new(forwardJitter, PercentileValue.Of(0.4), PercentileValue.Of(1.6), forwardRise, forwardRiseAt,
            reverseJitter, PercentileValue.Of(0.4), PercentileValue.Of(1.5), reverseRise, reverseRiseAt, 1);

    public static JitterSummary Jitter(double? meanMs = 0.8) =>
        new(meanMs, 1.9, 0.9, PercentileValue.Of(-2.1), PercentileValue.Of(2.3), 2_899);

    /// <summary>A 1 min idle latency result that passes the Calls set.</summary>
    public static LatencySummary LatencyResult(TimeSpan? duration = null) => new(
        Rtt(),
        Rtt(p50: 12.9, p95: 14.8),
        Loss(),
        Loss(sent: 290, lost: 0),
        Jitter(),
        Directional(),
        [],
        5,
        0,
        0,
        0,
        null,
        NoEchoes: false,
        ReturnPathBlocked: false,
        MtuHint: false,
        LevelShiftEvaluated: duration >= TimeSpan.FromHours(1),
        LevelShift: null,
        Start,
        duration ?? TimeSpan.FromMinutes(1));

    public static ConnectTimeSummary Connect(int refused = 0, int timedOut = 0, int reset = 0, int synRetransmitted = 0) =>
        new(10, 10 - refused - timedOut - reset, 12.1, 12.8, PercentileValue.TooFew, 14.0, refused, timedOut, reset, synRetransmitted);

    public static DirectionThroughput Direction(
        TestDirection direction,
        double goodputMbps,
        int rateMbps = 400,
        bool reached = true,
        bool windowLimited = false,
        double? streamRatio = 1.04,
        bool anyStreamEmpty = false) =>
        new(direction, goodputMbps, goodputMbps - 3, goodputMbps + 2, [.. Enumerable.Repeat(goodputMbps / 4, 4)], [], 0.01, 12.6,
            "CUBIC", null, streamRatio, rateMbps, reached, windowLimited, anyStreamEmpty);

    /// <summary>The mockup's 399 / 398 Mbit/s at the chosen 400 Mbit/s, 4 even streams.</summary>
    public static ThroughputSummary ThroughputResult() => new(
        Direction(TestDirection.InitiatorToResponder, 399),
        Direction(TestDirection.ResponderToInitiator, 398));

    public static MtuSummary MtuResult(int? forward = 1_400, int? reverse = 1_400) =>
        new(IpVersion.IPv4, forward, reverse, forward - 28, reverse - 28, null, true, null, null);

    /// <summary>+6 ms loading HQ → Branch-02, +5.8 ms the other way, both Good, no probe lost.</summary>
    public static LoadedLatencySummary UnderLoad(
        double? forwardIncrease = 6,
        double? reverseIncrease = 5.8,
        LossSummary? forwardLoss = null,
        LossSummary? reverseLoss = null) => new(
        12.4,
        PercentileValue.Of(14.1),
        12.4 + forwardIncrease,
        PercentileValue.Of(19.2),
        forwardIncrease,
        forwardIncrease is { } f ? LoadedLatencySummary.Grade(f) : null,
        forwardLoss ?? (forwardIncrease is null ? null : Loss(sent: 160, lost: 0)),
        12.4 + reverseIncrease,
        PercentileValue.Of(19.0),
        reverseIncrease,
        reverseIncrease is { } r ? LoadedLatencySummary.Grade(r) : null,
        reverseLoss ?? (reverseIncrease is null ? null : Loss(sent: 160, lost: 0)),
        12.5,
        0);

    public static PhaseSpan LatencySpan(TimeSpan? length = null) =>
        new(PhaseKind.Latency, "Latency", Start, Start + (length ?? TimeSpan.FromMinutes(1)), null, 0);

    public static PhaseSpan ForwardSpan(DateTimeOffset? start = null) =>
        new(PhaseKind.ThroughputForward, Local + " → " + Peer, start ?? Start, (start ?? Start) + TimeSpan.FromSeconds(12),
            TestDirection.InitiatorToResponder, 400);

    public static PhaseSpan ReverseSpan(DateTimeOffset? start = null) =>
        new(PhaseKind.ThroughputReverse, Peer + " → " + Local, start ?? Start, (start ?? Start) + TimeSpan.FromSeconds(12),
            TestDirection.ResponderToInitiator, 400);

    public static CallsThresholds Calls => CallsThresholds.Provisional;
}
