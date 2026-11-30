using System.Collections.ObjectModel;
using System.Reflection;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using NetworkTester.App.Dialogs;
using NetworkTester.App.Features.Pairing;
using NetworkTester.App.Infrastructure;
using NetworkTester.App.Navigation;
using NetworkTester.App.Shell;
using NetworkTester.Domain;
using NetworkTester.Domain.Formatting;
using NetworkTester.Domain.Profiles;
using NetworkTester.Engine.Hosting;
using NetworkTester.Engine.Peers;
using NetworkTester.Engine.Persistence;
using NetworkTester.Engine.Platform;
using NetworkTester.Engine.SelfTest;

namespace NetworkTester.App.Features.Devices;

/// <summary>
/// The Devices tab: with no peers the this-device line and the "No devices paired yet" empty state (FirstLaunch.dc.html,
/// PRP 16); otherwise the Devices table (Main.dc.html, PRP 17), whose rows are updated in place (G1) and whose ages tick
/// once a second on one timer while the tab is shown (G2). Engine events arrive through <see cref="IUiDispatcher"/>.
/// </summary>
public sealed partial class DevicesViewModel : ViewModelBase, IDisposable
{
    internal static readonly TimeSpan TickInterval = TimeSpan.FromSeconds(1);

    private const string UnknownLocalName = "this device";

    private readonly IPeerDirectory _peers;
    private readonly IDeviceStore _devices;
    private readonly IEngineHost _engine;
    private readonly IDialogService _dialogs;
    private readonly INavigationService _navigation;
    private readonly Func<PairDeviceViewModel> _createPairDevice;
    private readonly IUiDispatcher _ui;
    private readonly TimeProvider _time;
    private readonly ISelfTestService _selfTest;
    private readonly ILocalSystemInfo _system;
    private readonly IFirewallInfo _firewall;
    private string? _firewallName;
    private RowContext _context;
    private ITimer? _ticker;

    public DevicesViewModel(IPeerDirectory peers, IDeviceStore devices, IEngineHost engine, IDialogService dialogs,
        INavigationService navigation, Func<PairDeviceViewModel> createPairDevice, IUiDispatcher ui, TimeProvider time,
        ISelfTestService selfTest, ILocalSystemInfo system, IFirewallInfo firewall, ILogger<DevicesViewModel> logger)
        : base(logger)
    {
        ArgumentNullException.ThrowIfNull(peers);
        ArgumentNullException.ThrowIfNull(devices);
        ArgumentNullException.ThrowIfNull(engine);
        ArgumentNullException.ThrowIfNull(dialogs);
        ArgumentNullException.ThrowIfNull(navigation);
        ArgumentNullException.ThrowIfNull(createPairDevice);
        ArgumentNullException.ThrowIfNull(ui);
        ArgumentNullException.ThrowIfNull(time);
        ArgumentNullException.ThrowIfNull(selfTest);
        ArgumentNullException.ThrowIfNull(system);
        ArgumentNullException.ThrowIfNull(firewall);
        _peers = peers;
        _devices = devices;
        _engine = engine;
        _dialogs = dialogs;
        _navigation = navigation;
        _createPairDevice = createPairDevice;
        _ui = ui;
        _time = time;
        _selfTest = selfTest;
        _system = system;
        _firewall = firewall;
        _context = new RowContext(UnknownLocalName, LocalAppVersion, time.LocalTimeZone);
        ThisDeviceName = string.Empty;
        ThisDeviceRest = string.Empty;
        HeadingText = string.Empty;
        CaptionText = string.Empty;
        FootnoteText = string.Empty;
        ApplyLocalTexts();
        ApplyPeers();
        ApplyResponder();
        _peers.Changed += OnPeersChanged;
        _engine.ResponderStatusChanged += OnResponderStatusChanged;
    }

    public string EmptyTitle { get; } = "No devices paired yet";

    public string EmptyBody { get; } =
        "Pairing takes two people, one at each device, usually on a phone call. One person shows a code, the other enters it.";

    public string EmptyCaption { get; } = "Tests are chosen later, when you press Run test on a paired device.";

    /// <summary>This device's version, for "older than HQ" (§ 8 Q7): the App assembly's product version without build metadata.</summary>
    internal static Version? LocalAppVersion { get; } = ReadLocalAppVersion();

    /// <summary>Any peer, revoked included (revoked rows still show in the table, greyed with their date).</summary>
    [ObservableProperty]
    public partial bool HasPeers { get; private set; }

    /// <summary>The table, in <see cref="IPeerDirectory.Peers"/> order (non-revoked by name, then revoked).</summary>
    public ObservableCollection<DeviceRowViewModel> Rows { get; } = [];

