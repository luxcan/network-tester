using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using NetworkTester.App.Dialogs;
using NetworkTester.App.Features.Devices;
using NetworkTester.App.Infrastructure;
using NetworkTester.App.Navigation;
using NetworkTester.App.Shell;
using NetworkTester.Domain.Validation;
using NetworkTester.Engine.Clock;
using NetworkTester.Engine.Hosting;
using NetworkTester.Engine.Maintenance;
using NetworkTester.Engine.Pairing;
using NetworkTester.Engine.Peers;
using NetworkTester.Engine.Persistence;
using NetworkTester.Engine.Platform;
using NetworkTester.Engine.SelfTest;

namespace NetworkTester.App.Features.Settings;

/// <summary>
/// The Settings tab (Settings.dc.html): six cards and one Save on the tab strip. Edits live here until Save and survive
/// leaving the tab (G12); the engine-driven rows (Responder, pairing, clock, reachability, self-test, disk) refresh on
/// load, on engine events through <see cref="IUiDispatcher"/>, and once a second while the tab is shown (countdowns and
/// ages). Every field message comes from <see cref="ILocalDeviceSettings"/>; Save is off while one is invalid.
/// </summary>
public sealed partial class SettingsViewModel : ViewModelBase, IDisposable
{
    internal static readonly TimeSpan TickInterval = TimeSpan.FromSeconds(1);

    private const string FixFieldsHint = "Fix the fields marked in red to save.";

    private readonly ILocalDeviceSettings _settings;
    private readonly IEngineHost _engine;
    private readonly IPairingService _pairing;
    private readonly IClockCheckService _clock;
    private readonly ISelfTestService _selfTest;
    private readonly IStorageMaintenance _storage;
    private readonly IReachabilityService _reachability;
    private readonly IFirewallInfo _firewall;
    private readonly IDialogService _dialogs;
    private readonly Func<PortsSheetViewModel> _createPortsSheet;
    private readonly ILocalSystemInfo _system;
    private readonly IUiDispatcher _ui;
    private readonly TimeProvider _time;
    private readonly Dictionary<string, (string Value, string Text)> _saveErrors = new(StringComparer.Ordinal);
    private LocalDeviceEdit? _baseline;
    private ITimer? _ticker;

