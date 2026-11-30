using NetworkTester.Domain.Devices;
using NetworkTester.Domain.Latency;
using NetworkTester.Domain.Statistics;
using NetworkTester.Engine.Persistence;

namespace NetworkTester.Engine.Monitoring;

/// <summary>
/// A pair's monitoring history over a range (LinkDetail.dc.html): RTT points (p5 / p50 / p95 per minute or hour, from
/// merged histograms, never averaged percentiles, G6), the gaps in range, the range's totals and who measured it
/// ("Measured from HQ · 10 pps · 72 B").
/// </summary>
public sealed record LinkHistory(
    DeviceId PeerId,
    DateTimeOffset FromUtc,
    DateTimeOffset ToUtc,
    TimeSpan Resolution,
    IReadOnlyList<LinkHistory.Point> Points,
    IReadOnlyList<Gap> Gaps,
    LinkHistory.Totals Summary,
    string MeasuredText,
    bool IsMeasuredHere)
{
    /// <summary>One minute (or hour). <see cref="P95Ms"/> is null with <see cref="TooFewSamples"/> below 100 echoes (M-3, G7).</summary>
    public sealed record Point(
        DateTimeOffset AtUtc,
        double? P5Ms,
        double? P50Ms,
        double? P95Ms,
        bool TooFewSamples,
        long Sent,
        long Lost,
        bool UnderLoad,
        string? Label);

    /// <summary>
    /// The range's KPI cards: min, p50/p95/p99 and the delay spread (p99 − min, M-7) from every histogram merged, loss and
    /// its direction split (null when any minute's split is unknown), the received-weighted jitter mean, the per-direction
    /// delay variation (null in this version, see PRP 14 Deviations) and the last throughput run of the pair, its forward value
    /// being this device → peer and its reverse peer → this device whichever side started it (PRP 19).
    /// </summary>
    public sealed record Totals(
        double? MinMs,
        PercentileValue P50,
        PercentileValue P95,
        PercentileValue P99,
        PercentileValue DelaySpreadMs,
        long Sent,
        long Lost,
        long? LostForward,
        long? LostReverse,
        double? JitterMeanMs,
        DirectionalDelaySummary? ByDirection,
        DateTimeOffset? LastThroughputUtc,
        double? LastForwardMbps,
        double? LastReverseMbps);
}
