using System.Collections.Concurrent;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NetworkTester.Domain;
using NetworkTester.Domain.Devices;
using NetworkTester.Domain.Latency;
using NetworkTester.Domain.Profiles;
using NetworkTester.Domain.Specs;
using NetworkTester.Engine.Clock;
using NetworkTester.Engine.Hosting;
using NetworkTester.Engine.Peers;
using NetworkTester.Engine.Persistence;
using NetworkTester.Engine.Platform;
using NetworkTester.Engine.Runners.UdpEcho;
using NetworkTester.Engine.Runs;
using NetworkTester.Engine.Sessions;
using NetworkTester.Engine.Timing;
using NetworkTester.Protocol.Messages;

namespace NetworkTester.Engine.Monitoring;

/// <summary>
/// Continuous monitoring (FEATURES 2.4, M-22), engine component 500. For every pair this device is the designated
/// initiator of (the peer link's designated dialler) a <see cref="PairMonitor"/> runs while both sides keep "Continuous
/// monitoring" ticked, the link is up, the peer's app runs and no Latency run holds the pair (it stops within a second
/// of one and resumes on the next minute boundary after it). The service records the gaps no single monitor can see -
/// "app closed at &lt;device&gt;" (a peer's Bye, this app's own close, a reboot), "measuring host down" (suspend, a stalled
/// wall clock, the boot), "Latency run in progress" and "under load" - keeps each pair's live summary for the Devices
/// row, shares every finished minute with the peer (§8 Q1), pre-ticks "Metered link" from Windows, and answers link
/// detail's <see cref="GetHistoryAsync"/>. Monitoring writes no listed Runs row and no Activity row.
/// </summary>
public sealed partial class MonitoringService : IMonitoringService, IEngineComponent, IAsyncDisposable
{
    internal const string LatencyRunInProgress = "Latency run in progress";
    private const string AppClosedLabel = "app closed";
    private const string MonitoringOffLabel = "monitoring turned off";
    private const string LinkDownLabel = "peer link down";
    private static readonly TimeSpan s_tickEvery = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan s_rebootLookBack = TimeSpan.FromDays(1);

    private readonly PeerLinkManager _links;
    private readonly PeerDirectory _directory;
    private readonly IDeviceStore _devices;
    private readonly IRunCoordinator _runs;
    private readonly RunRegistry _registry;
    private readonly IRollupStore _rollups;
    private readonly IGapStore _gapStore;
    private readonly IRunStore _runStore;
    private readonly IRawSampleGate _rawGate;
    private readonly INetworkCostInfo _cost;
    private readonly IServiceProvider _services;
    private readonly LiveLinkBoard _board;
    private readonly PeerLinkMonitoringLink _link;
    private readonly IMonotonicClock _monotonic;
    private readonly TimeProvider _time;
    private readonly ILogger<MonitoringService> _logger;
    private readonly GapRecorder _gaps;
    private readonly SemaphoreSlim _evaluate = new(1, 1);
    private readonly ConcurrentDictionary<DeviceId, PairMonitor> _monitors = new();
    private readonly ConcurrentDictionary<DeviceId, DateTimeOffset> _refusedUntil = new();
    private readonly ConcurrentDictionary<DeviceId, int> _loads = new();
    private readonly ConcurrentDictionary<DeviceId, int> _sharedRate = new();
    private readonly ConcurrentDictionary<DeviceId, bool> _connected = new();
    private ITimer? _tick;
    private ITimer? _meteredTimer;
    private DateTimeOffset? _lastTickUtc;
    private DateTimeOffset? _lastStepUtc;
    private string _localName = string.Empty;
    private volatile bool _running;

