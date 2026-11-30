using System.Collections.Concurrent;
using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NetworkTester.Domain;
using NetworkTester.Domain.Devices;
using NetworkTester.Domain.Formatting;
using NetworkTester.Domain.HostMetrics;
using NetworkTester.Domain.Limits;
using NetworkTester.Domain.Profiles;
using NetworkTester.Domain.Runs;
using NetworkTester.Domain.Specs;
using NetworkTester.Engine.Clock;
using NetworkTester.Engine.Control;
using NetworkTester.Engine.Hosting;
using NetworkTester.Engine.HostMetrics;
using NetworkTester.Engine.Monitoring;
using NetworkTester.Engine.Persistence;
using NetworkTester.Engine.Runs;
using NetworkTester.Engine.Timing;
using NetworkTester.Protocol;
using NetworkTester.Protocol.Framing;
using NetworkTester.Protocol.Messages;
using NetworkTester.Protocol.Probes;
using NetworkTester.Protocol.Serialization;

namespace NetworkTester.Engine.Sessions;

/// <summary>
/// The Responder (P-9, P-12): admits each <c>TestRequest</c> through <see cref="LimitPolicy.Grant"/> (the ONE clamp),
/// the heavy lease, the light-session cap and the one-Latency-run-per-pair rule; arms the session BEFORE
/// <c>TestAccept</c>; on <c>Start</c> serves every session armed since the previous <c>Start</c> (G4) with its keyed
/// <see cref="ITestResponder"/> under a dead-man (granted + 5 s); sends each <c>Result</c>; and keeps its copy of the
/// run with the initiator's outcome (<c>ResultAck</c>) or its own when none comes. From a run's first <c>TestRequest</c>
/// to its <c>ResultAck</c>, <c>Stop</c>, dead-man or the connection's end it samples this host once a second and sends
/// each sample to the initiator as <c>Progress{second, host}</c> (PRP 13); the copy keeps its own series only (§8 Q2).
/// PRP 14: a <c>profile: monitoring</c> echo segment arrives on the PEER LINK instead (and only there): this device's own
/// monitoring tick and metered tick apply first (<see cref="MonitoringGrantRule"/>), it counts against its own cap (two per
/// peer: the running segment and the next one) instead of the 8 light sessions, and it writes no run row, no host
/// samples and no Activity row; the link is never closed by it.
/// PRP 20: a <c>reachability</c> connection from a paired peer ("Check reachability") may arm one TCP connect and one
/// UDP echo session only; like monitoring, those write no run copy, no host samples and no Activity row.
/// A peer can never change this device's settings or limits (P-9.6).
/// </summary>
public sealed partial class ResponderSessionHost
{
    private const string LatencyRunDetail = "latencyRun";
    private const string LightSessionsDetail = "light sessions";
    private const string MonitoringSessionsDetail = "monitoring sessions";

    private readonly SessionTable _sessions;
    private readonly HeavyLease _lease;
    private readonly HeavyTestCounter _heavyTests;
    private readonly RunRegistry _registry;
    private readonly IDeviceStore _devices;
    private readonly IOptionsMonitor<EngineOptions> _options;
    private readonly IServiceProvider _services;
    private readonly ResponderRunRecorder _recorder;
    private readonly IMonotonicClock _clock;
    private readonly LocalHelloFactory _hello;
    private readonly HostMetricsSampler _hostSampler;
    private readonly TestTrafficMeter _traffic;
    private readonly IClockCheckService _clockCheck;
    private readonly TimeProvider _time;
    private readonly ILogger<ResponderSessionHost> _logger;
    private readonly ConcurrentDictionary<ControlConnection, ConnectionState> _connections = new();
    private readonly ConcurrentDictionary<RunId, byte> _heavyRuns = new();
    private readonly Lock _admission = new();

    internal ResponderSessionHost(
        SessionTable sessions,
        HeavyLease lease,
        HeavyTestCounter heavyTests,
        RunRegistry registry,
        IDeviceStore devices,
        IOptionsMonitor<EngineOptions> options,
        IServiceProvider services,
        ResponderRunRecorder recorder,
        IMonotonicClock clock,
        LocalHelloFactory hello,
        HostMetricsSampler hostSampler,
        TestTrafficMeter traffic,
        IClockCheckService clockCheck,
        TimeProvider time,
        ILogger<ResponderSessionHost> logger)
    {
        _sessions = sessions;
        _lease = lease;
        _heavyTests = heavyTests;
        _registry = registry;
        _devices = devices;
        _options = options;
        _services = services;
        _recorder = recorder;
        _clock = clock;
        _hello = hello;
        _hostSampler = hostSampler;
        _traffic = traffic;
        _clockCheck = clockCheck;
        _time = time;
        _logger = logger;
    }

    /// <summary>A served session started (PRP 14: pause monitoring, under load on this pair). Engine thread.</summary>
    public event EventHandler<ResponderSessionEventArgs>? SessionStarted;

    public event EventHandler<ResponderSessionEventArgs>? SessionEnded;

