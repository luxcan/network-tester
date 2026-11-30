namespace NetworkTester.Spike.Measurement;

/// <summary>Nearest-rank percentiles on a sorted copy (measurement.md M-2), spike-local on purpose.</summary>
internal static class Percentiles
{
    public static long[] Sorted(long[] values, int count)
    {
        ArgumentNullException.ThrowIfNull(values);
        var copy = values.AsSpan(0, count).ToArray();
        Array.Sort(copy);
        return copy;
    }

    public static long NearestRank(long[] sorted, double percent)
    {
        ArgumentNullException.ThrowIfNull(sorted);
        if (sorted.Length == 0)
        {
            return 0;
        }

        var rank = (int)Math.Ceiling(percent / 100.0 * sorted.Length);
        return sorted[Math.Clamp(rank, 1, sorted.Length) - 1];
    }

    public static string Micros(long nanoseconds) => (nanoseconds / 1000.0).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);
}
