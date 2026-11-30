using System.Collections.Concurrent;
using System.Net.Sockets;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NetworkTester.Domain;
using NetworkTester.Domain.Devices;
using NetworkTester.Domain.Limits;
using NetworkTester.Domain.Profiles;
using NetworkTester.Domain.Runs;
using NetworkTester.Domain.Specs;
using NetworkTester.Engine.Clock;
using NetworkTester.Engine.Control;
using NetworkTester.Engine.Hosting;
using NetworkTester.Engine.HostMetrics;
using NetworkTester.Engine.Peers;
using NetworkTester.Engine.Persistence;
using NetworkTester.Engine.Sessions;
using NetworkTester.Engine.Timing;
using NetworkTester.Protocol;
using NetworkTester.Protocol.Framing;
using NetworkTester.Protocol.Messages;
using NetworkTester.Protocol.Serialization;

namespace NetworkTester.Engine.Runs;

/// <summary>
/// The initiator (FEATURES 2.4 How it works): plans the run with <see cref="ProfilePlanner"/>, refuses what P-9 forbids
/// here, records the run and hands back a live <see cref="IRunSession"/> at once while the phases run in the background
/// on ONE <c>test</c> connection under ONE run id. Preflight asks the responder for the grants without arming anything.
/// </summary>
public sealed partial class RunCoordinator : IRunCoordinator
{
    private readonly ConcurrentDictionary<RunId, RunSession> _active = new();

    internal RunCoordinator(
        IDeviceStore devices,
        IRunStore runs,
        IActivityLog activity,
        IControlDialer dialer,
        LocalHelloFactory hello,
        HeavyLease lease,
        ResponderSessionHost responder,
        RunRegistry registry,
        IPeerDirectory directory,
        IServiceProvider services,
        IOptionsMonitor<EngineOptions> options,
        IMonotonicClock clock,
        IClockCheckService clockCheck,
        HostMetricsSampler hostSampler,
        TestTrafficMeter traffic,
        InteractiveStateTracker interactive,
        TimeProvider time,
        ILogger<RunCoordinator> logger)
    {
        Devices = devices;
        Runs = runs;
        Activity = activity;
        Dialer = dialer;
        Hello = hello;
        Lease = lease;
        Responder = responder;
        Registry = registry;
        Directory = directory;
        Services = services;
        Options = options;
        Clock = clock;
        ClockCheck = clockCheck;
        HostSampler = hostSampler;
        Traffic = traffic;
        Interactive = interactive;
        Time = time;
        Logger = logger;
    }

    public event EventHandler<RunSessionEventArgs>? RunStarted;

    public event EventHandler<RunSessionEventArgs>? RunEnded;

    public IReadOnlyList<IRunSession> ActiveRuns => [.. _active.Values];

    internal IDeviceStore Devices { get; }

    internal IRunStore Runs { get; }

    internal IActivityLog Activity { get; }

    internal IControlDialer Dialer { get; }

    internal LocalHelloFactory Hello { get; }

    internal HeavyLease Lease { get; }

    internal ResponderSessionHost Responder { get; }

    internal RunRegistry Registry { get; }

    internal IPeerDirectory Directory { get; }

    internal IServiceProvider Services { get; }

    internal IOptionsMonitor<EngineOptions> Options { get; }

    internal IMonotonicClock Clock { get; }

    /// <summary>This device's clock status, its time steps and the peer cross-check (PRP 12).</summary>
    internal IClockCheckService ClockCheck { get; }

    /// <summary>This device's host samples during every run (PRP 13).</summary>
    internal HostMetricsSampler HostSampler { get; }

    internal TestTrafficMeter Traffic { get; }

    internal InteractiveStateTracker Interactive { get; }

    internal TimeProvider Time { get; }

    internal ILogger<RunCoordinator> Logger { get; }

    public Task<IRunSession> StartAsync(RunRequest request, CancellationToken ct) => StartCoreAsync(request, null, ct);

