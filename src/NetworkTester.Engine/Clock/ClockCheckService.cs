using Microsoft.Extensions.Logging;
using NetworkTester.Domain;
using NetworkTester.Domain.Clock;
using NetworkTester.Domain.Devices;
using NetworkTester.Engine.Hosting;
using NetworkTester.Engine.Persistence;
using NetworkTester.Engine.Platform;
using NetworkTester.Engine.Timing;

namespace NetworkTester.Engine.Clock;

/// <summary>
/// The clock check (FEATURES 2.3.11, M-19), engine component 400: a check at start, every 15 minutes, 5 s after a time
/// step and on Check now (one at a time); a 1 s loop feeds the <see cref="TimeStepDetector"/>. Each good SNTP check is
/// stored. The status is <see cref="ClockStatusEvaluator.Evaluate"/> over Windows' view, the own check, the peers' own
/// checks and evidence, and a step not yet followed by a good check. A failed or throwing check never ends the loop: it
/// becomes the failure text.
/// </summary>
public sealed partial class ClockCheckService : IClockCheckService, IEngineComponent, IDisposable
{
    private const string FallbackLocalName = "This device";
    private const string NoServerText = "No time server is configured on this PC.";

    private readonly TimeProvider _time;
    private readonly IMonotonicClock _clock;
    private readonly ITimeSyncStatusSource _source;
    private readonly ISntpQuery _sntp;
    private readonly IClockCheckStore _store;
    private readonly ISettingsStore _settings;
    private readonly IDeviceStore _devices;
    private readonly ILogger<ClockCheckService> _logger;
    private readonly Lock _lock = new();
    private readonly SemaphoreSlim _checking = new(1, 1);
    private readonly TimeStepDetector _detector = new();
    private readonly Dictionary<DeviceId, PeerClock> _peers = [];
    private WindowsTimeStatus _windows = WindowsTimeStatus.Unknown;
    private SntpMeasurement? _own;
    private string? _ownFailure;
    private string _server = string.Empty;
    private bool _serverFromWindows = true;
    private DateTimeOffset? _checkedUtc;
    private TimeStep? _unresolvedStep;
    private string _localName = FallbackLocalName;
    private CrossCheckOutcome _crossCheck = CrossCheckOutcome.None;
    private ClockStatus _current = ClockStatus.Unknown;
    private ClockCheckDetails _details = ClockCheckDetails.NotChecked;
    private DateTimeOffset _nextCheckUtc = DateTimeOffset.MinValue;
    private CancellationTokenSource? _stopping;
    private Task? _loop;

    internal ClockCheckService(
        TimeProvider time,
        IMonotonicClock clock,
        ITimeSyncStatusSource source,
        ISntpQuery sntp,
        IClockCheckStore store,
        ISettingsStore settings,
        IDeviceStore devices,
        ILogger<ClockCheckService> logger)
    {
        _time = time;
        _clock = clock;
        _source = source;
        _sntp = sntp;
        _store = store;
        _settings = settings;
        _devices = devices;
        _logger = logger;
    }

    public event EventHandler? Changed;

    public event EventHandler<TimeStepEventArgs>? TimeStepped;

    public ClockStatus Current
    {
        get
        {
            lock (_lock)
            {
                return _current;
            }
        }
    }

    public ClockCheckDetails Details
    {
        get
        {
            lock (_lock)
            {
                return _details;
            }
        }
    }

    public int Order => 400;

    public Task StartAsync(CancellationToken ct)
    {
        if (_loop is not null)
        {
            return Task.CompletedTask;
        }

        _stopping = new CancellationTokenSource();
        var token = _stopping.Token;
        _loop = Task.Run(() => RunAsync(token), CancellationToken.None);
        return Task.CompletedTask;
    }

    public async Task StopAsync(EngineStopReason reason, CancellationToken ct)
    {
        if (_stopping is not { } stopping || _loop is not { } loop)
        {
            return;
        }

        await stopping.CancelAsync().ConfigureAwait(false);
        await Task.WhenAny(loop, Task.Delay(NetworkTesterDefaults.StopWithin, CancellationToken.None)).ConfigureAwait(false);
        stopping.Dispose();
        _stopping = null;
        _loop = null;
    }

    public void Dispose()
    {
        _stopping?.Cancel();
        _stopping?.Dispose();
        _checking.Dispose();
    }

