using System.Net;
using Microsoft.Extensions.Logging;
using NetworkTester.Domain.Runs;
using NetworkTester.Domain.Specs;
using NetworkTester.Engine.Runs;
using NetworkTester.Engine.Sessions;
using NetworkTester.Engine.Timing;
using NetworkTester.Protocol.Messages;
using NetworkTester.Protocol.Probes;

namespace NetworkTester.Engine.Runners.UdpEcho;

/// <summary>
/// The responder half of the UDP echo test (FEATURES 2.3.1, protocol.md P-8.4), keyed <see cref="TestKind.UdpEcho"/>.
/// It is the data port's Echo handler: on the receive thread each admitted probe is recorded, answered in place (same
/// size, <c>IsReply</c>, receive time t2 and turnaround t3 − t2 written immediately before the echo MAC) and sent back
/// to its verified source. <see cref="ServeAsync"/> sends one <c>Progress</c> a second and ends at Start + granted
/// duration + late threshold + 500 ms, on Stop or on the dead-man, returning the bitmap and receive times. While it
/// serves, it holds the measurement mode (keep-awake, throttling opt-out, low-latency GC) as the initiator does.
/// A monitoring segment (PRP 14) holds no measurement mode (keep-awake is for runs only) and sends no Progress: once a
/// minute it sends <c>Result{chunk: n, last: false}</c> with the seqs received since the last one (G3), and its final
/// report is the remainder only, without receive times.
/// </summary>
public sealed partial class UdpEchoResponder : ITestResponder, IUdpProbeHandler
{
    private readonly UdpDataPort _dataPort;
    private readonly IMonotonicClock _clock;
    private readonly SessionTable _sessions;
    private readonly MeasurementModeScope.Factory _measurementMode;
    private readonly ILogger<UdpEchoResponder> _logger;
    private readonly Lock _lock = new();
    private EchoResponderState[] _states = [];

    public UdpEchoResponder(
        UdpDataPort dataPort,
        IMonotonicClock clock,
        SessionTable sessions,
        MeasurementModeScope.Factory measurementMode,
        ILogger<UdpEchoResponder> logger)
    {
        ArgumentNullException.ThrowIfNull(dataPort);
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentNullException.ThrowIfNull(sessions);
        ArgumentNullException.ThrowIfNull(measurementMode);
        ArgumentNullException.ThrowIfNull(logger);
        _dataPort = dataPort;
        _clock = clock;
        _sessions = sessions;
        _measurementMode = measurementMode;
        _logger = logger;
        dataPort.RegisterHandler(this);
    }

    public TestKind Kind => TestKind.UdpEcho;

    ProbeType IUdpProbeHandler.Type => ProbeType.Echo;

    internal int StateCount => Volatile.Read(ref _states).Length;

    public async Task<ResponderReport> ServeAsync(TestSpec granted, IResponderSession session, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (granted is not UdpEchoSpec spec)
        {
            throw new ArgumentException("An echo responder serves UdpEcho specs only.", nameof(granted));
        }

        var armed = session.Armed;
        var state = StateFor(armed) ?? throw new InvalidOperationException("The session is not an echo session.");
        using var mode = state.IsMonitoring ? null : _measurementMode.Enter();
        state.Start(_clock.NowNs(), spec);
        var rebinds = armed.Counters.NatRebinds;
        try
        {
            if (state.IsMonitoring)
            {
                await foreach (var chunk in state.Chunks.ReadAllAsync(ct).ConfigureAwait(false))
                {
                    rebinds = LogRebinds(armed, rebinds);
                    await session.SendResultAsync(chunk, ct).ConfigureAwait(false);
                }
            }
            else
            {
                await foreach (var progress in state.Progress.ReadAllAsync(ct).ConfigureAwait(false))
                {
                    rebinds = LogRebinds(armed, rebinds);
                    await session.SendProgressAsync(new ProgressBody(progress.Second, progress.Counts), ct).ConfigureAwait(false);
                }
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // Stop, the dead-man or the connection ended it: the partial report still goes back (ITestResponder).
            LogStopped(_logger, armed.RunId);
        }
        finally
        {
            state.End();
        }

        LogRebinds(armed, rebinds);
        return state.IsMonitoring ? state.BuildMonitoringRemainder() : state.BuildReport();
    }

    void IUdpProbeHandler.OnProbe(Span<byte> datagram, in ProbeHeader header, ArmedSession session, SocketAddress from, long receiveNs)
    {
        if (StateFor(session) is not { } state)
        {
            return;
        }

        if (!state.TryAdmit(header.Seq, receiveNs))
        {
            session.Counters.CountRateLimited();
            return;
        }

        var turnaroundNs = _clock.NowNs() - receiveNs;
        ProbeCodec.WriteReply(datagram, ProbeCodec.NotAvailable, ProbeCodec.NotAvailable, turnaroundNs, receiveNs);
        session.Mac.WriteEchoMac(datagram);
        _dataPort.SendReply(datagram, from);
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

    /// <summary>The session's state, created on first use; null for a session that is not an echo session.</summary>
    private EchoResponderState? StateFor(ArmedSession session)
    {
        foreach (var existing in Volatile.Read(ref _states))
        {
            if (existing.Token.Equals(session.Token))
            {
                return existing;
            }
        }

        if (session.Granted is not UdpEchoSpec spec)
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

            var created = new EchoResponderState(session, spec, _clock);
            Volatile.Write(ref _states, [.. _states, created]);
            return created;
        }
    }

    /// <summary>
    /// Drops the state of every session no longer armed, served or not: the host disarms only after ServeAsync has
    /// returned or when it can no longer start, so nothing still reads a pruned state (a state made by probes whose
    /// Start never came would otherwise live for the whole process).
    /// </summary>
    private void Prune()
    {
        EchoResponderState[] gone;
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

    private long LogRebinds(ArmedSession armed, long seen)
    {
        var now = armed.Counters.NatRebinds;
        if (now != seen)
        {
            LogNatRebind(_logger, armed.RunId, now - seen);
        }

        return now;
    }

    [LoggerMessage(EventId = 9110, Level = LogLevel.Information, Message = "Run {RunId}: the initiator's UDP source port changed {Count} time(s) (NAT rebind); probes kept")]
    private static partial void LogNatRebind(ILogger logger, RunId runId, long count);

    [LoggerMessage(EventId = 9111, Level = LogLevel.Debug, Message = "Run {RunId}: the echo session was stopped; returning the partial report")]
    private static partial void LogStopped(ILogger logger, RunId runId);
}