    internal MonitoringService(
        PeerLinkManager links,
        PeerDirectory directory,
        IDeviceStore devices,
        IRunCoordinator runs,
        RunRegistry registry,
        ResponderSessionHost responder,
        IRollupStore rollups,
        IGapStore gaps,
        IRunStore runStore,
        IRawSampleGate rawGate,
        IPowerEventsSource power,
        INetworkCostInfo cost,
        IServiceProvider services,
        IClockCheckService clock,
        LiveLinkBoard board,
        MonitoringPeerLinkHandler handler,
        IMonotonicClock monotonic,
        TimeProvider time,
        ILogger<MonitoringService> logger)
    {
        _links = links;
        _directory = directory;
        _devices = devices;
        _runs = runs;
        _registry = registry;
        _rollups = rollups;
        _gapStore = gaps;
        _runStore = runStore;
        _rawGate = rawGate;
        _cost = cost;
        _services = services;
        _board = board;
        _link = new PeerLinkMonitoringLink(links, handler);
        _monotonic = monotonic;
        _time = time;
        _logger = logger;
        _gaps = new GapRecorder(gaps, logger);

        directory.Changed += (_, _) => EvaluateQuietly();
        links.FactsChanged += (_, e) => _ = OnFactsChangedAsync(e.Facts);
        registry.Changed += (_, peer) => _ = OnRegistryChangedAsync(peer);
        runs.RunStarted += (_, e) => OnRunStarted(e);
        runs.RunEnded += (_, e) => OnRunEnded(e);
        responder.SessionStarted += (_, e) => OnSessionStarted(e);
        responder.SessionEnded += (_, e) => OnSessionEnded(e);
        power.PowerEvent += (_, e) => _ = OnPowerEventAsync(e);
        clock.TimeStepped += (_, e) => OnTimeStepped(e);
        handler.MinuteReceived += (_, e) => _ = OnSharedMinuteAsync(e);
    }

    public int Order => 500;

    /// <summary>False in the loopback tests that do not test monitoring: no pair is monitored, gaps are still recorded.</summary>
    internal bool AutoStart { get; set; } = true;

    /// <summary>Tests only: the first segment starts this long after the monitor does, not on the next minute boundary.</summary>
    internal TimeSpan? FirstStartDelay { get; set; }

    /// <summary>Tests only: every segment lasts this long instead of ending on the next whole hour.</summary>
    internal TimeSpan? SegmentLength { get; set; }

    /// <summary>The boot time is now minus this (Windows' tick count); tests replace it.</summary>
    internal Func<TimeSpan> Uptime { get; set; } = () => TimeSpan.FromMilliseconds(Environment.TickCount64);

    internal PairMonitor? MonitorOf(DeviceId peer) => _monitors.GetValueOrDefault(peer);

    public bool IsPausedFor(DeviceId peerId, out string? reason)
    {
        var paused = _registry.HasLatencyRun(peerId);
        reason = paused ? LatencyRunInProgress : null;
        return paused;
    }

    public async Task<LinkHistory> GetHistoryAsync(DeviceId peerId, DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken ct)
    {
        if (toUtc <= fromUtc)
        {
            throw new ArgumentOutOfRangeException(nameof(toUtc), "A history range ends after it starts.");
        }

        var local = await _devices.GetLocalAsync(ct).ConfigureAwait(false) ?? throw new InvalidOperationException("This device has no identity yet.");
        var peer = await _devices.FindPeerAsync(peerId, ct).ConfigureAwait(false) ?? throw new KeyNotFoundException($"No paired device {peerId}.");
        var rollups = await _rollups.ListAsync(peerId, fromUtc, toUtc, ct).ConfigureAwait(false);
        var gaps = await _gapStore.ListAsync(peerId, fromUtc, toUtc, ct).ConfigureAwait(false);
        var here = PeerLinkManager.IsDesignatedDialler(local, peer);
        var throughput = await LastThroughputAsync(peerId, ct).ConfigureAwait(false);
        var rate = here
            ? MonitorOf(peerId)?.LastGrant?.RatePps ?? await OwnRateAsync(peerId, ct).ConfigureAwait(false)
            : _sharedRate.TryGetValue(peerId, out var shared) ? shared : InferredRate(rollups);
        return LinkHistoryBuilder.Build(peerId, fromUtc, toUtc, rollups, gaps, throughput, here ? local.Name : peer.Name, rate, here);
    }

    public async Task StartAsync(CancellationToken ct)
    {
        if (_running)
        {
            return;
        }

        var now = _time.GetUtcNow();
        var local = await _devices.GetLocalAsync(ct).ConfigureAwait(false);
        _localName = local?.Name ?? string.Empty;
        var peers = await _devices.ListPeersAsync(includeRevoked: false, ct).ConfigureAwait(false);
        if (local is not null)
        {
            await RecordStartGapsAsync(local, peers, now, ct).ConfigureAwait(false);
        }

        foreach (var peer in peers)
        {
            await RefreshLiveAsync(peer.Id, ct).ConfigureAwait(false);
        }

        _running = true;
        _lastTickUtc = now;
        _tick = _time.CreateTimer(_ => _ = OnTickAsync(_time.GetUtcNow()), null, s_tickEvery, s_tickEvery);
        _meteredTimer = _time.CreateTimer(_ => _ = CheckMeteredQuietlyAsync(), null, NetworkTesterDefaults.MeteredRecheckInterval, NetworkTesterDefaults.MeteredRecheckInterval);
        await EvaluateAsync(ct).ConfigureAwait(false);
    }

