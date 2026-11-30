using System.Net;
using System.Net.NetworkInformation;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NetworkTester.Domain;
using NetworkTester.Domain.Activity;
using NetworkTester.Domain.Badges;
using NetworkTester.Domain.Devices;
using NetworkTester.Domain.Formatting;
using NetworkTester.Domain.Profiles;
using NetworkTester.Domain.Runs;
using NetworkTester.Domain.Samples;
using NetworkTester.Domain.Specs;
using NetworkTester.Engine.Control;
using NetworkTester.Engine.Hosting;
using NetworkTester.Engine.Persistence;
using NetworkTester.Engine.Platform;
using NetworkTester.Engine.Runners.TcpThroughput;
using NetworkTester.Engine.Runners.UdpEcho;
using NetworkTester.Engine.Runs;
using NetworkTester.Engine.Sessions;
using NetworkTester.Engine.Timing;
using NetworkTester.Protocol.Probes;

namespace NetworkTester.Engine.SelfTest;

/// <summary>
/// The loopback self-test (M-21, PRP 13): the real echo and throughput runners against this device's own responders on
/// 127.0.0.1 (or the bound interface address, G13), each part armed directly in the <see cref="SessionTable"/> — no
/// control connection and no <c>LimitPolicy</c>: the 100,000 Mbit/s TCP part exists only for this device's own address
/// (G16). Refused while a run is active or a heavy lease is held; holds this device's heavy lease during the TCP part
/// (peers get <c>busy</c>, "self-test"). Floor = max(loopback jitter mean, scheduling error p99). The result goes to
/// the Settings table and one Activity row, never anywhere else. As engine component 600 it runs by itself 10 s after
/// start when it is due (first start, app version or OS build changed), and never while a run is active.
/// </summary>
public sealed partial class SelfTestService : ISelfTestService, IEngineComponent, IDisposable
{
    internal const string AutoStartedBy = "Network Tester";

    private const string SelfTestBusyUser = "self-test";
    private const double NanosecondsPerMillisecond = 1e6;

    private readonly ITestRunner _echoRunner;
    private readonly ITestResponder _echoResponder;
    private readonly ITestRunner _tputRunner;
    private readonly ITestResponder _tputResponder;
    private readonly SessionTable _sessions;
    private readonly HeavyLease _heavyLease;
    private readonly IRunCoordinator _runs;
    private readonly ISettingsStore _settings;
    private readonly IActivityLog _activity;
    private readonly ILocalSystemInfo _system;
    private readonly ITcpSettingsInfo _tcp;
    private readonly IMonotonicClock _clock;
    private readonly TimeProvider _time;
    private readonly IOptionsMonitor<EngineOptions> _options;
    private readonly ILogger<SelfTestService> _logger;
    private readonly Lock _lock = new();
    private SelfTestResult? _last;
    private int _running;
    private CancellationTokenSource? _background;
    private Task? _backgroundTask;

    public SelfTestService(
        [FromKeyedServices(TestKind.UdpEcho)] ITestRunner echoRunner,
        [FromKeyedServices(TestKind.UdpEcho)] ITestResponder echoResponder,
        [FromKeyedServices(TestKind.TcpThroughput)] ITestRunner tputRunner,
        [FromKeyedServices(TestKind.TcpThroughput)] ITestResponder tputResponder,
        SessionTable sessions,
        HeavyLease heavyLease,
        IRunCoordinator runs,
        ISettingsStore settings,
        IActivityLog activity,
        ILocalSystemInfo system,
        ITcpSettingsInfo tcp,
        IMonotonicClock clock,
        TimeProvider timeProvider,
        IOptionsMonitor<EngineOptions> options,
        ILogger<SelfTestService> logger)
    {
        ArgumentNullException.ThrowIfNull(echoRunner);
        ArgumentNullException.ThrowIfNull(echoResponder);
        ArgumentNullException.ThrowIfNull(tputRunner);
        ArgumentNullException.ThrowIfNull(tputResponder);
        ArgumentNullException.ThrowIfNull(sessions);
        ArgumentNullException.ThrowIfNull(heavyLease);
        ArgumentNullException.ThrowIfNull(runs);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(activity);
        ArgumentNullException.ThrowIfNull(system);
        ArgumentNullException.ThrowIfNull(tcp);
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentNullException.ThrowIfNull(timeProvider);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(logger);
        _echoRunner = echoRunner;
        _echoResponder = echoResponder;
        _tputRunner = tputRunner;
        _tputResponder = tputResponder;
        _sessions = sessions;
        _heavyLease = heavyLease;
        _runs = runs;
        _settings = settings;
        _activity = activity;
        _system = system;
        _tcp = tcp;
        _clock = clock;
        _time = timeProvider;
        _options = options;
        _logger = logger;
    }

