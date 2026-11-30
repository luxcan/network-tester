using NetworkTester.Domain.Statistics;

namespace NetworkTester.Domain.Latency;

/// <summary>
/// The RFC 3550 interarrival-jitter estimator applied to RTT (M-6); also used per direction by M-8 and live by
/// PRP 09. The final J is never the headline (PRP 03 G4).
/// </summary>
public static class RttJitterEstimator
{
    private const double Gain = 16.0;
    private const double LowTail = 1;
    private const double HighTail = 99;

    /// <summary>M-6: J += (|D| − J) / 16 with D = current − previous.</summary>
    public static double Step(double j, double previousMs, double currentMs) =>
        j + ((Math.Abs(currentMs - previousMs) - j) / Gain);

    /// <summary>
    /// M-6 headline over <paramref name="valuesMs"/> in send order; <paramref name="sendNs"/> gives each value's send
    /// time and <paramref name="originNs"/> is the start of second 0. Mean = average of J₁…Jₙ₋₁; worst second = the
    /// largest J reached inside any 1 s interval.
    /// </summary>
    public static JitterSummary Compute(ReadOnlySpan<long> sendNs, ReadOnlySpan<double> valuesMs, long originNs)
    {
        if (sendNs.Length != valuesMs.Length)
        {
            throw new ArgumentException("Every value needs its send time.", nameof(sendNs));
        }

        if (valuesMs.Length < 2)
        {
            return new JitterSummary(null, null, null, PercentileValue.None, PercentileValue.None, 0);
        }

        var pairs = valuesMs.Length - 1;
        var ipdv = new double[pairs];
        var j = 0.0;
        var sum = 0.0;
        var absSum = 0.0;
        var worst = 0.0;
        var secondMax = 0.0;
        var currentSecond = long.MinValue;
        for (var i = 1; i < valuesMs.Length; i++)
        {
            j = Step(j, valuesMs[i - 1], valuesMs[i]);
            sum += j;
            ipdv[i - 1] = valuesMs[i] - valuesMs[i - 1];
            absSum += Math.Abs(ipdv[i - 1]);
            var second = SecondOf(sendNs[i], originNs);
            if (second != currentSecond)
            {
                worst = Math.Max(worst, secondMax);
                secondMax = 0;
                currentSecond = second;
            }

            secondMax = Math.Max(secondMax, j);
        }

        worst = Math.Max(worst, secondMax);
        Array.Sort(ipdv);
        return new JitterSummary(
            sum / pairs,
            worst,
            absSum / pairs,
            Percentiles.Gated(ipdv, LowTail),
            Percentiles.Gated(ipdv, HighTail),
            pairs);
    }

    /// <summary>M-6: J after each value; <c>Series[0]</c> = 0.</summary>
    public static double[] Series(ReadOnlySpan<double> valuesMs)
    {
        var series = new double[valuesMs.Length];
        for (var i = 1; i < valuesMs.Length; i++)
        {
            series[i] = Step(series[i - 1], valuesMs[i - 1], valuesMs[i]);
        }

        return series;
    }

    /// <summary>Mean of J₁…Jₙ₋₁ only (no second bookkeeping); null with fewer than two values.</summary>
    internal static double? Mean(ReadOnlySpan<double> valuesMs)
    {
        if (valuesMs.Length < 2)
        {
            return null;
        }

        var j = 0.0;
        var sum = 0.0;
        for (var i = 1; i < valuesMs.Length; i++)
        {
            j = Step(j, valuesMs[i - 1], valuesMs[i]);
            sum += j;
        }

        return sum / (valuesMs.Length - 1);
    }

    internal static long SecondOf(long sendNs, long originNs) => (sendNs - originNs) / Nanoseconds.PerSecond;
}
