using NetworkTester.Domain.Statistics;

namespace NetworkTester.Domain.Throughput;

/// <summary>TCP throughput per direction (M-13): receiver goodput after omit, p10/p90, streams, window limit.</summary>
public static class ThroughputAnalyzer
{
    /// <summary>M-17 ThroughputReachedRate: goodput at least 95 % of the chosen rate.</summary>
    public const double ReachedRateFraction = 0.95;

    public const double WindowLimitedFraction = 0.9;

    /// <summary>A stream ratio above this suggests ECMP/LAG hashing (PRP 04 badge).</summary>
    public const double EcmpRatio = 2.0;

    /// <summary>Receive window assumed for "normal" auto-tuning when suggesting streams (M-13).</summary>
    public const long NormalAutoTuningWindowBytes = 16L * 1024 * 1024;

    /// <summary>Receive window assumed for any other auto-tuning level.</summary>
    public const long LimitedAutoTuningWindowBytes = 4L * 1024 * 1024;

    private const string NormalAutoTuning = "normal";
    private const double BitsPerByte = 8;
    private const double NsPerSecond = 1e9;
    private const double MbpsFromBitsPerNs = 1e3;
    private const double LowTail = 10;
    private const double HighTail = 90;
    private const double Median = 50;
    private const double PercentScale = 100;
    private const double MicrosecondsPerMillisecond = 1_000;

    /// <summary>Relative slack for "at least a fraction of": absorbs binary rounding of decimal fractions.</summary>
    private const double FractionTolerance = 1e-12;

    private static readonly string[] s_limitedAutoTuning = ["disabled", "restricted"];

    /// <summary>M-13: receiver goodput after omit per direction, against the link speed when known.</summary>
    public static ThroughputSummary Analyze(ThroughputDirectionRaw? forward, ThroughputDirectionRaw? reverse, int? linkSpeedMbps) =>
        new(
            forward is null ? null : AnalyzeDirection(forward, linkSpeedMbps),
            reverse is null ? null : AnalyzeDirection(reverse, linkSpeedMbps));

    /// <summary>
    /// M-13: goodput = bytes after omit × 8 / span after omit (never the mean of the seconds, PRP 03 G11); p10/p90
    /// (nearest rank, ungated) over complete non-omit seconds; per-stream Mbit/s over the same span; retransmits,
    /// smoothed RTT and congestion control from the sender's stats.
    /// </summary>
    public static DirectionThroughput AnalyzeDirection(ThroughputDirectionRaw raw, int? linkSpeedMbps)
    {
        ArgumentNullException.ThrowIfNull(raw);
        if (linkSpeedMbps is <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(linkSpeedMbps), linkSpeedMbps, "A link speed is positive or blank.");
        }

        var goodput = Mbps(raw.BytesAfterOmit, raw.SpanAfterOmitNs);
        var (p10, p90) = SecondsTail(raw);
        var streamBytes = StreamBytesAfterOmit(raw);
        var streamMbps = streamBytes.Select(bytes => Mbps(bytes, raw.SpanAfterOmitNs)).ToArray();
        var anyStreamEmpty = streamBytes.Length > 0 && streamBytes.Min() == 0;
        double? ratio = streamBytes.Length == 0 || anyStreamEmpty ? null : (double)streamBytes.Max() / streamBytes.Min();
        var stats = raw.SenderStats;
        var sentBytes = stats.Sum(s => s.BytesSent);

