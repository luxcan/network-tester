using System.Diagnostics.CodeAnalysis;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NetworkTester.App.Features.RunDetail;
using NetworkTester.App.Infrastructure;
using NetworkTester.App.Navigation;
using NetworkTester.Engine.Clock;
using NetworkTester.Engine.Hosting;
using NetworkTester.Engine.Persistence;
using NetworkTester.Engine.Runs;

namespace NetworkTester.App.Shell;

/// <summary>
/// The 26 px status strip (ui-conventions U-3): Responder dot and line, "This device: HQ", this device's clock ("Clock:
/// synced ±0.8 ms", PRP 17), the running-run link (PRP 18: the most recently started active run, then the next one, § 8 Q7), the
/// low-disk badge and "Settings › This device". Engine events arrive through
/// <see cref="IUiDispatcher"/>; the low-disk gate has no change event, so it is polled every 10 s (PRP 15 § 8 Q8).
/// </summary>
public sealed partial class StatusStripViewModel : ObservableObject, IDisposable
{
    internal static readonly TimeSpan LowDiskPollInterval = TimeSpan.FromSeconds(10);

    private readonly IEngineHost _engine;
    private readonly IDeviceStore _devices;
    private readonly IRawSampleGate _rawSamples;
    private readonly IUiDispatcher _ui;
    private readonly TimeProvider _time;
    private readonly INavigationService _navigation;
    private readonly IClockCheckService _clock;
    private readonly IRunCoordinator _runs;
    private readonly ITimer _lowDiskPoll;
    private IRunSession? _shownRun;

    public StatusStripViewModel(IEngineHost engine, IDeviceStore devices, IRawSampleGate rawSamples, IUiDispatcher ui,
        TimeProvider time, INavigationService navigation, IClockCheckService clock, IRunCoordinator runs)
    {
        ArgumentNullException.ThrowIfNull(engine);
        ArgumentNullException.ThrowIfNull(devices);
        ArgumentNullException.ThrowIfNull(rawSamples);
        ArgumentNullException.ThrowIfNull(ui);
        ArgumentNullException.ThrowIfNull(time);
        ArgumentNullException.ThrowIfNull(navigation);
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentNullException.ThrowIfNull(runs);
        _engine = engine;
        _devices = devices;
        _rawSamples = rawSamples;
        _ui = ui;
        _time = time;
        _navigation = navigation;
        _clock = clock;
        _runs = runs;
        ApplyResponder();
        ApplyLowDisk();
        ApplyClock();
        _engine.ResponderStatusChanged += OnResponderStatusChanged;
        _clock.Changed += OnClockChanged;
        _runs.RunStarted += OnRunStarted;
        _runs.RunEnded += OnRunEnded;
        var active = _runs.ActiveRuns;
        ShowRun(active.Count > 0 ? active[^1] : null);
        _lowDiskPoll = time.CreateTimer(_ => _ui.Post(ApplyLowDisk), null, LowDiskPollInterval, LowDiskPollInterval);
    }

    /// <summary>The dot: Ok when true, Error when false.</summary>
    [ObservableProperty]
    public partial bool IsListening { get; private set; }

    [ObservableProperty]
    public partial string ResponderText { get; private set; }

    /// <summary>"This device: HQ"; null (collapsed) until the local device is known.</summary>
    [ObservableProperty]
    public partial string? ThisDeviceText { get; private set; }

    /// <summary>"Clock: synced ±0.8 ms", "Clock: unverified", "Clock: out of sync", "Clock: not checked yet" (ClockStatus.StripText).</summary>
    [ObservableProperty]
    public partial string ClockText { get; private set; }

    /// <summary>"Latency · Branch-02 · 0:42:10 of 1:00:00" while a run this device started is active; collapsed when null.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(OpenRunningRunCommand))]
    public partial string? RunningRunText { get; private set; }

    /// <summary>That run's Run detail.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(OpenRunningRunCommand))]
    public partial NavTarget? RunningRunTarget { get; private set; }

    /// <summary>"Low disk: raw samples paused" while the disk guard keeps no raw samples; otherwise null.</summary>
    [ObservableProperty]
    public partial string? LowDiskText { get; private set; }

    /// <summary>Reads the local device's name; the Responder line and low-disk badge are kept current on their own.</summary>
    public async Task RefreshAsync(CancellationToken ct)
    {
        ApplyResponder();
        ApplyLowDisk();
        ApplyClock();
        var local = await _devices.GetLocalAsync(ct).ConfigureAwait(true);
        ThisDeviceText = local is null ? null : "This device: " + local.Name;
    }

    public void Dispose()
    {
        _engine.ResponderStatusChanged -= OnResponderStatusChanged;
        _clock.Changed -= OnClockChanged;
        _runs.RunStarted -= OnRunStarted;
        _runs.RunEnded -= OnRunEnded;
        ShowRun(null);
        _lowDiskPoll.Dispose();
    }

    [RelayCommand]
    private Task OpenSettingsAsync() => _navigation.NavigateAsync(new NavTarget.Settings("this-device"));

    [RelayCommand(CanExecute = nameof(CanOpenRunningRun))]
    private Task OpenRunningRunAsync() =>
        RunningRunTarget is { } target ? _navigation.NavigateAsync(target) : Task.CompletedTask;

    private bool CanOpenRunningRun() => RunningRunTarget is not null && RunningRunText is not null;

    private void OnResponderStatusChanged(object? sender, EventArgs e) => _ui.Post(ApplyResponder);

    private void OnClockChanged(object? sender, EventArgs e) => _ui.Post(ApplyClock);

    private void OnRunStarted(object? sender, RunSessionEventArgs e) => _ui.Post(() => ShowRun(e.Session));

    /// <summary>§ 8 Q7: when the shown run ends, the next active one (if any) takes the slot.</summary>
    private void OnRunEnded(object? sender, RunSessionEventArgs e) => _ui.Post(() =>
    {
        if (ReferenceEquals(_shownRun, e.Session))
        {
            ShowRun(_runs.ActiveRuns.LastOrDefault(run => !ReferenceEquals(run, e.Session)));
        }
    });

    private void OnRunUpdated(object? sender, RunUpdatedEventArgs e) => _ui.Post(() =>
    {
        if (ReferenceEquals(sender, _shownRun))
        {
            ApplyRunning(e.Snapshot);
        }
    });

    private void ShowRun(IRunSession? session)
    {
        if (_shownRun is { } previous)
        {
            previous.Updated -= OnRunUpdated;
        }

        _shownRun = session;
        if (session is null)
        {
            RunningRunText = null;
            RunningRunTarget = null;
            return;
        }

        session.Updated += OnRunUpdated;
        RunningRunTarget = new NavTarget.RunDetail(session.Id);
        ApplyRunning(session.Current);
    }

    private void ApplyRunning(RunSnapshot snapshot)
    {
        if (RunDetailText.IsRunning(snapshot.Outcome))
        {
            RunningRunText = RunDetailText.RunningLink(snapshot, _time.LocalTimeZone);
        }
    }

    [MemberNotNull(nameof(ClockText))]
    private void ApplyClock() => ClockText = _clock.Current.StripText;

    [MemberNotNull(nameof(ResponderText))]
    private void ApplyResponder()
    {
        var status = _engine.Responder;
        IsListening = status.IsListening;
        ResponderText = ResponderStatusText.StatusLine(status, _time.LocalTimeZone);
    }

    private void ApplyLowDisk() => LowDiskText = _rawSamples.KeepRawSamples ? null : _rawSamples.PausedReason;
}
