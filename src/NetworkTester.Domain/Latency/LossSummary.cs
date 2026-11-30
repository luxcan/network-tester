namespace NetworkTester.Domain.Latency;

/// <summary>
/// Loss of one size class (M-4, M-5), warm-up excluded. Percentages are null, never NaN, when their denominator
/// is zero (PRP 03 G15).
/// </summary>
public sealed record LossSummary(
    long Sent,
    long Received,
    long Lost,
    long Late,
    long Duplicates,
    long Reordered,
    long MaxReorderExtent,
    long InFlightAtStop,
    int Episodes,
    int LongestBurstProbes,
    double LongestGapMs,
    long? LostForward,
    long? LostReverse,
    IReadOnlyList<LossEpisode> Bursts)
{
    /// <summary>M-4: sent − in flight at stop (<see cref="Sent"/> already excludes warm-up).</summary>
    public long Denominator => Sent - InFlightAtStop;

    /// <summary>M-4: (lost + late) / denominator × 100; null when nothing counts.</summary>
    public double? LossPercent => Denominator == 0 ? null : (Lost + Late) * 100.0 / Denominator;

    /// <summary>RFC 4737: reordered / received × 100; null when nothing was received.</summary>
    public double? ReorderedPercent => Received == 0 ? null : Reordered * 100.0 / Received;
}
