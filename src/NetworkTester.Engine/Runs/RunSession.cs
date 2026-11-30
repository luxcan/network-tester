using System.Collections.Concurrent;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NetworkTester.Domain;
using NetworkTester.Domain.Badges;
using NetworkTester.Domain.Clock;
using NetworkTester.Domain.Devices;
using NetworkTester.Domain.Findings;
using NetworkTester.Domain.Formatting;
using NetworkTester.Domain.HostMetrics;
using NetworkTester.Domain.Latency;
using NetworkTester.Domain.Limits;
using NetworkTester.Domain.Profiles;
using NetworkTester.Domain.Runs;
using NetworkTester.Domain.Samples;
using NetworkTester.Domain.Specs;
using NetworkTester.Domain.Throughput;
using NetworkTester.Domain.Verdicts;
using NetworkTester.Engine.Clock;
using NetworkTester.Engine.Control;
using NetworkTester.Engine.HostMetrics;
using NetworkTester.Engine.Runners.TcpThroughput;
using NetworkTester.Engine.Runners.UdpEcho;
using NetworkTester.Engine.SelfTest;
using NetworkTester.Engine.Sessions;
using NetworkTester.Protocol.Framing;
using NetworkTester.Protocol.Messages;
using NetworkTester.Protocol.Probes;
using NetworkTester.Protocol.Serialization;

namespace NetworkTester.Engine.Runs;

/// <summary>
/// One live run this device initiated: dials the <c>test</c> connection, runs every phase of the plan in order (the
/// specs of a concurrent phase together, under one <c>Start</c>), pumps the runners' samples into the live lists and
/// the hourly echo chunks, publishes a <see cref="RunSnapshot"/> at most once per second, and on the way out saves the
/// run (outcome first), its chunks, the <c>ResultAck</c> and the Activity row. Stop, the peer's app closing, this app
/// closing and a revoke all end it within 1 s with the partial result kept. A clock step during the run is stored with
/// it, raises the "Time step" badge and splits the M-8 fit; each echo phase gives the clock cross-check its evidence,
/// and the clock status of both ends is saved with the run (PRP 12). Both devices' host samples (PRP 13) come in once a
/// second, this device's from the sampler and the peer's in <c>Progress.host</c>; at the end they fill the host badge
/// inputs (busiest core ex-pacing, minimised / locked, the self-test floor) and <see cref="RunSummary.Host"/>.
/// </summary>
internal sealed partial class RunSession : IRunSession, IDisposable
{
    /// <summary>The peer sends one host sample a second; anything faster than one per half second is dropped.</summary>
    private const long PeerHostMinSpacingNs = 500_000_000;

    /// <summary>TestRequest → TestAccept (P-13). Safety budgets on the control path are real time, never the fake clock of a test.</summary>
    internal static readonly TimeSpan ReplyTimeout = TimeSpan.FromSeconds(5);

    private static readonly TimeSpan s_resultTimeout = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan s_appCloseCap = TimeSpan.FromMilliseconds(700);
    private static readonly TimeSpan s_publishInterval = TimeSpan.FromSeconds(1);

    private readonly RunCoordinator _owner;
    private readonly PeerDevice _peer;
    private readonly LinkSettings _link;
    private readonly LocalDevice _local;
    private readonly Lock _lock = new();
    private readonly CancellationTokenSource _cancel = new();
    private readonly TaskCompletionSource<Run> _completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly ConcurrentQueue<TaskCompletionSource<Envelope>> _replies = new();
    private readonly List<TestSession> _tests = [];
    private readonly List<SecondInterval> _seconds = [];
    private readonly List<ThroughputInterval> _throughput = [];
    private readonly List<HostMetricsSample> _localHost = [];
    private readonly List<HostMetricsSample> _peerHost = [];
    private readonly List<SampleChunk> _finalChunks = [];
    private readonly List<PhaseSpan> _spans = [];
    private readonly List<PhaseKind> _completed = [];
    private readonly List<(bool UnderLoad, LatencyRaw Raw)> _echoRaws = [];
    private readonly List<TimeStep> _timeSteps = [];
    private readonly LoadContext _load = new();
    private readonly ChannelProgress _progress = new();
    private readonly HourlyChunkWriter<EchoSample> _echoChunks;
    private readonly long _startTimestamp;
    private readonly long _startNs;
    private Run _run;
    private RunSnapshot _snapshot;
    private ControlConnection? _connection;
    private StopRequest? _stop;
    private StopBody? _peerStop;
    private bool _peerGone;
    private bool _finishing;
    private bool _disposed;
    private bool _dirty;
    private int _peerDataPort = NetworkTesterDefaults.DataPort;
    private bool _heavyRefused;
    private string? _noReplyText;
    private long _volumeBytes;
    private BadgeInputs _badgeInputs;
    private ITimer? _publishTimer;
    private ClockStatus _peerReportedClock = ClockStatus.Unknown;
    private IAsyncDisposable? _hostSampling;
    private HostMetricsSample? _latestPeerHost;
    private long _lastPeerHostNs = -PeerHostMinSpacingNs;

    public RunSession(RunCoordinator owner, Run run, PeerDevice peer, LinkSettings link, LocalDevice local)
    {
        _owner = owner;
        _run = run;
        _peer = peer;
        _link = link;
        _local = local;
        _startTimestamp = owner.Time.GetTimestamp();
        _startNs = owner.Clock.NowNs();
        _echoChunks = new HourlyChunkWriter<EchoSample>(run.Id, SampleChunkKind.Echo, run.StartedUtc, items => SampleChunkCodec.EncodeEcho([.. items]));
        _badgeInputs = new BadgeInputs
        {
            LocalName = local.Name,
            PeerName = peer.Name,
            LocalIsInitiator = true,
            Profile = run.Profile,
            Summary = RunSummary.Empty,
            MeasuringSpans = [],
            LinkSpeedMbps = link.LinkSpeedMbps,
        };
        _snapshot = Build(isLive: true);
    }

