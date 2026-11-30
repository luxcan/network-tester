using System.Runtime.InteropServices;
using NetworkTester.Domain.Devices;
using NetworkTester.Domain.Samples;
using NetworkTester.Domain.Specs;
using NetworkTester.Domain.Statistics;

namespace NetworkTester.Domain.Latency;

/// <summary>
/// Interval records (M-11): 1 s records for live and stored charts, 60 s rollups for monitoring (M-22), and the hourly
/// merge. Summaries are always recomputed from raw samples or merged histograms, never by averaging intervals.
/// </summary>
public static class IntervalAggregator
{
    private const double Median = 50;

    /// <summary>M-11: one <see cref="SecondInterval"/> per second that sent anything, J carried across the whole run.</summary>
    public static IReadOnlyList<SecondInterval> PerSecond(LatencyRaw raw)
    {
        ArgumentNullException.ThrowIfNull(raw);
        var samples = raw.Samples.Span;
        var seconds = new List<SecondInterval>();
        if (samples.IsEmpty)
        {
            return seconds;
        }

        var originNs = samples[0].SendNs;
        var (sendNs, valuesMs) = HeadlineEcho.InSendOrder(samples, SizeClass.Small);
        var series = RttJitterEstimator.Series(valuesMs);
        var next = 0;
        for (var start = 0; start < samples.Length;)
        {
            var second = RttJitterEstimator.SecondOf(samples[start].SendNs, originNs);
            var end = start;
            while (end < samples.Length && RttJitterEstimator.SecondOf(samples[end].SendNs, originNs) == second)
            {
                end++;
            }

            double? jitterEnd = null, jitterWorst = null;
            while (next < valuesMs.Length && RttJitterEstimator.SecondOf(sendNs[next], originNs) <= second)
            {
                if (next > 0)
                {
                    jitterEnd = series[next];
                    jitterWorst = Math.Max(jitterWorst ?? 0, series[next]);
                }

                next++;
            }

            var startUtc = Nanoseconds.Label(raw.StartUtc, second * Nanoseconds.PerSecond);
            seconds.Add(Second((int)second, startUtc, samples[start..end], jitterEnd, jitterWorst));
            start = end;
        }

        return seconds;
    }

    /// <summary>
    /// The record of one second from the probes SENT in it (live: PRP 09 keeps J with
    /// <see cref="RttJitterEstimator.Step"/> and passes the end and worst J of the second, J₀ excluded).
    /// </summary>
    public static SecondInterval Second(
        int second,
        DateTimeOffset startUtc,
        ReadOnlySpan<EchoSample> sentInSecond,
        double? jitterEndMs,
        double? jitterWorstMs)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(second);
        var counts = CountSent(sentInSecond);
        var rtts = new List<double>();
        TestDirection? underLoad = null;
        foreach (var sample in sentInSecond)
        {
            if (HeadlineEcho.IsUsable(sample, SizeClass.Small))
            {
                rtts.Add(Nanoseconds.ToMs(sample.NetworkRttNs!.Value));
            }

            underLoad ??= sample.LoadDirection;
        }