    /// <summary>The loop: a check at once, then every second a step check and, when due, the next check. Ends on <paramref name="ct"/>.</summary>
    public async Task RunAsync(CancellationToken ct)
    {
        try
        {
            await SeedFromStoreAsync(ct).ConfigureAwait(false);
            await CheckAsync(ct).ConfigureAwait(false);
            while (!ct.IsCancellationRequested)
            {
                await Task.Delay(NetworkTesterDefaults.ClockObserveInterval, _time, ct).ConfigureAwait(false);
                ObserveClock(_time.GetUtcNow(), _clock.NowNs());
                bool due;
                lock (_lock)
                {
                    due = _time.GetUtcNow() >= _nextCheckUtc;
                }

                if (due)
                {
                    await CheckAsync(ct).ConfigureAwait(false);
                }
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            LogLoopStopped(_logger);
        }
    }

    public async Task<ClockCheckDetails> CheckNowAsync(CancellationToken ct)
    {
        await CheckAsync(ct).ConfigureAwait(false);
        return Details;
    }

    public void ReportPeerEvidence(DeviceId peerId, PeerClockEvidence evidence)
    {
        ArgumentNullException.ThrowIfNull(evidence);
        lock (_lock)
        {
            var known = _peers.GetValueOrDefault(peerId);
            _peers[peerId] = new PeerClock(evidence.PeerName, evidence.PeerOwnCheck ?? known?.OwnCheck, evidence);
        }

        var estimate = evidence.Estimate;
        LogEvidence(_logger, evidence.PeerName, estimate.OffsetMs, estimate.BoundMs, estimate.DriftPpm, estimate.SampleCount);
        Recompute();
    }

    public void ReportPeerOwnCheck(DeviceId peerId, string peerName, SntpMeasurement? check)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(peerName);
        lock (_lock)
        {
            var known = _peers.GetValueOrDefault(peerId);
            _peers[peerId] = new PeerClock(peerName, check, known?.Evidence);
        }

        Recompute();
    }

    public ClockStatus StatusForPeer(DeviceId peerId, ClockStatus reportedByPeer)
    {
        ArgumentNullException.ThrowIfNull(reportedByPeer);
        lock (_lock)
        {
            return ClockStatusEvaluator.ForPeer(reportedByPeer, peerId, _crossCheck);
        }
    }

    /// <summary>One step check (the loop calls it every second); a step turns the status Red and brings the next check forward to 5 s.</summary>
    internal void ObserveClock(DateTimeOffset wallUtc, long monotonicNs)
    {
        TimeStep? step;
        lock (_lock)
        {
            step = _detector.Observe(wallUtc, monotonicNs);
            if (step is not null)
            {
                _unresolvedStep = step;
                var recheck = wallUtc + NetworkTesterDefaults.ClockRecheckAfterStep;
                _nextCheckUtc = recheck < _nextCheckUtc ? recheck : _nextCheckUtc;
            }
        }

        if (step is null)
        {
            return;
        }

        LogTimeStep(_logger, step.StepMs);
        Recompute();
        TimeStepped?.Invoke(this, new TimeStepEventArgs(step));
    }