    /// <summary>"Devices paired with HQ".</summary>
    [ObservableProperty]
    public partial string HeadingText { get; private set; }

    /// <summary>"4 devices · measured from HQ · live values cover the last 5 minutes" (revoked peers not counted).</summary>
    [ObservableProperty]
    public partial string CaptionText { get; private set; }

    /// <summary>"Click a name for its history. ↑ = HQ to the device, ↓ = the device to HQ. …"</summary>
    [ObservableProperty]
    public partial string FootnoteText { get; private set; }

    [ObservableProperty]
    public partial bool IsListening { get; private set; }

    /// <summary>"BRANCH-05-PC" (the bold run of "This device: …"); empty until the local device is known.</summary>
    [ObservableProperty]
    public partial string ThisDeviceName { get; private set; }

    /// <summary>
    /// " · listening on 10.50.0.9:47200 · firewall: Windows Defender Firewall" or " · not listening: port 47200 is in use";
    /// the firewall segment is <see cref="FirewallStatus.ManagedBy"/> verbatim (PRP 16 § 8 Q3, Q11), once it is known.
    /// </summary>
    [ObservableProperty]
    public partial string ThisDeviceRest { get; private set; }

    public override async Task LoadAsync(NavTarget target, CancellationToken ct)
    {
        ApplyResponder();
        var local = await _devices.GetLocalAsync(ct).ConfigureAwait(true);
        ThisDeviceName = local?.Name ?? string.Empty;
        _context = _context with { LocalName = local?.Name ?? UnknownLocalName, LocalZone = _time.LocalTimeZone };
        ApplyLocalTexts();
        ApplyPeers();
        StartTicker();
        await LoadFirewallAsync(ct).ConfigureAwait(true);
    }

    /// <summary>Leaving the tab stops the 1 s age refresh; the rows keep following the directory.</summary>
    public override void Unload() => StopTicker();

    /// <summary>Opens the one Pair device modal on <paramref name="tab"/> (PRP 20's Settings › Pairing calls this too).</summary>
    public async Task OpenPairDeviceAsync(PairTab tab, CancellationToken ct = default)
    {
        var modal = _createPairDevice();
        await modal.InitializeAsync(tab, ct).ConfigureAwait(true);
        var result = await _dialogs.ShowAsync(modal, ct).ConfigureAwait(true);
        ApplyPeers();
        if (result is { RunQuickCheck: true, PairedPeer: { } peer })
        {
            // § 8 Q4 (PRP 18): the Run test modal on Quick check, not a direct start.
            await _navigation.NavigateAsync(new NavTarget.RunTest(peer, ProfileKind.QuickCheck), ct).ConfigureAwait(true);
        }
    }

    public void Dispose()
    {
        _peers.Changed -= OnPeersChanged;
        _engine.ResponderStatusChanged -= OnResponderStatusChanged;
        StopTicker();
    }

    [RelayCommand]
    private Task PairDeviceAsync() => OpenSafelyAsync(PairTab.ShowCode);

    [RelayCommand]
    private Task ShowCodeAsync() => OpenSafelyAsync(PairTab.ShowCode);

    [RelayCommand]
    private Task EnterCodeAsync() => OpenSafelyAsync(PairTab.EnterCode);

    /// <summary>
    /// The toolbar's Run self-test (PRP 18 § 8 Q8): starts the loopback self-test, then opens Settings › Self-test and storage,
    /// where PRP 20 shows its progress and result. A refusal ("a run is active") is shown inline; a later failure is logged.
    /// </summary>
    [RelayCommand]
    private Task RunSelfTestAsync() => RunSafeAsync(StartSelfTestAsync, "Could not run the self-test", CancellationToken.None);

    [RelayCommand]
    private Task ChangeInSettingsAsync() => _navigation.NavigateAsync(new NavTarget.Settings("this-device"));

    private Task OpenSafelyAsync(PairTab tab) =>
        RunSafeAsync(ct => OpenPairDeviceAsync(tab, ct), "Could not open Pair device", CancellationToken.None);

    private async Task StartSelfTestAsync(CancellationToken ct)
    {
        var run = _selfTest.RunAsync(_system.UserName, CancellationToken.None);
        if (run.IsCompleted)
        {
            await run.ConfigureAwait(true);
        }
        else
        {
            _ = ObserveSelfTestAsync(run);
        }

        await _navigation.NavigateAsync(new NavTarget.Settings("self-test"), ct).ConfigureAwait(true);
    }