    public event EventHandler? Changed;

    public SelfTestResult? Last
    {
        get
        {
            lock (_lock)
            {
                return _last;
            }
        }
    }

    public bool IsRunning => Volatile.Read(ref _running) != 0;

    int IEngineComponent.Order => 600;

    /// <summary>The pause after engine start before a due self-test (G14: let the links settle); tests switch it off.</summary>
    internal TimeSpan SettleDelay { get; set; } = NetworkTesterDefaults.SelfTestSettleDelay;

    /// <summary>The ONE writer of <c>SelfTest.LastJson</c> and its reader.</summary>
    internal static string ToJson(SelfTestResult result) => JsonSerializer.Serialize(result, SelfTestJsonContext.Default.SelfTestResult);

    internal static SelfTestResult? FromJson(string json) => JsonSerializer.Deserialize(json, SelfTestJsonContext.Default.SelfTestResult);

    /// <summary>G16: the bypass of <c>LimitPolicy</c> is only ever for this device's own stack.</summary>
    internal static bool IsSelfTarget(IPAddress address, EngineOptions options)
    {
        ArgumentNullException.ThrowIfNull(address);
        ArgumentNullException.ThrowIfNull(options);
        if (address.Equals(IPAddress.Any) || address.Equals(IPAddress.IPv6Any))
        {
            // "Every address" is not a destination.
            return false;
        }

        return IPAddress.IsLoopback(address)
            || (options.InterfaceAddress is { } bound && IPAddress.TryParse(bound, out var own) && own.Equals(address));
    }

    /// <summary>
    /// G13: the loopback address when the data port listens on every address (127.0.0.1, or ::1 for "::", whose socket
    /// is IPv6 only), otherwise the bound address (still this PC).
    /// </summary>
    internal static IPAddress TargetFor(EngineOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (options.InterfaceAddress is not { } bound || !IPAddress.TryParse(bound, out var own) || own.Equals(IPAddress.Any))
        {
            return IPAddress.Loopback;
        }

        return own.Equals(IPAddress.IPv6Any) ? IPAddress.IPv6Loopback : own;
    }

