using NetworkTester.Domain.Samples;
using NetworkTester.Domain.Specs;
using NetworkTester.Domain.Statistics;

namespace NetworkTester.Domain.Latency;

/// <summary>Loss, late, duplicates, reordering, in flight at stop, episodes, gaps and loss direction (M-4, M-5).</summary>
public static class LossAnalyzer
{
    private const int BitsPerByte = 8;

    /// <summary>
    /// M-4, M-5 for one size class. Warm-up is excluded everywhere; a <see cref="EchoStatus.SendFailedMessageSize"/>
    /// probe never reached the network, so it is neither sent nor lost (M-9: a finding, not loss).
    /// </summary>
    public static LossSummary Analyze(LatencyRaw raw, SizeClass sizeClass)
    {
        ArgumentNullException.ThrowIfNull(raw);
        var samples = raw.Samples.Span;
        var bitmap = raw.ReceivedBitmap.Span;
        var hasBitmap = !bitmap.IsEmpty;

        long sent = 0, received = 0, lost = 0, late = 0, inFlight = 0, lostForward = 0, lostReverse = 0;
        foreach (var sample in samples)
        {
            if (!Counts(sample, sizeClass))
            {
                continue;
            }

            sent++;
            switch (sample.Status)
            {
                case EchoStatus.Received:
                    received++;
                    break;
                case EchoStatus.Late:
                    late++;
                    break;
                case EchoStatus.InFlightAtStop:
                    inFlight++;
                    break;
                case EchoStatus.Lost:
                    lost++;
                    if (hasBitmap && ReceivedByResponder(bitmap, sample.Seq, raw.FirstSeq))
                    {
                        lostReverse++;
                    }
                    else
                    {
                        lostForward++;
                    }

                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(raw), sample.Status, "Unknown echo status.");
            }
        }