        return new DirectionThroughput(
            raw.Direction,
            goodput,
            p10,
            p90,
            streamMbps,
            stats,
            stats.Count == 0 || sentBytes == 0 ? null : stats.Sum(s => s.RetransmittedBytes) * PercentScale / sentBytes,
            stats.Count == 0 ? null : MedianOf(stats.Select(s => s.RttUs / MicrosecondsPerMillisecond)),
            stats.Count == 0 ? null : MostCommon(stats.Select(s => s.CongestionControl)),
            linkSpeedMbps is { } link ? goodput * PercentScale / link : null,
            ratio,
            raw.RateMbps,
            AtLeast(goodput, ReachedRateFraction, raw.RateMbps),
            IsWindowLimited(raw, goodput, streamMbps),
            anyStreamEmpty);
    }

    /// <summary>M-13: clamp(⌈(rate_bps / 8) × RTT_s / W⌉, 1, cap), W = 16 MiB for "normal" auto-tuning, else 4 MiB.</summary>
    public static int SuggestStreams(int rateMbps, double rttMs, string autoTuningLevel, int cap)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(rateMbps);
        if (!double.IsFinite(rttMs) || rttMs < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(rttMs), rttMs, "RTT is a finite, non-negative number of ms.");
        }
        ArgumentNullException.ThrowIfNull(autoTuningLevel);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(cap);
        var window = string.Equals(autoTuningLevel, NormalAutoTuning, StringComparison.OrdinalIgnoreCase)
            ? NormalAutoTuningWindowBytes
            : LimitedAutoTuningWindowBytes;
        var bdpBytes = rateMbps * 1e6 / BitsPerByte * (rttMs / MicrosecondsPerMillisecond);
        return (int)Math.Clamp(Math.Ceiling(bdpBytes / window), 1, cap);
    }

    private static double Mbps(long bytes, long spanNs) =>
        spanNs == 0 ? 0 : bytes * BitsPerByte * MbpsFromBitsPerNs / spanNs;

    private static bool AtLeast(double value, double fraction, double of) =>
        value >= fraction * of * (1 - FractionTolerance);

    /// <summary>
    /// p10/p90 over complete non-omit seconds: a second counts only when it ends at or before the end of the span
    /// after omit (the final partial second is dropped, PRP 03 G11).
    /// </summary>
    private static (double? P10, double? P90) SecondsTail(ThroughputDirectionRaw raw)
    {
        var omitBoundaryNs = OmitBoundaryNs(raw);
        var spanEndNs = omitBoundaryNs + raw.SpanAfterOmitNs;
        var perSecond = raw.Intervals
            .Where(i => !i.IsOmit && (i.Second + 1) * NsPerSecond <= spanEndNs)
            .Select(i => i.ReceivedBytes * BitsPerByte / NsPerSecond * MbpsFromBitsPerNs)
            .Order()
            .ToArray();
        return perSecond.Length == 0
            ? (null, null)
            : (Percentiles.NearestRank(perSecond, LowTail), Percentiles.NearestRank(perSecond, HighTail));
    }

    /// <summary>The omit boundary: the end of the last omit second (0 when no second was omitted).</summary>
    private static double OmitBoundaryNs(ThroughputDirectionRaw raw)
    {
        var omitted = raw.Intervals.Where(i => i.IsOmit).ToArray();
        return omitted.Length == 0 ? 0 : (omitted.Max(i => i.Second) + 1) * NsPerSecond;
    }

    private static long[] StreamBytesAfterOmit(ThroughputDirectionRaw raw)
    {
        var streams = raw.Intervals.Count == 0 ? 0 : raw.Intervals.Max(i => i.StreamBytes.Count);
        var totals = new long[streams];
        foreach (var interval in raw.Intervals.Where(i => !i.IsOmit))
        {
            for (var s = 0; s < interval.StreamBytes.Count; s++)
            {
                totals[s] += interval.StreamBytes[s];
            }
        }

        return totals;
    }

    /// <summary>
    /// M-13: goodput under 90 % of the rate and either most streams running at ≥ 90 % of cwnd × 8 / RTT, or Windows
    /// auto-tuning reading "disabled" or "restricted".
    /// </summary>
    private static bool IsWindowLimited(ThroughputDirectionRaw raw, double goodput, double[] streamMbps)
    {
        if (AtLeast(goodput, WindowLimitedFraction, raw.RateMbps))
        {
            return false;
        }

        if (s_limitedAutoTuning.Contains(raw.AutoTuningLevel, StringComparer.OrdinalIgnoreCase))
        {
            return true;
        }

        var atWindow = 0;
        foreach (var stats in raw.SenderStats)
        {
            if (stats.RttUs <= 0 || stats.Stream < 0 || stats.Stream >= streamMbps.Length)
            {
                continue;
            }

            var capMbps = stats.CwndBytes * BitsPerByte / stats.RttUs;
            if (AtLeast(streamMbps[stats.Stream], WindowLimitedFraction, capMbps))
            {
                atWindow++;
            }
        }

        var streams = Math.Max(streamMbps.Length, raw.SenderStats.Count);
        return streams > 0 && atWindow * 2 > streams;
    }

    private static double MedianOf(IEnumerable<double> values)
    {
        var sorted = values.Order().ToArray();
        return Percentiles.NearestRank(sorted, Median);
    }

    /// <summary>The most common name; ties go to the ordinal-first, so the result never depends on stream order.</summary>
    private static string MostCommon(IEnumerable<string> names) =>
        names.GroupBy(n => n, StringComparer.Ordinal)
            .OrderByDescending(g => g.Count())
            .ThenBy(g => g.Key, StringComparer.Ordinal)
            .First()
            .Key;
}