    public SettingsViewModel(
        ILocalDeviceSettings settings,
        IEngineHost engine,
        IPairingService pairing,
        IClockCheckService clock,
        ISelfTestService selfTest,
        IStorageMaintenance storage,
        IReachabilityService reachability,
        IFirewallInfo firewall,
        IRemoveFromPcService remove,
        IAppExit exit,
        IDialogService dialogs,
        DevicesViewModel devices,
        Func<PortsSheetViewModel> createPortsSheet,
        ILocalSystemInfo system,
        IUiDispatcher ui,
        TimeProvider time,
        ILogger<SettingsViewModel> logger)
        : base(logger)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(engine);
        ArgumentNullException.ThrowIfNull(pairing);
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentNullException.ThrowIfNull(selfTest);
        ArgumentNullException.ThrowIfNull(storage);
        ArgumentNullException.ThrowIfNull(reachability);
        ArgumentNullException.ThrowIfNull(firewall);
        ArgumentNullException.ThrowIfNull(remove);
        ArgumentNullException.ThrowIfNull(exit);
        ArgumentNullException.ThrowIfNull(dialogs);
        ArgumentNullException.ThrowIfNull(devices);
        ArgumentNullException.ThrowIfNull(createPortsSheet);
        ArgumentNullException.ThrowIfNull(system);
        ArgumentNullException.ThrowIfNull(ui);
        ArgumentNullException.ThrowIfNull(time);
        _settings = settings;
        _engine = engine;
        _pairing = pairing;
        _clock = clock;
        _selfTest = selfTest;
        _storage = storage;
        _reachability = reachability;
        _firewall = firewall;
        _dialogs = dialogs;
        _createPortsSheet = createPortsSheet;
        _system = system;
        _ui = ui;
        _time = time;
        ThisDevice = new ThisDeviceSectionViewModel(OnEdited);
        Pairing = new PairingSectionViewModel(tab => OpenPairDeviceAsync(devices, tab));
        Clock = new ClockSectionViewModel(clock, time, logger, OnEdited);
        Limits = new LimitsSectionViewModel(OnEdited);
        Firewall = new FirewallSectionViewModel(reachability, OpenPortsSheetAsync, logger);
        SelfTestStorage = new SelfTestStorageSectionViewModel(
            selfTest, new RemoveFromPcPanelViewModel(remove, exit, () => _system.UserName, logger), () => _system.UserName, time, logger);
        _engine.ResponderStatusChanged += OnResponderStatusChanged;
        _pairing.WindowChanged += OnPairingWindowChanged;
        _clock.Changed += OnClockChanged;
        _selfTest.Changed += OnSelfTestChanged;
        _reachability.Changed += OnReachabilityChanged;
        RefreshEngineRows();
    }

    public ThisDeviceSectionViewModel ThisDevice { get; }

    public PairingSectionViewModel Pairing { get; }

    public ClockSectionViewModel Clock { get; }

    public LimitsSectionViewModel Limits { get; }

    public FirewallSectionViewModel Firewall { get; }

    public SelfTestStorageSectionViewModel SelfTestStorage { get; }

    public string SaveLabel { get; } = "Save";

    /// <summary>Edits not saved yet (§ 8 Q8: no Discard; the Save button's automation name says so).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SaveAutomationName))]
    public partial bool IsDirty { get; private set; }

    /// <summary>"Fix the fields marked in red to save." while a field is invalid; null otherwise.</summary>
    [ObservableProperty]
    public partial string? SaveHint { get; private set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial bool HasErrors { get; private set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial bool IsSaving { get; private set; }

    public string SaveAutomationName => IsDirty ? "Save, unsaved changes" : "Save";

    public override Task LoadAsync(NavTarget target, CancellationToken ct) => RunSafeAsync(LoadCoreAsync, "Could not load the settings", ct);

    /// <summary>Leaving the tab stops the 1 s refresh; edits stay.</summary>
    public override void Unload()
    {
        _ticker?.Dispose();
        _ticker = null;
    }

    public void Dispose()
    {
        Unload();
        _engine.ResponderStatusChanged -= OnResponderStatusChanged;
        _pairing.WindowChanged -= OnPairingWindowChanged;
        _clock.Changed -= OnClockChanged;
        _selfTest.Changed -= OnSelfTestChanged;
        _reachability.Changed -= OnReachabilityChanged;
    }

    private static Task OpenPairDeviceAsync(DevicesViewModel devices, Features.Pairing.PairTab tab) => devices.OpenPairDeviceAsync(tab);

    private static int? Port(string text) => int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var port) ? port : null;

    private async Task LoadCoreAsync(CancellationToken ct)
    {
        if (_baseline is null)
        {
            await ApplySavedAsync(ct).ConfigureAwait(true);
            ShowResponderErrors();
        }

        RefreshEngineRows();
        await RefreshFirewallAsync(ct).ConfigureAwait(true);
        await RefreshUsageAsync(ct).ConfigureAwait(true);
        Unload();
        _ticker = _time.CreateTimer(_ => _ui.Post(Tick), null, TickInterval, TickInterval);
    }

    /// <summary>The saved values replace the fields; the save-time messages and suggestions go.</summary>
    private async Task ApplySavedAsync(CancellationToken ct)
    {
        var saved = await _settings.LoadAsync(ct).ConfigureAwait(true);
        _baseline = saved;
        _saveErrors.Clear();
        ThisDevice.Apply(saved, _system.Hostname, _settings.Interfaces());
        Limits.Apply(saved);
        Clock.ApplyServer(saved.TimeServerOverrideText);
        IsDirty = false;
        Revalidate();
    }

    /// <summary>§ 8 Q9: a Responder that could not bind shows its message under the failing field, with the suggestion.</summary>
    private void ShowResponderErrors()
    {
        var status = _engine.Responder;
        var errors = _settings.ResponderErrors();
        if (errors.Count == 0)
        {
            return;
        }

        KeepSaveErrors(errors);
        var control = errors.Any(e => e.Field == nameof(LocalDeviceEdit.ControlPortText));
        var data = errors.Any(e => e.Field == nameof(LocalDeviceEdit.DataPortText));
        ThisDevice.ShowSuggestedPorts(control ? status.SuggestedPort : null, data ? status.SuggestedPort : null);
        Revalidate();
    }

    private LocalDeviceEdit CurrentEdit()
    {
        var edit = _baseline ?? new LocalDeviceEdit(string.Empty, string.Empty, null, string.Empty, string.Empty, string.Empty, string.Empty,
            Domain.Profiles.DurationUnit.Hours, string.Empty, string.Empty, string.Empty);
        edit = ThisDevice.WriteTo(edit);
        edit = Limits.WriteTo(edit);
        return edit with { TimeServerOverrideText = Clock.TimeServerText };
    }

    private void OnEdited()
    {
        if (_baseline is null)
        {
            return;
        }

        IsDirty = CurrentEdit() != _baseline;
        Revalidate();
    }

    /// <summary>The pure field rules, then the save-time messages of the fields not edited since.</summary>
    private void Revalidate()
    {
        var edit = CurrentEdit();
        var values = FieldValues(edit);
        foreach (var stale in _saveErrors.Where(e => !string.Equals(values.GetValueOrDefault(e.Key), e.Value.Value, StringComparison.Ordinal)).Select(e => e.Key).ToList())
        {
            _saveErrors.Remove(stale);
        }

        var pure = _settings.Validate(edit);
        var shown = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var error in pure)
        {
            shown.TryAdd(error.Field, error.Text);
        }

        foreach (var (field, (_, text)) in _saveErrors)
        {
            shown.TryAdd(field, text);
        }

        ThisDevice.ShowErrors(shown, _settings.AddressHint(edit));
        ThisDevice.ShowSuggestions(_settings.AddressSuggestions());
        Limits.ShowErrors(shown);
        Clock.ShowError(shown.GetValueOrDefault(nameof(LocalDeviceEdit.TimeServerOverrideText)));
        HasErrors = pure.Count > 0;
        SaveHint = HasErrors ? FixFieldsHint : null;
    }

    private static Dictionary<string, string> FieldValues(LocalDeviceEdit edit) => new(StringComparer.Ordinal)
    {
        [nameof(LocalDeviceEdit.DeviceName)] = edit.DeviceName,
        [nameof(LocalDeviceEdit.AdvertisedAddress)] = edit.AdvertisedAddress,
        [nameof(LocalDeviceEdit.InterfaceAddress)] = edit.InterfaceAddress ?? string.Empty,
        [nameof(LocalDeviceEdit.ControlPortText)] = edit.ControlPortText,
        [nameof(LocalDeviceEdit.DataPortText)] = edit.DataPortText,
        [nameof(LocalDeviceEdit.MaxThroughputText)] = edit.MaxThroughputText,
        [nameof(LocalDeviceEdit.MaxDurationValueText)] = edit.MaxDurationValueText,
        [nameof(LocalDeviceEdit.MaxStreamsText)] = edit.MaxStreamsText,
        [nameof(LocalDeviceEdit.HeavyTestsPerHourText)] = edit.HeavyTestsPerHourText,
        [nameof(LocalDeviceEdit.TimeServerOverrideText)] = edit.TimeServerOverrideText,
    };

    private void KeepSaveErrors(IReadOnlyList<ValidationMessage> errors)
    {
        var values = FieldValues(CurrentEdit());
        foreach (var error in errors)
        {
            _saveErrors[error.Field] = (values.GetValueOrDefault(error.Field) ?? string.Empty, error.Text);
        }
    }

    [RelayCommand(CanExecute = nameof(CanSave))]
    private Task SaveAsync() => RunSafeAsync(SaveCoreAsync, "Could not save", CancellationToken.None);

    private bool CanSave() => !HasErrors && !IsSaving;

    private async Task SaveCoreAsync(CancellationToken ct)
    {
        IsSaving = true;
        try
        {
            var outcome = await _settings.SaveAsync(CurrentEdit(), _system.UserName, ct).ConfigureAwait(true);
            if (outcome.Saved)
            {
                await ApplySavedAsync(ct).ConfigureAwait(true);
            }

            KeepSaveErrors(outcome.Errors);
            ThisDevice.ShowSuggestedPorts(outcome.SuggestedControlPort, outcome.SuggestedDataPort);
            Revalidate();
            RefreshEngineRows();
        }
        finally
        {
            IsSaving = false;
        }
    }

    private async Task OpenPortsSheetAsync() =>
        await RunSafeAsync(
            async ct =>
            {
                var sheet = _createPortsSheet();
                await sheet.InitializeAsync(ct).ConfigureAwait(true);
                await _dialogs.ShowAsync(sheet, ct).ConfigureAwait(true);
            },
            "Could not open Ports to open (for IT)",
            CancellationToken.None).ConfigureAwait(true);

    private async Task RefreshFirewallAsync(CancellationToken ct)
    {
        try
        {
            Firewall.ShowFirewall(await _firewall.GetStatusAsync(ct).ConfigureAwait(true));
        }
        catch (Exception ex) when (ex is not (OutOfMemoryException or OperationCanceledException))
        {
            LogFirewallUnreadable(Logger, ex);
            Firewall.ShowFirewall(FirewallStatus.Unknown);
        }
    }

    private async Task RefreshUsageAsync(CancellationToken ct)
    {
        try
        {
            SelfTestStorage.ShowUsage(await _storage.GetUsageAsync(ct).ConfigureAwait(true));
        }
        catch (Exception ex) when (ex is not (OutOfMemoryException or OperationCanceledException))
        {
            LogUsageUnreadable(Logger, ex);
        }
    }

    private void RefreshEngineRows()
    {
        RefreshResponder();
        Clock.Refresh();
        SelfTestStorage.Refresh();
        Firewall.ShowReachability(_reachability.Current);
    }

    private void RefreshResponder()
    {
        var status = _engine.Responder;
        ThisDevice.ShowResponder(status, _baseline?.InterfaceAddress, _time.LocalTimeZone);
        RefreshPairing();
    }

    private void RefreshPairing()
    {
        var control = Port(_baseline?.ControlPortText ?? string.Empty) ?? Domain.NetworkTesterDefaults.ControlPort;
        var data = Port(_baseline?.DataPortText ?? string.Empty) ?? Domain.NetworkTesterDefaults.DataPort;
        Pairing.Show(_pairing.Window, _engine.Responder, control, data, _time.GetUtcNow());
    }

    private void Tick()
    {
        RefreshPairing();
        Clock.Refresh();
        SelfTestStorage.Refresh();
    }

    private void OnResponderStatusChanged(object? sender, EventArgs e) => _ui.Post(RefreshResponder);

    private void OnPairingWindowChanged(object? sender, EventArgs e) => _ui.Post(RefreshPairing);

    private void OnClockChanged(object? sender, EventArgs e) => _ui.Post(Clock.Refresh);

    private void OnSelfTestChanged(object? sender, EventArgs e) => _ui.Post(SelfTestStorage.Refresh);

    private void OnReachabilityChanged(object? sender, EventArgs e) => _ui.Post(() => Firewall.ShowReachability(_reachability.Current));

    [LoggerMessage(Level = LogLevel.Warning, Message = "Settings: the firewall state could not be read")]
    private static partial void LogFirewallUnreadable(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Settings: the disk usage could not be read")]
    private static partial void LogUsageUnreadable(ILogger logger, Exception exception);
}
