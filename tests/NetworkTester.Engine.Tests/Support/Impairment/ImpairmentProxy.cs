using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using NetworkTester.Protocol.Probes;

namespace NetworkTester.Engine.Tests.Support.Impairment;

/// <summary>
/// In-process UDP impairment proxy on loopback (PRP 22). The initiator sends to <see cref="ListenEndPoint"/>; the proxy
/// forwards to the responder's endpoint from its own socket and relays replies back to the last initiator endpoint.
/// Decisions are made per datagram index with one seeded Random per direction, and every datagram draws the same
/// number of random values whatever its profile says, so a given seed and profile give the same drops on every run
/// regardless of timing. Delays use the real clock: tests assert ORDER and COUNTS, not times.
/// </summary>
internal sealed class ImpairmentProxy : IAsyncDisposable
{
    private const int SioUdpConnReset = unchecked((int)0x9800000C);
    private const int SocketBufferBytes = 4 * 1024 * 1024;   // FEATURES 2.3.1 default (G14)
    private const int MaxDatagramBytes = 65_536;
    private static readonly TimeSpan s_duplicateGap = TimeSpan.FromMilliseconds(1);
    private static readonly TimeSpan s_stopBudget = TimeSpan.FromSeconds(1);

    // A datagram held for reordering goes out this long after its own due time if no later one releases it first,
    // so the last datagram of a stream (or one followed only by drops) is never silently lost.
    private static readonly TimeSpan s_holdLimit = TimeSpan.FromMilliseconds(200);

    private readonly Socket _front;
    private readonly Socket _back;
    private readonly SocketAddress _responderAddress;
    private readonly bool _capture;
    private readonly DirectionState _forward;
    private readonly DirectionState _reverse;
    private readonly object _gate = new();   // a Monitor, not System.Threading.Lock: the release thread waits on it
    private readonly PriorityQueue<Pending, (long Due, long Order)> _queue = new();
    private readonly List<CapturedDatagram> _captured = [];
    private readonly List<(DirectionState State, int Count, TaskCompletionSource Done)> _waiters = [];
    private readonly Thread[] _threads;
    private volatile SocketAddress? _lastInitiator;
    private volatile bool _stopping;
    private volatile InvalidOperationException? _fault;
    private long _order;
    private int _duplicated;
    private int _reordered;
    private int _internalDrops;
    private bool _disposed;

    public ImpairmentProxy(IPEndPoint responder, ImpairmentProfile forward, ImpairmentProfile reverse, int seed, bool capture = false)
    {
        ArgumentNullException.ThrowIfNull(responder);
        ArgumentNullException.ThrowIfNull(forward);
        ArgumentNullException.ThrowIfNull(reverse);
        forward.Validate();
        reverse.Validate();

        _responderAddress = responder.Serialize();
        _capture = capture;
        _forward = new DirectionState(ImpairmentDirection.Forward, forward, new Random(seed));
        _reverse = new DirectionState(ImpairmentDirection.Reverse, reverse, new Random(unchecked((seed * 31) + 17)));

        var loopback = responder.AddressFamily == AddressFamily.InterNetworkV6 ? IPAddress.IPv6Loopback : IPAddress.Loopback;
        _front = OpenSocket(loopback);
        _back = OpenSocket(loopback);
        ListenEndPoint = (IPEndPoint)_front.LocalEndPoint!;

        _threads =
        [
            StartThread(() => ReceiveLoop(_forward, _front), "Impairment forward"),
            StartThread(() => ReceiveLoop(_reverse, _back), "Impairment reverse"),
            StartThread(ReleaseLoop, "Impairment release"),
        ];
    }

    public IPEndPoint ListenEndPoint { get; }

    public ImpairmentStats Stats
    {
        get
        {
            lock (_gate)
            {
                return new ImpairmentStats(_forward.Seen, _forward.Delivered, _reverse.Seen, _reverse.Delivered,
                    [.. _forward.Dropped], [.. _reverse.Dropped], _duplicated, _reordered, _internalDrops);
            }
        }
    }

    public IReadOnlyList<CapturedDatagram> Captured
    {
        get
        {
            lock (_gate)
            {
                return [.. _captured];
            }
        }
    }

    /// <summary>Swaps the profile of one direction; it applies from the next datagram the proxy decides on.</summary>
    public void Update(ImpairmentDirection direction, ImpairmentProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        profile.Validate();
        StateOf(direction).Profile = profile;
    }

    /// <summary>
    /// Completes once <paramref name="count"/> datagrams of <paramref name="direction"/> have been decided
    /// (dropped, queued or held), so a test can read <see cref="Stats"/> without sleeping (T-5).
    /// </summary>
    public Task WhenSeenAsync(ImpairmentDirection direction, int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        var state = StateOf(direction);
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_fault is not null)
            {
                return Task.FromException(_fault);
            }

            if (state.Seen >= count)
            {
                return Task.CompletedTask;
            }

