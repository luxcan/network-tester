using NetworkTester.Domain.Devices;
using NetworkTester.Domain.Latency;
using NetworkTester.Domain.Samples;
using NetworkTester.Protocol.Messages;

namespace NetworkTester.Engine.Monitoring;

/// <summary>
/// One pair's monitoring minutes (M-11, M-22). Finalised probes are grouped by the wall-clock minute they were SENT in
/// (across segment boundaries); a minute is finalised only after its late threshold has passed (G4: minute end + 3 s +
/// 1 s for the runner's once-a-second batch), then as soon as every unanswered probe in it can be placed - the
/// responder's received set for that probe's segment covers its send time - or, after 10 s more, with the direction
/// split unknown (null, §8 Q3). A minute already written is merged, never appended twice (G5). Not thread-safe: the
/// <see cref="PairMonitor"/> owns it under its lock.
/// </summary>
internal sealed class MinuteRollupBuilder
{
    private const int WrittenKept = 8;

    private readonly DeviceId _peer;
    private readonly TimeSpan _settle;
    private readonly TimeSpan _chunkWait;
    private readonly SortedDictionary<DateTimeOffset, List<Entry>> _open = [];
    private readonly Dictionary<int, Segment> _segments = [];
    private readonly SortedDictionary<DateTimeOffset, MinuteRollup> _written = [];
    private readonly List<(DateTimeOffset From, DateTimeOffset? To)> _underLoad = [];
    private int _nextSegment;

