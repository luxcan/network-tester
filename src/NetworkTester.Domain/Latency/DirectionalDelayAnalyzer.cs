using NetworkTester.Domain.Samples;
using NetworkTester.Domain.Statistics;

namespace NetworkTester.Domain.Latency;

/// <summary>
/// M-8: forward transit f = R − t1 and reverse transit r = t4 − (R + turnaround) mix two clocks, so each direction is
/// measured against its own lower envelope (offset and crystal drift removed). Values are rebased before any
/// floating-point maths (PRP 03 G3).
/// </summary>
public static class DirectionalDelayAnalyzer
{
    /// <summary>M-8 provisional: a rise is reported from 20 ms.</summary>
    public const double RiseReportMs = 20;

    private const double WindowMs = 10_000;
    private const double MinuteBinMs = 60_000;
    private const double ShortRunBinMs = 10_000;
    private const long ShortRunNs = 2 * Nanoseconds.PerMinute;
    private const double Median = 50;
    private const double HighTail = 95;

    /// <summary>
    /// M-8 over small, received, non-warm-up probes that carry the responder's times; null when none do. Each clock
    /// time step in <see cref="LatencyRaw.TimeStepsNs"/> starts a new segment with its own fit (a step at s belongs
    /// to the later segment). Per-direction jitter is the M-6 mean J over successive raw transits; the pair that
    /// spans a time step is skipped, so the step injects no jump.
    /// </summary>
    public static DirectionalDelaySummary? Analyze(LatencyRaw raw)
    {
        ArgumentNullException.ThrowIfNull(raw);
        var samples = raw.Samples.Span;
        var picked = new List<int>();
        for (var i = 0; i < samples.Length; i++)
        {
            if (HeadlineEcho.IsUsable(samples[i], SizeClass.Small) && samples[i].ResponderReceiveNs is not null)
            {
                picked.Add(i);
            }
        }

        if (picked.Count == 0)
        {
            return null;
        }

        var originNs = samples[0].SendNs;
        var count = picked.Count;
        var t = new double[count];
        var forward = new double[count];
        var reverse = new double[count];
        var segmentOf = new int[count];
        var steps = raw.TimeStepsNs.Order().ToArray();
        long? forwardBase = null, reverseBase = null;
        for (var k = 0; k < count; k++)
        {
            var sample = samples[picked[k]];
            var responderReceive = sample.ResponderReceiveNs!.Value;
            var f = responderReceive - sample.SendNs;
            var r = sample.ReceiveNs!.Value - (responderReceive + sample.TurnaroundNs!.Value);
            forwardBase ??= f;
            reverseBase ??= r;
            t[k] = Nanoseconds.ToMs(sample.SendNs - originNs);
            forward[k] = Nanoseconds.ToMs(f - forwardBase.Value);
            reverse[k] = Nanoseconds.ToMs(r - reverseBase.Value);
            segmentOf[k] = CountAtOrBefore(steps, sample.SendNs);
        }

        var forwardVariation = new double[count];
        var reverseVariation = new double[count];
        var segments = 0;
        for (var start = 0; start < count;)
        {
            var end = start;
            while (end < count && segmentOf[end] == segmentOf[start])
            {
                end++;
            }

            var range = new Range(start, end);
            FitAndSubtract(t.AsSpan(range), forward.AsSpan(range), forwardVariation.AsSpan(range));
            FitAndSubtract(t.AsSpan(range), reverse.AsSpan(range), reverseVariation.AsSpan(range));
            segments++;
            start = end;
        }

        var binMs = samples[^1].SendNs - originNs < ShortRunNs ? ShortRunBinMs : MinuteBinMs;
        var forwardSide = Describe(t, forwardVariation, SegmentedJitter(forward, segmentOf), binMs, raw.StartUtc);
        var reverseSide = Describe(t, reverseVariation, SegmentedJitter(reverse, segmentOf), binMs, raw.StartUtc);
        return new DirectionalDelaySummary(
            forwardSide.JitterMs,
            forwardSide.P50,
            forwardSide.P95,
            forwardSide.RiseMs,
            forwardSide.RiseAtUtc,
            reverseSide.JitterMs,
            reverseSide.P50,
            reverseSide.P95,
            reverseSide.RiseMs,
            reverseSide.RiseAtUtc,
            segments);
    }