    /// <summary>
    /// Tests only (PRP 10 §8 Q5): the planner's plan with shorter phases than the validator allows, through the same
    /// admission as any run. Never a production flag: nothing outside the test project calls it.
    /// </summary>
    internal Task<IRunSession> StartPlannedAsync(RunRequest request, Func<RunPlan, RunPlan> adjustPlan, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(adjustPlan);
        return StartCoreAsync(request, adjustPlan, ct);
    }

    private async Task<IRunSession> StartCoreAsync(RunRequest request, Func<RunPlan, RunPlan>? adjustPlan, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        var (peer, local, link) = await ResolveAsync(request, ct).ConfigureAwait(false);
        var plan = ProfilePlanner.Plan(request, local.Name, peer.Name, link);
        plan = adjustPlan?.Invoke(plan) ?? plan;
        if (plan.IsHeavy && (Responder.ServingHeavy ?? Lease.Holder) is { } busy)
        {
            throw new InvalidOperationException(ServingHeavyText(busy));
        }

        var run = new Run
        {
            Id = RunId.New(),
            PeerId = peer.Id,
            Profile = request.Profile,
            Plan = plan,
            Granted = [],
            ProtocolVersion = ProtocolVersions.Max,
            StartedUtc = Time.GetUtcNow(),
            StartedBy = request.StartedBy,
            Outcome = RunOutcome.Running,
            Phases = PhaseProgress.FromPlan(plan),
            IsInitiator = true,
        };
        // One step for the check and the insert: two Starts at once cannot both pass "one Latency run per pair" (P-9.5).
        if (!Registry.TryAdd(run.Id, peer.Id, request.Profile, isInitiator: true))
        {
            throw new InvalidOperationException(request.Profile == ProfileKind.Latency ? RunActivityText.LatencyRunOnPair : "A run with this id is already active.");
        }

        try
        {
            await Runs.CreateAsync(run, ct).ConfigureAwait(false);
        }
        catch
        {
            Registry.Remove(run.Id);
            throw;
        }

        var session = new RunSession(this, run, peer, link, local);
        _active[run.Id] = session;
        LogRunStarted(Logger, run.Id, request.Profile, peer.Name);
        RunStarted?.Invoke(this, new RunSessionEventArgs(session, peer.Id, request.Profile, plan.IsHeavy));
        session.Begin();
        return session;
    }

    public async Task<RunPreflight> PreflightAsync(RunRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        var (peer, local, link) = await ResolveAsync(request, ct).ConfigureAwait(false);
        var plan = ProfilePlanner.Plan(request, local.Name, peer.Name, link);
        var localBusy = plan.IsHeavy ? Responder.ServingHeavy ?? Lease.Holder : null;
        var dial = await Dialer.DialAsync(DialRequestFor(peer, local), ct).ConfigureAwait(false);
        if (dial.Connection is not { } connection)
        {
            return new RunPreflight(plan, [], null, localBusy, dial.Failure, dial.FailureText, null, CanStart: false);
        }

        var grants = new List<PhaseGrant>();
        BusyInfo? peerBusy = null;
        var runId = RunId.New();
        await using (connection.ConfigureAwait(false))
        {
            foreach (var phase in plan.Phases)
            {
                foreach (var spec in phase.Specs)
                {
                    var body = new TestRequestBody(phase.Kind, spec, plan.Profile, new RequestedByDto(request.StartedBy.UserName, request.StartedBy.DeviceName), Preflight: true, Time.GetUtcNow());
                    await connection.SendAsync(MessageTypes.TestRequest, body, runId, ct).ConfigureAwait(false);
                    var reply = await NextReplyAsync(connection, ct).ConfigureAwait(false);
                    var grant = ToGrant(phase.Kind, spec, reply, peer.Name);
                    grants.Add(grant.Grant);
                    peerBusy ??= grant.Busy;
                }
            }

            await TrySendByeAsync(connection, ByeReason.Done).ConfigureAwait(false);
        }

        var missing = MissingCapabilityText(plan, connection.RemoteHelloAck?.Capabilities ?? [], peer.Name);
        var canStart = missing is null && localBusy is null && grants.All(g => g.Reject is null);
        return new RunPreflight(plan, grants, peerBusy, localBusy, null, null, missing, canStart);
    }

