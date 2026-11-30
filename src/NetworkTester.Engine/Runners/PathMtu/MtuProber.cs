using System.Net.Sockets;
using NetworkTester.Domain.Samples;
using NetworkTester.Domain.Specs;
using NetworkTester.Engine.Platform;
using NetworkTester.Engine.Timing;
using NetworkTester.Protocol.Probes;

namespace NetworkTester.Engine.Runners.PathMtu;

/// <summary>
/// Sends MTU probes for one search thread (both directions use it): one size up to N tries, each try spaced at least
/// <c>MtuProbeSpacing</c> after the previous send (G5, waited on the <see cref="IPreciseWaiter"/>, never a timer) and
/// waiting the per-try timeout for its ack. A local "message too large" ends the size at once and is recorded as
/// such, never as a lost try (G1). Every try becomes one <see cref="MtuProbeResult"/>. One pre-allocated buffer.
/// </summary>
internal sealed class MtuProber
{
    private readonly IMtuTransport _transport;
    private readonly MtuProbeWriter _writer;
    private readonly IPreciseWaiter _waiter;
    private readonly IMonotonicClock _clock;
    private readonly TestDirection _direction;
    private readonly long _spacingNs;
    private readonly byte[] _buffer;
    private uint _seq;
    private long _lastSendNs;
    private bool _sentAny;

    public MtuProber(IMtuTransport transport, MtuProbeWriter writer, IPreciseWaiter waiter, IMonotonicClock clock, TestDirection direction, uint firstSeq, TimeSpan spacing)
    {
        ArgumentNullException.ThrowIfNull(transport);
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(waiter);
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentOutOfRangeException.ThrowIfLessThan(spacing, TimeSpan.Zero);
        _transport = transport;
        _writer = writer;
        _waiter = waiter;
        _clock = clock;
        _direction = direction;
        _seq = firstSeq;
        _spacingNs = ToNs(spacing);
        _buffer = GC.AllocateUninitializedArray<byte>(ProbeLimits.MtuMaxIPv4);
    }

    /// <summary>The probes sent so far (every try counts).</summary>
    public int Sent { get; private set; }

    public static long ToNs(TimeSpan span) => span.Ticks * TimeSpan.NanosecondsPerTick;

    /// <summary>The largest acknowledged search size (the non-DF fragment probe excluded), 0 when none: for the log line.</summary>
    public static int LargestAcked(IEnumerable<MtuProbeResult> steps) =>
        steps.Where(s => s.Acked && !s.NoDf).Select(s => s.SizeBytes).DefaultIfEmpty(0).Max();

    /// <summary>
    /// The whole search of <paramref name="spec"/>: every try is added to <paramref name="steps"/> (and handed to
    /// <paramref name="onStep"/> once its size is decided, the step that proves ICMP marked <c>IcmpSeen</c>).
    /// </summary>
    public MtuSearch Search(PathMtuSpec spec, List<MtuProbeResult> steps, Action<MtuProbeResult>? onStep, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(spec);
        ArgumentNullException.ThrowIfNull(steps);
        var search = new MtuSearch(spec.FloorBytes, spec.CeilingBytes);
        var perTryNs = ToNs(spec.PerTryTimeout);
        while (search.NextSize is { } size)
        {
            var before = steps.Count;
            var icmpBefore = search.IcmpSeen;
            var outcome = Probe(size, ProbeFlags.None, spec.TriesPerSize, perTryNs, steps, ct);
            search.Report(size, outcome);
            if (search.IcmpSeen && !icmpBefore)
            {
                steps[^1] = steps[^1] with { IcmpSeen = true };
            }

            for (var i = before; i < steps.Count; i++)
            {
                onStep?.Invoke(steps[i]);
            }
        }

        return search;
    }

    /// <summary>
    /// One size, up to <paramref name="tries"/> tries: Acked on the first ack whose received size matches (G7), else
    /// TimedOut; LocalMessageSize as soon as this device refuses to send it. Throws <see cref="OperationCanceledException"/>
    /// on Stop (within 50 ms); the tries made so far are already in <paramref name="steps"/>.
    /// </summary>
    public MtuTryOutcome Probe(int size, ProbeFlags flags, int tries, long perTryNs, List<MtuProbeResult> steps, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(steps);
        ArgumentOutOfRangeException.ThrowIfLessThan(size, ProbeLimits.HeaderBytes);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(size, _buffer.Length);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(tries);
        var noDf = (flags & ProbeFlags.NoDf) != 0;
        for (var attempt = 1; attempt <= tries; attempt++)
        {
            ct.ThrowIfCancellationRequested();
            if (_sentAny)
            {
                _waiter.WaitUntil(_lastSendNs + _spacingNs, ct);
                ct.ThrowIfCancellationRequested();
            }

            var packet = _buffer.AsSpan(0, size);
            var seq = _seq++;
            var sendNs = _clock.NowNs();
            var probeMac = _writer.Write(packet, seq, flags, sendNs);
            _lastSendNs = sendNs;
            _sentAny = true;
            Sent++;
            var error = _transport.Send(packet);
            if (error == SocketError.MessageSize)
            {
                steps.Add(new MtuProbeResult(_direction, size, attempt, Acked: false, LocalMessageSize: true, IcmpSeen: false, noDf));
                return MtuTryOutcome.LocalMessageSize;
            }

            // Any other send error is a try that could not pass; it still waits its time-out, so a failing path stays paced.
            var acked = _transport.WaitAck(seq, probeMac, sendNs + perTryNs, out var received, ct) && error == SocketError.Success && received == size;
            ct.ThrowIfCancellationRequested();
            steps.Add(new MtuProbeResult(_direction, size, attempt, acked, LocalMessageSize: false, IcmpSeen: false, noDf));
            if (acked)
            {
                return MtuTryOutcome.Acked;
            }
        }

        return MtuTryOutcome.TimedOut;
    }
}
