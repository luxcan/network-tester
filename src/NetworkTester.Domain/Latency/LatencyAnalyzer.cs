using NetworkTester.Domain.Samples;
using NetworkTester.Domain.Statistics;

namespace NetworkTester.Domain.Latency;

/// <summary>Builds the whole <see cref="LatencySummary"/> from a run's raw echo data (M-1 … M-10).</summary>
public sealed class LatencyAnalyzer : ITestAnalyzer<LatencyRaw, LatencySummary>
{
    private const double Median = 50;
    private const double P95 = 95;
    private const double P99 = 99;
    private const double MtuHintLargeLossPercent = 2;
    private const long MtuHintLargeLostProbes = 3;
    private const double MtuHintSmallLossPercent = 0.5;

    /// <summary>
    /// M-1, M-9: warm-up reported separately and excluded everywhere; received echoes with a negative network RTT
    /// discarded and counted; <see cref="LatencySummary.NoEchoes"/> when probes went out and no non-warm-up echo
    /// (received or late) came back; <see cref="LatencySummary.ReturnPathBlocked"/> when, in addition, the
    /// responder's bitmap shows every one of them arrived; level shift evaluated from 10 minutes (M-10).
    /// </summary>
    public LatencySummary Analyze(LatencyRaw raw)
    {
        ArgumentNullException.ThrowIfNull(raw);
        var samples = raw.Samples.Span;
        var bitmap = raw.ReceivedBitmap.Span;

        int warmupSent = 0, warmupLost = 0, discarded = 0, largeSendFailures = 0, onNetwork = 0, echoes = 0, reachedResponder = 0;
        var anyLarge = false;
        foreach (var sample in samples)
        {
            if (sample.IsWarmup)
            {
                warmupSent++;
                warmupLost += sample.Status is EchoStatus.Lost or EchoStatus.Late ? 1 : 0;
                continue;
            }

            anyLarge |= sample.SizeClass == SizeClass.Large;
            discarded += HeadlineEcho.IsDiscarded(sample) ? 1 : 0;
            if (sample.Status == EchoStatus.SendFailedMessageSize)
            {
                largeSendFailures++;
                continue;
            }

            onNetwork++;
            echoes += sample.Status is EchoStatus.Received or EchoStatus.Late ? 1 : 0;
            reachedResponder += LossAnalyzer.ReceivedByResponder(bitmap, sample.Seq, raw.FirstSeq) ? 1 : 0;
        }

        var small = Stats(samples, SizeClass.Small);
        var smallLoss = LossAnalyzer.Analyze(raw, SizeClass.Small);
        var large = anyLarge ? Stats(samples, SizeClass.Large) : null;
        var largeLoss = anyLarge ? LossAnalyzer.Analyze(raw, SizeClass.Large) : null;
        var (sendNs, valuesMs) = HeadlineEcho.InSendOrder(samples, SizeClass.Small);
        var originNs = samples.IsEmpty ? 0 : samples[0].SendNs;
        var duration = samples.IsEmpty ? TimeSpan.Zero : Nanoseconds.ToTimeSpan(samples[^1].SendNs - originNs);
        var noEchoes = onNetwork > 0 && echoes == 0;
        var levelShiftEvaluated = duration >= LevelShiftDetector.MinRunLength;

        return new LatencySummary(
            small,
            large,
            smallLoss,
            largeLoss,
            RttJitterEstimator.Compute(sendNs, valuesMs, originNs),
            DirectionalDelayAnalyzer.Analyze(raw),
            Histogram(samples),
            warmupSent,
            warmupLost,
            discarded,
            largeSendFailures,
            raw.LocalPmtuCacheBytes,
            noEchoes,
            noEchoes && !bitmap.IsEmpty && reachedResponder == onNetwork,
            IsMtuHint(largeSendFailures, smallLoss, largeLoss),
            levelShiftEvaluated,
            levelShiftEvaluated ? LevelShiftDetector.Detect(IntervalAggregator.PerMinuteMinMs(raw), raw.StartUtc) : null,
            raw.StartUtc,
            duration);
    }

    /// <summary>
    /// M-9: a send refused for size, or large loss ≥ 2 % with at least 3 large probes lost while small loss is
    /// under 0.5 %.
    /// </summary>
    private static bool IsMtuHint(int largeSendFailures, LossSummary smallLoss, LossSummary? largeLoss) =>
        largeSendFailures > 0
        || (largeLoss is { LossPercent: >= MtuHintLargeLossPercent } large
            && large.Lost + large.Late >= MtuHintLargeLostProbes
            && smallLoss.LossPercent is < MtuHintSmallLossPercent);

    /// <summary>M-2.2 run histogram of the small-probe RTTs, rounded to µs the same way as a monitoring minute (M-11).</summary>
    private static byte[] Histogram(ReadOnlySpan<EchoSample> samples)
    {
        var histogram = new LogHistogram();
        foreach (var sample in samples)
        {
            if (HeadlineEcho.IsUsable(sample, SizeClass.Small))
            {
                histogram.Record(Nanoseconds.ToMicroseconds(sample.NetworkRttNs!.Value));
            }
        }

        return histogram.ToBytes();
    }

    /// <summary>One class's RTT statistics, sorting only that class (PRP 03 G14).</summary>
    private static RttStats Stats(ReadOnlySpan<EchoSample> samples, SizeClass sizeClass)
    {
        var values = new List<double>();
        var rawSum = 0.0;
        foreach (var sample in samples)
        {
            if (HeadlineEcho.IsUsable(sample, sizeClass))
            {
                values.Add(Nanoseconds.ToMs(sample.NetworkRttNs!.Value));
                rawSum += Nanoseconds.ToMs(sample.RawRttNs!.Value);
            }
        }

        if (values.Count == 0)
        {
            return new RttStats(null, null, null, PercentileValue.None, PercentileValue.None, null, PercentileValue.None, 0, null);
        }

        var sorted = values.ToArray();
        Array.Sort(sorted);
        var sum = 0.0;
        foreach (var value in sorted)
        {
            sum += value;
        }

        var p99 = Percentiles.Gated(sorted, P99);
        var pdv = p99.Value is { } top ? PercentileValue.Of(top - sorted[0]) : p99;
        return new RttStats(
            sorted[0],
            Percentiles.NearestRank(sorted, Median),
            sum / sorted.Length,
            Percentiles.Gated(sorted, P95),
            p99,
            sorted[^1],
            pdv,
            sorted.Length,
            rawSum / sorted.Length);
    }
}
