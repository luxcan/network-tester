using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using NetworkTester.App.Dialogs;
using NetworkTester.App.Features.CloseApp;
using NetworkTester.App.Infrastructure;
using NetworkTester.App.Navigation;
using NetworkTester.Engine.Hosting;
using NetworkTester.Engine.Peers;
using NetworkTester.Engine.Persistence;
using NetworkTester.Engine.Platform;

namespace NetworkTester.App.Shell;

/// <summary>
/// The window's state (ui-conventions U-3): which tab is selected, the shown screen and modal, the startup problem, and
/// the close path of U-13. Lives on the UI thread; navigation and dialog events are raised there.
/// </summary>
public sealed partial class ShellViewModel : ObservableObject, IAppExit
{
    internal static readonly TimeSpan EngineStopBudget = TimeSpan.FromSeconds(2);

    private readonly INavigationService _navigation;
    private readonly IDialogService _dialogs;
    private readonly IPeerDirectory _peers;
    private readonly IEngineHost _engine;
    private readonly IDeviceStore _devices;
    private readonly ILocalSystemInfo _systemInfo;
    private readonly Func<CloseAppViewModel> _closeAppFactory;
    private readonly TimeProvider _time;
    private readonly ILogger<ShellViewModel> _logger;

    public ShellViewModel(INavigationService navigation, IDialogService dialogs, StatusStripViewModel statusStrip,
        IPeerDirectory peers, IEngineHost engine, IDeviceStore devices, ILocalSystemInfo systemInfo,
        Func<CloseAppViewModel> closeAppFactory, TimeProvider time, ILogger<ShellViewModel> logger)
    {
        ArgumentNullException.ThrowIfNull(navigation);
        ArgumentNullException.ThrowIfNull(dialogs);
        ArgumentNullException.ThrowIfNull(statusStrip);
        ArgumentNullException.ThrowIfNull(peers);
        ArgumentNullException.ThrowIfNull(engine);
        ArgumentNullException.ThrowIfNull(devices);
        ArgumentNullException.ThrowIfNull(systemInfo);
        ArgumentNullException.ThrowIfNull(closeAppFactory);
        ArgumentNullException.ThrowIfNull(time);
        ArgumentNullException.ThrowIfNull(logger);
        _navigation = navigation;
        _dialogs = dialogs;
        StatusStrip = statusStrip;
        _peers = peers;
        _engine = engine;
        _devices = devices;
        _systemInfo = systemInfo;
        _closeAppFactory = closeAppFactory;
        _time = time;
        _logger = logger;
        AreTabsEnabled = true;
        _navigation.Navigated += (_, _) => OnNavigated();
        _dialogs.CurrentChanged += (_, _) => OnModalChanged();
    }

    /// <summary>The engine has stopped and the window must close without the prompt (<see cref="ExitWithoutPromptAsync"/>).</summary>
    public event EventHandler? ExitRequested;

    public string Title { get; } = "Network Tester";

    public StatusStripViewModel StatusStrip { get; }

    public ViewModelBase? CurrentScreen => _navigation.CurrentScreen;

    public ModalViewModel? CurrentModal => _dialogs.Current;

    public bool IsModalOpen => _dialogs.Current is not null;

    public bool IsDevicesSelected => _navigation.Current?.OwningTab is NavTarget.Devices;

    public bool IsActivitySelected => _navigation.Current?.OwningTab is NavTarget.Activity;

    public bool IsSettingsSelected => _navigation.Current?.OwningTab is NavTarget.Settings;

    /// <summary>False when the folder check failed: no screen that needs the database may open (U-2 step 2).</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ShowDevicesCommand), nameof(ShowActivityCommand), nameof(ShowSettingsCommand), nameof(NavigateCommand))]
    public partial bool AreTabsEnabled { get; private set; }

    /// <summary>A folder, Responder or settings problem, shown above the content as an Error notice.</summary>
    [ObservableProperty]
    public partial string? StartupProblemText { get; set; }