    /// <summary>App close: every monitored pair gets "app closed at &lt;this device&gt;" (closed at the next start), then the monitors stop.</summary>
    public async Task StopAsync(EngineStopReason reason, CancellationToken ct)
    {
        if (!_running)
        {
            return;
        }

        _running = false;
        _tick?.Dispose();
        _meteredTimer?.Dispose();
        var now = _time.GetUtcNow();
        var monitors = _monitors.Values.ToList();
        _monitors.Clear();
        foreach (var monitor in monitors)
        {
            await _gaps.OpenAsync(monitor.Peer, GapKind.AppClosed, now, monitor.LocalName, ct).ConfigureAwait(false);
        }

        await Task.WhenAll(monitors.Select(m => StopMonitorAsync(m, AppClosedLabel))).ConfigureAwait(false);
    }

    public async ValueTask DisposeAsync()
    {
        await StopAsync(EngineStopReason.AppClosing, CancellationToken.None).ConfigureAwait(false);
        _gaps.Dispose();
        _evaluate.Dispose();
    }

    /// <summary>
    /// The 1 s tick: a wall clock that jumped more than 3 s past the expected second means this process did not run -
    /// the PC slept - so the span is "measuring host down", never an outage (G2); then each monitor writes its due minutes.
    /// </summary>
    internal async Task OnTickAsync(DateTimeOffset nowUtc)
    {
        try
        {
            if (_lastTickUtc is { } last && nowUtc - last > s_tickEvery + NetworkTesterDefaults.MonitoringStallThreshold
                && !(_lastStepUtc is { } step && step > last))
            {
                await _gaps.RecordAsync(null, GapKind.HostDown, last, nowUtc, _localName, CancellationToken.None).ConfigureAwait(false);
            }

            _lastTickUtc = nowUtc;
            foreach (var monitor in _monitors.Values)
            {
                monitor.Tick(nowUtc);
            }
        }
        catch (Exception ex) when (ex is not ObjectDisposedException)
        {
            // Engine cannot name the store's exception types; the next tick goes on.
            var error = ex.GetType().Name;
            LogTickFailed(_logger, error, ex);
        }
    }

