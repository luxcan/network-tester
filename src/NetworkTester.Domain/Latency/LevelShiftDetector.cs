using NetworkTester.Domain.Statistics;

namespace NetworkTester.Domain.Latency;

/// <summary>M-10 route-change suspicion: the per-minute min RTT moves more than 20 % and stays there for 5 minutes.</summary>
public static class LevelShiftDetector
{
    public static readonly TimeSpan MinRunLength = TimeSpan.FromMinutes(10);

    private const int BaselineMinutes = 5;
    private const int HeldMinutes = 5;
    private const double ShiftFraction = 0.2;

    /// <summary>
    /// <paramref name="perMinuteMinMs"/>[i] = small-probe min RTT of minute i (null when the minute had no small
    /// echo). Baseline = median of minutes 0–4 (all present). The first minute m whose window m … m + 4 is all
    /// present and all more than 20 % off the baseline in the same direction is the shift; null when none.
    /// </summary>
    public static LevelShift? Detect(IReadOnlyList<double?> perMinuteMinMs, DateTimeOffset startUtc)
    {
        ArgumentNullException.ThrowIfNull(perMinuteMinMs);
        if (perMinuteMinMs.Count < (int)MinRunLength.TotalMinutes)
        {
            return null;
        }

        if (MedianOf(perMinuteMinMs, 0, BaselineMinutes) is not { } baseline)
        {
            return null;
        }

        for (var m = BaselineMinutes; m + HeldMinutes <= perMinuteMinMs.Count; m++)
        {
            if (IsHeldShift(perMinuteMinMs, m, baseline) && MedianOf(perMinuteMinMs, m, HeldMinutes) is { } level)
            {
                return new LevelShift(baseline, level, startUtc + TimeSpan.FromMinutes(m));
            }
        }

        return null;
    }

    private static bool IsHeldShift(IReadOnlyList<double?> minutes, int start, double baseline)
    {
        var up = 0;
        var down = 0;
        for (var i = start; i < start + HeldMinutes; i++)
        {
            if (minutes[i] is not { } value)
            {
                return false;
            }

            if (value > baseline * (1 + ShiftFraction))
            {
                up++;
            }
            else if (value < baseline * (1 - ShiftFraction))
            {
                down++;
            }
        }

        return up == HeldMinutes || down == HeldMinutes;
    }

    /// <summary>Lower-middle median of minutes [start, start + length), null if any is missing.</summary>
    private static double? MedianOf(IReadOnlyList<double?> minutes, int start, int length)
    {
        var values = new double[length];
        for (var i = 0; i < length; i++)
        {
            if (minutes[start + i] is not { } value)
            {
                return null;
            }

            values[i] = value;
        }

        Array.Sort(values);
        return Percentiles.NearestRank(values, 50);
    }
}
