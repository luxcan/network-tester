using System.Threading.Channels;
using NetworkTester.Domain;
using NetworkTester.Domain.Profiles;
using NetworkTester.Domain.Specs;
using NetworkTester.Engine.Runs;
using NetworkTester.Engine.Sessions;
using NetworkTester.Engine.Timing;
using NetworkTester.Protocol.Messages;
using NetworkTester.Protocol.Probes;

namespace NetworkTester.Engine.Runners.UdpEcho;

/// <summary>
/// One echo session on the responder: which seqs arrived and when (its monotonic ns), duplicates, the P-12.2 rate
/// bucket (granted pps × 1.2, 1 s deep) and the once-per-second counts. Written by the data port's receive thread
/// (one short lock per probe, no allocation once the arrays are sized), read by <see cref="UdpEchoResponder.ServeAsync"/>.
/// Created by the first admitted probe or by <c>ServeAsync</c>, whichever comes first: the initiator starts sending as
/// soon as it has sent <c>Start</c>, so probes can beat the responder's own start (PRP 09 Deviations).
/// For a monitoring segment (PRP 14 G3) the once-a-second tick sends no counts; instead, 60 s × (n + 1) + late threshold +
/// 1.5 s after Start, chunk n is due: the bitmap of every seq received since the previous chunk (from the end of the
/// previous one to the highest seq seen), so the initiator can tell, for each probe sent before minute n's end, whether
/// it reached this side.
/// </summary>
internal sealed class EchoResponderState
{
    private const long NanosecondsPerSecond = 1_000_000_000;
    private const double RateHeadroom = 1.2;
    private const int InitialCapacity = 4_096;
    private const int ProgressCapacity = 4;
    private const int BitsPerWord = 64;
    private static readonly TimeSpan s_endExtra = TimeSpan.FromMilliseconds(500);
    private static readonly long s_chunkPeriodNs = 60 * NanosecondsPerSecond;

    private readonly Lock _lock = new();
    private readonly ArmedSession _session;
    private readonly TokenBucket _rate;
    private readonly int _window;
    private readonly ulong[] _seen;
    private readonly Channel<EchoProgress> _progress = Channel.CreateBounded<EchoProgress>(new BoundedChannelOptions(ProgressCapacity)
    {
        FullMode = BoundedChannelFullMode.DropOldest,
        SingleReader = true,
        SingleWriter = true,
    });

    private readonly Channel<ResultBody> _chunks = Channel.CreateUnbounded<ResultBody>(new UnboundedChannelOptions
    {
        SingleReader = true,
        SingleWriter = true,
    });

    private int[] _offsets = new int[InitialCapacity];
    private long[] _times = new long[InitialCapacity];
    private int _count;
    private bool _any;
    private uint _firstReceived;
    private uint _highestSeq;
    private long _duplicates;
    private long _beyondWindow;
    private long _startNs = -1;
    private long _endNs = long.MaxValue;
    private int _nextSecond;
    private bool _ended;
    private long _chunkDelayNs;
    private int _nextChunk;
    private int _chunkCursor;
    private int? _chunkStartOffset;

