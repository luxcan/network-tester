namespace NetworkTester.Domain.Statistics;

/// <summary>Exact nearest-rank percentiles (M-2.1) and the minimum-sample gate (M-3).</summary>
public static class Percentiles
{
    private const int NoMinimum = 1;
    private const int MinimumForP95 = 100;
    private const int MinimumForP99 = 1_000;
    private const int MinimumForP999 = 10_000;

    /// <summary>
    /// M-3: samples needed before percentile <paramref name="p"/> is shown, by the tail it reads
    /// (q = max(p, 100 − p)): q ≤ 90 → 1; ≤ 95 → 100; ≤ 99 → 1,000; else 10,000.
    /// </summary>
    public static int MinSamplesFor(double p)
    {
        RequirePercentile(p);
        var q = Math.Max(p, 100 - p);
        return q switch
        {
            <= 90 => NoMinimum,
            <= 95 => MinimumForP95,
            <= 99 => MinimumForP99,
            _ => MinimumForP999,
        };
    }

    /// <summary>M-2.1: x at rank ⌈p × N / 100⌉ of the ascending <paramref name="sorted"/> values; no interpolation.</summary>
    public static double NearestRank(ReadOnlySpan<double> sorted, double p)
    {
        if (sorted.IsEmpty)
        {
            throw new ArgumentException("A percentile needs at least one value.", nameof(sorted));
        }

        return sorted[(int)(Rank(sorted.Length, p) - 1)];
    }

    /// <summary>M-2.1 gated by M-3: <see cref="PercentileValue.None"/> when empty, too few below the minimum.</summary>
    public static PercentileValue Gated(ReadOnlySpan<double> sorted, double p)
    {
        var minimum = MinSamplesFor(p);
        if (sorted.IsEmpty)
        {
            return PercentileValue.None;
        }

        return sorted.Length < minimum ? PercentileValue.TooFew : PercentileValue.Of(NearestRank(sorted, p));
    }

    /// <summary>
    /// 1-based nearest rank ⌈p × N / 100⌉ computed in decimal, so 0.95 × 1,000 is exactly 950 (PRP 03 G1);
    /// clamped to [1, N].
    /// </summary>
    internal static long Rank(long count, double p)
    {
        RequirePercentile(p);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(count);
        var rank = (long)Math.Ceiling((decimal)p * count / 100m);
        return Math.Clamp(rank, 1, count);
    }

    private static void RequirePercentile(double p)
    {
        if (!(p > 0 && p <= 100))
        {
            throw new ArgumentOutOfRangeException(nameof(p), p, "A percentile is in (0, 100].");
        }
    }
}