        var (reordered, maxExtent) = Reordering(samples, sizeClass);
        var scan = ScanEpisodes(samples, sizeClass, bitmap, raw.FirstSeq, raw.StartUtc, raw.IntervalNs);
        return new LossSummary(
            sent,
            received,
            lost,
            late,
            CountDuplicates(raw, samples, sizeClass),
            reordered,
            maxExtent,
            inFlight,
            scan.Episodes,
            scan.LongestBurstProbes,
            scan.LongestGapMs,
            hasBitmap ? lostForward : null,
            hasBitmap ? lostReverse : null,
            scan.Bursts);
    }

    /// <summary>A non-warm-up probe of the class that went onto the network.</summary>
    internal static bool Counts(in EchoSample sample, SizeClass sizeClass) =>
        sample.SizeClass == sizeClass && !sample.IsWarmup && sample.Status != EchoStatus.SendFailedMessageSize;

    /// <summary>Bit (seq − firstSeq) of the responder's LSB-first bitmap; beyond its end = not received.</summary>
    internal static bool ReceivedByResponder(ReadOnlySpan<byte> bitmap, uint seq, uint firstSeq)
    {
        var index = SequenceArithmetic.IndexOf(seq, firstSeq);
        var byteIndex = index / BitsPerByte;
        return byteIndex < (uint)bitmap.Length && ((bitmap[(int)byteIndex] >> (int)(index % BitsPerByte)) & 1) == 1;
    }

    /// <summary>
    /// M-5 episodes: maximal runs (by index, in-flight probes skipped) of lost or late probes of the class. Gap = send
    /// time of the next received probe − send time of the first lost one; a run that reaches the end adds the class's
    /// median spacing (<paramref name="fallbackSpacingNs"/> when the class has fewer than two probes). An empty
    /// <paramref name="bitmap"/> leaves every direction unknown.
    /// </summary>
    internal static EpisodeScan ScanEpisodes(
        ReadOnlySpan<EchoSample> samples,
        SizeClass sizeClass,
        ReadOnlySpan<byte> bitmap,
        uint firstSeq,
        DateTimeOffset startUtc,
        long fallbackSpacingNs)
    {
        var bursts = new List<LossEpisode>();
        var episodes = 0;
        var longestBurst = 0;
        var longestGapNs = 0L;
        var runStart = -1;
        var runLast = -1;
        var runCount = 0;
        var allForward = false;
        var allReverse = false;
        var origin = samples.IsEmpty ? 0 : samples[0].SendNs;

        void Close(ReadOnlySpan<EchoSample> all, long gapNs)
        {
            episodes++;
            longestBurst = Math.Max(longestBurst, runCount);
            longestGapNs = Math.Max(longestGapNs, gapNs);
            if (gapNs >= Nanoseconds.PerSecond)
            {
                var start = Nanoseconds.Label(startUtc, all[runStart].SendNs - origin);
                TestDirection? direction = allForward ? TestDirection.InitiatorToResponder
                    : allReverse ? TestDirection.ResponderToInitiator
                    : null;
                bursts.Add(new LossEpisode(start, start + Nanoseconds.ToTimeSpan(gapNs), runCount, Nanoseconds.ToMs(gapNs), direction));
            }

            runStart = -1;
        }

        for (var i = 0; i < samples.Length; i++)
        {
            var sample = samples[i];
            if (!Counts(sample, sizeClass) || sample.Status == EchoStatus.InFlightAtStop)
            {
                continue;
            }

            if (sample.Status is EchoStatus.Lost or EchoStatus.Late)
            {
                if (runStart < 0)
                {
                    runStart = i;
                    runCount = 0;
                    allForward = allReverse = !bitmap.IsEmpty;
                }

                runLast = i;
                runCount++;
                if (sample.Status == EchoStatus.Lost && !bitmap.IsEmpty)
                {
                    var reachedResponder = ReceivedByResponder(bitmap, sample.Seq, firstSeq);
                    allForward &= !reachedResponder;
                    allReverse &= reachedResponder;
                }
                else
                {
                    allForward = allReverse = false;
                }
            }
            else if (runStart >= 0)
            {
                Close(samples, sample.SendNs - samples[runStart].SendNs);
            }
        }

        if (runStart >= 0)
        {
            var spacing = MedianSpacingNs(samples, sizeClass, fallbackSpacingNs);
            Close(samples, samples[runLast].SendNs - samples[runStart].SendNs + spacing);
        }

        return new EpisodeScan(episodes, longestBurst, Nanoseconds.ToMs(longestGapNs), bursts);
    }

    private static long MedianSpacingNs(ReadOnlySpan<EchoSample> samples, SizeClass sizeClass, long fallbackNs)
    {
        var gaps = new List<long>();
        long? previous = null;
        foreach (var sample in samples)
        {
            if (!Counts(sample, sizeClass))
            {
                continue;
            }

            if (previous is { } before)
            {
                gaps.Add(sample.SendNs - before);
            }

            previous = sample.SendNs;
        }

        if (gaps.Count == 0)
        {
            return fallbackNs;
        }

        gaps.Sort();
        return gaps[(int)(Percentiles.Rank(gaps.Count, 50) - 1)];
    }

    private static long CountDuplicates(LatencyRaw raw, ReadOnlySpan<EchoSample> samples, SizeClass sizeClass)
    {
        var count = 0L;
        foreach (var seq in raw.Duplicates)
        {
            var index = SequenceArithmetic.IndexOf(seq, raw.FirstSeq);
            if (index < (uint)samples.Length && samples[(int)index].Seq == seq && Counts(samples[(int)index], sizeClass))
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>RFC 4737: walking echoes by arrival, one whose seq precedes the highest seen so far is reordered.</summary>
    private static (long Reordered, long MaxExtent) Reordering(ReadOnlySpan<EchoSample> samples, SizeClass sizeClass)
    {
        var arrivals = new List<Arrival>();
        for (var i = 0; i < samples.Length; i++)
        {
            var sample = samples[i];
            if (Counts(sample, sizeClass) && sample.Status == EchoStatus.Received && sample.ReceiveNs is { } receiveNs)
            {
                arrivals.Add(new Arrival(receiveNs, i, sample.Seq));
            }
        }

        arrivals.Sort();
        var reordered = 0L;
        var maxExtent = 0L;
        uint? highest = null;
        foreach (var arrival in arrivals)
        {
            if (highest is { } top && SequenceArithmetic.IsLess(arrival.Seq, top))
            {
                reordered++;
                maxExtent = Math.Max(maxExtent, top - arrival.Seq);
            }
            else
            {
                highest = arrival.Seq;
            }
        }

        return (reordered, maxExtent);
    }

    /// <summary>Arrival order: receive time, ties by send index (a stable sort).</summary>
    private readonly record struct Arrival(long ReceiveNs, int Index, uint Seq) : IComparable<Arrival>
    {
        public int CompareTo(Arrival other)
        {
            var byTime = ReceiveNs.CompareTo(other.ReceiveNs);
            return byTime != 0 ? byTime : Index.CompareTo(other.Index);
        }
    }
}
