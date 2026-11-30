using System.Net;
using System.Threading.Channels;
using NetworkTester.Domain;
using NetworkTester.Domain.Samples;
using NetworkTester.Domain.Specs;
using NetworkTester.Engine.Sessions;
using NetworkTester.Engine.Timing;
using NetworkTester.Protocol.Messages;
using NetworkTester.Protocol.Probes;

namespace NetworkTester.Engine.Runners.PathMtu;

/// <summary>
/// One MTU session on the responder: the P-12.2 rate bucket (<c>MtuProbeRatePps</c> × 1.2, 1 s deep, §8 Q3), the sizes
/// that arrived (forward), the endpoint learned from the initiator's first probe (reverse, G6), the reverse search's ack
/// hand-over and at most one <c>Progress.mtu</c> per second. Written by the data port's receive thread (one short lock
/// per probe) and the reverse search thread; created by the first probe or by <c>ServeAsync</c>, whichever comes first.
/// The session ends on its own: forward once the initiator has been quiet for longer than its search can still last
/// (<see cref="MtuSearchMirror"/>: oversized probes a tunnel blackholes never arrive, so silence alone proves nothing),
/// reverse when the search ends; both at the latest at Start + granted duration + 1 s.
/// </summary>
internal sealed class MtuResponderState
{
    private const long NanosecondsPerSecond = 1_000_000_000;
    private const double RateHeadroom = 1.2;
    private const int ProgressCapacity = 4;
    private const int InitialSteps = 64;
    private static readonly long s_extraNs = NanosecondsPerSecond;

    private readonly Lock _lock = new();
    private readonly ArmedSession _session;
    private readonly PathMtuSpec _spec;
    private readonly TokenBucket _rate;
    private readonly MtuSearchMirror _mirror;
    private readonly long _grantedNs;
    private readonly List<MtuProbeResult> _received = new(InitialSteps);
    private readonly TaskCompletionSource<SocketAddress> _announced = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly Channel<MtuProgress> _progress = Channel.CreateBounded<MtuProgress>(new BoundedChannelOptions(ProgressCapacity)
    {
        FullMode = BoundedChannelFullMode.DropOldest,
        SingleReader = true,
        SingleWriter = false,
    });

    private DataPortMtuTransport? _transport;
    private long _startNs = -1;
    private long _lastProbeNs = -1;
    private long _lastProgressNs = long.MinValue;
    private int _lastSize = -1;
    private int _tryOfSize;
    private int _pendingSize = -1;
    private bool _pendingAcked;
    private bool _ended;

