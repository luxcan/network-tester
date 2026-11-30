using System.Net.Sockets;
using NetworkTester.Domain.Samples;
using NetworkTester.Domain.Specs;
using NetworkTester.Engine.HostMetrics;
using NetworkTester.Engine.Platform;
using NetworkTester.Engine.Timing;

namespace NetworkTester.Engine.Runners.TcpThroughput;

/// <summary>
/// The receiving end of one direction (receiver goodput, M-13, G9): one thread reads every stream (non-blocking,
/// round-robin, one 64 KiB scratch buffer, the bytes are discarded) and closes a <see cref="ThroughputInterval"/> per
/// second of its own clock, the first <c>omit</c> seconds flagged. With a <see cref="TokenBucket"/> (the responder in
/// forward mode, G6) it reads no more than the grant allows: bytes above it stay in the socket, TCP flow control closes
/// the window and the sender stalls. Second 0 starts at the given start, or at the first byte when there is none.
/// </summary>
internal sealed class ThroughputReceiver
{
    public const string ThreadName = "nt-tput-recv";

    private const long NanosecondsPerSecond = 1_000_000_000;
    private const int ScratchBytes = 64 * 1024;
    private const long IdleWaitNs = 200_000;
    private const long SpinWindowNs = 0;

    private readonly IReadOnlyList<ThroughputStream> _streams;
    private readonly IMonotonicClock _clock;
    private readonly IPreciseWaiterFactory _waiters;
    private readonly TestTrafficMeter _traffic;
    private readonly TestDirection _direction;
    private readonly int _omitSeconds;
    private readonly int _streamSlots;
    private readonly long _pacedRateBytesPerSecond;
    private readonly Action<ThroughputInterval> _onSecond;
    private int _second;

    /// <summary>
    /// <paramref name="streamSlots"/> is the granted stream count: every interval lists that many per-stream totals (a
    /// stream that never connected reads 0). <paramref name="pacedRateMbps"/> is the grant to read at (responder, forward
    /// mode); null reads as fast as data comes.
    /// </summary>
    public ThroughputReceiver(
        IReadOnlyList<ThroughputStream> streams,
        IMonotonicClock clock,
        IPreciseWaiterFactory waiters,
        TestTrafficMeter traffic,
        TestDirection direction,
        int omitSeconds,
        int streamSlots,
        int? pacedRateMbps,
        Action<ThroughputInterval> onSecond)
    {
        ArgumentNullException.ThrowIfNull(streams);
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentNullException.ThrowIfNull(waiters);
        ArgumentNullException.ThrowIfNull(traffic);
        ArgumentNullException.ThrowIfNull(onSecond);
        ArgumentOutOfRangeException.ThrowIfNegative(omitSeconds);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(streamSlots);
        _streams = streams;
        _streamSlots = streamSlots;
        _clock = clock;
        _waiters = waiters;
        _traffic = traffic;
        _direction = direction;
        _omitSeconds = omitSeconds;
        _pacedRateBytesPerSecond = pacedRateMbps is { } rate ? ThroughputSender.RateBytesPerSecond(rate) : 0;
        _onSecond = onSecond;
    }

    /// <summary>Monotonic ns of second 0; null until the first byte when no start was given.</summary>
    public long? StartNs { get; private set; }

    public long LastByteNs { get; private set; }

    public long TotalBytes { get; private set; }

    /// <summary>Bytes in the seconds not flagged omit.</summary>
    public long BytesAfterOmit { get; private set; }