    /// <summary>Starts, restarts (rate change, ended) or stops the monitor of every pair; serialised.</summary>
    internal async Task EvaluateAsync(CancellationToken ct)
    {
        if (!_running)
        {
            return;
        }

        await _evaluate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            var local = await _devices.GetLocalAsync(ct).ConfigureAwait(false);
            if (local is null || !_running)
            {
                return;
            }

            var now = _time.GetUtcNow();
            var views = _directory.Peers.Where(v => !v.Peer.IsRevoked).ToList();
            foreach (var view in views)
            {
                await EvaluatePeerAsync(local, view, now).ConfigureAwait(false);
            }

            foreach (var gone in _monitors.Keys.Where(id => views.All(v => v.Peer.Id != id)).ToList())
            {
                if (_monitors.TryRemove(gone, out var monitor))
                {
                    await StopMonitorAsync(monitor, MonitoringOffLabel).ConfigureAwait(false);
                }
            }
        }
        finally
        {
            _evaluate.Release();
        }
    }

    private static int InferredRate(IReadOnlyList<MinuteRollup> rollups) =>
        rollups.Any(r => !r.IsHourly && r.Sent > NetworkTesterDefaults.MonitoringMeteredRatePps * 60 * 2)
            ? NetworkTesterDefaults.MonitoringRatePps
            : rollups.Count > 0 ? NetworkTesterDefaults.MonitoringMeteredRatePps : NetworkTesterDefaults.MonitoringRatePps;

    private static int RateFor(LinkSettings link) =>
        link.Metered ? NetworkTesterDefaults.MonitoringMeteredRatePps : NetworkTesterDefaults.MonitoringRatePps;

    private async Task EvaluatePeerAsync(LocalDevice local, PeerView view, DateTimeOffset now)
    {
        var peer = view.Peer;
        var (want, label) = Want(local, view, now);
        var rate = RateFor(view.Link);
        if (_monitors.TryGetValue(peer.Id, out var current) && (!want || current.RatePps != rate || current.Completion.IsCompleted))
        {
            _monitors.TryRemove(peer.Id, out _);
            if (current.Completion.IsCompleted && current.Refusal is not null)
            {
                _refusedUntil[peer.Id] = now + NetworkTesterDefaults.MonitoringRetryAfterRefusal;
            }

            await StopMonitorAsync(current, want ? null : label).ConfigureAwait(false);
            current = null;
            (want, _) = Want(local, view, now);
        }

        if (!want || current is not null)
        {
            return;
        }

        var monitor = new PairMonitor(Context(), peer.Id, local.Name, peer.Name, rate, rollup => OnOwnMinuteAsync(peer.Id, rollup, rate));
        if (!_monitors.TryAdd(peer.Id, monitor))
        {
            await monitor.DisposeAsync().ConfigureAwait(false);
            return;
        }

        if (_loads.GetValueOrDefault(peer.Id) > 0)
        {
            monitor.MarkUnderLoad(now);
        }

        monitor.Start();
        _ = monitor.Completion.ContinueWith(_ => EvaluateQuietly(), CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
        LogStarted(_logger, peer.Name, rate);
    }

    /// <summary>The M-22 / PRP 14 "who monitors, and when" rule, and the label of a stop it causes.</summary>
    private (bool Want, string? Label) Want(LocalDevice local, PeerView view, DateTimeOffset now)
    {
        var peer = view.Peer;
        if (!AutoStart || peer.IsRevoked || !PeerLinkManager.IsDesignatedDialler(local, peer))
        {
            return (false, MonitoringOffLabel);
        }

        if (_registry.HasLatencyRun(peer.Id))
        {
            return (false, LatencyRunInProgress);
        }

        var facts = _links.FactsOf(peer.Id);
        if (!view.Link.MonitoringEnabled || facts.LastPeerStatus?.Monitoring == false)
        {
            return (false, MonitoringOffLabel);
        }

        if (!_links.IsConnected(peer.Id) || view.Status.Reachability == Reachability.NotRunning)
        {
            return (false, LinkDownLabel);
        }

        return _refusedUntil.TryGetValue(peer.Id, out var until) && until > now ? (false, MonitoringOffLabel) : (true, null);
    }

    private PairMonitorContext Context() => new(
        _link,
        RunSegmentAsync,
        _monotonic,
        _time,
        _rollups,
        _runStore,
        _rawGate,
        _gaps,
        _board,
        _logger)
    {
        FirstStartDelay = FirstStartDelay,
        SegmentLength = SegmentLength,
    };

    /// <summary>PRP 09's echo core without the measurement mode (a test's fake runner as it is).</summary>
    private Task<TestRunnerOutput> RunSegmentAsync(UdpEchoSpec spec, ITestSession session, IProgress<RunSample> progress, CancellationToken ct)
    {
        var runner = _services.GetRequiredKeyedService<ITestRunner>(TestKind.UdpEcho);
        return runner is UdpEchoRunner echo ? echo.RunMonitoringAsync(spec, session, progress, ct) : runner.RunAsync(spec, session, progress, ct);
    }

    private async Task StopMonitorAsync(PairMonitor monitor, string? label)
    {
        await monitor.StopAsync(label).ConfigureAwait(false);
        _board.SetEchoActive(monitor.Peer, null);
        LogStoppedMonitor(_logger, monitor.PeerName, label ?? "restart");
    }

    private async Task RestartAllAsync()
    {
        foreach (var monitor in _monitors.Values.ToList())
        {
            if (_monitors.TryRemove(monitor.Peer, out _))
            {
                await StopMonitorAsync(monitor, null).ConfigureAwait(false);
            }
        }

        await EvaluateAsync(CancellationToken.None).ConfigureAwait(false);
    }

    /// <summary>A finished minute of this device's own monitoring: shared with the peer (§8 Q1), then the live values.</summary>
    private async Task OnOwnMinuteAsync(DeviceId peer, MinuteRollup rollup, int requestedRate)
    {
        var rate = MonitorOf(peer)?.LastGrant?.RatePps ?? requestedRate;
        await _links.TrySendAsync(peer, MessageTypes.MonitoringMinute, MonitoringPeerLinkHandler.ToBody(rollup, rate), CancellationToken.None).ConfigureAwait(false);
        await RefreshLiveAsync(peer, CancellationToken.None).ConfigureAwait(false);
    }

    private async Task OnSharedMinuteAsync(MinuteReceivedEventArgs e)
    {
        _sharedRate[e.Peer] = e.RatePps;
        try
        {
            await RefreshLiveAsync(e.Peer, CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not ObjectDisposedException)
        {
            var error = ex.GetType().Name;
            LogTickFailed(_logger, error, ex);
        }
    }

    /// <summary>The Devices row's live values for the pair (own or shared minutes) and the last throughput run.</summary>
    private async Task RefreshLiveAsync(DeviceId peer, CancellationToken ct)
    {
        var now = _time.GetUtcNow();
        var local = await _devices.GetLocalAsync(ct).ConfigureAwait(false);
        var row = await _devices.FindPeerAsync(peer, ct).ConfigureAwait(false);
        if (local is null || row is null)
        {
            return;
        }

        var rollups = await _rollups.ListAsync(peer, now - NetworkTesterDefaults.MonitoringLiveMaxAge, now.AddMinutes(1), ct).ConfigureAwait(false);
        var throughput = await LastThroughputAsync(peer, ct).ConfigureAwait(false);
        var measuredBy = PeerLinkManager.IsDesignatedDialler(local, row) ? local.Name : row.Name;
        _board.SetLive(peer, LiveSummaryCalculator.Compute(rollups, throughput, now, measuredBy));
    }

    /// <summary>The newest Throughput or Commission link run of the pair (newest first, PRP 05) and its two directions, this device → peer first.</summary>
    private async Task<LiveSummaryCalculator.LastThroughput?> LastThroughputAsync(DeviceId peer, CancellationToken ct)
    {
        var runs = await _runStore.ListForPeerAsync(peer, DateTimeOffset.MinValue, _time.GetUtcNow().AddMinutes(1), ct).ConfigureAwait(false);
        foreach (var item in runs.Where(r => r.Profile is ProfileKind.Throughput or ProfileKind.CommissionLink))
        {
            if (await _runStore.GetAsync(item.RunId, ct).ConfigureAwait(false) is { Summary.Throughput: { } throughput } run)
            {
                // Forward / reverse from THIS device's side (this device → peer first, PRP 19): a run the peer started is stored
                // here as the responder's copy, whose forward direction is peer → this device.
                var (toPeer, fromPeer) = run.IsInitiator ? (throughput.Forward, throughput.Reverse) : (throughput.Reverse, throughput.Forward);
                return new LiveSummaryCalculator.LastThroughput(run.EndedUtc ?? run.StartedUtc, toPeer?.GoodputMbps, fromPeer?.GoodputMbps);
            }
        }

        return null;
    }

    private async Task<int> OwnRateAsync(DeviceId peer, CancellationToken ct) =>
        RateFor(await _devices.GetLinkSettingsAsync(peer, ct).ConfigureAwait(false));

    /// <summary>
    /// At start: gaps a previous run left open end (at the boot when they began before it). A pair whose last minute ended
    /// before this PC booted, with no "app closed" of ours covering it, gets "measuring host down" to the boot and "app
    /// closed at &lt;this device&gt;" from the boot to now (the PC restarted under the app).
    /// </summary>
    private async Task RecordStartGapsAsync(LocalDevice local, IReadOnlyList<PeerDevice> peers, DateTimeOffset now, CancellationToken ct)
    {
        var boot = now - Uptime();
        var orphans = await _gaps.CloseOrphansAsync(peers.Select(p => p.Id), boot, now, ct).ConfigureAwait(false);
        DateTimeOffset? hostDownFrom = null;
        var restarted = new List<DeviceId>();
        foreach (var peer in peers.Where(p => PeerLinkManager.IsDesignatedDialler(local, p)))
        {
            var recent = await _rollups.ListAsync(peer.Id, now - s_rebootLookBack, now, ct).ConfigureAwait(false);
            if (recent.Count == 0)
            {
                continue;
            }

            var lastEnd = recent[^1].MinuteUtc.AddMinutes(1);
            var covered = orphans.Any(g => g.PeerId == peer.Id && g.Kind == GapKind.AppClosed && g.StartUtc >= lastEnd.AddMinutes(-1));
            if (lastEnd < boot && !covered)
            {
                hostDownFrom = hostDownFrom is { } from && from > lastEnd ? from : lastEnd;
                restarted.Add(peer.Id);
            }
        }

        if (hostDownFrom is { } start)
        {
            await _gaps.RecordAsync(null, GapKind.HostDown, start, boot, local.Name, ct).ConfigureAwait(false);
            foreach (var peer in restarted)
            {
                await _gaps.RecordAsync(peer, GapKind.AppClosed, boot, now, local.Name, ct).ConfigureAwait(false);
            }
        }
    }

    private async Task OnFactsChangedAsync(PeerLinkFacts? facts)
    {
        if (!_running)
        {
            return;
        }

        try
        {
            if (facts is not null)
            {
                var name = _directory.Peers.FirstOrDefault(v => v.Peer.Id == facts.Peer)?.Peer.Name;
                if (!facts.Connected && facts.LastByeReason == PeerLinkFacts.AppClosing && facts.ByeUtc is { } bye)
                {
                    await _gaps.OpenAsync(facts.Peer, GapKind.AppClosed, bye, name, CancellationToken.None).ConfigureAwait(false);
                }

                var wasConnected = _connected.TryGetValue(facts.Peer, out var before) && before;
                _connected[facts.Peer] = facts.Connected;
                if (facts.Connected)
                {
                    await _gaps.CloseAsync(facts.Peer, GapKind.AppClosed, _time.GetUtcNow(), CancellationToken.None).ConfigureAwait(false);
                    if (!wasConnected)
                    {
                        await CheckMeteredAsync(facts.Peer).ConfigureAwait(false);
                    }
                }
            }

            await EvaluateAsync(CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not ObjectDisposedException)
        {
            var error = ex.GetType().Name;
            LogTickFailed(_logger, error, ex);
        }
    }

    /// <summary>A Latency run on the pair (either role) starts or ends: "Latency run in progress" opens or closes, monitoring stops or resumes.</summary>
    private async Task OnRegistryChangedAsync(DeviceId peer)
    {
        try
        {
            var now = _time.GetUtcNow();
            if (_registry.HasLatencyRun(peer))
            {
                await _gaps.OpenAsync(peer, GapKind.LatencyRun, now, null, CancellationToken.None).ConfigureAwait(false);
            }
            else
            {
                await _gaps.CloseAsync(peer, GapKind.LatencyRun, now, CancellationToken.None).ConfigureAwait(false);
            }

            await EvaluateAsync(CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not ObjectDisposedException)
        {
            var error = ex.GetType().Name;
            LogTickFailed(_logger, error, ex);
        }
    }

    private void OnRunStarted(RunSessionEventArgs e)
    {
        if (e.Profile is ProfileKind.Throughput or ProfileKind.CommissionLink)
        {
            _ = ChangeLoadAsync(e.Peer, +1);
        }
    }

    private void OnRunEnded(RunSessionEventArgs e)
    {
        if (e.Profile is ProfileKind.Throughput or ProfileKind.CommissionLink)
        {
            _ = ChangeLoadAsync(e.Peer, -1);
        }
    }

    private void OnSessionStarted(ResponderSessionEventArgs e)
    {
        if (e.Kind == TestKind.TcpThroughput)
        {
            _ = ChangeLoadAsync(e.Peer, +1);
        }
    }

    private void OnSessionEnded(ResponderSessionEventArgs e)
    {
        if (e.Kind == TestKind.TcpThroughput)
        {
            _ = ChangeLoadAsync(e.Peer, -1);
        }
    }

    /// <summary>
    /// A throughput test on the pair (either role; §8 Q5: this pair only) begins or ends: its minutes are "under load",
    /// excluded from the baseline, with an UnderLoad gap. A run's end also refreshes the row's last throughput.
    /// </summary>
    private async Task ChangeLoadAsync(DeviceId peer, int delta)
    {
        try
        {
            var now = _time.GetUtcNow();
            var count = _loads.AddOrUpdate(peer, Math.Max(0, delta), (_, c) => Math.Max(0, c + delta));
            if (delta > 0 && count == 1)
            {
                MonitorOf(peer)?.MarkUnderLoad(now);
                await _gaps.OpenAsync(peer, GapKind.UnderLoad, now, null, CancellationToken.None).ConfigureAwait(false);
            }
            else if (delta < 0 && count == 0)
            {
                MonitorOf(peer)?.EndUnderLoad(now);
                await _gaps.CloseAsync(peer, GapKind.UnderLoad, now, CancellationToken.None).ConfigureAwait(false);
                await RefreshLiveAsync(peer, CancellationToken.None).ConfigureAwait(false);
            }
        }
        catch (Exception ex) when (ex is not ObjectDisposedException)
        {
            var error = ex.GetType().Name;
            LogTickFailed(_logger, error, ex);
        }
    }

    /// <summary>Suspend opens "measuring host down" (device-wide), resume closes it and restarts every monitor (its sessions expired).</summary>
    private async Task OnPowerEventAsync(PowerEventArgs e)
    {
        try
        {
            switch (e.Kind)
            {
                case PowerEventKind.Suspend or PowerEventKind.Shutdown:
                    await _gaps.OpenAsync(null, GapKind.HostDown, e.AtUtc, _localName, CancellationToken.None).ConfigureAwait(false);
                    break;
                case PowerEventKind.Resume:
                    await _gaps.CloseAsync(null, GapKind.HostDown, e.AtUtc, CancellationToken.None).ConfigureAwait(false);
                    _lastTickUtc = e.AtUtc;
                    await RestartAllAsync().ConfigureAwait(false);
                    break;
            }
        }
        catch (Exception ex) when (ex is not ObjectDisposedException)
        {
            var error = ex.GetType().Name;
            LogTickFailed(_logger, error, ex);
        }
    }

    /// <summary>PRP 12's time step: the minutes in progress are written and every segment starts again on the next boundary (G5).</summary>
    private void OnTimeStepped(TimeStepEventArgs e)
    {
        _lastStepUtc = e.Step.AtUtc;
        _ = RestartQuietlyAsync();
    }

    private async Task RestartQuietlyAsync()
    {
        try
        {
            await RestartAllAsync().ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not ObjectDisposedException)
        {
            var error = ex.GetType().Name;
            LogTickFailed(_logger, error, ex);
        }
    }

    /// <summary>FEATURES 2.1: "Metered link" pre-ticked when Windows says the route to the peer is metered (false → true only).</summary>
    private async Task CheckMeteredAsync(DeviceId peer)
    {
        if (_link.RemoteAddressOf(peer) is not { } address)
        {
            return;
        }

        var metered = await Task.Run(() => _cost.IsMetered(address)).ConfigureAwait(false);
        var link = await _devices.GetLinkSettingsAsync(peer, CancellationToken.None).ConfigureAwait(false);
        if (MeteredPreTick.Apply(link, metered) is { } updated)
        {
            await _directory.SaveLinkSettingsAsync(updated, CancellationToken.None).ConfigureAwait(false);
        }
    }

    private async Task CheckMeteredQuietlyAsync()
    {
        try
        {
            foreach (var peer in _connected.Where(p => p.Value).Select(p => p.Key).ToList())
            {
                await CheckMeteredAsync(peer).ConfigureAwait(false);
            }
        }
        catch (Exception ex) when (ex is not ObjectDisposedException)
        {
            var error = ex.GetType().Name;
            LogTickFailed(_logger, error, ex);
        }
    }

    private void EvaluateQuietly() => _ = EvaluateQuietlyAsync();

    private async Task EvaluateQuietlyAsync()
    {
        try
        {
            await EvaluateAsync(CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not ObjectDisposedException)
        {
            var error = ex.GetType().Name;
            LogTickFailed(_logger, error, ex);
        }
        catch (ObjectDisposedException)
        {
            // The engine is shutting down: nothing to monitor any more.
        }
    }

    [LoggerMessage(EventId = 14040, Level = LogLevel.Information, Message = "Monitoring of {Peer} started at {RatePps} pps")]
    private static partial void LogStarted(ILogger logger, string peer, int ratePps);

    [LoggerMessage(EventId = 14041, Level = LogLevel.Information, Message = "Monitoring of {Peer} stopped ({Label})")]
    private static partial void LogStoppedMonitor(ILogger logger, string peer, string label);

    [LoggerMessage(EventId = 14042, Level = LogLevel.Warning, Message = "Monitoring could not update its state: {Error}")]
    private static partial void LogTickFailed(ILogger logger, string error, Exception exception);
}