    private static int CountAtOrBefore(long[] sortedSteps, long sendNs)
    {
        var count = 0;
        while (count < sortedSteps.Length && sortedSteps[count] <= sendNs)
        {
            count++;
        }

        return count;
    }

    /// <summary>
    /// M-8 per-direction jitter: the M-6 mean J over successive transits of the same segment. J carries across a time
    /// step but the pair spanning it is not a step; null when no pair lies inside one segment.
    /// </summary>
    private static double? SegmentedJitter(double[] transitMs, int[] segmentOf)
    {
        var j = 0.0;
        var sum = 0.0;
        var pairs = 0;
        for (var i = 1; i < transitMs.Length; i++)
        {
            if (segmentOf[i] != segmentOf[i - 1])
            {
                continue;
            }

            j = RttJitterEstimator.Step(j, transitMs[i - 1], transitMs[i]);
            sum += j;
            pairs++;
        }

        return pairs == 0 ? null : sum / pairs;
    }

    /// <summary>
    /// Lower envelope: the minimum of each 10 s window, a least-squares line through them (one window: slope 0),
    /// shifted down to lie at or below every minimum; variation = max(0, x − line(t)).
    /// </summary>
    private static void FitAndSubtract(ReadOnlySpan<double> t, ReadOnlySpan<double> x, Span<double> variation)
    {
        var minima = new List<(double T, double X)>();
        var window = long.MinValue;
        for (var i = 0; i < t.Length; i++)
        {
            var w = (long)Math.Floor(t[i] / WindowMs);
            if (w != window)
            {
                minima.Add((t[i], x[i]));
                window = w;
            }
            else if (x[i] < minima[^1].X)
            {
                minima[^1] = (t[i], x[i]);
            }
        }

        var (slope, intercept) = LinearFit.LeastSquares(minima);
        var shift = 0.0;
        foreach (var (wt, wx) in minima)
        {
            shift = Math.Max(shift, (slope * wt) + intercept - wx);
        }

        intercept -= shift;
        for (var i = 0; i < t.Length; i++)
        {
            variation[i] = Math.Max(0, x[i] - ((slope * t[i]) + intercept));
        }
    }

    private static Side Describe(double[] t, double[] variation, double? jitterMs, double binMs, DateTimeOffset startUtc)
    {
        var sorted = (double[])variation.Clone();
        Array.Sort(sorted);
        var (riseMs, riseAtUtc) = LargestRise(t, variation, binMs, startUtc);
        return new Side(
            jitterMs,
            Percentiles.Gated(sorted, Median),
            Percentiles.Gated(sorted, HighTail),
            riseMs,
            riseAtUtc);
    }

    /// <summary>
    /// M-8 rise: per bin (1 minute; 10 s for runs under 2 minutes) the median variation; baseline = the lowest
    /// median; the largest median − baseline is reported with its bin's start when it reaches <see cref="RiseReportMs"/>.
    /// </summary>
    private static (double? RiseMs, DateTimeOffset? AtUtc) LargestRise(double[] t, double[] variation, double binMs, DateTimeOffset startUtc)
    {
        var bins = new List<(long Bin, double MedianMs)>();
        for (var start = 0; start < t.Length;)
        {
            var bin = (long)Math.Floor(t[start] / binMs);
            var end = start;
            while (end < t.Length && (long)Math.Floor(t[end] / binMs) == bin)
            {
                end++;
            }

            var values = variation[start..end];
            Array.Sort(values);
            bins.Add((bin, Percentiles.NearestRank(values, Median)));
            start = end;
        }

        var baseline = bins.Min(b => b.MedianMs);
        var best = bins.MaxBy(b => b.MedianMs);
        var rise = best.MedianMs - baseline;
        if (rise < RiseReportMs)
        {
            return (null, null);
        }

        var atNs = (long)(best.Bin * binMs) * Nanoseconds.PerMillisecond;
        return (rise, Nanoseconds.Label(startUtc, atNs));
    }

    private readonly record struct Side(double? JitterMs, PercentileValue P50, PercentileValue P95, double? RiseMs, DateTimeOffset? RiseAtUtc);
}
