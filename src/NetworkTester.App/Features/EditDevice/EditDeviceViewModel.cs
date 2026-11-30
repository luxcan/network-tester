using System.ComponentModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using NetworkTester.App.Dialogs;
using NetworkTester.App.Navigation;
using NetworkTester.Domain;
using NetworkTester.Domain.Devices;
using NetworkTester.Domain.Formatting;
using NetworkTester.Engine.Peers;
using NetworkTester.Engine.Persistence;
using NetworkTester.Engine.Platform;

namespace NetworkTester.App.Features.EditDevice;

/// <summary>
/// The one Edit &lt;name&gt; modal (DeviceModal.dc.html, U-7): the editable address, the read-only connection facts, the
/// link settings, and the inline Revoke panel with its type-the-name confirmation. Completes true when it saved or revoked.
/// Save rebuilds the settings from the directory's latest entry, changing only the four edited fields (G9).
/// </summary>
public sealed partial class EditDeviceViewModel : ModalViewModel<bool>
{
    private const string FallbackTitle = "Edit device";
    private const string UnknownLocalName = "This device";
    private const string AddressErrorText = "Enter a name or IPv4 address, optionally :port.";
    private const int Directions = 2;
    private const int SecondsPerMonth = 30 * 24 * 60 * 60;

    private readonly IPeerDirectory _peers;
    private readonly IDeviceStore _devices;
    private readonly ILocalSystemInfo _system;
    private readonly TimeProvider _time;
    private DeviceId _peerId;
    private string _peerName = string.Empty;
    private string _localName = UnknownLocalName;
    private LinkSettings? _link;
    private string _title = FallbackTitle;

    public EditDeviceViewModel(IPeerDirectory peers, IDeviceStore devices, ILocalSystemInfo system, TimeProvider time,
        ILogger<EditDeviceViewModel> logger)
        : base(logger)
    {
        ArgumentNullException.ThrowIfNull(peers);
        ArgumentNullException.ThrowIfNull(devices);
        ArgumentNullException.ThrowIfNull(system);
        ArgumentNullException.ThrowIfNull(time);
        _peers = peers;
        _devices = devices;
        _system = system;
        _time = time;
        Address = string.Empty;
        LinkSpeedText = string.Empty;
        ConfirmText = string.Empty;
        NameText = string.Empty;
        PairedText = string.Empty;
        FingerprintText = string.Empty;
        VersionText = string.Empty;
        WhoCanStartText = string.Empty;
        LinkSpeedHelp = string.Empty;
        MonitoringLabel = string.Empty;
        AllowThroughputLabel = string.Empty;
        RevokeTitle = string.Empty;
        RevokeText = string.Empty;
        ConfirmLabel = string.Empty;
        KeepLabel = string.Empty;
        RevokeButtonLabel = string.Empty;
    }

    /// <summary>"Edit Branch-02".</summary>
    public override string Title => _title;

    // ===== Connection =====

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial string Address { get; set; }

    /// <summary>The field error under Address; null while the address parses.</summary>
    public string? AddressError => IsAddressValid ? null : AddressErrorText;

    public bool IsAddressInvalid => !IsAddressValid;

    public string AddressLabel { get; } = "Address";

    /// <summary>"Branch-02 (PC name BRANCH02-PC) · renamed on that device in its Settings".</summary>
    [ObservableProperty]
    public partial string NameText { get; private set; }

    /// <summary>"12 Nov 14:31 by a.lee · fingerprint " (the fingerprint follows in Consolas).</summary>
    [ObservableProperty]
    public partial string PairedText { get; private set; }

    /// <summary>"9C11-07D2-A4E8".</summary>
    [ObservableProperty]
    public partial string FingerprintText { get; private set; }

    /// <summary>"1.0.0 · last resolved 10.20.0.5".</summary>
    [ObservableProperty]
    public partial string VersionText { get; private set; }

    /// <summary>"Both devices", "HQ only", … (DisplayText.WhoCanStartTests).</summary>
    [ObservableProperty]
    public partial string WhoCanStartText { get; private set; }

    /// <summary>"Revoked 12 Nov" for a revoked peer (the modal then shows its facts only, § 8 Q3); otherwise null.</summary>
    [ObservableProperty]
    public partial string? RevokedText { get; private set; }

    /// <summary>False for a revoked or vanished peer: fields read-only, no Save and no Revoke.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSaveVisible), nameof(IsStartRevokeVisible), nameof(AreFieldsReadOnly))]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand), nameof(StartRevokeCommand))]
    public partial bool IsEditable { get; private set; }

