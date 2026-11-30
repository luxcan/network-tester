using System.Net.Sockets;
using NetworkTester.Engine.HostMetrics;
using NetworkTester.Engine.Platform;
using NetworkTester.Engine.Timing;

namespace NetworkTester.Engine.Runners.TcpThroughput;

/// <summary>
/// The pacing thread of one direction (G5): ONE <see cref="TokenBucket"/> for every stream, depth 2 ms at the granted
/// rate (FEATURES 2.3.3), fresh payload for every write. Each pass first pushes what a stream's socket did not take
/// last time (already paid for), then spends the tokens there are in writes of at most min(write size, depth) (G2),
/// round-robin over the streams; with nothing to do it waits on the precise waiter until tokens arrive or 0.2 ms when
/// every socket is full. Non-blocking sends on this one thread: no thread-pool completions, no allocation per write.
/// Stops at the end, on the token or when every stream is gone; the caller resets the sockets.
/// </summary>
internal sealed class ThroughputSender
{
    public const string ThreadName = "nt-tput-send";

    private const long NanosecondsPerSecond = 1_000_000_000;
    private const long BlockedWaitNs = 200_000;
    private const long SpinWindowNs = 200_000;

    private readonly IReadOnlyList<ThroughputStream> _streams;
    private readonly IMonotonicClock _clock;
    private readonly IPreciseWaiterFactory _waiters;
    private readonly ITcpInfoReader _tcpInfo;
    private readonly TestTrafficMeter _traffic;
    private readonly PacingCpuMeter _pacing;
    private readonly string _congestionControl;
    private readonly long _rateBytesPerSecond;
    private readonly long _depthBytes;
    private readonly int _chunkBytes;
    private readonly int _minChunkBytes;
    private long _secondBytes;

    public ThroughputSender(
        IReadOnlyList<ThroughputStream> streams,
        IMonotonicClock clock,
        IPreciseWaiterFactory waiters,
        ITcpInfoReader tcpInfo,
        TestTrafficMeter traffic,
        PacingCpuMeter pacing,
        string congestionControl,
        int rateMbps,
        int writeBytes)
    {
        ArgumentNullException.ThrowIfNull(streams);
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentNullException.ThrowIfNull(waiters);
        ArgumentNullException.ThrowIfNull(tcpInfo);
        ArgumentNullException.ThrowIfNull(traffic);
        ArgumentNullException.ThrowIfNull(pacing);
        ArgumentNullException.ThrowIfNull(congestionControl);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(rateMbps);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(writeBytes);
        _streams = streams;
        _clock = clock;
        _waiters = waiters;
        _tcpInfo = tcpInfo;
        _traffic = traffic;
        _pacing = pacing;
        _congestionControl = congestionControl;
        _rateBytesPerSecond = RateBytesPerSecond(rateMbps);
        _depthBytes = DepthBytes(_rateBytesPerSecond);
        _chunkBytes = ChunkBytes(writeBytes, _depthBytes);
        _minChunkBytes = MinChunkBytes(_depthBytes);
    }

    /// <summary>No stream's sender statistics could ever be read (G10); one failed read later keeps the last good ones.</summary>
    public bool StatsUnavailable
    {
        get
        {
            foreach (var stream in _streams)
            {
                if (stream.LastStats is not null)
                {
                    return false;
                }
            }

            return true;
        }
    }

    public long BytesSent { get; private set; }

    /// <summary>The OS's ideal send backlog of stream 0 at the last read (logged; the kernel's dynamic send buffering follows it).</summary>
    public int? IdealSendBacklog { get; private set; }

    /// <summary>Mbit/s → bytes per second.</summary>
    public static long RateBytesPerSecond(int rateMbps) => rateMbps * 1_000_000L / 8;

    /// <summary>2 ms at the rate, at least one full segment (FEATURES 2.3.3, G2).</summary>
    public static long DepthBytes(long rateBytesPerSecond) => Math.Max(rateBytesPerSecond * 2 / 1_000, 1_460);

    /// <summary>The largest write (G2): min(write size, depth), never below one segment (the depth is at least one).</summary>
    public static int ChunkBytes(int writeBytes, long depthBytes) => (int)Math.Max(Math.Min(writeBytes, depthBytes), Math.Min(1_460, depthBytes));

    /// <summary>The smallest write the pacer waits for: one segment, or half the depth when that is smaller (low rates).</summary>
    public static int MinChunkBytes(long depthBytes) => (int)Math.Max(1, Math.Min(1_460, depthBytes / 2));