    /// <summary>The app is closing: every active run is saved "Stopped: app closed at &lt;this device&gt;" within the 700 ms cap (G7).</summary>
    internal Task StopAllAsync(CancellationToken ct) =>
        Task.WhenAll(_active.Values.Select(session => session.StopForAppCloseAsync(ct)));

    /// <summary>Revoke: every run with that peer ends at once (its connection is closed by the caller).</summary>
    internal void CancelRunsWith(DeviceId peer)
    {
        foreach (var session in _active.Values.Where(s => s.PeerId == peer))
        {
            session.CancelForRevoke();
        }
    }

    internal void OnEnded(RunSession session, Run run)
    {
        _active.TryRemove(run.Id, out _);
        LogRunEnded(Logger, run.Id, run.Outcome.DisplayText);
        RunEnded?.Invoke(this, new RunSessionEventArgs(session, run.PeerId, run.Profile, run.Plan.IsHeavy));
    }

    /// <summary>
    /// PRP 11 G4 / P-13: max(300 ms, 3 × the idle small-probe RTT p50 of this run's Latency phase), so a satellite or LTE
    /// RTT is never taken for loss; 1 s when the run measured no idle latency first.
    /// </summary>
    internal static TimeSpan MtuPerTryTimeout(double? idleP50Ms)
    {
        if (idleP50Ms is not { } p50 || !double.IsFinite(p50) || p50 < 0)
        {
            return NetworkTesterDefaults.MtuPerTryTimeoutWithoutLatency;
        }

        return PathMtuSpec.Default(TestDirection.InitiatorToResponder, IpVersion.IPv4, TimeSpan.FromMilliseconds(p50)).PerTryTimeout;
    }

    /// <summary>
    /// The planned Find MTU spec as it is asked for (PRP 11 step 7): the per-try timeout from the idle RTT, and the floor
    /// and ceiling of the family the run's connection actually uses (the planner cannot know it).
    /// </summary>
    internal static PathMtuSpec ForRun(PathMtuSpec planned, double? idleP50Ms, AddressFamily family)
    {
        ArgumentNullException.ThrowIfNull(planned);
        var version = family == AddressFamily.InterNetworkV6 ? IpVersion.IPv6 : IpVersion.IPv4;
        var shaped = planned.AddressFamily == version
            ? planned
            : PathMtuSpec.Default(planned.Direction, version, idleRtt: null) with { TriesPerSize = planned.TriesPerSize };
        return shaped with { PerTryTimeout = MtuPerTryTimeout(idleP50Ms) };
    }

    internal static DialRequest DialRequestFor(PeerDevice peer, LocalDevice local) => PeerDialRequest.For(peer, local, ControlPurposes.Test);

    /// <summary>"This device is serving a heavy test for r.singh (from Branch-03) until 09:40." (§8 Q4).</summary>
    internal string ServingHeavyText(BusyInfo busy) => RunActivityText.ServingHeavy(RunActivityText.ThisDevice, busy, Time.LocalTimeZone);

    /// <summary>The display text of a refusal: the busy line, the Latency-run line, or the responder's own sentence.</summary>
    internal string RejectText(TestRejectBody reject, string peerName) => reject switch
    {
        { Reason: TestRejectReason.Busy, Detail: "latencyRun" } => RunActivityText.LatencyRunOnPair,
        { Reason: TestRejectReason.Busy, Busy: { } busy } =>
            RunActivityText.ServingHeavy(peerName, new BusyInfo(busy.UserName, busy.FromDevice, busy.UntilUtc), Time.LocalTimeZone),
        _ => reject.Detail,
    };