    public event EventHandler<RunUpdatedEventArgs>? Updated;

    public RunId Id => _run.Id;

    public DeviceId PeerId => _peer.Id;

    public RunSnapshot Current => Volatile.Read(ref _snapshot);

    public Task<Run> Completion => _completion.Task;

    private TimeSpan Elapsed => _owner.Time.GetElapsedTime(_startTimestamp);

    public void Begin()
    {
        _owner.ClockCheck.TimeStepped += OnTimeStepped;
        _publishTimer = _owner.Time.CreateTimer(_ => PublishIfDirty(), null, s_publishInterval, s_publishInterval);
        _ = Task.Run(ExecuteAsync, CancellationToken.None);
    }

    public async Task StopAsync(string stoppedBy, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(stoppedBy);
        if (!TrySetStop(new StopRequest(StopKind.User, stoppedBy, Elapsed)))
        {
            await WaitForEndAsync(ct).ConfigureAwait(false);
            return;
        }

        // Do not wait for the peer (G6): Stop goes out, the runners are cancelled, the sockets close on their tokens. The
        // write starts first, so the connection's close at the end of the run cannot overtake it.
        var stop = TrySendStopAsync(StopReason.User, stoppedBy);
        Cancel();
        await stop.ConfigureAwait(false);
        await WaitForEndAsync(ct).ConfigureAwait(false);
    }

    /// <summary>G7: the run is saved "Stopped: app closed at &lt;this device&gt;" within 700 ms, never left Running.</summary>
    internal async Task StopForAppCloseAsync(CancellationToken ct)
    {
        if (TrySetStop(new StopRequest(StopKind.AppClosingHere, null, Elapsed)))
        {
            var stop = TrySendStopAsync(StopReason.AppClosing, null);
            Cancel();
            await stop.ConfigureAwait(false);
        }

        var ended = await Task.WhenAny(Completion, Task.Delay(s_appCloseCap, ct)).ConfigureAwait(false) == Completion;
        if (!ended)
        {
            Run run;
            lock (_lock)
            {
                run = _run with { Outcome = RunOutcome.StoppedAppClosed(_local.Name), EndedUtc = _owner.Time.GetUtcNow() };
            }

            await SaveQuietlyAsync(run).ConfigureAwait(false);
        }
    }

    internal void CancelForRevoke()
    {
        if (TrySetStop(new StopRequest(StopKind.Revoked, null, Elapsed)))
        {
            Cancel();
        }
    }

    public void Dispose()
    {
        lock (_lock)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
        }