    public EchoResponderState(ArmedSession session, UdpEchoSpec spec, IMonotonicClock clock)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(spec);
        _session = session;
        IsMonitoring = session.Profile == ProfileKind.Monitoring;
        var ratePps = (long)Math.Ceiling(spec.RatePps * RateHeadroom);
        _rate = new TokenBucket(clock, ratePps, ratePps);
        _window = WindowFor(spec);
        _seen = new ulong[((2L * _window) + BitsPerWord - 1) / BitsPerWord];
    }

    public SessionToken Token => _session.Token;

    public ArmedSession Session => _session;

    public ChannelReader<EchoProgress> Progress => _progress.Reader;

    /// <summary>PRP 14: a monitoring segment (per-minute chunks instead of per-second counts).</summary>
    public bool IsMonitoring { get; }

    /// <summary>A monitoring segment's per-minute <c>Result</c> chunks; completed with <see cref="Progress"/>.</summary>
    public ChannelReader<ResultBody> Chunks => _chunks.Reader;

    /// <summary>ServeAsync is over: the state stays only until its session is disarmed (late probes find it, not a new one).</summary>
    public bool Ended
    {
        get
        {
            lock (_lock)
            {
                return _ended;
            }
        }
    }

    /// <summary>The most probes one session can send: granted rate over duration + late threshold + 2 s, with the rate headroom.</summary>
    internal static int WindowFor(UdpEchoSpec spec)
    {
        var seconds = (spec.Duration + spec.LateThreshold + TimeSpan.FromSeconds(2)).TotalSeconds;
        return (int)Math.Min(int.MaxValue / 4, Math.Ceiling(spec.RatePps * RateHeadroom * seconds) + InitialCapacity);
    }

    /// <summary>
    /// The rate check, then the arrival (first copy wins; a duplicate is counted). False = over the granted rate: drop it
    /// (the caller counts it). Allocation-free unless the arrival arrays have to grow.
    /// </summary>
    public bool TryAdmit(uint seq, long receiveNs)
    {
        lock (_lock)
        {
            if (!_rate.TryTake(1))
            {
                return false;
            }

            if (!_any)
            {
                _any = true;
                _firstReceived = seq;
                _highestSeq = seq;
            }
            else if (SequenceGreater(seq, _highestSeq))
            {
                _highestSeq = seq;
            }

            var offset = unchecked((int)(seq - _firstReceived));
            if (offset <= -_window || offset >= _window)
            {
                _beyondWindow++;
                return true;
            }

            var bit = (long)offset + _window;
            ref var word = ref _seen[bit / BitsPerWord];
            var mask = 1UL << (int)(bit % BitsPerWord);
            if ((word & mask) != 0)
            {
                _duplicates++;
                return true;
            }

            word |= mask;
            if (_count == _offsets.Length)
            {
                Grow();
            }

            _offsets[_count] = offset;
            _times[_count] = receiveNs;
            _count++;
            return true;
        }
    }

    /// <summary><c>Start</c> was served: the normal end is start + granted duration + late threshold + 500 ms (gap C-G5).</summary>
    public void Start(long nowNs, UdpEchoSpec spec)
    {
        ArgumentNullException.ThrowIfNull(spec);
        lock (_lock)
        {
            _startNs = nowNs;
            _nextSecond = 0;
            _endNs = nowNs + ToNs(spec.Duration + spec.LateThreshold + s_endExtra);
            _chunkDelayNs = ToNs(spec.LateThreshold + NetworkTesterDefaults.MonitoringChunkEmitSlack);
        }
    }

    /// <summary>From the data port's thread (≥ every 50 ms): a counts snapshot per second; at the end, the reader completes.</summary>
    public void Tick(long nowNs)
    {
        EchoProgress? due = null;
        ResultBody? chunk = null;
        var end = false;
        lock (_lock)
        {
            if (_startNs < 0 || _ended)
            {
                return;
            }

            if (IsMonitoring)
            {
                if (nowNs >= _startNs + ((_nextChunk + 1L) * s_chunkPeriodNs) + _chunkDelayNs && nowNs < _endNs)
                {
                    var (firstSeq, bitmap, received) = TakeChunkLocked();
                    chunk = new ResultBody(
                        TestKind.UdpEcho,
                        new ResultResponderDto(received, bitmap, [], firstSeq),
                        [],
                        Chunk: _nextChunk++,
                        Last: false);
                }
            }
            else if (nowNs >= _startNs + ((_nextSecond + 1L) * NanosecondsPerSecond))
            {
                due = new EchoProgress(_nextSecond++, CountsLocked());
            }

            end = nowNs >= _endNs;
        }

        if (due is not null)
        {
            _progress.Writer.TryWrite(due);
        }

        if (chunk is not null)
        {
            _chunks.Writer.TryWrite(chunk);
        }

        if (end)
        {
            _progress.Writer.TryComplete();
            _chunks.Writer.TryComplete();
        }
    }

    /// <summary>No more progress; the receive thread keeps the state (and echoes) until the session is disarmed.</summary>
    public void End()
    {
        lock (_lock)
        {
            _ended = true;
        }

        _progress.Writer.TryComplete();
        _chunks.Writer.TryComplete();
    }

    /// <summary>A monitoring segment's final report (PRP 14): what arrived since the last chunk, no receive times.</summary>
    public ResponderReport BuildMonitoringRemainder()
    {
        (uint FirstSeq, byte[] Bitmap, long Received) remainder;
        long beyond;
        lock (_lock)
        {
            remainder = TakeChunkLocked();
            beyond = _beyondWindow;
        }

        return new ResponderReport(TestKind.UdpEcho, remainder.Received + beyond, remainder.Bitmap, [], remainder.FirstSeq, null, null, [], null, [], null);
    }

    public ResponderCountsDto Counts()
    {
        lock (_lock)
        {
            return CountsLocked();
        }
    }

    /// <summary>
    /// The report: bitmap LSB-first from the lowest seq that arrived (serial order, across a wrap), receive times in
    /// bitmap order (PRP 08's <c>ResultMapper</c> chunks and encodes them with PRP 06's <c>ResultEncoding</c>).
    /// </summary>
    public ResponderReport BuildReport()
    {
        int[] offsets;
        long[] times;
        uint firstReceived;
        long beyond;
        lock (_lock)
        {
            offsets = _offsets[.._count];
            times = _times[.._count];
            firstReceived = _firstReceived;
            beyond = _beyondWindow;
        }

        if (offsets.Length == 0)
        {
            return new ResponderReport(TestKind.UdpEcho, beyond, [], [], 0, null, null, [], null, [], null);
        }

        Array.Sort(offsets, times);
        var min = offsets[0];
        var span = offsets[^1] - min + 1;
        var bitmap = new byte[ResultEncoding.BitmapLength(span)];
        foreach (var offset in offsets)
        {
            ResultEncoding.SetReceived(bitmap, offset - min);
        }

        var firstSeq = unchecked(firstReceived + (uint)min);
        return new ResponderReport(TestKind.UdpEcho, offsets.Length + beyond, bitmap, times, firstSeq, null, null, [], null, [], null);
    }

    private static long ToNs(TimeSpan span) => span.Ticks * TimeSpan.NanosecondsPerTick;

    /// <summary>
    /// Under the lock: the arrivals since the previous chunk at or past its end, as a bitmap from that end (or, for the
    /// first chunk, the lowest one) to the highest; a reordered straggler from before the end is left out. Allocates
    /// once a minute, on the data port's tick, never per packet.
    /// </summary>
    private (uint FirstSeq, byte[] Bitmap, long Received) TakeChunkLocked()
    {
        var start = _chunkStartOffset;
        var max = int.MinValue;
        for (var i = _chunkCursor; i < _count; i++)
        {
            var offset = _offsets[i];
            if (start is { } s && offset < s)
            {
                continue;
            }

            max = Math.Max(max, offset);
        }

        if (max == int.MinValue)
        {
            _chunkCursor = _count;
            return (unchecked(_firstReceived + (uint)(start ?? 0)), [], 0);
        }

        var from = start ?? MinOffsetSince(_chunkCursor);
        var bitmap = new byte[ResultEncoding.BitmapLength(max - from + 1)];
        long received = 0;
        for (var i = _chunkCursor; i < _count; i++)
        {
            var offset = _offsets[i];
            if (offset >= from)
            {
                ResultEncoding.SetReceived(bitmap, offset - from);
                received++;
            }
        }

        _chunkCursor = _count;
        _chunkStartOffset = max + 1;
        return (unchecked(_firstReceived + (uint)from), bitmap, received);
    }

    private int MinOffsetSince(int index)
    {
        var min = int.MaxValue;
        for (var i = index; i < _count; i++)
        {
            min = Math.Min(min, _offsets[i]);
        }

        return min;
    }

    private static bool SequenceGreater(uint a, uint b) => unchecked((int)(a - b)) > 0;

    private ResponderCountsDto CountsLocked() => new(
        _count + _beyondWindow,
        _highestSeq,
        _duplicates,
        _session.Counters.DroppedBadMac,
        _session.Counters.DroppedRateLimited,
        Busy: false,
        CpuShort: false);

    private void Grow()
    {
        var capacity = (int)Math.Min((long)_offsets.Length * 2, (2L * _window) + 1);
        Array.Resize(ref _offsets, capacity);
        Array.Resize(ref _times, capacity);
    }

    /// <summary>One second's counts for the responder's <c>Progress</c>.</summary>
    internal sealed record EchoProgress(int Second, ResponderCountsDto Counts);
}