    /// <summary>Opens Devices, or Settings with the reason when the Responder could not listen (U-2 step 5).</summary>
    internal async Task InitializeAsync(StartupOutcome startup, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(startup);
        if (!startup.Location.IsOk)
        {
            AreTabsEnabled = false;
            StartupProblemText = startup.Location.Text;
            return;
        }

        await StatusStrip.RefreshAsync(ct).ConfigureAwait(true);
        var responderNotice = startup.Responder is { } responder
            ? ResponderStatusText.StartupNotice(responder, _time.LocalTimeZone)
            : null;
        StartupProblemText = startup.OptionsProblem ?? responderNotice;
        await _navigation.NavigateAsync(StartupProblemText is null ? new NavTarget.Devices() : new NavTarget.Settings("this-device"), ct)
            .ConfigureAwait(true);
    }

    /// <summary>
    /// True when the window may close; the engine has then been stopped (Stop on runs, Bye to peers). With a non-revoked
    /// peer the close prompt asks first (U-13); a blocked modal refuses the close, any other open modal is cancelled.
    /// </summary>
    public async Task<bool> RequestCloseAsync(CancellationToken ct)
    {
        if (_dialogs.Current is { } open)
        {
            if (open is CloseAppViewModel || open.IsCloseBlocked)
            {
                return false;
            }

            _dialogs.TryCancelCurrent();
        }

        var names = _peers.Peers
            .Where(p => !p.Peer.IsRevoked && p.Status.Reachability != Reachability.Revoked)
            .Select(p => p.Peer.Name)
            .ToList();
        if (names.Count > 0)
        {
            var local = await _devices.GetLocalAsync(ct).ConfigureAwait(true);
            var modal = _closeAppFactory();
            modal.Initialize(names, local?.Name ?? _systemInfo.Hostname);
            if (!await _dialogs.ShowAsync(modal, ct).ConfigureAwait(true))
            {
                return false;
            }
        }

        await StopEngineAsync(ct).ConfigureAwait(true);
        return true;
    }

    /// <summary>PRP 20 § 8 Q3: "Close" after Remove from this PC — no prompt, the engine stops, the window closes.</summary>
    public async Task ExitWithoutPromptAsync(CancellationToken ct)
    {
        _dialogs.TryCancelCurrent();
        await StopEngineAsync(ct).ConfigureAwait(true);
        ExitRequested?.Invoke(this, EventArgs.Empty);
    }

    [RelayCommand(CanExecute = nameof(AreTabsEnabled))]
    private Task ShowDevicesAsync() => _navigation.NavigateAsync(new NavTarget.Devices());

    [RelayCommand(CanExecute = nameof(AreTabsEnabled))]
    private Task ShowActivityAsync() => _navigation.NavigateAsync(new NavTarget.Activity());

    [RelayCommand(CanExecute = nameof(AreTabsEnabled))]
    private Task ShowSettingsAsync() => _navigation.NavigateAsync(new NavTarget.Settings());

    /// <summary>Breadcrumb parts and status-strip links.</summary>
    [RelayCommand(CanExecute = nameof(CanNavigate))]
    private Task NavigateAsync(NavTarget? target) => target is null ? Task.CompletedTask : _navigation.NavigateAsync(target);

    /// <summary>Esc on the modal host.</summary>
    [RelayCommand]
    private void CancelModal() => _dialogs.TryCancelCurrent();

    private bool CanNavigate(NavTarget? target) => AreTabsEnabled && target is not null;

    private async Task StopEngineAsync(CancellationToken ct)
    {
        using var timeout = new CancellationTokenSource(EngineStopBudget, _time);
        using var budget = CancellationTokenSource.CreateLinkedTokenSource(ct, timeout.Token);
        try
        {
            await _engine.StopAsync(EngineStopReason.AppClosing, budget.Token).WaitAsync(budget.Token).ConfigureAwait(true);
        }
        catch (OperationCanceledException) when (timeout.IsCancellationRequested && !ct.IsCancellationRequested)
        {
            // The engine promises 1 s; a close never hangs on it (PRP 15 § 5).
            LogEngineStopTimedOut(_logger);
        }
    }

    private void OnNavigated()
    {
        OnPropertyChanged(nameof(CurrentScreen));
        OnPropertyChanged(nameof(IsDevicesSelected));
        OnPropertyChanged(nameof(IsActivitySelected));
        OnPropertyChanged(nameof(IsSettingsSelected));
    }

    private void OnModalChanged()
    {
        OnPropertyChanged(nameof(CurrentModal));
        OnPropertyChanged(nameof(IsModalOpen));
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Engine did not stop within 2 s; closing anyway")]
    private static partial void LogEngineStopTimedOut(ILogger logger);
}