        _owner.ClockCheck.TimeStepped -= OnTimeStepped;
        _publishTimer?.Dispose();
        _cancel.Dispose();
    }

    /// <summary>Cancels the run; the callbacks run off this thread, and a finished (disposed) run ignores it.</summary>
    private void Cancel()
    {
        lock (_lock)
        {
            if (!_disposed)
            {
                _ = _cancel.CancelAsync();
            }
        }
    }

    private async Task WaitForEndAsync(CancellationToken ct)
    {
        await Task.WhenAny(Completion, Task.Delay(NetworkTesterDefaults.StopWithin + NetworkTesterDefaults.StopWithin, ct)).ConfigureAwait(false);
    }

    private bool TrySetStop(StopRequest stop)
    {
        lock (_lock)
        {
            if (_stop is not null || _completion.Task.IsCompleted)
            {
                return false;
            }

            _stop = stop;
            return true;
        }
    }

    private async Task TrySendStopAsync(StopReason reason, string? by)
    {
        if (Volatile.Read(ref _connection) is not { } connection)
        {
            return;
        }

        try
        {
            using var timeout = new CancellationTokenSource(NetworkTesterDefaults.StopWithin);
            await connection.SendAsync(MessageTypes.Stop, new StopBody(reason, _local.Name, by), Id, timeout.Token).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or OperationCanceledException)
        {
            LogStopNotSent(_owner.Logger, Id);
        }
    }

    private async Task ExecuteAsync()
    {
        string? failure = null;
        var pump = Task.Run(PumpSamplesAsync, CancellationToken.None);
        try
        {
            SetPhase(PhaseKind.Connecting, PhaseState.Current);
            var dial = await _owner.Dialer.DialAsync(RunCoordinator.DialRequestFor(_peer, _local), _cancel.Token).ConfigureAwait(false);
            if (dial.Connection is not { } connection)
            {
                failure = dial.FailureText ?? "Could not connect.";
                SetPhase(PhaseKind.Connecting, PhaseState.Failed);
            }
            else
            {
                Volatile.Write(ref _connection, connection);
                lock (_lock)
                {
                    _run = _run with { ProtocolVersion = connection.ProtocolVersion };
                    _peerReportedClock = ClockStatusMapper.FromDto(connection.RemoteHelloAck?.Clock, _peer.Name);
                }

                _ = Task.Run(() => ReadLoopAsync(connection), CancellationToken.None);
                _hostSampling = _owner.HostSampler.Start(Id, connection.RemoteEndPoint.Address, _owner.Traffic, () => _owner.ClockCheck.Current, OnLocalHostSample);
                SetPhase(PhaseKind.Connecting, PhaseState.Done);
                failure = await RunPhasesAsync(connection).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (_cancel.IsCancellationRequested)
        {
            LogRunCancelled(_owner.Logger, Id);
        }
        catch (Exception ex)
        {
            // A store or protocol fault ends this run as failed, never the engine.
            var error = ex.GetType().Name;
            LogRunFailed(_owner.Logger, Id, error, ex);
            failure = "Network Tester hit an internal error.";
        }

        // The sampler stops before the progress channel closes: no host second is reported into a completed channel.
        if (_hostSampling is { } sampling)
        {
            await sampling.DisposeAsync().ConfigureAwait(false);
        }

        _progress.Complete();
        await pump.ConfigureAwait(false);
        await FinishAsync(failure).ConfigureAwait(false);
    }

    /// <summary>Every phase but Connecting and Saving, in plan order; returns a failure text that fails the whole run, if any.</summary>
    private async Task<string?> RunPhasesAsync(ControlConnection connection)
    {
        var heavyPlan = _run.Plan.IsHeavy;
        if (heavyPlan && _local.Id < _peer.Id && !TakeLocalLease())
        {
            return _owner.ServingHeavyText(_owner.Lease.Holder ?? new BusyInfo("another user", _local.Name, _owner.Time.GetUtcNow()));
        }

        foreach (var phase in _run.Plan.Phases.Where(p => p.Kind is not (PhaseKind.Connecting or PhaseKind.Saving)))
        {
            if (_cancel.IsCancellationRequested || _peerGone || NoReplyText is not null)
            {
                break;
            }

            var heavyPhase = phase.Specs.Any(s => LimitPolicy.IsHeavy(s, _link));
            if (heavyPhase && _heavyRefused)
            {
                SetPhase(phase.Kind, PhaseState.NotRun);
                continue;
            }

            await RunPhaseAsync(connection, phase, heavyPhase).ConfigureAwait(false);
        }

        return NoReplyText;
    }

    private string? NoReplyText
    {
        get
        {
            lock (_lock)
            {
                return _noReplyText;
            }
        }
    }

    private async Task RunPhaseAsync(ControlConnection connection, PhasePlan phase, bool heavyPhase)
    {
        SetPhase(phase.Kind, PhaseState.Current);
        var startUtc = _owner.Time.GetUtcNow();
        var outcome = PhaseState.Done;
        string? rejectText = null;
        if (phase.Concurrent)
        {
            var accepted = new List<(TestSpec Spec, TestAcceptBody Accept)>();
            foreach (var spec in phase.Specs)
            {
                var reply = await RequestAsync(connection, phase.Kind, spec).ConfigureAwait(false);
                if (reply.Accept is null)
                {
                    rejectText = reply.RejectText;
                    break;
                }

                accepted.Add((spec, reply.Accept));
            }

            if (rejectText is null)
            {
                // Registered before Start: a Result can come back before the runner has even begun.
                var tests = accepted.Select(a => (Session: Register(connection, a.Accept), a.Accept)).ToList();
                await connection.SendAsync(MessageTypes.Start, new StartBody(), Id, _cancel.Token).ConfigureAwait(false);
                var results = await Task.WhenAll(tests.Select(t => RunTestAsync(t.Session, t.Accept))).ConfigureAwait(false);
                outcome = Combine(results);
            }
        }
        else
        {
            foreach (var spec in phase.Specs)
            {
                var reply = await RequestAsync(connection, phase.Kind, spec).ConfigureAwait(false);
                if (reply.Accept is null)
                {
                    rejectText = reply.RejectText;
                    break;
                }

                var test = Register(connection, reply.Accept);
                await connection.SendAsync(MessageTypes.Start, new StartBody(), Id, _cancel.Token).ConfigureAwait(false);
                outcome = Combine([outcome, await RunTestAsync(test, reply.Accept).ConfigureAwait(false)]);
                if (outcome != PhaseState.Done)
                {
                    break;
                }
            }
        }

        if (rejectText is not null)
        {
            // §8 Q5: the phase fails with the refusal; later heavy phases are not run; light phases still are.
            _heavyRefused |= heavyPhase;
            outcome = PhaseState.Failed;
        }

        var endUtc = _owner.Time.GetUtcNow();
        lock (_lock)
        {
            if (outcome == PhaseState.Done)
            {
                _completed.Add(phase.Kind);
            }

            var through = phase.Specs.OfType<TcpThroughputSpec>().FirstOrDefault();
            _spans.Add(new PhaseSpan(phase.Kind, phase.ShortName, startUtc, endUtc, through?.Direction, through?.RateMbps ?? 0));
        }

        SetPhase(phase.Kind, outcome, rejectText ?? PhaseValueText(phase.Kind, outcome));
    }

    /// <summary>A finished phase's value this PRP knows: Find MTU's smaller path MTU ("1,400 B", PRP 11).</summary>
    private string PhaseValueText(PhaseKind kind, PhaseState outcome)
    {
        lock (_lock)
        {
            return kind == PhaseKind.FindMtu && outcome == PhaseState.Done ? RunActivityText.MtuPhaseValue(_run.Summary.Mtu) : string.Empty;
        }
    }

    private static PhaseState Combine(IEnumerable<PhaseState> states)
    {
        var all = states.ToList();
        return all.Contains(PhaseState.Failed) ? PhaseState.Failed
            : all.Contains(PhaseState.Stopped) ? PhaseState.Stopped
            : PhaseState.Done;
    }

    private async Task<(TestAcceptBody? Accept, string? RejectText)> RequestAsync(ControlConnection connection, PhaseKind phase, TestSpec spec)
    {
        if (spec is PathMtuSpec mtu)
        {
            double? idleP50Ms;
            lock (_lock)
            {
                idleP50Ms = _run.Summary.Latency?.Small.P50Ms;
            }

            spec = RunCoordinator.ForRun(mtu, idleP50Ms, connection.RemoteEndPoint.AddressFamily);
        }

        var reply = new TaskCompletionSource<Envelope>(TaskCreationOptions.RunContinuationsAsynchronously);
        _replies.Enqueue(reply);
        var startedBy = _run.StartedBy;
        var body = new TestRequestBody(phase, spec, _run.Profile, new RequestedByDto(startedBy.UserName, startedBy.DeviceName), Preflight: false, _run.StartedUtc);
        await connection.SendAsync(MessageTypes.TestRequest, body, Id, _cancel.Token).ConfigureAwait(false);
        Envelope envelope;
        try
        {
            envelope = await reply.Task.WaitAsync(ReplyTimeout, _cancel.Token).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            // Replies are matched in order; with one missing, no later reply on this connection can be trusted, so the
            // phase fails with this text and no further phase is requested.
            LogNoReply(_owner.Logger, Id, phase);
            var text = RunActivityText.NoAnswer(_peer.Name);
            lock (_lock)
            {
                _noReplyText = text;
            }

            return (null, text);
        }

        switch (envelope.Type)
        {
            case MessageTypes.TestAccept:
                var accept = MessageSerializer.Unwrap<TestAcceptBody>(envelope);
                if (accept.Heavy && _local.Id > _peer.Id && !TakeLocalLease())
                {
                    // The peer's lease is ours; ours went to someone else in between: the heavy phase cannot run.
                    return (null, _owner.ServingHeavyText(_owner.Lease.Holder ?? new BusyInfo("another user", _local.Name, _owner.Time.GetUtcNow())));
                }

                lock (_lock)
                {
                    _run = _run with { Granted = [.. _run.Granted, accept.Granted] };
                }

                return (accept, null);
            case MessageTypes.TestReject:
                var reject = MessageSerializer.Unwrap<TestRejectBody>(envelope);
                LogRejected(_owner.Logger, Id, phase, reject.Reason);
                return (null, _owner.RejectText(reject, _peer.Name));
            default:
                var error = MessageSerializer.Unwrap<ErrorBody>(envelope);
                return (null, RunActivityText.RequestRefused(_peer.Name, error.Code));
        }
    }

    /// <summary>The initiator half of one granted test, registered so its Progress and Result frames find it.</summary>
    private TestSession Register(ControlConnection connection, TestAcceptBody accept)
    {
        var granted = accept.Granted;
        var session = new TestSession(
            Id,
            granted.Kind,
            SessionToken.FromBytes(accept.SessionToken),
            accept.MacKey,
            connection.RemoteEndPoint.Address,
            accept.DataPort ?? NetworkTesterDefaults.DataPort,
            _local.Name,
            _peer.Name,
            _owner.Clock,
            _owner.Time,
            _load);
        lock (_lock)
        {
            _tests.Add(session);
            _peerDataPort = session.PeerDataPort;
        }

        return session;
    }

    /// <summary>One runner: its samples go to the pump; afterwards the peer's Result, then the analyser through the output.</summary>
    private async Task<PhaseState> RunTestAsync(TestSession session, TestAcceptBody accept)
    {
        var granted = accept.Granted;
        if (_owner.Services.GetKeyedService<ITestRunner>(granted.Kind) is not { } runner)
        {
            LogNoRunner(_owner.Logger, Id, granted.Kind);
            Unregister(session);
            return PhaseState.Failed;
        }

        TestRunnerOutput? output = null;
        ResponderReport? report = null;
        try
        {
            try
            {
                output = await runner.RunAsync(granted, session, _progress, _cancel.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (_cancel.IsCancellationRequested)
            {
                LogRunnerCancelled(_owner.Logger, Id, granted.Kind);
            }
            catch (Exception ex)
            {
                // A runner fault fails this test only (as a responder fault does on the far end); the run goes on.
                var error = ex.GetType().Name;
                LogRunnerFailed(_owner.Logger, Id, granted.Kind, error, ex);
            }

            try
            {
                report = await session.PeerResultAsync(CancellationToken.None).WaitAsync(ResultWait()).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is TimeoutException or IOException or InvalidDataException)
            {
                var error = ex.GetType().Name;
                LogNoResult(_owner.Logger, Id, granted.Kind, error);
            }
        }
        finally
        {
            Unregister(session);
        }

        if (output is TcpThroughputRunnerOutput throughput)
        {
            // PRP 10: "% of link speed" needs this link's speed; reverse sender stats come in the responder's report.
            output = throughput.WithRunFacts(_link.LinkSpeedMbps, report);
        }

        if (output is UdpEchoRunnerOutput stepped)
        {
            lock (_lock)
            {
                output = stepped with { TimeStepsNs = [.. _timeSteps.Select(s => s.MonotonicNs)] };
            }
        }

        if (output is not null)
        {
            LatencyRaw? echoRaw = null;
            lock (_lock)
            {
                if (output is UdpEchoRunnerOutput echo)
                {
                    echoRaw = echo.ToRaw(report);
                    _echoRaws.Add((echo.Spec.MeasureUnderLoad, echoRaw));
                    _badgeInputs = HostBadgeInputs.WithResponderReceived(_badgeInputs, report);
                }

                _run = _run with { Summary = WithUnderLoad(output.ApplyTo(_run.Summary, report)) };
                _badgeInputs = output.ContributeTo(_badgeInputs);
                _finalChunks.AddRange(output.FinalChunks(Id, _run.StartedUtc));
                _dirty = true;
            }

            if (echoRaw is not null)
            {
                ReportClockEvidence(session, echoRaw);
            }
        }

        return _cancel.IsCancellationRequested ? PhaseState.Stopped : output is null || report is null ? PhaseState.Failed : PhaseState.Done;
    }

    /// <summary>
    /// M-19 step 3: the echo probes with both sides' clock anchors become the peer offset estimate this device hands
    /// the clock check. A run in which this clock stepped gives no evidence (its wall stamps are not one timeline).
    /// </summary>
    private void ReportClockEvidence(TestSession session, LatencyRaw raw)
    {
        lock (_lock)
        {
            if (_timeSteps.Count > 0)
            {
                return;
            }
        }

        var samples = ClockOffsetSampleBuilder.Build(raw.Samples.Span, session.LocalAnchors, session.PeerAnchors);
        if (PeerOffsetEstimator.Estimate(samples) is { } estimate)
        {
            _owner.ClockCheck.ReportPeerEvidence(_peer.Id, new PeerClockEvidence(_peer.Id, _peer.Name, estimate, null, _owner.Time.GetUtcNow()));
        }
    }

    /// <summary>M-19: a step while the run is going is stored, raises the "Time step" badge input and splits later fits.</summary>
    private void OnTimeStepped(object? sender, TimeStepEventArgs e)
    {
        lock (_lock)
        {
            if (_finishing || _completion.Task.IsCompleted)
            {
                return;
            }

            _timeSteps.Add(e.Step);
            _badgeInputs = _badgeInputs with { TimeStepDuringRun = true };
            _dirty = true;
        }
    }

    /// <summary>
    /// Latency under load (M-13.1, PRP 10), recomputed whenever an echo test ends so the live findings can say "so far":
    /// idle = the Latency phase's summary; loaded = each echo that ran beside a throughput direction, its probes tagged
    /// with that direction (the warm-up seconds are untagged by construction, G12); after load = the first plain echo
    /// after a loaded one. Called under the lock.
    /// </summary>
    private RunSummary WithUnderLoad(RunSummary summary)
    {
        if (summary.Latency is not { } idle)
        {
            return summary;
        }

        LatencyRaw? forward = null;
        LatencyRaw? reverse = null;
        LatencyRaw? afterLoad = null;
        var anyLoaded = false;
        foreach (var (underLoad, raw) in _echoRaws)
        {
            if (!underLoad)
            {
                afterLoad = anyLoaded ? afterLoad ?? raw : null;
                continue;
            }

            anyLoaded = true;
            switch (LoadDirectionOf(raw))
            {
                case TestDirection.InitiatorToResponder:
                    forward ??= raw;
                    break;
                case TestDirection.ResponderToInitiator:
                    reverse ??= raw;
                    break;
            }
        }

        if (!anyLoaded)
        {
            return summary;
        }

        var after = afterLoad is null ? null : new LatencyAnalyzer().Analyze(afterLoad);
        return summary with { UnderLoad = LoadedLatencySummary.Compute(idle, forward, reverse, after) };
    }

    private static TestDirection? LoadDirectionOf(LatencyRaw raw)
    {
        foreach (var sample in raw.Samples.Span)
        {
            if (sample.LoadDirection is { } direction)
            {
                return direction;
            }
        }

        return null;
    }

    /// <summary>
    /// How long the peer's Result is worth waiting for: normally its late window; after Stop at most 1 s; not at all
    /// when either app is closing or the peer is gone (no Result will come, and the 700 ms close cap must hold, G7).
    /// </summary>
    private TimeSpan ResultWait()
    {
        lock (_lock)
        {
            if (_stop?.Kind is StopKind.AppClosingHere or StopKind.Revoked || _peerStop?.Reason == StopReason.AppClosing || _peerGone)
            {
                return TimeSpan.Zero;
            }

            return _stop is not null || _peerStop is not null ? NetworkTesterDefaults.StopWithin : s_resultTimeout;
        }
    }

    private void Unregister(TestSession session)
    {
        session.End(new IOException("The phase ended."));
        lock (_lock)
        {
            _tests.Remove(session);
        }
    }

    private bool TakeLocalLease() =>
        _owner.Lease.TryAcquire(Id, new BusyInfo(_run.StartedBy.UserName, _local.Name, default), _run.Plan.EstimatedTotal);

    private async Task ReadLoopAsync(ControlConnection connection)
    {
        try
        {
            while (await connection.ReceiveAsync(CancellationToken.None).ConfigureAwait(false) is { } envelope)
            {
                if (!Route(envelope))
                {
                    break;
                }
            }
        }
        catch (Exception ex) when (ex is JsonException or InvalidDataException)
        {
            var error = ex.GetType().Name;
            LogBadFrame(_owner.Logger, Id, error);
        }

        while (_replies.TryDequeue(out var pending))
        {
            pending.TrySetException(new IOException("The responder closed the connection."));
        }

        List<TestSession> open;
        lock (_lock)
        {
            open = [.. _tests];
            if (!_finishing && _stop is null && _peerStop is null)
            {
                _peerGone = true;
            }
        }

        foreach (var test in open)
        {
            test.End(new IOException("The responder closed the connection."));
        }

        bool gone;
        lock (_lock)
        {
            gone = _peerGone;
        }

        if (gone)
        {
            Cancel();
        }
    }

    /// <summary>False when the run connection is over (Bye).</summary>
    private bool Route(Envelope envelope)
    {
        switch (envelope.Type)
        {
            case MessageTypes.TestAccept or MessageTypes.TestReject or MessageTypes.Error:
                if (_replies.TryDequeue(out var pending))
                {
                    pending.TrySetResult(envelope);
                }

                return true;
            case MessageTypes.Progress:
                var progress = MessageSerializer.Unwrap<ProgressBody>(envelope);
                OnPeerProgress(progress);
                foreach (var test in Tests())
                {
                    test.DeliverProgress(progress);
                }

                return true;
            case MessageTypes.Result:
                var result = MessageSerializer.Unwrap<ResultBody>(envelope);
                Tests().FirstOrDefault(t => t.Kind == result.Test && !t.HasResult)?.DeliverResult(result);
                return true;
            case MessageTypes.Stop:
                var stop = MessageSerializer.Unwrap<StopBody>(envelope);
                lock (_lock)
                {
                    _peerStop ??= stop;
                }

                Cancel();
                return true;
            case MessageTypes.Bye:
                return false;
            default:
                return true;
        }
    }

    /// <summary>
    /// The run-wide parts of a responder Progress: its host sample (C-5: mapped here, checked first — a frame from the wire
    /// is hostile — and at most one per half second, so a flood cannot grow the series) and its busy flags.
    /// </summary>
    private void OnPeerProgress(ProgressBody progress)
    {
        var nowNs = _owner.Clock.NowNs();
        lock (_lock)
        {
            if (progress.Responder is { Busy: true } or { CpuShort: true })
            {
                _badgeInputs = _badgeInputs with { ResponderReportedBusy = true };
            }

            if (progress.Host is { } host && !_finishing && nowNs - _lastPeerHostNs >= PeerHostMinSpacingNs && HostSampleValidation.IsPlausible(host))
            {
                var sample = ResultMapper.FromDto(host);
                _peerHost.Add(sample);
                _latestPeerHost = sample;
                _lastPeerHostNs = nowNs;
                _dirty = true;
            }
        }
    }

    /// <summary>This device's second, paired with the peer's latest one not yet paired (the peer series is kept as it arrives).</summary>
    private void OnLocalHostSample(HostMetricsSample local)
    {
        HostMetricsSample? peer;
        lock (_lock)
        {
            if (_finishing)
            {
                return;
            }

            peer = _latestPeerHost;
            _latestPeerHost = null;
        }

        _progress.Report(new RunSample.HostSecond(local, peer));
    }

    private List<TestSession> Tests()
    {
        lock (_lock)
        {
            return [.. _tests];
        }
    }

    private async Task PumpSamplesAsync()
    {
        await foreach (var sample in _progress.Reader.ReadAllAsync().ConfigureAwait(false))
        {
            SampleChunk? chunk = null;
            lock (_lock)
            {
                switch (sample)
                {
                    case RunSample.EchoSecond echo:
                        _seconds.Add(echo.Interval);
                        break;
                    case RunSample.ThroughputSecond throughput:
                        _throughput.Add(throughput.Interval);
                        _volumeBytes += throughput.Interval.ReceivedBytes;
                        break;
                    case RunSample.HostSecond host:
                        // The peer half is already in the peer series (OnPeerProgress): only this device's is added.
                        _localHost.Add(host.Local);
                        break;
                    case RunSample.EchoBatch batch:
                        chunk = _echoChunks.Add(batch.Samples, _owner.Time.GetUtcNow());
                        foreach (var probe in batch.Samples)
                        {
                            _volumeBytes += probe.Status == EchoStatus.Received ? 2L * probe.PayloadBytes : probe.PayloadBytes;
                        }

                        break;
                }

                _dirty = true;
            }

            if (chunk is not null)
            {
                await AppendQuietlyAsync(chunk).ConfigureAwait(false);
            }
        }
    }

    private async Task FinishAsync(string? failure)
    {
        lock (_lock)
        {
            _finishing = true;
        }

        _owner.ClockCheck.TimeStepped -= OnTimeStepped;
        var localClock = _owner.ClockCheck.Current;
        ClockStatus peerClock;
        lock (_lock)
        {
            peerClock = _owner.ClockCheck.StatusForPeer(_peer.Id, _peerReportedClock);
        }

        var outcome = DecideOutcome(failure);
        var endUtc = _owner.Time.GetUtcNow();
        Run run;
        List<SampleChunk> chunks;
        lock (_lock)
        {
            var phases = _run.Phases.Select(p => p with
            {
                State = p.Kind == PhaseKind.Saving ? PhaseState.Done
                    : p.State == PhaseState.Current ? (outcome.State == RunState.Failed ? PhaseState.Failed : PhaseState.Stopped)
                    : p.State == PhaseState.Waiting ? PhaseState.NotRun
                    : p.State,
            }).ToList();
            _owner.Interactive.WasMinimisedOrLockedSince(_startNs, out var minimised, out var locked);
            var floorMs = _owner.Services.GetService<ISelfTestService>()?.Last?.FloorMs;
            var summary = _run.Summary with { Host = HostMetricsSummarizer.Summarize([.. _localHost], [.. _peerHost], _local.Name, _peer.Name) };
            var badges = TrustBadgeEvaluator.Evaluate(HostBadgeInputs.Fill(
                _badgeInputs with { Summary = summary, MeasuringSpans = [.. _spans] }, [.. _localHost], [.. _peerHost], minimised, locked, floorMs));
            var thresholds = CallsThresholds.Provisional;
            var findings = FindingsEngine.Evaluate(FindingsInputFor(summary, badges, outcome, isFinal: true));
            var verdict = summary.Latency is { } latency
                ? CallsVerdictEvaluator.Evaluate(latency, thresholds, _run.Profile, _local.Name, _peer.Name)
                : null;
            run = _run with
            {
                Summary = summary,
                Outcome = outcome,
                EndedUtc = endUtc,
                Phases = phases,
                Badges = badges,
                Findings = findings,
                ThresholdsUsed = thresholds,
                Verdict = verdict,
                LocalClock = localClock,
                PeerClock = peerClock,
                TimeSteps = [.. _timeSteps],
            };
            _run = run;
            chunks = [.. _finalChunks];
            if (_echoChunks.Flush() is { } lastEcho)
            {
                chunks.Add(lastEcho);
            }

            chunks.AddRange(PerSecondChunks(run));
        }

        // G7: the outcome is saved before anything else.
        await SaveQuietlyAsync(run).ConfigureAwait(false);
        foreach (var chunk in chunks)
        {
            await AppendQuietlyAsync(chunk).ConfigureAwait(false);
        }

        await CloseConnectionAsync(run.Outcome).ConfigureAwait(false);
        try
        {
            await _owner.Activity.AppendAsync(RunActivityText.TestRow(run, _local.Name, _peer.Name, _volumeBytes, endUtc), CancellationToken.None).ConfigureAwait(false);
            if (RunActivityText.FindMtuRow(run, _local.Name, _peer.Name, endUtc) is { } findMtu)
            {
                await _owner.Activity.AppendAsync(findMtu, CancellationToken.None).ConfigureAwait(false);
            }
        }
        catch (Exception ex)
        {
            var error = ex.GetType().Name;
            LogActivityFailed(_owner.Logger, Id, error, ex);
        }

        _owner.Registry.Remove(Id);
        _owner.Lease.Release(Id);
        _publishTimer?.Dispose();
        Publish();
        _completion.TrySetResult(run);
        _owner.OnEnded(this, run);
        Dispose();
    }

    private RunOutcome DecideOutcome(string? failure)
    {
        lock (_lock)
        {
            if (failure is not null)
            {
                return RunOutcome.Failed(failure);
            }

            if (_stop is { Kind: StopKind.User } user)
            {
                return RunOutcome.StoppedByUser(user.By!, user.AtElapsed);
            }

            if (_stop is { Kind: StopKind.AppClosingHere })
            {
                return RunOutcome.StoppedAppClosed(_local.Name);
            }

            if (_stop is { Kind: StopKind.Revoked })
            {
                return RunOutcome.Failed($"{_peer.Name} was revoked");
            }

            if (_peerStop is { } peerStop)
            {
                return peerStop.Reason == StopReason.User && peerStop.By is { Length: > 0 } by
                    ? RunOutcome.StoppedByUser(by, Elapsed)
                    : RunOutcome.StoppedAppClosed(peerStop.AtDevice);
            }

            if (_peerGone)
            {
                return RunOutcome.Failed($"{_peer.Name} stopped answering at {DisplayText.TimeOfDay(_owner.Time.GetUtcNow(), _owner.Time.LocalTimeZone)}");
            }

            return RunOutcome.Completed;
        }
    }

    /// <summary>ResultAck (the responder saves the same outcome) and Bye — unless the peer or this app is closing.</summary>
    private async Task CloseConnectionAsync(RunOutcome outcome)
    {
        if (Volatile.Read(ref _connection) is not { } connection)
        {
            return;
        }

        bool tellPeer;
        lock (_lock)
        {
            tellPeer = _peerStop?.Reason != StopReason.AppClosing && _stop?.Kind is not (StopKind.AppClosingHere or StopKind.Revoked) && !_peerGone;
        }

        if (tellPeer && !connection.IsClosed)
        {
            try
            {
                await connection.SendAsync(MessageTypes.ResultAck, new ResultAckBody(ResponderRunRecorder.ToDto(outcome)), Id, CancellationToken.None).ConfigureAwait(false);
            }
            catch (IOException)
            {
                LogAckNotSent(_owner.Logger, Id);
            }

            await RunCoordinator.TrySendByeAsync(connection, ByeReason.Done).ConfigureAwait(false);
        }

        await connection.CloseAsync(CancellationToken.None).ConfigureAwait(false);
    }

    /// <summary>The per-second lists, split by hour like the raw probes, so the stored chart equals the live one.</summary>
    private List<SampleChunk> PerSecondChunks(Run run)
    {
        var chunks = new List<SampleChunk>();
        if (_seconds.Count > 0 || _load.Spans.Count > 0)
        {
            var spans = _load.Spans;
            var groups = _seconds.GroupBy(s => HourOf(run, s.StartUtc)).ToList();
            if (groups.Count == 0)
            {
                chunks.Add(new SampleChunk(run.Id, SampleChunkKind.Intervals1s, 0, run.StartedUtc, run.StartedUtc, 0, SampleChunkCodec.EncodeIntervals([], spans)));
            }

            foreach (var group in groups)
            {
                var items = group.ToList();
                chunks.Add(new SampleChunk(
                    run.Id, SampleChunkKind.Intervals1s, group.Key, items[0].StartUtc, items[^1].StartUtc, items.Count,
                    SampleChunkCodec.EncodeIntervals(items, group.Key == groups[0].Key ? spans : [])));
            }
        }

        if (_throughput.Count > 0)
        {
            foreach (var group in _throughput.GroupBy(t => HourOf(run, run.StartedUtc + TimeSpan.FromSeconds(t.Second))))
            {
                var items = group.ToList();
                chunks.Add(new SampleChunk(
                    run.Id, SampleChunkKind.ThroughputIntervals, group.Key, run.StartedUtc + TimeSpan.FromSeconds(items[0].Second),
                    run.StartedUtc + TimeSpan.FromSeconds(items[^1].Second), items.Count, SampleChunkCodec.EncodeThroughput(items)));
            }
        }

        chunks.AddRange(HostMetricsChunks.Build(run.Id, run.StartedUtc, _localHost, SampleChunkKind.HostMetricsLocal));
        chunks.AddRange(HostMetricsChunks.Build(run.Id, run.StartedUtc, _peerHost, SampleChunkKind.HostMetricsPeer));
        return chunks;
    }

    private static int HourOf(Run run, DateTimeOffset utc) => Math.Max(0, (int)Math.Floor((utc - run.StartedUtc).TotalHours));

    private FindingsInput FindingsInputFor(RunSummary summary, IReadOnlyList<TrustBadge> badges, RunOutcome outcome, bool isFinal) => new()
    {
        Profile = _run.Profile,
        LocalName = _local.Name,
        PeerName = _peer.Name,
        Summary = summary,
        Badges = badges,
        MeasuringSpans = [.. _spans],
        CompletedPhases = [.. _completed],
        Outcome = outcome,
        Thresholds = CallsThresholds.Provisional,
        LocalHost = HostBadgeInputs.ForBadges(_localHost),
        PeerHost = HostBadgeInputs.ForBadges(_peerHost),
        DataPort = _peerDataPort,
        TimeZone = _owner.Time.LocalTimeZone,
        IsFinal = isFinal,
    };

    private void SetPhase(PhaseKind kind, PhaseState state, string valueText = "")
    {
        lock (_lock)
        {
            _run = _run with { Phases = [.. _run.Phases.Select(p => p.Kind == kind ? p with { State = state, ValueText = valueText } : p)] };
            _dirty = true;
        }
    }

    private void PublishIfDirty()
    {
        bool dirty;
        lock (_lock)
        {
            dirty = _dirty && !_completion.Task.IsCompleted;
            _dirty = false;
        }

        if (dirty)
        {
            Publish();
        }
    }

    private void Publish()
    {
        RunSnapshot snapshot;
        lock (_lock)
        {
            snapshot = Build(isLive: true);
        }

        Volatile.Write(ref _snapshot, snapshot);
        Updated?.Invoke(this, new RunUpdatedEventArgs(snapshot));
    }

    /// <summary>Called under the lock (or from the constructor).</summary>
    private RunSnapshot Build(bool isLive)
    {
        IReadOnlyList<Finding> live = [];
        if (_run.EndedUtc is null && _run.Summary != RunSummary.Empty)
        {
            live = FindingsEngine.Evaluate(FindingsInputFor(_run.Summary, [], RunOutcome.Running, isFinal: false));
        }

        return RunSnapshotBuilder.Build(_run, _local.Name, _peer.Name, RunActivityText.SetupText(_run, _link), _seconds, _load.Spans, _throughput, _localHost, _peerHost, live, isLive, Elapsed);
    }

    private async Task SaveQuietlyAsync(Run run)
    {
        try
        {
            await _owner.Runs.SaveAsync(run, CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            // Engine cannot name the store's exception types; orphan recovery ends the row at the next start.
            var error = ex.GetType().Name;
            LogSaveFailed(_owner.Logger, Id, error, ex);
        }
    }

    private async Task AppendQuietlyAsync(SampleChunk chunk)
    {
        try
        {
            await _owner.Runs.AppendChunkAsync(chunk, CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            var error = ex.GetType().Name;
            LogChunkFailed(_owner.Logger, Id, chunk.Kind, error, ex);
        }
    }

    [LoggerMessage(EventId = 8050, Level = LogLevel.Debug, Message = "Run {RunId}: Stop could not be sent")]
    private static partial void LogStopNotSent(ILogger logger, RunId runId);

    [LoggerMessage(EventId = 8051, Level = LogLevel.Information, Message = "Run {RunId} was cancelled")]
    private static partial void LogRunCancelled(ILogger logger, RunId runId);

    [LoggerMessage(EventId = 8052, Level = LogLevel.Error, Message = "Run {RunId} failed: {Error}")]
    private static partial void LogRunFailed(ILogger logger, RunId runId, string error, Exception exception);

    [LoggerMessage(EventId = 8053, Level = LogLevel.Information, Message = "Run {RunId}: {Phase} was refused ({Reason})")]
    private static partial void LogRejected(ILogger logger, RunId runId, PhaseKind phase, TestRejectReason reason);

    [LoggerMessage(EventId = 8054, Level = LogLevel.Warning, Message = "Run {RunId}: this device has no runner for {Kind}")]
    private static partial void LogNoRunner(ILogger logger, RunId runId, TestKind kind);

    [LoggerMessage(EventId = 8055, Level = LogLevel.Debug, Message = "Run {RunId}: the {Kind} runner was cancelled")]
    private static partial void LogRunnerCancelled(ILogger logger, RunId runId, TestKind kind);

    [LoggerMessage(EventId = 8056, Level = LogLevel.Information, Message = "Run {RunId}: no Result for {Kind} ({Error})")]
    private static partial void LogNoResult(ILogger logger, RunId runId, TestKind kind, string error);

    [LoggerMessage(EventId = 8057, Level = LogLevel.Warning, Message = "Run {RunId}: a bad frame closed the run connection ({Error})")]
    private static partial void LogBadFrame(ILogger logger, RunId runId, string error);

    [LoggerMessage(EventId = 8058, Level = LogLevel.Warning, Message = "Run {RunId}: the Activity row could not be written: {Error}")]
    private static partial void LogActivityFailed(ILogger logger, RunId runId, string error, Exception exception);

    [LoggerMessage(EventId = 8059, Level = LogLevel.Debug, Message = "Run {RunId}: ResultAck could not be sent")]
    private static partial void LogAckNotSent(ILogger logger, RunId runId);

    [LoggerMessage(EventId = 8060, Level = LogLevel.Error, Message = "Run {RunId} could not be saved: {Error}")]
    private static partial void LogSaveFailed(ILogger logger, RunId runId, string error, Exception exception);

    [LoggerMessage(EventId = 8061, Level = LogLevel.Warning, Message = "Run {RunId}: a {Kind} chunk could not be stored: {Error}")]
    private static partial void LogChunkFailed(ILogger logger, RunId runId, SampleChunkKind kind, string error, Exception exception);

    [LoggerMessage(EventId = 8062, Level = LogLevel.Warning, Message = "Run {RunId}: the {Kind} runner failed: {Error}")]
    private static partial void LogRunnerFailed(ILogger logger, RunId runId, TestKind kind, string error, Exception exception);

    [LoggerMessage(EventId = 8063, Level = LogLevel.Warning, Message = "Run {RunId}: the peer did not answer the {Phase} TestRequest in time")]
    private static partial void LogNoReply(ILogger logger, RunId runId, PhaseKind phase);

    private enum StopKind
    {
        User,
        AppClosingHere,
        Revoked,
    }

    private sealed record StopRequest(StopKind Kind, string? By, TimeSpan AtElapsed);
}
