using System.Net;
using Microsoft.Extensions.Logging;
using NetworkTester.Domain;
using NetworkTester.Domain.Mtu;
using NetworkTester.Domain.Runs;
using NetworkTester.Domain.Samples;
using NetworkTester.Domain.Specs;
using NetworkTester.Engine.Platform;
using NetworkTester.Engine.Runners.UdpEcho;
using NetworkTester.Engine.Runs;
using NetworkTester.Engine.Sessions;
using NetworkTester.Engine.Timing;
using NetworkTester.Protocol.Messages;
using NetworkTester.Protocol.Probes;

namespace NetworkTester.Engine.Runners.PathMtu;

/// <summary>
/// The responder half of Find MTU (FEATURES 2.3.8, protocol.md P-8.5), keyed <see cref="TestKind.PathMtu"/>. It is the
/// data port's <c>Mtu</c> and <c>MtuAck</c> handler. Every admitted <c>Mtu</c> probe is acknowledged on the receive
/// thread with a 72-byte <c>MtuAck</c> carrying the received size (forward, and the reverse announce). Reverse: from the
/// endpoint learned by that announce (never anything else), a dedicated thread ("nt-mtu-rev") runs the same DF search
/// towards the initiator from the shared data port (DF is never toggled there, G3) and the acks come back through the
/// <c>MtuAck</c> handler. The report carries the analysed result (<c>Result.mtu</c>) and, reverse, the raw tries for this
/// device's own copy (<see cref="ResponderReport.MtuSteps"/>); the forward one also tells this device's own copy what arrived.
/// </summary>
public sealed partial class PathMtuResponder : ITestResponder, IUdpProbeHandler
{
    public const string ReverseThreadName = "nt-mtu-rev";
    private const long SpinWindowNs = 0;

    private readonly UdpDataPort _dataPort;
    private readonly IPreciseWaiterFactory _waiters;
    private readonly IMonotonicClock _clock;
    private readonly SessionTable _sessions;
    private readonly ILogger<PathMtuResponder> _logger;
    private readonly Lock _lock = new();
    private MtuResponderState[] _states = [];

    public PathMtuResponder(UdpDataPort dataPort, IPreciseWaiterFactory waiters, IMonotonicClock clock, SessionTable sessions, ILogger<PathMtuResponder> logger)
    {
        ArgumentNullException.ThrowIfNull(dataPort);
        ArgumentNullException.ThrowIfNull(waiters);
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentNullException.ThrowIfNull(sessions);
        ArgumentNullException.ThrowIfNull(logger);
        _dataPort = dataPort;
        _waiters = waiters;
        _clock = clock;
        _sessions = sessions;
        _logger = logger;
        dataPort.RegisterHandler(this);
        dataPort.RegisterHandler(new AckHandler(this));
    }

    public TestKind Kind => TestKind.PathMtu;

    ProbeType IUdpProbeHandler.Type => ProbeType.Mtu;

    internal int StateCount => Volatile.Read(ref _states).Length;