    public MtuResponderState(ArmedSession session, PathMtuSpec spec, IMonotonicClock clock)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(spec);
        ArgumentNullException.ThrowIfNull(clock);
        _session = session;
        _spec = spec;
        var ratePps = (long)Math.Ceiling(NetworkTesterDefaults.MtuProbeRatePps * RateHeadroom);
        _rate = new TokenBucket(clock, ratePps, ratePps);
        _mirror = new MtuSearchMirror(spec, fragmentCheck: spec.AddressFamily == IpVersion.IPv4);
        _grantedNs = MtuProber.ToNs(GrantedDuration.Of(spec));
    }

    public SessionToken Token => _session.Token;

    public ArmedSession Session => _session;

    public PathMtuSpec Spec => _spec;

    public bool IsReverse => _spec.Direction == TestDirection.ResponderToInitiator;

    public ChannelReader<MtuProgress> Progress => _progress.Reader;

    /// <summary>Completes with the initiator's endpoint at its first valid probe (reverse: where the search goes).</summary>
    public Task<SocketAddress> Announced => _announced.Task;

    /// <summary>
    /// One <c>Mtu</c> probe from the initiator: the rate check, then the record (forward) and, on the first one, the
    /// endpoint (copied once per session). False = over the rate: drop it, unanswered (the caller counts it).
    /// </summary>
    public bool TryAdmitProbe(int sizeBytes, ProbeFlags flags, long receiveNs, SocketAddress from)
    {
        lock (_lock)
        {
            if (!_rate.TryTake(1))
            {
                return false;
            }

            _lastProbeNs = receiveNs;
            if (!_announced.Task.IsCompleted)
            {
                var copy = new SocketAddress(from.Family, from.Size);
                from.Buffer.Span[..from.Size].CopyTo(copy.Buffer.Span);
                _announced.TrySetResult(copy);
            }

            if (!IsReverse)
            {
                _tryOfSize = sizeBytes == _lastSize ? _tryOfSize + 1 : 1;
                _lastSize = sizeBytes;
                var noDf = (flags & ProbeFlags.NoDf) != 0;
                _received.Add(new MtuProbeResult(TestDirection.InitiatorToResponder, sizeBytes, _tryOfSize, Acked: true, LocalMessageSize: false, IcmpSeen: false, noDf));
                _mirror.OnArrival(sizeBytes, noDf);
                Pend(sizeBytes, acked: true);
            }

            return true;
        }
    }

    /// <summary>An <c>MtuAck</c> of the reverse search (its echo MAC already verified); false = over the rate.</summary>
    public bool TryAdmitAck(uint seq, ulong ackedProbeMac, uint receivedPayloadBytes)
    {
        lock (_lock)
        {
            if (!_rate.TryTake(1))
            {
                return false;
            }

            _transport?.OnAck(seq, ackedProbeMac, receivedPayloadBytes);
            return true;
        }
    }

    /// <summary>The reverse search's transport receives acks from now until <see cref="Detach"/>.</summary>
    public void Attach(DataPortMtuTransport transport)
    {
        lock (_lock)
        {
            _transport = transport;
        }
    }

    public void Detach()
    {
        lock (_lock)
        {
            _transport = null;
        }
    }

    /// <summary>A size of the reverse search was decided: the next <c>Progress.mtu</c> may report it.</summary>
    public void OnSearchStep(MtuProbeResult step)
    {
        lock (_lock)
        {
            Pend(step.SizeBytes, step.Acked);
        }
    }

    /// <summary><c>Start</c> was served.</summary>
    public void Start(long nowNs)
    {
        lock (_lock)
        {
            _startNs = nowNs;
        }
    }

    /// <summary>From the data port's thread (≥ every 50 ms): at most one progress a second; the quiet / budget end.</summary>
    public void Tick(long nowNs)
    {
        MtuProgress? due = null;
        bool end;
        lock (_lock)
        {
            if (_startNs < 0 || _ended)
            {
                return;
            }

            if (_pendingSize >= 0 && (_lastProgressNs == long.MinValue || nowNs - _lastProgressNs >= NanosecondsPerSecond))
            {
                var second = (int)Math.Max(0, (nowNs - _startNs) / NanosecondsPerSecond);
                due = new MtuProgress(second, new ProgressMtuDto(_spec.Direction, _pendingSize, _pendingAcked));
                _lastProgressNs = nowNs;
                _pendingSize = -1;
            }

            var overBudget = nowNs - _startNs > _grantedNs + s_extraNs;
            var quiet = !IsReverse && _lastProbeNs >= 0 && nowNs - _lastProbeNs > _mirror.QuietWindowNs;
            end = overBudget || quiet;
        }

        if (due is not null)
        {
            _progress.Writer.TryWrite(due);
        }

        if (end)
        {
            Complete();
        }
    }

    /// <summary>No more progress (the search ended, the session went quiet or over its budget).</summary>
    public void Complete() => _progress.Writer.TryComplete();

    /// <summary>ServeAsync is over; the state stays until its session is disarmed.</summary>
    public void End()
    {
        lock (_lock)
        {
            _ended = true;
        }

        Complete();
    }

    /// <summary>The forward probes that arrived, in arrival order (each one acknowledged by this side).</summary>
    public MtuProbeResult[] ReceivedSteps()
    {
        lock (_lock)
        {
            return [.. _received];
        }
    }

    private void Pend(int sizeBytes, bool acked)
    {
        _pendingSize = sizeBytes;
        _pendingAcked = acked;
    }

    /// <summary>One <c>Progress.mtu</c>, with the second since Start.</summary>
    internal sealed record MtuProgress(int Second, ProgressMtuDto Mtu);
}