    /// <summary>
    /// Reads until <paramref name="lengthNs"/> after second 0 (omit included), until every stream is gone, until
    /// <paramref name="noDataDeadlineNs"/> when no byte ever came, or the token. Then closes the partial second.
    /// <paramref name="onLoaded"/> runs once, on this thread, at the omit boundary.
    /// </summary>
    public void Run(long? startNs, long lengthNs, long noDataDeadlineNs, Action? onLoaded, CancellationToken ct)
    {
        StartNs = startNs;
        foreach (var stream in _streams)
        {
            stream.Socket.Blocking = false;
        }

        var bucket = _pacedRateBytesPerSecond > 0
            ? new TokenBucket(_clock, _pacedRateBytesPerSecond, ThroughputSender.DepthBytes(_pacedRateBytesPerSecond))
            : null;
        var minRead = bucket is null ? 1 : ThroughputSender.MinChunkBytes(ThroughputSender.DepthBytes(_pacedRateBytesPerSecond));
        var scratch = new byte[ScratchBytes];
        using var waiter = _waiters.Create(SpinWindowNs);
        var loaded = onLoaded is null;
        var next = 0;
        while (!ct.IsCancellationRequested)
        {
            var now = _clock.NowNs();
            if (StartNs is { } start)
            {
                if (now >= start + lengthNs)
                {
                    break;
                }

                if (!loaded && now >= start + (_omitSeconds * NanosecondsPerSecond))
                {
                    onLoaded!();
                    loaded = true;
                }

                CloseDueSeconds(start, now);
            }
            else if (now >= noDataDeadlineNs)
            {
                break;
            }

            if (AllClosed())
            {
                break;
            }

            var allowed = bucket is null ? ScratchBytes : (int)Math.Min(ScratchBytes, bucket.Available);
            if (allowed < minRead)
            {
                waiter.WaitUntil(now + Math.Max(bucket!.NanosUntilAvailable(minRead), 1), ct);
                continue;
            }

            var read = ReadPass(scratch.AsSpan(0, allowed), bucket, ref next);
            if (read == 0)
            {
                waiter.WaitUntil(now + IdleWaitNs, ct);
            }
        }

        if (StartNs is { } begun)
        {
            CloseDueSeconds(begun, Math.Min(_clock.NowNs(), begun + lengthNs));
            CloseSecond(partial: true);
        }
    }

    /// <summary>One read from each open stream in turn, sharing <paramref name="room"/>.</summary>
    private int ReadPass(Span<byte> room, TokenBucket? bucket, ref int next)
    {
        var total = 0;
        for (var i = 0; i < _streams.Count && total < room.Length; i++)
        {
            var stream = _streams[(next + i) % _streams.Count];
            if (stream.Closed)
            {
                continue;
            }

            int read;
            SocketError error;
            try
            {
                read = stream.Socket.Receive(room[total..], SocketFlags.None, out error);
            }
            catch (ObjectDisposedException)
            {
                stream.Closed = true;
                continue;
            }

            if (error == SocketError.WouldBlock)
            {
                continue;
            }

            if (error != SocketError.Success || read == 0)
            {
                // RST from the sender at its end (or Stop), or its FIN: this stream is over.
                stream.Closed = true;
                continue;
            }

            var at = _clock.NowNs();
            StartNs ??= at;
            LastByteNs = at;
            stream.SecondBytes += read;
            TotalBytes += read;
            bucket?.TryTake(read);
            total += read;
        }

        next = (next + 1) % Math.Max(1, _streams.Count);
        return total;
    }

    private void CloseDueSeconds(long startNs, long nowNs)
    {
        while (nowNs >= startNs + ((_second + 1) * NanosecondsPerSecond))
        {
            CloseSecond(partial: false);
        }
    }

    /// <summary>The current second's interval; a partial second with no bytes is not reported.</summary>
    private void CloseSecond(bool partial)
    {
        var perStream = new long[_streamSlots];
        long received = 0;
        foreach (var stream in _streams)
        {
            perStream[Math.Min(stream.Index, perStream.Length - 1)] += stream.SecondBytes;
            received += stream.SecondBytes;
            stream.SecondBytes = 0;
        }

        if (partial && received == 0)
        {
            return;
        }

        var omit = _second < _omitSeconds;
        if (!omit)
        {
            BytesAfterOmit += received;
        }

        _traffic.AddIn(WireOverhead.Tcp(received));
        _onSecond(new ThroughputInterval(_direction, _second, received, omit, perStream));
        _second++;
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
}