    /// <summary>
    /// Sends from <paramref name="startNs"/> to <paramref name="endNs"/> (monotonic ns). <paramref name="onLoaded"/> runs once,
    /// on this thread, when the clock passes <paramref name="omitBoundaryNs"/> (the loaded span starts after the warm-up, G12).
    /// </summary>
    public void Run(long startNs, long omitBoundaryNs, long endNs, Action? onLoaded, CancellationToken ct)
    {
        foreach (var stream in _streams)
        {
            stream.Socket.Blocking = false;
            stream.Buffer = new byte[_chunkBytes];
            stream.Payload ??= PayloadGenerator.CreateRandom();
        }

        var bucket = new TokenBucket(_clock, _rateBytesPerSecond, _depthBytes);
        using var waiter = _waiters.Create(SpinWindowNs);
        var nextSecondNs = startNs + NanosecondsPerSecond;
        var loaded = onLoaded is null;
        var next = 0;
        ReadAllStats();

        // PRP 13 G5: this thread spins by design; its own CPU goes to the pacing meter once a second (EndSecond).
        _pacing.ReportFromCurrentThread(ThreadName);
        while (!ct.IsCancellationRequested)
        {
            var now = _clock.NowNs();
            if (now >= endNs || AllClosed())
            {
                break;
            }

            if (!loaded && now >= omitBoundaryNs)
            {
                onLoaded!();
                loaded = true;
            }

            if (now >= nextSecondNs)
            {
                EndSecond();
                nextSecondNs += NanosecondsPerSecond;
            }

            var progressed = FlushPending();
            progressed |= SpendTokens(bucket, ref next);
            if (progressed)
            {
                continue;
            }

            var wait = AllBlocked() ? BlockedWaitNs : Math.Max(bucket.NanosUntilAvailable(_minChunkBytes), 1);
            var target = Math.Min(Math.Min(now + wait, endNs), Math.Min(nextSecondNs, loaded ? long.MaxValue : omitBoundaryNs));
            waiter.WaitUntil(target, ct);
        }

        // G15: the last statistics just before the caller's RST.
        ReadAllStats();
        _traffic.AddOut(WireOverhead.Tcp(_secondBytes));
        _secondBytes = 0;
    }

    private void EndSecond()
    {
        _traffic.AddOut(WireOverhead.Tcp(_secondBytes));
        _secondBytes = 0;
        _pacing.ReportFromCurrentThread(ThreadName);
        ReadAllStats();
    }

    /// <summary>Once a second on this thread, between sends (G15): Socket.IOControl is not safe against Dispose from elsewhere.</summary>
    private void ReadAllStats()
    {
        foreach (var stream in _streams)
        {
            if (!stream.Closed)
            {
                stream.ReadStats(_tcpInfo, _congestionControl);
            }
        }

        if (_streams.Count > 0 && !_streams[0].Closed)
        {
            IdealSendBacklog = _tcpInfo.IdealSendBacklog(_streams[0].Socket);
        }
    }

    private bool FlushPending()
    {
        var progressed = false;
        foreach (var stream in _streams)
        {
            if (!stream.Closed && stream.PendingLength > 0)
            {
                progressed |= TrySend(stream) > 0;
            }
        }

        return progressed;
    }

    /// <summary>New writes while tokens last, each to the next stream (round-robin) whose last write has gone out.</summary>
    private bool SpendTokens(TokenBucket bucket, ref int next)
    {
        var progressed = false;
        var available = bucket.Available;
        while (available >= _minChunkBytes && NextReady(ref next) is { } stream)
        {
            var chunk = (int)Math.Min(_chunkBytes, available);
            if (!bucket.TryTake(chunk))
            {
                break;
            }

            available -= chunk;
            stream.Payload!.Fill(stream.Buffer.AsSpan(0, chunk));
            stream.PendingOffset = 0;
            stream.PendingLength = chunk;
            TrySend(stream);
            progressed = true;
        }

        return progressed;
    }

    private ThroughputStream? NextReady(ref int next)
    {
        for (var i = 0; i < _streams.Count; i++)
        {
            var stream = _streams[(next + i) % _streams.Count];
            if (!stream.Closed && stream.PendingLength == 0)
            {
                next = (next + i + 1) % _streams.Count;
                return stream;
            }
        }

        return null;
    }

    /// <summary>Bytes the socket took now (0 when its buffer is full); a reset or failure closes the stream.</summary>
    private int TrySend(ThroughputStream stream)
    {
        int sent;
        SocketError error;
        try
        {
            sent = stream.Socket.Send(stream.Buffer.AsSpan(stream.PendingOffset, stream.PendingLength), SocketFlags.None, out error);
        }
        catch (ObjectDisposedException)
        {
            stream.Closed = true;
            return 0;
        }

        if (error == SocketError.WouldBlock)
        {
            return 0;
        }

        if (error != SocketError.Success)
        {
            stream.Closed = true;
            return 0;
        }

        stream.PendingOffset += sent;
        stream.PendingLength -= sent;
        stream.SecondBytes += sent;
        BytesSent += sent;
        _secondBytes += sent;
        return sent;
    }

    private bool AllClosed()
    {
        foreach (var stream in _streams)
        {
            if (!stream.Closed)
            {
                return false;
            }
        }

        return true;
    }

    private bool AllBlocked()
    {
        foreach (var stream in _streams)
        {
            if (!stream.Closed && stream.PendingLength == 0)
            {
                return false;
            }
        }

        return true;
    }
}