    public async Task<SelfTestResult?> RunAsync(string startedBy, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(startedBy);
        if (BusyReason() is { } busy)
        {
            throw new InvalidOperationException(busy);
        }

        if (Interlocked.Exchange(ref _running, 1) != 0)
        {
            throw new InvalidOperationException("A self-test is already running.");
        }

        Changed?.Invoke(this, EventArgs.Empty);
        try
        {
            var result = await MeasureAsync(ct).ConfigureAwait(false);
            if (result is null || ct.IsCancellationRequested)
            {
                LogCancelled(_logger);
                return null;
            }

            // Measured: stored whole or not at all, so a Stop from here on no longer cuts the three keys and the row apart.
            await StoreAsync(result, startedBy, CancellationToken.None).ConfigureAwait(false);
            lock (_lock)
            {
                _last = result;
            }

            LogCompleted(_logger, result.FloorMs, result.MaxTcpMbps, result.UdpPpsAchieved, result.Level);
            return result;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            LogCancelled(_logger);
            return null;
        }
        finally
        {
            Volatile.Write(ref _running, 0);
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    public async Task RunIfDueAsync(CancellationToken ct)
    {
        if (!await IsDueAsync(ct).ConfigureAwait(false))
        {
            return;
        }

        var busy = BusyReason() ?? (IsRunning ? "a self-test is already running" : null);
        if (busy is not null)
        {
            LogDeferred(_logger, busy);
            return;
        }

        await RunAsync(AutoStartedBy, ct).ConfigureAwait(false);
    }

    async Task IEngineComponent.StartAsync(CancellationToken ct)
    {
        await LoadLastAsync(ct).ConfigureAwait(false);
        lock (_lock)
        {
            if (_background is not null || SettleDelay == Timeout.InfiniteTimeSpan)
            {
                return;
            }

            _background = new CancellationTokenSource();
            var token = _background.Token;
            _backgroundTask = Task.Run(() => RunWhenDueAsync(token), CancellationToken.None);
        }
    }

    async Task IEngineComponent.StopAsync(EngineStopReason reason, CancellationToken ct)
    {
        Task? task;
        lock (_lock)
        {
            task = _backgroundTask;
            if (_background is { } background)
            {
                background.Cancel();
            }
        }

        if (task is not null)
        {
            await Task.WhenAny(task, Task.Delay(NetworkTesterDefaults.StopWithin, ct)).ConfigureAwait(false);
        }

        lock (_lock)
        {
            _background?.Dispose();
            _background = null;
            _backgroundTask = null;
        }
    }

    public void Dispose()
    {
        lock (_lock)
        {
            _background?.Cancel();
            _background?.Dispose();
            _background = null;
        }
    }

    /// <summary>Why a self-test cannot start now (G14), or null.</summary>
    internal string? BusyReason()
    {
        if (_runs.ActiveRuns.Count > 0)
        {
            return "A test is running: the self-test can start when it ends.";
        }

        return _heavyLease.Holder is not null ? "A heavy test holds this PC: the self-test can start when it ends." : null;
    }

    /// <summary>No readable result yet, or the app version or the OS build differs from the last one's (M-21).</summary>
    internal async Task<bool> IsDueAsync(CancellationToken ct)
    {
        var stored = await _settings.GetAllAsync(ct).ConfigureAwait(false);
        return !stored.TryGetValue(SettingKeys.SelfTestLastJson, out var json) || TryFromJson(json) is null
            || !stored.TryGetValue(SettingKeys.SelfTestLastAppVersion, out var version) || version != LocalHelloFactory.AppVersion
            || !stored.TryGetValue(SettingKeys.SelfTestLastOsBuild, out var os) || os != _system.OsBuild;
    }

    /// <summary>The stored result, or null when it is blank or unreadable (<see cref="LoadLastAsync"/> logs that once).</summary>
    private static SelfTestResult? TryFromJson(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        try
        {
            return FromJson(json);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>After the settle delay: due → run; busy → try again a minute later; a failure is logged and Last stays.</summary>
    private async Task RunWhenDueAsync(CancellationToken ct)
    {
        try
        {
            await Task.Delay(SettleDelay, _time, ct).ConfigureAwait(false);
            while (!ct.IsCancellationRequested && await IsDueAsync(ct).ConfigureAwait(false))
            {
                if (BusyReason() is null && !IsRunning)
                {
                    await RunAsync(AutoStartedBy, ct).ConfigureAwait(false);
                    return;
                }

                await Task.Delay(NetworkTesterDefaults.SelfTestBusyRetry, _time, ct).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // The engine is stopping.
        }
        catch (Exception ex)
        {
            // Engine cannot name the store's exception types; the self-test is not retried until the next start.
            var error = ex.GetType().Name;
            LogFailed(_logger, error, ex);
        }
    }

    private async Task LoadLastAsync(CancellationToken ct)
    {
        var stored = await _settings.GetAllAsync(ct).ConfigureAwait(false);
        if (!stored.TryGetValue(SettingKeys.SelfTestLastJson, out var json) || string.IsNullOrWhiteSpace(json))
        {
            return;
        }

        SelfTestResult? last;
        try
        {
            last = FromJson(json);
        }
        catch (JsonException ex)
        {
            // An unreadable stored result counts as none: it is due (IsDueAsync), so the next self-test replaces it.
            LogUnreadable(_logger, ex.Message);
            return;
        }

        lock (_lock)
        {
            _last = last;
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Echo, then TCP under this device's heavy lease, then the figures; null when cancelled.</summary>
    private async Task<SelfTestResult?> MeasureAsync(CancellationToken ct)
    {
        var options = _options.CurrentValue;
        var target = TargetFor(options);
        var peersBefore = _sessions.LightSessionCount;
        var echoSpec = EchoSpec();
        var echo = await RunPartAsync(_echoRunner, _echoResponder, echoSpec, target, options, isHeavy: false, ct).ConfigureAwait(false);
        if (ct.IsCancellationRequested)
        {
            return null;
        }

        var peersAfterEcho = _sessions.LightSessionCount;
        var tputSpec = ThroughputSpec();
        var runId = RunId.New();
        PartResult? tput = null;
        if (_heavyLease.TryAcquire(runId, new BusyInfo(SelfTestBusyUser, LocalName(options), default), tputSpec.Omit + tputSpec.DurationPerDirection))
        {
            try
            {
                tput = await RunPartAsync(_tputRunner, _tputResponder, tputSpec, target, options, isHeavy: true, ct, runId).ConfigureAwait(false);
            }
            finally
            {
                _heavyLease.Release(runId);
            }
        }

        if (ct.IsCancellationRequested)
        {
            return null;
        }

        return Compute(echo, tput, echoSpec, target, options, Math.Max(peersBefore, peersAfterEcho));
    }

    private static UdpEchoSpec EchoSpec() => new(
        NetworkTesterDefaults.SelfTestEchoRatePps,
        NetworkTesterDefaults.EchoSmallPayloadBytes,
        NetworkTesterDefaults.EchoLargePayloadBytes,
        LargeEvery: 0,
        NetworkTesterDefaults.SelfTestEchoDuration,
        WarmupProbes: 0,
        NetworkTesterDefaults.SelfTestEchoLateThreshold,
        ProbeSchedule.Fixed,
        NetworkTesterDefaults.EchoDscp,
        MeasureUnderLoad: false);

    private static TcpThroughputSpec ThroughputSpec() => new(
        TestDirection.InitiatorToResponder,
        NetworkTesterDefaults.SelfTestThroughputRateMbps,
        NetworkTesterDefaults.SelfTestThroughputDuration,
        NetworkTesterDefaults.SelfTestThroughputOmit,
        NetworkTesterDefaults.SelfTestThroughputStreams,
        NetworkTesterDefaults.ThroughputWriteBytes,
        WindowOverrideBytes: null);

    private string LocalName(EngineOptions options) => options.DeviceName is { Length: > 0 } name ? name : _system.Hostname;

    /// <summary>
    /// One part: arms a session for this device's own address (never another, G16), serves it with the real responder
    /// and runs the real runner against it, then disarms. A part that faults is logged and reported as missing.
    /// </summary>
    private async Task<PartResult?> RunPartAsync(
        ITestRunner runner, ITestResponder responder, TestSpec spec, IPAddress target, EngineOptions options, bool isHeavy, CancellationToken ct, RunId? runId = null)
    {
        if (!IsSelfTarget(target, options))
        {
            throw new InvalidOperationException("The self-test only ever arms a session for this PC's own address.");
        }

        var id = runId ?? RunId.New();
        var token = SessionToken.NewRandom();
        var key = RandomNumberGenerator.GetBytes(ProbeMac.KeyLength);
        var duration = GrantedDuration.Of(spec);
        var request = new ArmedSessionRequest(
            id, default(DeviceId), SelfTestBusyUser, ProfileKind.SelfTest, spec, target, isHeavy, _time.GetUtcNow() + duration + NetworkTesterDefaults.SessionExpiryExtra);
        var armed = _sessions.Create(request, token, key);
        var initiator = new LoopbackTestSession(id, token, key, target, options.DataPort, LocalName(options), _clock);
        _sessions.Arm(armed);
        var linked = CancellationTokenSource.CreateLinkedTokenSource(ct);
        Task<ResponderReport>? serve = null;
        try
        {
            linked.CancelAfter(duration + NetworkTesterDefaults.DeadManExtra);
            serve = Task.Run(() => responder.ServeAsync(spec, new LoopbackResponderSession(armed, _clock, initiator), linked.Token), CancellationToken.None);
            _ = serve.ContinueWith(initiator.Complete, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
            TestRunnerOutput? output = null;
            try
            {
                output = await runner.RunAsync(spec, initiator, new Progress(), ct).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                var error = ex.GetType().Name;
                LogPartFailed(_logger, spec.Kind, error, ex);
            }

            ResponderReport? report = null;
            try
            {
                report = await initiator.PeerResultAsync(ct).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
            {
                var error = ex.GetType().Name;
                LogPartFailed(_logger, spec.Kind, error, ex);
            }

            return output is null ? null : new PartResult(output, report);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return null;
        }
        finally
        {
            if (serve is not null)
            {
                // A Stop ends the initiator half first: the responder half may still be on its threads, and it must be
                // done with the session's MACs before they are disposed and the key is zeroed. Bounded by the Stop budget.
                await linked.CancelAsync().ConfigureAwait(false);
                if (await Task.WhenAny(serve, Task.Delay(NetworkTesterDefaults.StopWithin, CancellationToken.None)).ConfigureAwait(false) != serve)
                {
                    LogServeOutlived(_logger, spec.Kind);
                }
            }

            linked.Dispose();
            _sessions.Disarm(token);
            armed.Dispose();
            CryptographicOperations.ZeroMemory(key);
        }
    }

    private SelfTestResult Compute(PartResult? echo, PartResult? tput, UdpEchoSpec echoSpec, IPAddress target, EngineOptions options, int peerSessions)
    {
        var issues = new List<(Level Level, string Text)>();
        var latency = echo?.Output.ApplyTo(RunSummary.Empty, echo.Report).Latency;
        var drift = (echo?.Output as UdpEchoRunnerOutput)?.Drift ?? default;
        var samples = (echo?.Output as UdpEchoRunnerOutput)?.Samples ?? [];
        var received = samples.Count(s => s.Status is EchoStatus.Received or EchoStatus.Late);
        var lost = samples.LongCount(s => s.Status == EchoStatus.Lost);
        var seconds = echoSpec.Duration.TotalSeconds;
        var pps = (int)Math.Round(received / seconds);
        var jitterMs = latency?.Jitter.MeanMs ?? 0;
        var schedulingMs = drift.P99DriftNs / NanosecondsPerMillisecond;
        if (echo is null || received == 0)
        {
            issues.Add((Level.Red, "No echo came back on loopback"));
        }
        else
        {
            if (drift.Sent > 0)
            {
                var late = (double)drift.LateCount / drift.Sent;
                if (late > TrustBadgeEvaluator.DriftAmberFraction)
                {
                    issues.Add((late > TrustBadgeEvaluator.DriftRedFraction ? Level.Red : Level.Amber, "Schedule drift: " + DisplayText.PercentShort(late * 100) + " sent late"));
                }
            }

            if (lost > 0)
            {
                issues.Add((Level.Amber, "Loopback lost " + DisplayText.CountOf(lost, samples.Length) + " probes"));
            }

            if (pps < NetworkTesterDefaults.SelfTestMinPpsFraction * echoSpec.RatePps)
            {
                issues.Add((Level.Amber, "UDP reached " + DisplayText.Count(pps) + " of " + DisplayText.Count(echoSpec.RatePps) + " pps"));
            }
        }

        var throughput = tput?.Output is TcpThroughputRunnerOutput bound ? bound.WithRunFacts(null, tput.Report) : tput?.Output;
        var mbps = throughput?.ApplyTo(RunSummary.Empty, tput!.Report).Throughput?.Forward?.GoodputMbps ?? 0;
        if (mbps <= 0)
        {
            issues.Add((Level.Amber, "The loopback TCP test did not run"));
        }

        var level = issues.Count == 0 ? Level.Green : issues.Max(i => i.Level);
        var bindNote = IPAddress.IsLoopback(target) ? string.Empty : " (the bound address: still this PC)";
        return new SelfTestResult(
            _time.GetUtcNow(),
            LocalHelloFactory.AppVersion,
            _system.OsBuild,
            target + bindNote,
            latency?.Small.P99Ms.Value ?? 0,
            jitterMs,
            schedulingMs,
            Math.Max(jitterMs, schedulingMs),
            mbps,
            pps,
            lost,
            _system.PowerPlanName,
            _tcp.AutoTuningLevel,
            NicSpeeds(),
            level,
            [.. issues.OrderByDescending(i => i.Level).Select(i => i.Text)],
            peerSessions);
    }

    private static IReadOnlyList<NicSpeed> NicSpeeds()
    {
        try
        {
            return [.. NetworkInterface.GetAllNetworkInterfaces()
                .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
                .Select(n => new NicSpeed(n.Name, Math.Max(0, n.Speed)))];
        }
        catch (NetworkInformationException)
        {
            return [];
        }
    }

    private async Task StoreAsync(SelfTestResult result, string startedBy, CancellationToken ct)
    {
        await _settings.SetAsync(SettingKeys.SelfTestLastJson, ToJson(result), ct).ConfigureAwait(false);
        await _settings.SetAsync(SettingKeys.SelfTestLastAppVersion, result.AppVersion, ct).ConfigureAwait(false);
        await _settings.SetAsync(SettingKeys.SelfTestLastOsBuild, result.OsBuild, ct).ConfigureAwait(false);
        var (outcome, tone) = result.Level switch
        {
            Level.Green => (TrustBadgeEvaluator.AllGreen, OutcomeTone.Normal),
            Level.Amber => (result.Issues[0], OutcomeTone.Warn),
            _ => (result.Issues[0], OutcomeTone.Error),
        };
        var granted = DisplayText.Duration(NetworkTesterDefaults.SelfTestEchoDuration) + " echo at " + DisplayText.Count(NetworkTesterDefaults.SelfTestEchoRatePps)
            + " pps · " + DisplayText.Duration(NetworkTesterDefaults.SelfTestThroughputDuration) + " TCP, " + DisplayText.Count(NetworkTesterDefaults.SelfTestThroughputStreams) + " streams";
        await _activity.AppendAsync(
            new ActivityEntry(0, result.AtUtc, ActivityKind.SelfTest, "Self-test", LocalName(_options.CurrentValue), startedBy, granted, null, outcome, tone, null, null),
            ct).ConfigureAwait(false);
    }

    [LoggerMessage(EventId = 13100, Level = LogLevel.Information, Message = "Self-test: floor {FloorMs} ms, {Mbps} Mbit/s, {Pps} pps, {Level}")]
    private static partial void LogCompleted(ILogger logger, double floorMs, double mbps, int pps, Level level);

    [LoggerMessage(EventId = 13101, Level = LogLevel.Information, Message = "Self-test stopped; nothing stored")]
    private static partial void LogCancelled(ILogger logger);

    [LoggerMessage(EventId = 13102, Level = LogLevel.Information, Message = "Self-test due but not started: {Reason}")]
    private static partial void LogDeferred(ILogger logger, string reason);

    [LoggerMessage(EventId = 13103, Level = LogLevel.Warning, Message = "Self-test failed: {Error}; the last result is kept")]
    private static partial void LogFailed(ILogger logger, string error, Exception exception);

    [LoggerMessage(EventId = 13104, Level = LogLevel.Warning, Message = "Self-test: the {Kind} part failed: {Error}")]
    private static partial void LogPartFailed(ILogger logger, TestKind kind, string error, Exception exception);

    [LoggerMessage(EventId = 13105, Level = LogLevel.Warning, Message = "The stored self-test result could not be read ({Reason}); it counts as none")]
    private static partial void LogUnreadable(ILogger logger, string reason);

    [LoggerMessage(EventId = 13106, Level = LogLevel.Warning, Message = "Self-test: the {Kind} responder half did not end within the Stop budget")]
    private static partial void LogServeOutlived(ILogger logger, TestKind kind);

    /// <summary>One part's runner output and the responder's report (null when the responder half failed).</summary>
    private sealed record PartResult(TestRunnerOutput Output, ResponderReport? Report);

    /// <summary>The runners' samples are not shown anywhere: the self-test keeps only its result.</summary>
    private sealed class Progress : IProgress<RunSample>
    {
        public void Report(RunSample value)
        {
        }
    }
}