    private async Task ObserveSelfTestAsync(Task run)
    {
        try
        {
            await run.ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            LogSelfTestFailed(Logger, ex);
        }
    }

    private void OnPeersChanged(object? sender, EventArgs e) => _ui.Post(ApplyPeers);

    private void OnResponderStatusChanged(object? sender, EventArgs e) => _ui.Post(ApplyResponder);

    private static string TargetName(NavTarget target) => target switch
    {
        NavTarget.EditDevice => "Edit device",
        NavTarget.RunTest => "Run test",
        _ => "the device's history",
    };

    private static Version? ReadLocalAppVersion()
    {
        var assembly = typeof(DevicesViewModel).Assembly;
        var informational = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        var plus = informational?.IndexOf('+', StringComparison.Ordinal) ?? -1;
        var text = plus < 0 ? informational : informational![..plus];
        return Version.TryParse(text, out var version) ? version : assembly.GetName().Version;
    }

    /// <summary>Diffs the rows by peer id (G1): existing rows are updated in place and moved, new ones inserted, gone ones removed.</summary>
    private void ApplyPeers()
    {
        var peers = _peers.Peers;
        var now = _time.GetUtcNow();
        var byId = Rows.ToDictionary(row => row.PeerId);
        for (var i = 0; i < peers.Count; i++)
        {
            var view = peers[i];
            if (byId.Remove(view.Peer.Id, out var row))
            {
                var at = Rows.IndexOf(row);
                if (at != i)
                {
                    Rows.Move(at, i);
                }
            }
            else
            {
                row = new DeviceRowViewModel(view.Peer.Id, NavigateFromRowAsync);
                Rows.Insert(Math.Min(i, Rows.Count), row);
            }

            row.Apply(view, _context, now);
        }

        foreach (var gone in byId.Values)
        {
            Rows.Remove(gone);
        }

        HasPeers = peers.Count > 0;
        var active = peers.Count(view => !view.Peer.IsRevoked && view.Status.Reachability != Reachability.Revoked);
        var devices = active == 1 ? "1 device" : DisplayText.Count(active) + " devices";
        var window = DisplayText.Count((long)NetworkTesterDefaults.MonitoringLiveWindow.TotalMinutes);
        CaptionText = devices + " · measured from " + _context.LocalName + " · live values cover the last " + window + " minutes";
    }

    private void ApplyLocalTexts()
    {
        var local = _context.LocalName;
        HeadingText = "Devices paired with " + local;
        FootnoteText = "Click a name for its history. ↑ = " + local + " to the device, ↓ = the device to " + local
            + ". A hollow grey dot means the other device's app is closed, which never raises a link alert.";
    }

    private Task NavigateFromRowAsync(NavTarget target) =>
        RunSafeAsync(ct => _navigation.NavigateAsync(target, ct), "Could not open " + TargetName(target), CancellationToken.None);

    private void StartTicker()
    {
        StopTicker();
        _ticker = _time.CreateTimer(_ => _ui.Post(TickRows), null, TickInterval, TickInterval);
    }

    private void StopTicker()
    {
        _ticker?.Dispose();
        _ticker = null;
    }

    private void TickRows()
    {
        var now = _time.GetUtcNow();
        foreach (var row in Rows)
        {
            row.Tick(now);
        }
    }

    private void ApplyResponder()
    {
        var status = _engine.Responder;
        IsListening = status.IsListening;
        var responder = status switch
        {
            { IsListening: true, Endpoint: { } endpoint } => " · listening on " + endpoint,
            _ when ResponderStatusText.NotListeningReason(status) is { } reason => " · not listening: " + reason,
            _ => " · not listening",
        };
        ThisDeviceRest = _firewallName is { } firewall ? responder + " · firewall: " + firewall : responder;
    }

    /// <summary>Slow (WMI): read after the tab is shown; an unreadable state leaves the segment out.</summary>
    private async Task LoadFirewallAsync(CancellationToken ct)
    {
        try
        {
            var status = await _firewall.GetStatusAsync(ct).ConfigureAwait(true);
            _firewallName = status.ManagedBy == FirewallStatus.UnknownName ? null : status.ManagedBy;
        }
        catch (Exception ex) when (ex is not (OutOfMemoryException or OperationCanceledException))
        {
            LogFirewallUnreadable(Logger, ex);
            _firewallName = null;
        }

        ApplyResponder();
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The firewall state could not be read for the this-device line")]
    private static partial void LogFirewallUnreadable(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The self-test started from the Devices toolbar failed")]
    private static partial void LogSelfTestFailed(ILogger logger, Exception exception);
}