    public async Task<ResponderReport> ServeAsync(TestSpec granted, IResponderSession session, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (granted is not PathMtuSpec spec)
        {
            throw new ArgumentException("An MTU responder serves PathMtu specs only.", nameof(granted));
        }

        var armed = session.Armed;
        var state = StateFor(armed) ?? throw new InvalidOperationException("The session is not an MTU session.");
        state.Start(_clock.NowNs());
        using var search = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var reverse = state.IsReverse ? RunReverseAsync(state, search.Token) : null;
        try
        {
            await foreach (var progress in state.Progress.ReadAllAsync(ct).ConfigureAwait(false))
            {
                await session.SendProgressAsync(new ProgressBody(progress.Second, Mtu: progress.Mtu), ct).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // Stop, the dead-man or the connection ended it: the partial report still goes back (ITestResponder).
            LogStopped(_logger, armed.RunId);
        }
        finally
        {
            await search.CancelAsync().ConfigureAwait(false);
            state.End();
        }

        var family = spec.AddressFamily;
        if (reverse is null)
        {
            var arrived = state.ReceivedSteps();
            return Report(arrived.Length, MtuAnalyzer.Analyze(arrived, family, osReportedPmtuBytes: null));
        }

        var steps = await reverse.ConfigureAwait(false);
        var largest = MtuProber.LargestAcked(steps);
        LogReverseFinished(_logger, armed.RunId, steps.Count, largest);
        return Report(steps.Count, MtuAnalyzer.Analyze(steps, family, osReportedPmtuBytes: null)) with { MtuSteps = [.. steps] };
    }

    void IUdpProbeHandler.OnProbe(Span<byte> datagram, in ProbeHeader header, ArmedSession session, SocketAddress from, long receiveNs)
    {
        if ((header.Flags & ProbeFlags.IsReply) != 0 || StateFor(session) is not { } state)
        {
            return;
        }

        if (!state.TryAdmitProbe(datagram.Length, header.Flags, receiveNs, from))
        {
            session.Counters.CountRateLimited();
            return;
        }

        // In place: the header was read already; the ack is the first 72 bytes of the receive buffer (no allocation).
        MtuAckWriter.Write(datagram, header, datagram.Length, session.Mac);
        _dataPort.SendReply(datagram[..ProbeLimits.MtuAckBytes], from);
    }

    void IUdpProbeHandler.OnTick(long nowNs)
    {
        var states = Volatile.Read(ref _states);
        var prune = false;
        foreach (var state in states)
        {
            state.Tick(nowNs);
            prune |= !_sessions.TryGetArmed(state.Token, out _);
        }

        if (prune)
        {
            Prune();
        }
    }

    private static ResponderReport Report(long received, MtuSummary mtu) =>
        ResponderReport.Empty(TestKind.PathMtu) with { Received = received, Mtu = mtu };

    private void OnAck(in ProbeHeader header, ArmedSession session)
    {
        if ((header.Flags & ProbeFlags.IsReply) == 0 || StateFor(session) is not { IsReverse: true } state)
        {
            return;
        }

        // The data port verified the echo MAC and the learned port before dispatching (P-12.2, P-12.3).
        if (!state.TryAdmitAck(header.Seq, header.ProbeMac, header.MtuAckReceivedBytes))
        {
            session.Counters.CountRateLimited();
        }
    }

    /// <summary>
    /// Reverse: waits for the initiator's announce (its endpoint), then runs the search on its own thread; Stop, the
    /// dead-man or the session's budget cancels it, and the tries made so far are the result.
    /// </summary>
    private async Task<List<MtuProbeResult>> RunReverseAsync(MtuResponderState state, CancellationToken ct)
    {
        var steps = new List<MtuProbeResult>();
        SocketAddress endpoint;
        try
        {
            endpoint = await state.Announced.WaitAsync(ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            LogNoAnnounce(_logger, state.Session.RunId);
            return steps;
        }

        using var transport = new DataPortMtuTransport(_dataPort, endpoint, _clock);
        state.Attach(transport);
        try
        {
            await DedicatedThread.Run(ReverseThreadName, () => Search(state, transport, steps, ct)).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            LogReverseStopped(_logger, state.Session.RunId, steps.Count);
        }
        finally
        {
            state.Detach();
            state.Complete();
        }

        return steps;
    }

    private void Search(MtuResponderState state, DataPortMtuTransport transport, List<MtuProbeResult> steps, CancellationToken ct)
    {
        using var waiter = _waiters.Create(SpinWindowNs);
        var padding = Xoshiro256.CreateRandom();
        var armed = state.Session;
        var writer = new MtuProbeWriter(armed.Token, armed.StreamMac, padding);
        var prober = new MtuProber(transport, writer, waiter, _clock, TestDirection.ResponderToInitiator, (uint)padding.NextUInt64(), NetworkTesterDefaults.MtuProbeSpacing);
        prober.Search(state.Spec, steps, state.OnSearchStep, ct);
    }

    /// <summary>The session's state, created on first use; null for a session that is not an MTU session.</summary>
    private MtuResponderState? StateFor(ArmedSession session)
    {
        foreach (var existing in Volatile.Read(ref _states))
        {
            if (existing.Token.Equals(session.Token))
            {
                return existing;
            }
        }

        if (session.Granted is not PathMtuSpec spec)
        {
            return null;
        }

        lock (_lock)
        {
            foreach (var existing in _states)
            {
                if (existing.Token.Equals(session.Token))
                {
                    return existing;
                }
            }

            var created = new MtuResponderState(session, spec, _clock);
            Volatile.Write(ref _states, [.. _states, created]);
            return created;
        }
    }

    /// <summary>Drops the state of every session no longer armed (as the echo responder does).</summary>
    private void Prune()
    {
        MtuResponderState[] gone;
        lock (_lock)
        {
            gone = [.. _states.Where(s => !_sessions.TryGetArmed(s.Token, out _))];
            Volatile.Write(ref _states, [.. _states.Except(gone)]);
        }

        foreach (var state in gone)
        {
            state.End();
        }
    }

    [LoggerMessage(EventId = 9152, Level = LogLevel.Debug, Message = "Run {RunId}: the MTU session was stopped; returning the partial report")]
    private static partial void LogStopped(ILogger logger, RunId runId);

    [LoggerMessage(EventId = 9153, Level = LogLevel.Information, Message = "Run {RunId}: Find MTU reverse: {Steps} tries, largest acknowledged {Largest} B")]
    private static partial void LogReverseFinished(ILogger logger, RunId runId, int steps, int largest);

    [LoggerMessage(EventId = 9154, Level = LogLevel.Information, Message = "Run {RunId}: Find MTU reverse: the initiator never announced its endpoint; nothing was probed")]
    private static partial void LogNoAnnounce(ILogger logger, RunId runId);

    [LoggerMessage(EventId = 9155, Level = LogLevel.Debug, Message = "Run {RunId}: Find MTU reverse stopped after {Steps} tries")]
    private static partial void LogReverseStopped(ILogger logger, RunId runId, int steps);

    /// <summary>The data port's <c>MtuAck</c> handler: the reverse search's acks, back to their session's state.</summary>
    private sealed class AckHandler(PathMtuResponder owner) : IUdpProbeHandler
    {
        public ProbeType Type => ProbeType.MtuAck;

        public void OnProbe(Span<byte> datagram, in ProbeHeader header, ArmedSession session, SocketAddress from, long receiveNs) =>
            owner.OnAck(header, session);

        public void OnTick(long nowNs)
        {
            // The Mtu handler ticks every state; acks need no clock of their own.
        }
    }
}