    private async Task SeedFromStoreAsync(CancellationToken ct)
    {
        try
        {
            var latest = await _store.LatestAsync(ct).ConfigureAwait(false);
            if (latest is not null && latest.IsFreshAt(_time.GetUtcNow()))
            {
                var windows = ReadWindows();
                lock (_lock)
                {
                    _own ??= latest;
                    _windows = windows;
                }

                // The stored check shows while the first query is still out.
                Recompute();
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Engine cannot name the store's exception types; the first check fills the own check instead.
            var error = ex.GetType().Name;
            LogStoreFailed(_logger, error, ex);
        }
    }

    private async Task CheckAsync(CancellationToken ct)
    {
        await _checking.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            await CheckCoreAsync(ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            var error = ex.GetType().Name;
            LogCheckFailed(_logger, error, ex);
            lock (_lock)
            {
                _own = null;
                _ownFailure = FailedText(error);
                _checkedUtc = _time.GetUtcNow();
                _nextCheckUtc = _time.GetUtcNow() + NetworkTesterDefaults.ClockCheckInterval;
            }

            Recompute();
        }
        finally
        {
            _checking.Release();
        }
    }

    private async Task CheckCoreAsync(CancellationToken ct)
    {
        var windows = ReadWindows();
        var settings = await _settings.GetAllAsync(ct).ConfigureAwait(false);
        var local = await _devices.GetLocalAsync(ct).ConfigureAwait(false);
        var overrideServer = settings.TryGetValue(SettingKeys.ClockTimeServerOverride, out var value) && !string.IsNullOrWhiteSpace(value) ? value.Trim() : null;
        var server = overrideServer ?? _source.ConfiguredTimeServer() ?? windows.Source;
        var result = string.IsNullOrWhiteSpace(server) ? SntpQueryResult.Failed(NoServerText) : await QueryAsync(server, ct).ConfigureAwait(false);
        if (result.Measurement is { } measurement)
        {
            try
            {
                await _store.AppendAsync(measurement, ct).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                var error = ex.GetType().Name;
                LogStoreFailed(_logger, error, ex);
            }
        }

        var now = _time.GetUtcNow();
        lock (_lock)
        {
            _windows = windows;
            _server = server ?? string.Empty;
            _serverFromWindows = overrideServer is null;
            _localName = local?.Name ?? FallbackLocalName;
            _own = result.Measurement;
            _ownFailure = result.FailureText;
            _checkedUtc = now;
            _nextCheckUtc = now + NetworkTesterDefaults.ClockCheckInterval;
            if (_unresolvedStep is { } step && result.Measurement is { } good && good.AtUtc > step.AtUtc)
            {
                _unresolvedStep = null;
            }
        }

        if (result.FailureText is { } failure)
        {
            LogNoOwnCheck(_logger, failure);
        }

        Recompute();
    }

    /// <summary>The SNTP query; one that throws is a failed check with the exception's type as the reason, never the end of the loop.</summary>
    private async Task<SntpQueryResult> QueryAsync(string server, CancellationToken ct)
    {
        try
        {
            return await _sntp.QueryAsync(server, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            var error = ex.GetType().Name;
            LogCheckFailed(_logger, error, ex);
            return SntpQueryResult.Failed(FailedText(error));
        }
    }

    private static string FailedText(string error) => "The clock check failed (" + error + ").";

    private WindowsTimeStatus ReadWindows()
    {
        try
        {
            return _source.Read();
        }
        catch (Exception ex)
        {
            // A platform read that throws is "not known": the status stays Amber at best (contracts.md § 8).
            var error = ex.GetType().Name;
            LogWindowsUnreadable(_logger, error, ex);
            return WindowsTimeStatus.Unknown;
        }
    }

    private void Recompute()
    {
        bool changed;
        bool statusChanged;
        ClockStatus current;
        lock (_lock)
        {
            var now = _time.GetUtcNow();
            IReadOnlyList<PeerClockEvidence> evidence =
            [
                .. _peers.Where(p => p.Value.Evidence is not null)
                    .Select(p => p.Value.Evidence! with { PeerId = p.Key, PeerName = p.Value.Name, PeerOwnCheck = p.Value.OwnCheck }),
            ];
            var crossCheck = ClockStatusEvaluator.CrossCheck(_localName, _own, evidence, now);
            var crossCheckChanged = !crossCheck.SameAs(_crossCheck);
            _crossCheck = crossCheck;
            var inputs = new ClockInputs(_windows, _own, _ownFailure, _crossCheck, _unresolvedStep, _localName, _server, now)
            {
                TimeZone = _time.LocalTimeZone,
            };
            var status = ClockStatusEvaluator.Evaluate(inputs) with { OwnCheck = _own };
            statusChanged = status.Kind != _current.Kind
                || !string.Equals(status.Reason, _current.Reason, StringComparison.Ordinal)
                || Rounded(status.BoundMs) != Rounded(_current.BoundMs);

            // A new own check must reach the peers in PeerStatus (their copy goes stale after 30 min), and a new
            // cross-check outcome can turn a peer's Clock cell Red while this device's status stays the same.
            changed = statusChanged || crossCheckChanged || status.OwnCheck?.AtUtc != _current.OwnCheck?.AtUtc;
            _current = status;
            current = status;
            _details = new ClockCheckDetails(status, _windows, _own, _ownFailure, _server, _serverFromWindows, _crossCheck, _checkedUtc);
        }

        if (statusChanged)
        {
            LogStatus(_logger, current.StripText, current.Reason ?? string.Empty);
        }

        if (changed)
        {
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    private static double? Rounded(double? ms) => ms is { } value ? Math.Round(value, 1, MidpointRounding.AwayFromZero) : null;

    [LoggerMessage(EventId = 12001, Level = LogLevel.Information, Message = "Clock: no own check ({Failure})")]
    private static partial void LogNoOwnCheck(ILogger logger, string failure);

    [LoggerMessage(EventId = 12002, Level = LogLevel.Warning, Message = "Clock check failed: {Error}")]
    private static partial void LogCheckFailed(ILogger logger, string error, Exception exception);

    [LoggerMessage(EventId = 12003, Level = LogLevel.Warning, Message = "Clock: the clock stepped by {StepMs} ms")]
    private static partial void LogTimeStep(ILogger logger, double stepMs);

    [LoggerMessage(EventId = 12004, Level = LogLevel.Information, Message = "Clock cross-check with {Peer}: offset {OffsetMs} ms ± {BoundMs} ms, drift {DriftPpm} ppm from {Count} probes")]
    private static partial void LogEvidence(ILogger logger, string peer, double offsetMs, double boundMs, double driftPpm, int count);

    [LoggerMessage(EventId = 12005, Level = LogLevel.Warning, Message = "Clock: the clock check could not be stored or read: {Error}")]
    private static partial void LogStoreFailed(ILogger logger, string error, Exception exception);

    [LoggerMessage(EventId = 12006, Level = LogLevel.Warning, Message = "Clock: Windows' time status could not be read: {Error}")]
    private static partial void LogWindowsUnreadable(ILogger logger, string error, Exception exception);

    [LoggerMessage(EventId = 12008, Level = LogLevel.Information, Message = "{Status} {Reason}")]
    private static partial void LogStatus(ILogger logger, string status, string reason);

    [LoggerMessage(EventId = 12007, Level = LogLevel.Debug, Message = "Clock check loop stopped")]
    private static partial void LogLoopStopped(ILogger logger);

    private sealed record PeerClock(string Name, SntpMeasurement? OwnCheck, PeerClockEvidence? Evidence);
}