        rtts.Sort();
        var span = CollectionsMarshal.AsSpan(rtts);
        return new SecondInterval(
            second,
            startUtc,
            counts.Sent,
            counts.Received,
            counts.Lost,
            rtts.Count == 0 ? null : span[0],
            rtts.Count == 0 ? null : Percentiles.NearestRank(span, Median),
            rtts.Count == 0 ? null : span[^1],
            jitterEndMs,
            jitterWorstMs,
            underLoad);
    }

    /// <summary>M-10/M-11: small-probe min RTT (ms) of each minute from the first send; null for a minute without a small echo.</summary>
    public static IReadOnlyList<double?> PerMinuteMinMs(LatencyRaw raw)
    {
        ArgumentNullException.ThrowIfNull(raw);
        var samples = raw.Samples.Span;
        if (samples.IsEmpty)
        {
            return [];
        }

        var originNs = samples[0].SendNs;
        var minutes = new double?[((samples[^1].SendNs - originNs) / Nanoseconds.PerMinute) + 1];
        foreach (var sample in samples)
        {
            if (HeadlineEcho.IsUsable(sample, SizeClass.Small))
            {
                var minute = (sample.SendNs - originNs) / Nanoseconds.PerMinute;
                var ms = Nanoseconds.ToMs(sample.NetworkRttNs!.Value);
                minutes[minute] = Math.Min(minutes[minute] ?? ms, ms);
            }
        }

        return minutes;
    }

    /// <summary>
    /// One monitoring minute (M-11, M-22; small probes): counts, min and histogram in µs, mean J restarted at the
    /// minute's first pair, longest gap by the M-5 episode rule. Loss direction comes from the responder's bitmap,
    /// which the caller (PRP 14) splits; null = unknown.
    /// </summary>
    public static MinuteRollup Minute(
        DeviceId peerId,
        DateTimeOffset minuteUtc,
        ReadOnlySpan<EchoSample> sentInMinute,
        int? lostForward,
        int? lostReverse,
        bool underLoad,
        string? label)
    {
        if (lostForward < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(lostForward), "Lost counts are not negative.");
        }

        if (lostReverse < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(lostReverse), "Lost counts are not negative.");
        }

        var counts = CountSent(sentInMinute);
        var histogram = new LogHistogram();
        var valuesMs = new List<double>();
        long? minUs = null;
        foreach (var sample in sentInMinute)
        {
            if (HeadlineEcho.IsUsable(sample, SizeClass.Small))
            {
                var rttNs = sample.NetworkRttNs!.Value;
                var us = Nanoseconds.ToMicroseconds(rttNs);
                histogram.Record(us);
                minUs = Math.Min(minUs ?? us, us);
                valuesMs.Add(Nanoseconds.ToMs(rttNs));
            }
        }

        var jitterMs = RttJitterEstimator.Mean(CollectionsMarshal.AsSpan(valuesMs));
        var scan = LossAnalyzer.ScanEpisodes(sentInMinute, SizeClass.Small, [], 0, minuteUtc, fallbackSpacingNs: 0);
        return new MinuteRollup(
            peerId,
            minuteUtc,
            counts.Sent,
            counts.Received,
            lostForward,
            lostReverse,
            minUs,
            histogram.ToBytes(),
            jitterMs is { } j ? (long)Math.Round(j * 1_000, MidpointRounding.AwayFromZero) : null,
            (int)Math.Round(scan.LongestGapMs, MidpointRounding.AwayFromZero),
            underLoad,
            label,
            IsHourly: false);
    }

    /// <summary>
    /// Merges minute rows of one peer and one hour (PRP 03 G5): counts summed (a direction stays null if any minute
    /// lacks it), min of mins, histograms merged, jitter weighted by received, longest gap the max, under load if any,
    /// the first label; <see cref="MinuteRollup.MinuteUtc"/> = the hour's start.
    /// </summary>
    public static MinuteRollup MergeToHour(IReadOnlyList<MinuteRollup> minutes)
    {
        ArgumentNullException.ThrowIfNull(minutes);
        if (minutes.Count == 0)
        {
            throw new ArgumentException("An hour needs at least one minute.", nameof(minutes));
        }

        return Merge(minutes, HourOf(minutes[0].MinuteUtc), HourOf, isHourly: true);
    }

    /// <summary>
    /// PRP 14 G5: two records of the SAME minute (a segment realigned after a time step or a restart) merged by the
    /// <see cref="MergeToHour"/> rules into one minute row, never appended twice.
    /// </summary>
    public static MinuteRollup MergeSameMinute(IReadOnlyList<MinuteRollup> records)
    {
        ArgumentNullException.ThrowIfNull(records);
        if (records.Count == 0)
        {
            throw new ArgumentException("A merge needs at least one record.", nameof(records));
        }

        return Merge(records, records[0].MinuteUtc, minute => minute, isHourly: false);
    }

    private static MinuteRollup Merge(IReadOnlyList<MinuteRollup> rows, DateTimeOffset keyUtc, Func<DateTimeOffset, DateTimeOffset> keyOf, bool isHourly)
    {
        var first = rows[0];
        var histogram = new LogHistogram();
        int sent = 0, received = 0, longestGap = 0, jitterWeight = 0;
        int? lostForward = 0, lostReverse = 0;
        long? minUs = null;
        var jitterSum = 0.0;
        var underLoad = false;
        string? label = null;
        foreach (var row in rows)
        {
            if (row.PeerId != first.PeerId || keyOf(row.MinuteUtc) != keyUtc)
            {
                throw new ArgumentException("Every record must be of the same peer and period.", nameof(rows));
            }

            sent += row.Sent;
            received += row.Received;
            lostForward = lostForward + row.LostForward;
            lostReverse = lostReverse + row.LostReverse;
            minUs = row.MinUs is { } m ? Math.Min(minUs ?? m, m) : minUs;
            histogram.MergeBytes(row.HistogramBytes);
            if (row.JitterMeanUs is { } jitter)
            {
                jitterSum += (double)jitter * row.Received;
                jitterWeight += row.Received;
            }

            longestGap = Math.Max(longestGap, row.LongestGapMs);
            underLoad |= row.UnderLoad;
            label ??= row.Label;
        }

        return new MinuteRollup(
            first.PeerId,
            keyUtc,
            sent,
            received,
            lostForward,
            lostReverse,
            minUs,
            histogram.ToBytes(),
            jitterWeight == 0 ? null : (long)Math.Round(jitterSum / jitterWeight, MidpointRounding.AwayFromZero),
            longestGap,
            underLoad,
            label,
            isHourly);
    }

    private static DateTimeOffset HourOf(DateTimeOffset utc)
    {
        var u = utc.ToUniversalTime();
        return new DateTimeOffset(u.Year, u.Month, u.Day, u.Hour, 0, 0, TimeSpan.Zero);
    }

    /// <summary>Probes that count (not warm-up, not in flight, sent to the network); late counts as lost (M-11).</summary>
    private static (int Sent, int Received, int Lost) CountSent(ReadOnlySpan<EchoSample> samples)
    {
        int sent = 0, received = 0, lost = 0;
        foreach (var sample in samples)
        {
            if (sample.IsWarmup || sample.Status is EchoStatus.InFlightAtStop or EchoStatus.SendFailedMessageSize)
            {
                continue;
            }

            sent++;
            if (sample.Status == EchoStatus.Received)
            {
                received++;
            }
            else
            {
                lost++;
            }
        }

        return (sent, received, lost);
    }
}