    internal static async Task TrySendByeAsync(ControlConnection connection, ByeReason reason)
    {
        try
        {
            await connection.SendAsync(MessageTypes.Bye, new ByeBody(reason), null, CancellationToken.None).ConfigureAwait(false);
        }
        catch (IOException)
        {
            // The peer is already gone: there is nobody to say goodbye to.
        }
    }

    private static string? MissingCapabilityText(RunPlan plan, IReadOnlyList<string> capabilities, string peerName)
    {
        foreach (var kind in plan.Phases.SelectMany(p => p.Specs).Select(s => s.Kind).Distinct())
        {
            if (!capabilities.Contains(Capabilities.For(kind), StringComparer.Ordinal))
            {
                return RunActivityText.MissingCapability(peerName, kind);
            }
        }

        return null;
    }

    /// <summary>The next TestAccept / TestReject; Progress and other frames on a preflight connection are skipped.</summary>
    private static async Task<Envelope> NextReplyAsync(ControlConnection connection, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(RunSession.ReplyTimeout);
        while (await connection.ReceiveAsync(timeout.Token).ConfigureAwait(false) is { } envelope)
        {
            if (envelope.Type is MessageTypes.TestAccept or MessageTypes.TestReject or MessageTypes.Error)
            {
                return envelope;
            }
        }

        throw new IOException("The responder closed the connection.");
    }

    private (PhaseGrant Grant, BusyInfo? Busy) ToGrant(PhaseKind phase, TestSpec spec, Envelope reply, string peerName)
    {
        switch (reply.Type)
        {
            case MessageTypes.TestAccept:
                var accept = MessageSerializer.Unwrap<TestAcceptBody>(reply);
                return (new PhaseGrant(phase, spec, accept.Granted, accept.GrantReasons, null, null), null);
            case MessageTypes.TestReject:
                var reject = MessageSerializer.Unwrap<TestRejectBody>(reply);
                var busy = reject.Busy is { } b ? new BusyInfo(b.UserName, b.FromDevice, b.UntilUtc) : null;
                return (new PhaseGrant(phase, spec, null, [], reject.Reason, RejectText(reject, peerName)), busy);
            default:
                var error = MessageSerializer.Unwrap<ErrorBody>(reply);
                return (new PhaseGrant(phase, spec, null, [], TestRejectReason.Disabled, RunActivityText.RequestRefused(peerName, error.Code)), null);
        }
    }

    private async Task<(PeerDevice Peer, LocalDevice Local, LinkSettings Link)> ResolveAsync(RunRequest request, CancellationToken ct)
    {
        var peer = await Devices.FindPeerAsync(request.PeerId, ct).ConfigureAwait(false)
            ?? throw new InvalidOperationException("This device is not paired with that device.");
        if (peer.IsRevoked)
        {
            throw new InvalidOperationException($"{peer.Name} is revoked: pair again to test it.");
        }

        var status = Directory.Peers.FirstOrDefault(p => p.Peer.Id == peer.Id)?.Status;
        if (status?.Reachability == Reachability.NotRunning)
        {
            throw new InvalidOperationException(status.RunTestDisabledReason ?? $"Start is off: {RunTestValidator.AppClosedReason}.");
        }

        var local = await Hello.LocalAsync(ct).ConfigureAwait(false);
        var link = await Devices.GetLinkSettingsAsync(peer.Id, ct).ConfigureAwait(false);
        return (peer, local, link);
    }

    [LoggerMessage(EventId = 8040, Level = LogLevel.Information, Message = "Run {RunId}: {Profile} to {Peer} started")]
    private static partial void LogRunStarted(ILogger logger, RunId runId, ProfileKind profile, string peer);

    [LoggerMessage(EventId = 8041, Level = LogLevel.Information, Message = "Run {RunId} ended: {Outcome}")]
    private static partial void LogRunEnded(ILogger logger, RunId runId, string outcome);
}