    /// <summary>Set while this device serves a heavy test: it must not start one as initiator (P-9.2).</summary>
    public BusyInfo? ServingHeavy => _lease.HeldBy is { } run && _heavyRuns.ContainsKey(run) ? _lease.Holder : null;

    /// <summary>The <c>test</c> purpose: owns the connection until the initiator closes it, says Bye or this side stops.</summary>
    internal async Task ServeConnectionAsync(ControlConnection connection, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(connection);
        var state = _connections.GetOrAdd(connection, c => new ConnectionState(c));
        try
        {
            while (await connection.ReceiveAsync(ct).ConfigureAwait(false) is { } envelope)
            {
                if (!await DispatchAsync(state, envelope, ct).ConfigureAwait(false))
                {
                    break;
                }
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            LogConnectionStopped(_logger, connection.RemoteEndPoint);
        }
        finally
        {
            _connections.TryRemove(connection, out _);
            await EndConnectionAsync(state).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// One <c>TestRequest</c>: <c>TestAccept</c> or <c>TestReject</c> on <paramref name="connection"/>. False = the body
    /// was bad: <c>Error{BadMessage}</c> was sent and the connection must close (P-3). Reused on peer links by PRP 14.
    /// </summary>
    internal async Task<bool> HandleRequestAsync(ControlConnection connection, Envelope request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(request);
        var state = _connections.GetOrAdd(connection, c => new ConnectionState(c));
        if (request.RunId is not { } runId || connection.RemoteDeviceId is not { } peer)
        {
            await connection.SendErrorAsync(ErrorCodes.BadMessage, "runId", null, ct).ConfigureAwait(false);
            return false;
        }

        var local = await _hello.LocalAsync(ct).ConfigureAwait(false);

        // G13: an unknown $kind fails deserialisation, so it is refused politely before the body is read.
        if (!MessageSerializer.TryReadSpecKind(request, out var kindText) || !SpecKinds.IsKnown(kindText))
        {
            await RejectAsync(connection, runId, TestRejectReason.UnknownKind, $"{local.Name} does not know {kindText ?? "this kind of"} tests.", null, ct).ConfigureAwait(false);
            return true;
        }

        TestRequestBody body;
        try
        {
            body = MessageSerializer.Unwrap<TestRequestBody>(request);
        }
        catch (Exception ex) when (ex is JsonException or InvalidDataException)
        {
            await connection.SendErrorAsync(ErrorCodes.BadMessage, ex is InvalidDataException ? ex.Message : null, null, ct).ConfigureAwait(false);
            return false;
        }

        var onPeerLink = connection.Purpose == ControlPurposes.PeerLink;
        if (onPeerLink != (body.Profile == ProfileKind.Monitoring))
        {
            var where = onPeerLink ? "Only monitoring runs on the peer link." : "Monitoring runs on the peer link only.";
            await RejectAsync(connection, runId, TestRejectReason.NotAllowed, where, null, ct).ConfigureAwait(false);
            return true;
        }

        if (IsReachabilityCheck(connection) && body.Spec.Kind is not (TestKind.TcpConnect or TestKind.UdpEcho))
        {
            await RejectAsync(connection, runId, TestRejectReason.NotAllowed, "Only connect and echo checks run on a reachability connection.", null, ct).ConfigureAwait(false);
            return true;
        }

        var peerRow = await _devices.FindPeerAsync(peer, ct).ConfigureAwait(false);
        var peerName = peerRow?.Name ?? connection.RemoteHello?.DeviceName ?? peer.ToString();
        var link = await _devices.GetLinkSettingsAsync(peer, ct).ConfigureAwait(false);
        var kind = body.Spec.Kind;
        if (_services.GetKeyedService<ITestResponder>(kind) is not { } responder)
        {
            await RejectAsync(connection, runId, TestRejectReason.Disabled, $"{local.Name} has no responder for {kindText} tests.", null, ct).ConfigureAwait(false);
            return true;
        }

        var heavy = LimitPolicy.IsHeavy(body.Spec, link);
        var asked = new AdmissionRequest(runId, peer, peerName, local.Name, body, link, heavy);
        if (body.Preflight)
        {
            var check = Decide(asked);
            if (check.Reject is { } refused)
            {
                await RejectAsync(connection, runId, refused, check.Detail!, check.Busy, ct).ConfigureAwait(false);
                return true;
            }

            var dry = new TestAcceptBody([], [], check.Granted!, check.Reasons, ExpiresAfterMs(check.Granted!), heavy);
            await connection.SendAsync(MessageTypes.TestAccept, dry, runId, ct).ConfigureAwait(false);
            return true;
        }

        var token = SessionToken.NewRandom();
        var key = RandomNumberGenerator.GetBytes(ProbeMac.KeyLength);
        try
        {
            // The caps, the lease and the one-Latency-run rule are checked and taken in one step: two TestRequests on
            // two connections can never both pass a cap with one slot left.
            Admission admitted;
            lock (_admission)
            {
                admitted = Admit(state, asked, responder, connection.RemoteEndPoint.Address, token, key);
            }

            if (admitted.Reject is { } refused)
            {
                await RejectAsync(connection, runId, refused, admitted.Detail!, admitted.Busy, ct).ConfigureAwait(false);
                return true;
            }

            var granted = admitted.Granted!;
            var recorded = IsRecorded(connection, body.Profile);
            if (recorded)
            {
                await _recorder.AddTestAsync(runId, body, granted, peer, peerName, local.Name, connection.ProtocolVersion, ct).ConfigureAwait(false);
            }

            // P-4.1 / P-12.1: armed (inside Admit) before TestAccept is sent.
            // PRP 09: the data port rides in TestAccept (the peer's data port is not stored at pairing).
            var accept = new TestAcceptBody(token.ToArray(), key, granted, admitted.Reasons, ExpiresAfterMs(granted), heavy, _options.CurrentValue.DataPort);
            await connection.SendAsync(MessageTypes.TestAccept, accept, runId, ct).ConfigureAwait(false);
            LogArmed(_logger, runId, kind, heavy);
            if (recorded && state.Runs.TryGetValue(runId, out var served))
            {
                StartHostSampling(state, served);
            }
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
        }

        return true;
    }

    private static bool IsReachabilityCheck(ControlConnection connection) => connection.Purpose == ControlPurposes.Reachability;

    private static bool IsRecorded(ControlConnection connection, ProfileKind profile) =>
        profile != ProfileKind.Monitoring && !IsReachabilityCheck(connection);

    private static long ExpiresAfterMs(TestSpec granted) =>
        (long)(GrantedDuration.Of(granted) + NetworkTesterDefaults.SessionExpiryExtra).TotalMilliseconds;

    /// <summary>
    /// The refusals that need no state change, then the ONE clamp (<see cref="LimitPolicy.Grant"/>, which writes every
    /// sentence and applies the per-hour cap). Under <see cref="_admission"/> for a real request; alone for a preflight.
    /// </summary>
    private Admission Decide(AdmissionRequest request)
    {
        var body = request.Body;
        if (body.Profile == ProfileKind.Latency && _registry.HasLatencyRun(request.Peer, otherThan: request.RunId))
        {
            return Admission.Refused(TestRejectReason.Busy, LatencyRunDetail, null);
        }

        var spec = body.Spec;
        string? monitoringReason = null;
        if (body.Profile == ProfileKind.Monitoring)
        {
            var rule = MonitoringGrantRule.Apply(spec, request.Link, request.LocalName);
            if (rule.Reject is { } ruled)
            {
                return Admission.Refused(ruled, rule.RejectDetail!, null);
            }

            if (!body.Preflight && _sessions.MonitoringSessionCount(request.Peer) >= NetworkTesterDefaults.MaxMonitoringSessionsPerPeer)
            {
                return Admission.Refused(TestRejectReason.Busy, MonitoringSessionsDetail, null);
            }

            spec = rule.Spec!;
            monitoringReason = rule.Reason;
        }
        else if (!request.Heavy && !body.Preflight && _sessions.LightSessionCount >= NetworkTesterDefaults.MaxLightLatencySessions)
        {
            return Admission.Refused(TestRejectReason.Busy, LightSessionsDetail, null);
        }

        var holder = _lease.Holder;
        var leaseFree = !request.Heavy || holder is null || _lease.HeldBy == request.RunId;
        var decision = LimitPolicy.Grant(spec, _options.CurrentValue.Limits, request.Link, GrantContextOf(request, leaseFree));
        if (decision.Reject is { } refused)
        {
            return Admission.Refused(refused, decision.Reasons[0], refused == TestRejectReason.Busy ? holder : null);
        }

        IReadOnlyList<string> reasons = monitoringReason is null ? decision.Reasons : [monitoringReason, .. decision.Reasons];
        return new Admission(decision.Granted, reasons, null, null, null);
    }

    private GrantContext GrantContextOf(AdmissionRequest request, bool leaseFree) =>
        new(request.LocalName, request.PeerName, leaseFree, _heavyTests.CountInLastHour(except: request.RunId));

    /// <summary>
    /// One real TestRequest, all synchronous, under <see cref="_admission"/>: drops what an abandoned phase left
    /// pending, decides, takes the lease, registers the run and arms the session.
    /// </summary>
    private Admission Admit(ConnectionState state, AdmissionRequest request, ITestResponder responder, IPAddress source, SessionToken token, byte[] key)
    {
        DropAbandonedPending(state, request.Body.Phase);
        var decision = Decide(request);
        if (decision.Reject is not null)
        {
            return decision;
        }

        var (runId, body) = (request.RunId, request.Body);
        var granted = decision.Granted!;
        var duration = GrantedDuration.Of(granted);
        var known = state.Runs.ContainsKey(runId);

        // PRP 14: a monitoring segment is not a run: it never holds the registry (rebinds, the Latency rule) either;
        // nor does a reachability check (PRP 20).
        var recorded = IsRecorded(state.Connection, body.Profile);
        if (!known && recorded && !_registry.TryAdd(runId, request.Peer, body.Profile, isInitiator: false) && body.Profile == ProfileKind.Latency)
        {
            return Admission.Refused(TestRejectReason.Busy, LatencyRunDetail, null);
        }

        if (request.Heavy && !_lease.TryAcquire(runId, new BusyInfo(body.RequestedBy.UserName, request.PeerName, default), duration))
        {
            if (!known)
            {
                _registry.Remove(runId);
            }

            // Lost to another run since Decide: the busy sentence is LimitPolicy.Grant's, as for every other refusal.
            var busy = LimitPolicy.Grant(body.Spec, _options.CurrentValue.Limits, request.Link, GrantContextOf(request, leaseFree: false));
            return Admission.Refused(TestRejectReason.Busy, busy.Reasons[0], _lease.Holder);
        }

        var run = state.Runs.GetOrAdd(runId, id => new ServedRun(id, request.Peer, request.PeerName, request.LocalName, body.Profile, recorded, _time.GetUtcNow()));
        if (request.Heavy)
        {
            _heavyTests.Record(runId);
            _heavyRuns.TryAdd(runId, 0);
        }

        var expiry = duration + NetworkTesterDefaults.SessionExpiryExtra;
        var armed = _sessions.Create(new ArmedSessionRequest(runId, request.Peer, request.PeerName, body.Profile, granted, source, request.Heavy, _time.GetUtcNow() + expiry), token, key);
        var entry = new ServedTest(run, armed, responder, duration, body.Phase);
        lock (state.Lock)
        {
            entry.ExpiryTimer = _time.CreateTimer(_ => OnExpired(state, entry), null, expiry, Timeout.InfiniteTimeSpan);
            state.Pending.Add(entry);
            state.All.Add(entry);
        }

        _sessions.Arm(armed);
        return decision;
    }

    /// <summary>
    /// A TestRequest for another phase means the initiator abandoned the phase whose sessions are still pending (a
    /// half-refused concurrent phase, or its own lease lost): they are disarmed, so the next Start begins only the
    /// sessions the initiator means to run (G4).
    /// </summary>
    private void DropAbandonedPending(ConnectionState state, PhaseKind phase)
    {
        List<ServedTest> abandoned;
        lock (state.Lock)
        {
            abandoned = [.. state.Pending.Where(e => e.Phase != phase)];
            state.Pending.RemoveAll(e => e.Phase != phase);
        }

        foreach (var entry in abandoned)
        {
            LogAbandoned(_logger, entry.Armed.RunId, entry.Armed.Kind);
            entry.Cancel.Cancel();
            Finish(entry);
        }
    }

    /// <summary>
    /// The app is closing (G7): <c>Stop{appClosing}</c> to every initiator, every copy saved "Stopped: app closed at
    /// &lt;this device&gt;" first, then the sessions end and the connections close.
    /// </summary>
    internal async Task StopAllAsync(CancellationToken ct)
    {
        var states = _connections.Values.ToList();
        await Task.WhenAll(states.Select(state => StopConnectionAsync(state, ct))).ConfigureAwait(false);
    }

    /// <summary>
    /// PRP 14: a monitoring frame on a peer link (<c>TestRequest</c>, <c>Start</c>, <c>Stop</c>): served like a test
    /// connection's, except that the link's end only ends its sessions. False = the body was bad (Error{BadMessage} was
    /// sent); the link stays up.
    /// </summary>
    internal async Task<bool> HandlePeerLinkFrameAsync(ControlConnection link, Envelope envelope, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(link);
        ArgumentNullException.ThrowIfNull(envelope);
        var created = false;
        var state = _connections.GetOrAdd(link, c =>
        {
            created = true;
            return new ConnectionState(c);
        });
        if (created)
        {
            _ = link.Completion.ContinueWith(
                _ => EndPeerLinkAsync(link),
                CancellationToken.None,
                TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default).Unwrap();
        }

        return envelope.Type switch
        {
            MessageTypes.TestRequest or MessageTypes.Start or MessageTypes.Stop => await DispatchAsync(state, envelope, ct).ConfigureAwait(false),
            _ => true,
        };
    }

    private async Task EndPeerLinkAsync(ControlConnection link)
    {
        if (_connections.TryRemove(link, out var state))
        {
            await EndConnectionAsync(state).ConfigureAwait(false);
        }
    }

    /// <summary>Revoke: every session of the peer ends at once (its connections are closed by the caller).</summary>
    internal void EndSessionsOf(DeviceId peer)
    {
        foreach (var armed in _sessions.DisarmAll(peer))
        {
            CancelEntry(armed.Token);
        }
    }

    private async Task StopConnectionAsync(ConnectionState state, CancellationToken ct)
    {
        foreach (var run in state.Runs.Values)
        {
            run.ClosingHere = true;
            try
            {
                await state.Connection.SendAsync(MessageTypes.Stop, new StopBody(StopReason.AppClosing, run.LocalName), run.Id, ct).ConfigureAwait(false);
            }
            catch (IOException)
            {
                LogStopNotSent(_logger, run.Id);
            }

            await StopHostSamplingAsync(run).ConfigureAwait(false);
            if (run.Recorded)
            {
                await _recorder.SaveOutcomeAsync(run.Id, RunOutcome.StoppedAppClosed(run.LocalName), ct).ConfigureAwait(false);
            }
        }

        CancelAll(state);

        // A peer link says Bye{appClosing} itself (PeerLinkManager); closing it here would beat the Bye.
        if (state.Connection.Purpose != ControlPurposes.PeerLink)
        {
            await state.Connection.CloseAsync(ct).ConfigureAwait(false);
        }
    }

    private async Task<bool> DispatchAsync(ConnectionState state, Envelope envelope, CancellationToken ct)
    {
        try
        {
            switch (envelope.Type)
            {
                case MessageTypes.TestRequest:
                    return await HandleRequestAsync(state.Connection, envelope, ct).ConfigureAwait(false);
                case MessageTypes.Start:
                    MessageSerializer.Unwrap<StartBody>(envelope);
                    StartPending(state);
                    return true;
                case MessageTypes.Stop:
                    await OnStopAsync(state, envelope.RunId, MessageSerializer.Unwrap<StopBody>(envelope), ct).ConfigureAwait(false);
                    return true;
                case MessageTypes.ResultAck:
                    await OnResultAckAsync(state, envelope.RunId, MessageSerializer.Unwrap<ResultAckBody>(envelope), ct).ConfigureAwait(false);
                    return true;
                case MessageTypes.Bye:
                    MessageSerializer.Unwrap<ByeBody>(envelope);
                    return false;
                default:
                    // Progress from the initiator, Error, and any frame this purpose does not use: nothing to do.
                    return true;
            }
        }
        catch (Exception ex) when (ex is JsonException or InvalidDataException)
        {
            await state.Connection.SendErrorAsync(ErrorCodes.BadMessage, ex is InvalidDataException ? ex.Message : null, null, ct).ConfigureAwait(false);
            return false;
        }
    }

    /// <summary>G4: <c>Start</c> begins EVERY session armed since the previous <c>Start</c>.</summary>
    private void StartPending(ConnectionState state)
    {
        // Under the connection's lock, like OnExpired: a session that expired before Start is never served.
        var now = _time.GetUtcNow();
        lock (state.Lock)
        {
            foreach (var entry in state.Pending.Where(e => !e.Cancel.IsCancellationRequested))
            {
                entry.Armed.ExtendTo(now + entry.Duration + NetworkTesterDefaults.SessionExpiryExtra);
                entry.ExpiryTimer?.Change(entry.Duration + NetworkTesterDefaults.SessionExpiryExtra, Timeout.InfiniteTimeSpan);
                entry.DeadManTimer = _time.CreateTimer(_ => OnDeadMan(entry), null, entry.Duration + NetworkTesterDefaults.DeadManExtra, Timeout.InfiniteTimeSpan);
                entry.Serve = Task.Run(() => ServeAsync(state, entry), CancellationToken.None);
            }

            state.Pending.Clear();
        }
    }

    private async Task ServeAsync(ConnectionState state, ServedTest entry)
    {
        var armed = entry.Armed;
        var args = new ResponderSessionEventArgs(armed.Peer, armed.RunId, armed.Profile, armed.Kind, armed.IsHeavy);
        SessionStarted?.Invoke(this, args);
        ResponderReport? report = null;
        var startUtc = _time.GetUtcNow();
        try
        {
            report = await entry.Responder.ServeAsync(armed.Granted, new ResponderSession(armed, _clock, _time, state.Connection), entry.Cancel.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (entry.Cancel.IsCancellationRequested)
        {
            LogServeCancelled(_logger, armed.RunId, armed.Kind);
        }
        catch (Exception ex)
        {
            // A responder fault ends this test only; the initiator sees no Result and records the phase as failed.
            var error = ex.GetType().Name;
            LogServeFailed(_logger, armed.RunId, armed.Kind, error, ex);
        }
        finally
        {
            Finish(entry);
            SessionEnded?.Invoke(this, args);
            if (armed.Profile == ProfileKind.Monitoring)
            {
                // Segments come every hour for as long as the link lives: their run state goes with each one.
                state.Runs.TryRemove(armed.RunId, out _);
            }
        }

        if (report is not null && armed.Granted is PathMtuSpec mtuSpec)
        {
            report = await KeepMtuAsync(armed.RunId, mtuSpec.Direction, report, startUtc).ConfigureAwait(false);
        }

        if (report is not null && !entry.Run.ClosingHere && entry.Run.Stop?.Reason != StopReason.AppClosing && !state.Connection.IsClosed)
        {
            // P-4.1 hostSummary: this host's latest second (the whole series went out in Progress).
            report = report with { HostSummary = entry.Run.LatestHost() ?? report.HostSummary };
            await SendResultAsync(state.Connection, armed.RunId, report).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// PRP 11: this device's copy of the run keeps what each Find MTU direction found here, and the raw tries of the
    /// reverse search (the one this side ran); only that search's result goes back in <c>Result.mtu</c> — the forward
    /// one is the initiator's own measurement.
    /// </summary>
    private async Task<ResponderReport> KeepMtuAsync(RunId runId, TestDirection direction, ResponderReport report, DateTimeOffset startUtc)
    {
        if (report.Mtu is not { } mtu)
        {
            return report;
        }

        await _recorder.AddMtuAsync(runId, direction, mtu, report.MtuSteps, startUtc, CancellationToken.None).ConfigureAwait(false);
        return direction == TestDirection.InitiatorToResponder ? report with { Mtu = null } : report;
    }

    private async Task SendResultAsync(ControlConnection connection, RunId runId, ResponderReport report)
    {
        try
        {
            foreach (var body in ResultMapper.ToBodies(report))
            {
                await connection.SendAsync(MessageTypes.Result, body, runId, CancellationToken.None).ConfigureAwait(false);
            }
        }
        catch (IOException)
        {
            LogResultNotSent(_logger, runId);
        }
    }

    private async Task OnStopAsync(ConnectionState state, RunId? runId, StopBody stop, CancellationToken ct)
    {
        var runs = state.Runs.Values.Where(r => runId is null || r.Id == runId).ToList();
        foreach (var run in runs)
        {
            run.Stop = stop;
            run.StopUtc = _time.GetUtcNow();
        }

        var serving = CancelAll(state, runId);
        foreach (var run in runs)
        {
            await StopHostSamplingAsync(run).ConfigureAwait(false);
        }

        if (stop.Reason == StopReason.AppClosing)
        {
            // No ResultAck will come (G7): the copy records the closing device with its partial, after the sessions end.
            await WaitWithinAsync(serving, NetworkTesterDefaults.StopWithin).ConfigureAwait(false);
            foreach (var run in runs.Where(r => r.Recorded))
            {
                await _recorder.SaveOutcomeAsync(run.Id, RunOutcome.StoppedAppClosed(stop.AtDevice), ct).ConfigureAwait(false);
            }
        }
    }

    private async Task OnResultAckAsync(ConnectionState state, RunId? runId, ResultAckBody ack, CancellationToken ct)
    {
        if (runId is not { } id || !state.Runs.TryGetValue(id, out var run))
        {
            await state.Connection.SendErrorAsync(ErrorCodes.RunUnknown, null, null, ct).ConfigureAwait(false);
            return;
        }

        // Converted before the run counts as acknowledged: a frame that cannot become an outcome leaves this side's own.
        var outcome = ResponderRunRecorder.FromDto(ack.Outcome);
        run.Acked = true;
        await StopHostSamplingAsync(run).ConfigureAwait(false);
        if (run.Recorded)
        {
            await _recorder.SaveOutcomeAsync(id, outcome, ct).ConfigureAwait(false);
        }
    }

    /// <summary>The connection is gone: every session ends, leases go, and a copy with no outcome yet gets this side's.</summary>
    private async Task EndConnectionAsync(ConnectionState state)
    {
        var serving = CancelAll(state);
        await WaitWithinAsync(serving, NetworkTesterDefaults.StopWithin).ConfigureAwait(false);
        List<ServedTest> all;
        lock (state.Lock)
        {
            all = [.. state.All];
        }

        foreach (var entry in all)
        {
            Finish(entry);
        }

        var now = _time.GetUtcNow();
        foreach (var run in state.Runs.Values)
        {
            await StopHostSamplingAsync(run).ConfigureAwait(false);
            _lease.Release(run.Id);
            _heavyRuns.TryRemove(run.Id, out _);
            _registry.Remove(run.Id);
            if (run.Acked || !run.Recorded)
            {
                continue;
            }

            var outcome = run.Stop switch
            {
                { Reason: StopReason.AppClosing } stop => RunOutcome.StoppedAppClosed(stop.AtDevice),
                { Reason: StopReason.User, By: { Length: > 0 } by } => RunOutcome.StoppedByUser(by, Max(TimeSpan.Zero, (run.StopUtc ?? now) - run.FirstRequestUtc)),
                _ => RunOutcome.Failed($"{run.PeerName} stopped answering at {DisplayText.TimeOfDay(now, _time.LocalTimeZone)}"),
            };
            await _recorder.SaveOutcomeAsync(run.Id, outcome, CancellationToken.None).ConfigureAwait(false);
        }
    }

    private List<Task> CancelAll(ConnectionState state, RunId? runId = null)
    {
        List<ServedTest> entries;
        lock (state.Lock)
        {
            entries = [.. state.All.Where(e => runId is null || e.Run.Id == runId)];
            state.Pending.RemoveAll(e => runId is null || e.Run.Id == runId);
        }

        foreach (var entry in entries)
        {
            entry.Cancel.Cancel();
            if (entry.Serve is null)
            {
                Finish(entry);
            }
        }

        return [.. entries.Select(e => e.Serve).OfType<Task>()];
    }

    private void CancelEntry(SessionToken token)
    {
        foreach (var state in _connections.Values)
        {
            List<ServedTest> matches;
            lock (state.Lock)
            {
                matches = [.. state.All.Where(e => e.Armed.Token.Equals(token))];
            }

            foreach (var entry in matches)
            {
                entry.Cancel.Cancel();
            }
        }
    }

    private void OnDeadMan(ServedTest entry)
    {
        if (entry.Cancel.IsCancellationRequested)
        {
            return;
        }

        LogDeadMan(_logger, entry.Armed.RunId, entry.Armed.Kind);
        entry.Cancel.Cancel();
        _ = StopHostSamplingAsync(entry.Run);
    }

    /// <summary>
    /// PRP 13: once a second from the run's first TestRequest, this host's sample goes to the initiator as
    /// <c>Progress{second, host}</c> (with the clock anchor every responder Progress carries) and into the copy's series.
    /// A run whose sampling was stopped (ResultAck, Stop, dead-man) starts again on its next TestRequest.
    /// </summary>
    private void StartHostSampling(ConnectionState state, ServedRun run)
    {
        lock (run.HostLock)
        {
            if (run.Sampling is not null || run.ClosingHere || run.Stop is not null || run.Acked)
            {
                return;
            }

            run.Sampling = _hostSampler.Start(run.Id, state.Connection.RemoteEndPoint.Address, _traffic, () => _clockCheck.Current, sample =>
            {
                int second;
                lock (run.HostLock)
                {
                    run.Host.Add(sample);
                    second = ++run.HostSecond;
                }

                _ = SendHostAsync(state.Connection, run.Id, second, sample);
            });
        }
    }

    private async Task SendHostAsync(ControlConnection connection, RunId runId, int second, HostMetricsSample sample)
    {
        try
        {
            var body = new ProgressBody(second, Host: ResultMapper.ToDto(sample), ClockAnchor: ClockAnchors.Now(_clock, _time));
            await connection.SendAsync(MessageTypes.Progress, body, runId, CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException or OperationCanceledException)
        {
            LogHostNotSent(_logger, runId);
        }
    }

    /// <summary>Stops the run's sampling (once) and hands its series to the copy, before the copy's outcome is saved.</summary>
    private async Task StopHostSamplingAsync(ServedRun run)
    {
        IAsyncDisposable? sampling;
        lock (run.HostLock)
        {
            sampling = run.Sampling;
            run.Sampling = null;
        }

        if (sampling is null)
        {
            return;
        }

        await sampling.DisposeAsync().ConfigureAwait(false);
        await _recorder.AddHostAsync(run.Id, run.HostSnapshot(), CancellationToken.None).ConfigureAwait(false);
    }

    /// <summary>Granted + 10 s (P-12.1): an armed session that never started, or outlived its dead-man, is disarmed.</summary>
    private void OnExpired(ConnectionState state, ServedTest entry)
    {
        bool finishNow;
        lock (state.Lock)
        {
            // Out of Pending first: a Start after this point can no longer serve it.
            state.Pending.Remove(entry);
            finishNow = entry.Serve is null || entry.Serve.IsCompleted;
        }

        entry.Cancel.Cancel();
        if (finishNow)
        {
            Finish(entry);
        }
    }

    private void Finish(ServedTest entry)
    {
        if (!entry.TryMarkFinished())
        {
            return;
        }

        _sessions.Disarm(entry.Armed.Token);
        entry.ExpiryTimer?.Dispose();
        entry.DeadManTimer?.Dispose();
        entry.Armed.Dispose();
    }

    private static async Task WaitWithinAsync(List<Task> tasks, TimeSpan limit)
    {
        if (tasks.Count == 0)
        {
            return;
        }

        var all = Task.WhenAll(tasks);
        await Task.WhenAny(all, Task.Delay(limit)).ConfigureAwait(false);
    }

    private static TimeSpan Max(TimeSpan a, TimeSpan b) => a > b ? a : b;

    private Task RejectAsync(ControlConnection connection, RunId runId, TestRejectReason reason, string detail, BusyInfo? busy, CancellationToken ct)
    {
        LogRejected(_logger, runId, reason);
        var body = new TestRejectBody(reason, detail, busy is null ? null : new BusyInfoDto(busy.UserName, busy.FromDevice, busy.UntilUtc));
        return connection.SendAsync(MessageTypes.TestReject, body, runId, ct).AsTask();
    }

    [LoggerMessage(EventId = 8030, Level = LogLevel.Information, Message = "Run {RunId}: armed a {Kind} session (heavy {Heavy})")]
    private static partial void LogArmed(ILogger logger, RunId runId, TestKind kind, bool heavy);

    [LoggerMessage(EventId = 8031, Level = LogLevel.Information, Message = "Run {RunId}: refused a test ({Reason})")]
    private static partial void LogRejected(ILogger logger, RunId runId, TestRejectReason reason);

    [LoggerMessage(EventId = 8032, Level = LogLevel.Warning, Message = "Run {RunId}: the {Kind} session reached its dead-man (granted + 5 s) and ended")]
    private static partial void LogDeadMan(ILogger logger, RunId runId, TestKind kind);

    [LoggerMessage(EventId = 8033, Level = LogLevel.Warning, Message = "Run {RunId}: the {Kind} responder failed: {Error}")]
    private static partial void LogServeFailed(ILogger logger, RunId runId, TestKind kind, string error, Exception exception);

    [LoggerMessage(EventId = 8034, Level = LogLevel.Debug, Message = "Run {RunId}: the {Kind} session was cancelled")]
    private static partial void LogServeCancelled(ILogger logger, RunId runId, TestKind kind);

    [LoggerMessage(EventId = 8035, Level = LogLevel.Debug, Message = "Run {RunId}: the connection closed before its Result was sent")]
    private static partial void LogResultNotSent(ILogger logger, RunId runId);

    [LoggerMessage(EventId = 8036, Level = LogLevel.Debug, Message = "Run {RunId}: the connection closed before Stop was sent")]
    private static partial void LogStopNotSent(ILogger logger, RunId runId);

    [LoggerMessage(EventId = 8037, Level = LogLevel.Debug, Message = "Test connection {Remote} stopped with the engine")]
    private static partial void LogConnectionStopped(ILogger logger, IPEndPoint remote);

    [LoggerMessage(EventId = 8038, Level = LogLevel.Information, Message = "Run {RunId}: the {Kind} session of an abandoned phase was disarmed before Start")]
    private static partial void LogAbandoned(ILogger logger, RunId runId, TestKind kind);

    [LoggerMessage(EventId = 8039, Level = LogLevel.Debug, Message = "Run {RunId}: the connection closed before a host sample was sent")]
    private static partial void LogHostNotSent(ILogger logger, RunId runId);

    private sealed class ConnectionState(ControlConnection connection)
    {
        public ControlConnection Connection { get; } = connection;

        public Lock Lock { get; } = new();

        public ConcurrentDictionary<RunId, ServedRun> Runs { get; } = new();

        /// <summary>Armed since the previous Start.</summary>
        public List<ServedTest> Pending { get; } = [];

        public List<ServedTest> All { get; } = [];
    }

    private sealed class ServedRun(RunId id, DeviceId peer, string peerName, string localName, ProfileKind profile, bool recorded, DateTimeOffset firstRequestUtc)
    {
        /// <summary>False for a monitoring segment and a reachability check: no run copy, no host samples, no Activity row.</summary>
        public bool Recorded { get; } = recorded;

        public RunId Id { get; } = id;

        public DeviceId Peer { get; } = peer;

        public string PeerName { get; } = peerName;

        public string LocalName { get; } = localName;

        public ProfileKind Profile { get; } = profile;

        public DateTimeOffset FirstRequestUtc { get; } = firstRequestUtc;

        public StopBody? Stop { get; set; }

        public DateTimeOffset? StopUtc { get; set; }

        public bool Acked { get; set; }

        public bool ClosingHere { get; set; }

        /// <summary>Guards <see cref="Sampling"/>, <see cref="Host"/> and <see cref="HostSecond"/> (PRP 13).</summary>
        public Lock HostLock { get; } = new();

        public IAsyncDisposable? Sampling { get; set; }

        public List<HostMetricsSample> Host { get; } = [];

        public int HostSecond { get; set; }

        public HostMetricsSample? LatestHost()
        {
            lock (HostLock)
            {
                return Host.Count == 0 ? null : Host[^1];
            }
        }

        public IReadOnlyList<HostMetricsSample> HostSnapshot()
        {
            lock (HostLock)
            {
                return [.. Host];
            }
        }
    }

    /// <summary>What one TestRequest asks for, as the admission steps read it.</summary>
    private sealed record AdmissionRequest(RunId RunId, DeviceId Peer, string PeerName, string LocalName, TestRequestBody Body, LinkSettings Link, bool Heavy);

    /// <summary>Granted with its reasons, or refused with the reason, the detail sentence and who holds the lease.</summary>
    private sealed record Admission(TestSpec? Granted, IReadOnlyList<string> Reasons, TestRejectReason? Reject, string? Detail, BusyInfo? Busy)
    {
        public static Admission Refused(TestRejectReason reason, string detail, BusyInfo? busy) => new(null, [], reason, detail, busy);
    }

    private sealed class ServedTest(ServedRun run, ArmedSession armed, ITestResponder responder, TimeSpan duration, PhaseKind phase)
    {
        private int _finished;

        public ServedRun Run { get; } = run;

        public ArmedSession Armed { get; } = armed;

        public ITestResponder Responder { get; } = responder;

        public TimeSpan Duration { get; } = duration;

        public PhaseKind Phase { get; } = phase;

        public CancellationTokenSource Cancel { get; } = new();

        public Task? Serve { get; set; }

        public ITimer? ExpiryTimer { get; set; }

        public ITimer? DeadManTimer { get; set; }

        /// <summary>True for the first caller only: disarming and disposing happen once.</summary>
        public bool TryMarkFinished() => Interlocked.Exchange(ref _finished, 1) == 0;
    }
}