    public MinuteRollupBuilder(DeviceId peer, TimeSpan lateThreshold, TimeSpan settleSlack, TimeSpan chunkWait)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(lateThreshold, TimeSpan.Zero);
        ArgumentOutOfRangeException.ThrowIfLessThan(settleSlack, TimeSpan.Zero);
        ArgumentOutOfRangeException.ThrowIfLessThan(chunkWait, TimeSpan.Zero);
        _peer = peer;
        _settle = lateThreshold + settleSlack;
        _chunkWait = chunkWait;
    }

    /// <summary>Minutes with probes not finalised yet.</summary>
    public int OpenMinutes => _open.Count;

    public static DateTimeOffset MinuteOf(DateTimeOffset utc)
    {
        var u = utc.ToUniversalTime();
        return new DateTimeOffset(u.Year, u.Month, u.Day, u.Hour, u.Minute, 0, TimeSpan.Zero);
    }

    /// <summary>G5: minutes already in the store (the last 2 at start), so a realigned segment merges into them.</summary>
    public void Seed(IEnumerable<MinuteRollup> written)
    {
        ArgumentNullException.ThrowIfNull(written);
        foreach (var rollup in written.Where(r => !r.IsHourly && r.PeerId == _peer))
        {
            _written[rollup.MinuteUtc] = rollup;
        }

        PruneWritten();
    }

    /// <summary>A new segment (its own token, seq space and responder chunks); returns its number.</summary>
    public int StartSegment()
    {
        var id = _nextSegment++;
        _segments[id] = new Segment();
        return id;
    }

    /// <summary>The segment's runner returned: once its minutes are written, its received set is dropped.</summary>
    public void EndSegment(int segment)
    {
        if (_segments.TryGetValue(segment, out var state))
        {
            state.Ended = true;
        }

        PruneSegments();
    }

    public void Add(int segment, in EchoSample sample, DateTimeOffset sendUtc)
    {
        if (!_segments.ContainsKey(segment))
        {
            throw new ArgumentOutOfRangeException(nameof(segment), segment, "Unknown segment.");
        }

        var minute = MinuteOf(sendUtc);
        if (!_open.TryGetValue(minute, out var entries))
        {
            entries = [];
            _open[minute] = entries;
        }

        entries.Add(new Entry(segment, sample, sendUtc));
    }

    /// <summary>
    /// One responder <c>Result</c> of a segment (G3): the seqs it had received by the time it sent it, and the send time
    /// before which every probe of the segment is now placed (a probe sent earlier is either in the set or lost on the
    /// way there). <see cref="DateTimeOffset.MaxValue"/> for the segment's final Result.
    /// </summary>
    public void AddResponderChunk(int segment, uint firstSeq, ReadOnlySpan<byte> bitmap, DateTimeOffset coversSentBeforeUtc)
    {
        if (!_segments.TryGetValue(segment, out var state))
        {
            return;
        }

        for (var i = 0; i < bitmap.Length * 8; i++)
        {
            if (ResultEncoding.IsReceived(bitmap, i))
            {
                state.Received.Add(unchecked(firstSeq + (uint)i));
            }
        }

        if (coversSentBeforeUtc > state.CoveredBeforeUtc)
        {
            state.CoveredBeforeUtc = coversSentBeforeUtc;
        }
    }

    /// <summary>A throughput test on the pair started: the minutes it overlaps are "under load" (M-22).</summary>
    public void MarkUnderLoad(DateTimeOffset fromUtc) => _underLoad.Add((fromUtc, null));

    public void EndUnderLoad(DateTimeOffset toUtc)
    {
        for (var i = 0; i < _underLoad.Count; i++)
        {
            if (_underLoad[i].To is null)
            {
                _underLoad[i] = (_underLoad[i].From, toUtc);
            }
        }
    }

    /// <summary>Every minute due at <paramref name="nowUtc"/>, oldest first (G4).</summary>
    public IReadOnlyList<MinuteRollup> TakeFinished(DateTimeOffset nowUtc)
    {
        var finished = new List<MinuteRollup>();
        foreach (var (minute, entries) in _open.ToList())
        {
            var settled = minute.AddMinutes(1) + _settle;
            if (nowUtc < settled)
            {
                break;
            }

            var placed = AllPlaced(entries);
            if (!placed && nowUtc < settled + _chunkWait)
            {
                continue;
            }

            finished.Add(Finish(minute, entries, placed, label: null));
        }

        PruneSegments();
        return finished;
    }

    /// <summary>Monitoring stops (pause, unticked, app closing): every open minute is written now, partial and labelled.</summary>
    public IReadOnlyList<MinuteRollup> FlushAll(string? label)
    {
        var finished = _open.ToList().Select(pair => Finish(pair.Key, pair.Value, AllPlaced(pair.Value), label)).ToList();
        PruneSegments();
        return finished;
    }

    private static bool Counts(in EchoSample sample) =>
        !sample.IsWarmup && sample.Status is not (EchoStatus.InFlightAtStop or EchoStatus.SendFailedMessageSize);

    private bool AllPlaced(List<Entry> entries)
    {
        foreach (var entry in entries)
        {
            if (Counts(entry.Sample) && entry.Sample.Status != EchoStatus.Received
                && (!_segments.TryGetValue(entry.Segment, out var state) || state.CoveredBeforeUtc <= entry.SendUtc))
            {
                return false;
            }
        }

        return true;
    }

    private MinuteRollup Finish(DateTimeOffset minute, List<Entry> entries, bool placed, string? label)
    {
        _open.Remove(minute);
        entries.Sort((a, b) => a.Sample.SendNs.CompareTo(b.Sample.SendNs));
        int? forward = null, reverse = null;
        if (placed)
        {
            forward = 0;
            reverse = 0;
            foreach (var entry in entries)
            {
                if (!Counts(entry.Sample) || entry.Sample.Status == EchoStatus.Received)
                {
                    continue;
                }

                if (_segments.TryGetValue(entry.Segment, out var state) && state.Received.Contains(entry.Sample.Seq))
                {
                    reverse++;
                }
                else
                {
                    forward++;
                }
            }
        }

        var samples = entries.Select(e => e.Sample).ToArray();
        var rollup = IntervalAggregator.Minute(_peer, minute, samples, forward, reverse, IsUnderLoad(minute), label);
        if (_written.TryGetValue(minute, out var earlier))
        {
            rollup = IntervalAggregator.MergeSameMinute([earlier, rollup]);
        }

        _written[minute] = rollup;
        PruneWritten();
        return rollup;
    }

    private bool IsUnderLoad(DateTimeOffset minute)
    {
        var end = minute.AddMinutes(1);
        return _underLoad.Exists(span => span.From < end && (span.To ?? DateTimeOffset.MaxValue) > minute);
    }

    private void PruneWritten()
    {
        while (_written.Count > WrittenKept)
        {
            _written.Remove(_written.Keys.First());
        }

        // A closed span that ended before the newest written minute can no longer overlap a minute still to come.
        if (_written.Count > 0)
        {
            var newest = _written.Keys.Last();
            _underLoad.RemoveAll(span => span.To is { } to && to < newest);
        }
    }

    private void PruneSegments()
    {
        var referenced = _open.Values.SelectMany(entries => entries.Select(e => e.Segment)).ToHashSet();
        foreach (var id in _segments.Where(pair => pair.Value.Ended && !referenced.Contains(pair.Key)).Select(pair => pair.Key).ToList())
        {
            _segments.Remove(id);
        }
    }

    private readonly record struct Entry(int Segment, EchoSample Sample, DateTimeOffset SendUtc);

    private sealed class Segment
    {
        public HashSet<uint> Received { get; } = [];

        public DateTimeOffset CoveredBeforeUtc { get; set; } = DateTimeOffset.MinValue;

        public bool Ended { get; set; }
    }
}