            var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            _waiters.Add((state, count, done));
            return done.Task;
        }
    }

    /// <summary>Stops the proxy; rethrows (wrapped) an exception a profile's <c>Mutate</c> callback threw.</summary>
    public ValueTask DisposeAsync()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return ValueTask.CompletedTask;
            }

            _disposed = true;
            _stopping = true;
            foreach (var waiter in _waiters)
            {
                waiter.Done.TrySetException(new ObjectDisposedException(nameof(ImpairmentProxy)));
            }

            _waiters.Clear();
            Monitor.PulseAll(_gate);
        }

        _front.Dispose();
        _back.Dispose();

        var stopwatch = Stopwatch.StartNew();
        foreach (var thread in _threads)
        {
            var left = s_stopBudget - stopwatch.Elapsed;
            if (!thread.Join(left > TimeSpan.Zero ? left : TimeSpan.Zero))
            {
                throw new InvalidOperationException($"{thread.Name} thread did not stop within {s_stopBudget.TotalSeconds} s.");
            }
        }

        return _fault is { } fault ? ValueTask.FromException(fault) : ValueTask.CompletedTask;
    }

    private static Socket OpenSocket(IPAddress loopback)
    {
        var socket = new Socket(loopback.AddressFamily, SocketType.Dgram, ProtocolType.Udp)
        {
            ReceiveBufferSize = SocketBufferBytes,
            SendBufferSize = SocketBufferBytes,
        };
        socket.IOControl(SioUdpConnReset, new byte[4], null);   // an ICMP port-unreachable must not break the receive loop
        socket.Bind(new IPEndPoint(loopback, 0));
        return socket;
    }

    private static Thread StartThread(ThreadStart body, string name)
    {
        var thread = new Thread(body) { IsBackground = true, Name = name };
        thread.Start();
        return thread;
    }

    /// <summary>A Network Tester probe (magic "NTE1") with the <c>NoDf</c> flag (byte 5, 0x08) set.</summary>
    private static bool IsNoDfProbe(byte[] datagram) =>
        datagram.Length >= ProbeCodec.HeaderLength
        && datagram.AsSpan(0, 4).SequenceEqual(ProbeCodec.Magic)
        && (datagram[ProbeCodec.OffsetFlags] & (byte)ProbeFlags.NoDf) != 0;

    private static long ToStopwatchTicks(TimeSpan span) => (long)(span.TotalSeconds * Stopwatch.Frequency);

    private DirectionState StateOf(ImpairmentDirection direction) =>
        direction == ImpairmentDirection.Forward ? _forward : _reverse;

    private void ReceiveLoop(DirectionState state, Socket socket)
    {
        var buffer = new byte[MaxDatagramBytes];
        var from = new SocketAddress(socket.AddressFamily);
        while (!_stopping && _fault is null)
        {
            int received;
            try
            {
                received = socket.ReceiveFrom(buffer, SocketFlags.None, from);
            }
            catch (Exception ex) when (_stopping && ex is SocketException or ObjectDisposedException)
            {
                return;
            }
            catch (SocketException)
            {
                Interlocked.Increment(ref _internalDrops);
                continue;
            }

            Decide(state, buffer.AsSpan(0, received), from);
        }
    }

    private void Decide(DirectionState state, ReadOnlySpan<byte> datagram, SocketAddress from)
    {
        var receivedTicks = Stopwatch.GetTimestamp();
        SocketAddress? destination;
        if (state.Direction == ImpairmentDirection.Forward)
        {
            if (!from.Equals(_lastInitiator))
            {
                var copy = new SocketAddress(from.Family, from.Size);
                from.Buffer.Span[..from.Size].CopyTo(copy.Buffer.Span);
                _lastInitiator = copy;
            }

            destination = _responderAddress;
        }
        else
        {
            destination = _lastInitiator;
        }

        var profile = state.Profile;
        var random = state.Random;
        var dropDraw = random.NextDouble();
        var jitterDraw = random.NextDouble();
        var reorderDraw = random.NextDouble();
        var duplicateDraw = random.NextDouble();

        var original = datagram.ToArray();
        var index = state.Seen;
        var drop = profile.DropIndexes.Contains(index)
            || dropDraw < profile.DropProbability
            || (profile.SizeCapBytes is int cap && original.Length > cap && !(profile.PassNoDf && IsNoDfProbe(original)));
        byte[]? bytes;
        try
        {
            bytes = drop || profile.Mutate is null ? original : profile.Mutate(index, (byte[])original.Clone());
        }
        catch (Exception ex)
        {
            // A throwing callback must fail the test that supplied it, not the whole test host (unhandled on this thread).
            Fail(new InvalidOperationException($"The {state.Direction} profile's Mutate callback threw on datagram {index}.", ex));
            return;
        }

        drop |= bytes is null;

        lock (_gate)
        {
            state.Seen++;
            if (_capture)
            {
                _captured.Add(new CapturedDatagram(state.Direction, index, receivedTicks, original, !drop && destination is not null));
            }

            if (destination is null)
            {
                _internalDrops++;   // a reply before any initiator has sent: nobody to relay it to
            }
            else if (drop)
            {
                state.Dropped.Add(index);
            }
            else
            {
                var delay = profile.Delay
                    + (profile.Jitter * ((jitterDraw * 2) - 1))
                    + profile.DelayIndexes.GetValueOrDefault(index);
                var due = receivedTicks + ToStopwatchTicks(delay > TimeSpan.Zero ? delay : TimeSpan.Zero);
                var item = new Pending(state.Direction, bytes!, destination, IsDuplicate: false);
                var duplicate = duplicateDraw < profile.DuplicateProbability;

                if (state.Held is null && reorderDraw < profile.ReorderProbability)
                {
                    state.Held = new Held(item, due, duplicate, due + ToStopwatchTicks(s_holdLimit));
                }
                else
                {
                    Enqueue(item, due, duplicate);
                    if (state.Held is { } held)
                    {
                        Enqueue(held.Item, Math.Max(held.Due, due), held.Duplicate);
                        state.Held = null;
                        _reordered++;
                    }
                }
            }

            CompleteWaiters();
            Monitor.PulseAll(_gate);
        }
    }

    private void Fail(InvalidOperationException fault)
    {
        lock (_gate)
        {
            _fault ??= fault;
            foreach (var waiter in _waiters)
            {
                waiter.Done.TrySetException(_fault);
            }

            _waiters.Clear();
        }
    }

    // Under _gate: queues a held datagram whose hold limit has passed (not a swap, so not counted as Reordered) and
    // returns when the one still held must go out (long.MaxValue when nothing is held).
    private long ReleaseExpiredHeld(DirectionState state, long now)
    {
        if (state.Held is not { } held)
        {
            return long.MaxValue;
        }

        if (held.Deadline > now)
        {
            return held.Deadline;
        }

        Enqueue(held.Item, held.Due, held.Duplicate);
        state.Held = null;
        return long.MaxValue;
    }

    private void Enqueue(Pending item, long due, bool duplicate)
    {
        _queue.Enqueue(item, (due, _order++));
        if (duplicate)
        {
            _queue.Enqueue(item with { IsDuplicate = true }, (due + ToStopwatchTicks(s_duplicateGap), _order++));
            _duplicated++;
        }
    }

    private void CompleteWaiters()
    {
        for (var i = _waiters.Count - 1; i >= 0; i--)
        {
            if (_waiters[i].State.Seen >= _waiters[i].Count)
            {
                _waiters[i].Done.TrySetResult();
                _waiters.RemoveAt(i);
            }
        }
    }

    private void ReleaseLoop()
    {
        while (true)
        {
            Pending item;
            lock (_gate)
            {
                while (true)
                {
                    if (_stopping)
                    {
                        return;
                    }

                    var now = Stopwatch.GetTimestamp();
                    var wakeAt = Math.Min(ReleaseExpiredHeld(_forward, now), ReleaseExpiredHeld(_reverse, now));
                    if (_queue.TryPeek(out _, out var key))
                    {
                        if (key.Due <= now)
                        {
                            item = _queue.Dequeue();
                            if (!item.IsDuplicate)
                            {
                                StateOf(item.Direction).Delivered++;
                            }

                            break;
                        }

                        wakeAt = Math.Min(wakeAt, key.Due);
                    }

                    if (wakeAt == long.MaxValue)
                    {
                        Monitor.Wait(_gate);
                    }
                    else
                    {
                        Monitor.Wait(_gate, (int)Math.Clamp(((wakeAt - now) * 1000 / Stopwatch.Frequency) + 1, 1, int.MaxValue));
                    }
                }
            }

            Send(item);
        }
    }

    private void Send(Pending item)
    {
        var socket = item.Direction == ImpairmentDirection.Forward ? _back : _front;
        try
        {
            socket.SendTo(item.Bytes, SocketFlags.None, item.Destination);
        }
        catch (Exception ex) when (_stopping && ex is SocketException or ObjectDisposedException)
        {
            // Shutting down: a datagram still queued is simply not sent.
        }
        catch (SocketException)
        {
            lock (_gate)
            {
                _internalDrops++;
                if (!item.IsDuplicate)
                {
                    StateOf(item.Direction).Delivered--;
                }
            }
        }
    }

    private sealed class DirectionState(ImpairmentDirection direction, ImpairmentProfile profile, Random random)
    {
        private volatile ImpairmentProfile _profile = profile;

        public ImpairmentDirection Direction { get; } = direction;

        public Random Random { get; } = random;

        public ImpairmentProfile Profile
        {
            get => _profile;
            set => _profile = value;
        }

        public int Seen { get; set; }

        public int Delivered { get; set; }

        public List<int> Dropped { get; } = [];

        public Held? Held { get; set; }
    }

    private sealed record Pending(ImpairmentDirection Direction, byte[] Bytes, SocketAddress Destination, bool IsDuplicate);

    private sealed record Held(Pending Item, long Due, bool Duplicate, long Deadline);
}