    public bool AreFieldsReadOnly => !IsEditable;

    // ===== Tests and monitoring =====

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial string LinkSpeedText { get; set; }

    /// <summary>"Enter 1 to 100,000 Mbit/s, or leave it blank." while the link speed does not parse (§ 8 Q4).</summary>
    public string? LinkSpeedError => TryParseLinkSpeed(LinkSpeedText, out _)
        ? null
        : "Enter 1 to " + DisplayText.Count(NetworkTesterDefaults.MaxLinkSpeedMbps) + " Mbit/s, or leave it blank.";

    public bool IsLinkSpeedInvalid => LinkSpeedError is not null;

    public string LinkSpeedLabel { get; } = "Link speed (optional)";

    public string LinkSpeedUnit { get; } = "Mbit/s";

    /// <summary>"Run test suggests half of it (400 Mbit/s) and warns above that. Left blank, tests are capped at 100 Mbit/s."</summary>
    [ObservableProperty]
    public partial string LinkSpeedHelp { get; private set; }

    [ObservableProperty]
    public partial bool MonitoringEnabled { get; set; }

    /// <summary>"Continuous monitoring (RTT, loss, jitter · about 5 GB a month)"; the volume follows Metered (§ 8 Q13).</summary>
    [ObservableProperty]
    public partial string MonitoringLabel { get; private set; }

    [ObservableProperty]
    public partial bool AllowThroughput { get; set; }

    /// <summary>"Allow throughput tests from Branch-02".</summary>
    [ObservableProperty]
    public partial string AllowThroughputLabel { get; private set; }

    [ObservableProperty]
    public partial bool Metered { get; set; }

    public string MeteredLabel { get; } = "Metered link (4G/5G backup): slower monitoring and stronger warnings";

    public string ConnectionHeading { get; } = "Connection";

    public string TestsHeading { get; } = "Tests and monitoring";

    // ===== Revoke =====

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSaveVisible), nameof(IsStartRevokeVisible), nameof(IsCancelVisible))]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand), nameof(RevokeCommand), nameof(KeepPeerCommand), nameof(StartRevokeCommand))]
    public partial bool IsRevokePanelOpen { get; private set; }

    /// <summary>"Revoke Branch-02".</summary>
    [ObservableProperty]
    public partial string RevokeTitle { get; private set; }

    /// <summary>"HQ will refuse Branch-02 from now on … Branch-03 and Branch-04 still trust Branch-02; revoke it there too if needed."</summary>
    [ObservableProperty]
    public partial string RevokeText { get; private set; }

    /// <summary>"Type Branch-02 to confirm".</summary>
    [ObservableProperty]
    public partial string ConfirmLabel { get; private set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RevokeCommand))]
    public partial string ConfirmText { get; set; }

    /// <summary>"Keep Branch-02".</summary>
    [ObservableProperty]
    public partial string KeepLabel { get; private set; }

    /// <summary>"Revoke Branch-02".</summary>
    [ObservableProperty]
    public partial string RevokeButtonLabel { get; private set; }

    public string StartRevokeLabel { get; } = "Revoke…";

    public string CancelLabel { get; } = "Cancel";

    public string SaveLabel { get; } = "Save";

    public bool IsSaveVisible => IsEditable && !IsRevokePanelOpen;

    public bool IsStartRevokeVisible => IsEditable && !IsRevokePanelOpen;

    public bool IsCancelVisible => !IsRevokePanelOpen;

    protected override bool CancelResult => false;

    private bool IsAddressValid => PeerAddress.TryParse(Address, NetworkTesterDefaults.ControlPort, out _);

    public override async Task LoadAsync(NavTarget target, CancellationToken ct)
    {
        if (target is not NavTarget.EditDevice edit)
        {
            throw new ArgumentException("Edit device opens for NavTarget.EditDevice only.", nameof(target));
        }

        _peerId = edit.PeerId;
        var local = await _devices.GetLocalAsync(ct).ConfigureAwait(true);
        _localName = local?.Name ?? UnknownLocalName;
        var view = _peers.Peers.FirstOrDefault(p => p.Peer.Id == _peerId);
        if (view is null)
        {
            ErrorText = "This device is no longer paired.";
            IsEditable = false;
            return;
        }

        ShowPeer(view);
    }

    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnPropertyChanged(e);
        if (e.PropertyName == nameof(IsCloseBlocked))
        {
            CloseModalCommand.NotifyCanExecuteChanged();
        }
        else if (e.PropertyName == nameof(IsBusy))
        {
            KeepPeerCommand.NotifyCanExecuteChanged();
        }
    }

    internal static bool TryParseLinkSpeed(string? text, out int? speedMbps)
    {
        speedMbps = null;
        var digits = (text ?? string.Empty).Replace(" ", string.Empty, StringComparison.Ordinal)
            .Replace(",", string.Empty, StringComparison.Ordinal);
        if (digits.Length == 0)
        {
            return true;
        }

        if (!digits.All(char.IsAsciiDigit)
            || !int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out var value)
            || value < 1 || value > NetworkTesterDefaults.MaxLinkSpeedMbps)
        {
            return false;
        }

        speedMbps = value;
        return true;
    }

    /// <summary>Monitoring probes both ways for 30 days: pps × (probe + IPv4/UDP header) × 2 directions.</summary>
    internal static long MonitoringBytesPerMonth(bool metered)
    {
        var pps = metered ? NetworkTesterDefaults.MonitoringMeteredRatePps : NetworkTesterDefaults.MonitoringRatePps;
        return (long)pps * (NetworkTesterDefaults.MonitoringProbeBytes + NetworkTesterDefaults.UdpIPv4OverheadBytes) * Directions * SecondsPerMonth;
    }

    // ===== Commands =====

    [RelayCommand(CanExecute = nameof(CanSave))]
    private async Task SaveAsync(CancellationToken ct)
    {
        var latest = _peers.Peers.FirstOrDefault(p => p.Peer.Id == _peerId);
        if (latest is null || latest.Peer.IsRevoked || latest.Status.Reachability == Reachability.Revoked)
        {
            ErrorText = _peerName + " was revoked or removed meanwhile. Nothing was saved.";
            IsEditable = false;
            return;
        }

        if (!IsAddressValid || !TryParseLinkSpeed(LinkSpeedText, out var speed))
        {
            return;
        }

        var address = Address.Trim();
        var link = latest.Link with
        {
            LinkSpeedMbps = speed,
            MonitoringEnabled = MonitoringEnabled,
            AllowThroughputFromPeer = AllowThroughput,
            Metered = Metered,
        };
        await RunSafeAsync(async c =>
        {
            if (!string.Equals(address, latest.Peer.AdvertisedAddress, StringComparison.OrdinalIgnoreCase))
            {
                await _peers.UpdateAddressAsync(_peerId, address, c).ConfigureAwait(true);
            }

            await _peers.SaveLinkSettingsAsync(link, c).ConfigureAwait(true);
            Close(true);
        }, "Could not save", ct).ConfigureAwait(true);
    }

    [RelayCommand]
    private void CancelEdit() => Close(false);

    /// <summary>The header ×: refused while the Revoke panel is open, like Esc (U-7).</summary>
    [RelayCommand(CanExecute = nameof(CanCloseModal))]
    private void CloseModal() => Cancel();

    /// <summary>"Revoke…": opens the inline panel with an empty confirmation; Esc, × and closing the window wait for Keep.</summary>
    [RelayCommand(CanExecute = nameof(CanStartRevoke))]
    private void StartRevoke()
    {
        RevokeText = ComposeRevokeText();
        ConfirmText = string.Empty;
        ErrorText = null;
        IsRevokePanelOpen = true;
        IsCloseBlocked = true;
    }

    /// <summary>"Keep Branch-02" and Esc while the panel is open.</summary>
    [RelayCommand(CanExecute = nameof(CanKeepPeer))]
    private void KeepPeer()
    {
        IsRevokePanelOpen = false;
        IsCloseBlocked = false;
        ConfirmText = string.Empty;
        ErrorText = null;
    }

    [RelayCommand(CanExecute = nameof(CanRevoke))]
    private Task RevokeAsync(CancellationToken ct) => RunSafeAsync(async c =>
    {
        await _peers.RevokeAsync(_peerId, _system.UserName, c).ConfigureAwait(true);
        IsCloseBlocked = false;
        Close(true);
    }, "Could not revoke", ct);

    private bool CanSave() => IsEditable && !IsRevokePanelOpen && IsAddressValid && TryParseLinkSpeed(LinkSpeedText, out _);

    private bool CanCloseModal() => !IsCloseBlocked;

    private bool CanStartRevoke() => IsEditable && !IsRevokePanelOpen;

    private bool CanKeepPeer() => IsRevokePanelOpen && !IsBusy;

    /// <summary>The mockup's rule: <c>typed.trim() === name</c> — ordinal and case-sensitive (G8).</summary>
    private bool CanRevoke() => IsRevokePanelOpen && string.Equals(ConfirmText.Trim(), _peerName, StringComparison.Ordinal);

    // ===== State =====

    partial void OnAddressChanged(string value)
    {
        OnPropertyChanged(nameof(AddressError));
        OnPropertyChanged(nameof(IsAddressInvalid));
    }

    partial void OnLinkSpeedTextChanged(string value)
    {
        OnPropertyChanged(nameof(LinkSpeedError));
        OnPropertyChanged(nameof(IsLinkSpeedInvalid));
        LinkSpeedHelp = ComposeLinkSpeedHelp(value);
    }

    partial void OnMeteredChanged(bool value) => MonitoringLabel = ComposeMonitoringLabel(value);

    private void ShowPeer(PeerView view)
    {
        var peer = view.Peer;
        var now = _time.GetUtcNow();
        var zone = _time.LocalTimeZone;
        _peerName = peer.Name;
        _link = view.Link;
        _title = "Edit " + peer.Name;
        OnPropertyChanged(nameof(Title));

        NameText = string.Equals(peer.Name, peer.Hostname, StringComparison.OrdinalIgnoreCase)
            ? peer.Hostname + " · its PC name, renamed on that device in its Settings"
            : peer.Name + " (PC name " + peer.Hostname + ") · renamed on that device in its Settings";
        PairedText = DisplayText.Date(peer.PairedUtc, now, zone) + " " + DisplayText.TimeOfDay(peer.PairedUtc, zone)
            + " by " + peer.PairedBy + " · fingerprint ";
        FingerprintText = peer.Fingerprint.ShortForm;
        VersionText = peer.AppVersion + (peer.LastResolvedAddress is { Length: > 0 } resolved ? " · last resolved " + resolved : string.Empty);
        WhoCanStartText = DisplayText.WhoCanStartTests(peer.DialDirections, _localName, peer.Name);
        var revoked = peer.RevokedUtc ?? (view.Status.Reachability == Reachability.Revoked ? now : null);
        RevokedText = revoked is { } when ? "Revoked " + DisplayText.Date(when, now, zone) : null;

        Address = peer.AdvertisedAddress;
        LinkSpeedText = view.Link.LinkSpeedMbps is { } speed ? DisplayText.Count(speed) : string.Empty;
        LinkSpeedHelp = ComposeLinkSpeedHelp(LinkSpeedText);
        MonitoringEnabled = view.Link.MonitoringEnabled;
        AllowThroughput = view.Link.AllowThroughputFromPeer;
        Metered = view.Link.Metered;
        MonitoringLabel = ComposeMonitoringLabel(Metered);
        AllowThroughputLabel = "Allow throughput tests from " + peer.Name;

        RevokeTitle = "Revoke " + peer.Name;
        RevokeButtonLabel = "Revoke " + peer.Name;
        KeepLabel = "Keep " + peer.Name;
        ConfirmLabel = "Type " + peer.Name + " to confirm";
        RevokeText = ComposeRevokeText();
        IsEditable = RevokedText is null;
    }

    private string ComposeLinkSpeedHelp(string text)
    {
        var cap = DisplayText.Mbps(NetworkTesterDefaults.BlankLinkSpeedCapMbps);
        var link = _link ?? LinkSettings.DefaultFor(_peerId);
        return TryParseLinkSpeed(text, out var speed) && speed is not null
            ? "Run test suggests half of it (" + DisplayText.Mbps((link with { LinkSpeedMbps = speed }).DefaultRateMbps)
                + ") and warns above that. Left blank, tests are capped at " + cap + "."
            : "Run test suggests half of the link speed and warns above that. Left blank, tests are capped at " + cap + ".";
    }

    private static string ComposeMonitoringLabel(bool metered) =>
        "Continuous monitoring (RTT, loss, jitter · " + DisplayText.VolumeRounded(MonitoringBytesPerMonth(metered)) + " a month)";

    /// <summary>
    /// This device's other non-revoked peers are named as the devices that "still trust" the peer (§ 8 Q5: a mesh
    /// assumption; this device cannot know who else paired with it).
    /// </summary>
    private string ComposeRevokeText()
    {
        var text = _localName + " will refuse " + _peerName + " from now on and stop its monitoring. Pairing again needs a new code.";
        var others = _peers.Peers
            .Where(p => p.Peer.Id != _peerId && !p.Peer.IsRevoked && p.Status.Reachability != Reachability.Revoked)
            .Select(p => p.Peer.Name)
            .ToList();
        return others.Count == 0
            ? text
            : text + " " + DisplayText.NameList(others) + (others.Count == 1 ? " still trusts " : " still trust ") + _peerName
                + "; revoke it there too if needed.";
    }
}
