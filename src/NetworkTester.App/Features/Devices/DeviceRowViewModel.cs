using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NetworkTester.App.Navigation;
using NetworkTester.Domain.Badges;
using NetworkTester.Domain.Clock;
using NetworkTester.Domain.Devices;
using NetworkTester.Domain.Formatting;
using NetworkTester.Engine.Peers;

namespace NetworkTester.App.Features.Devices;

/// <summary>
/// One row of the Devices table (Main.dc.html). Updated in place by <see cref="Apply"/> so a refresh never rebuilds the
/// row (G1); <see cref="Tick"/> re-words the ages each second (G2). Texts come from <see cref="DeviceRowMapper"/>.
/// </summary>
public sealed partial class DeviceRowViewModel : ObservableObject
{
    private PeerView? _view;
    private RowContext? _context;

    internal DeviceRowViewModel(DeviceId peerId, Func<NavTarget, Task> navigate)
    {
        ArgumentNullException.ThrowIfNull(navigate);
        PeerId = peerId;
        Name = string.Empty;
        NameAutomationName = string.Empty;
        AddressPrimary = string.Empty;
        VersionText = string.Empty;
        ReachableText = string.Empty;
        RttText = DisplayText.Dash;
        LossText = DisplayText.Dash;
        JitterText = DisplayText.Dash;
        ThroughputText = DisplayText.Dash;
        ClockText = DisplayText.Dash;
        OpenLinkDetailCommand = new AsyncRelayCommand(() => navigate(new NavTarget.LinkDetail(PeerId)));
        RunTestCommand = new AsyncRelayCommand(() => navigate(new NavTarget.RunTest(PeerId)), () => CanRunTest);
        EditCommand = new AsyncRelayCommand(() => navigate(new NavTarget.EditDevice(PeerId)));
    }

    public DeviceId PeerId { get; }

    /// <summary>The name link (SemiBold, body colour; the grey of "—" when revoked).</summary>
    [ObservableProperty]
    public partial string Name { get; private set; }

    /// <summary>"Branch-02, open history" (U-15).</summary>
    [ObservableProperty]
    public partial string NameAutomationName { get; private set; }

    /// <summary>The whole row greys out; Run test is gone, Edit stays (§ 8 Q3).</summary>
    [ObservableProperty]
    public partial bool IsRevoked { get; private set; }

    [ObservableProperty]
    public partial string AddressPrimary { get; private set; }

    /// <summary>"10.20.0.5" / "via NAT · tests run from HQ" / "address changed 09:14 (was 10.1.2.3)"; null = one line.</summary>
    [ObservableProperty]
    public partial string? AddressSecondary { get; private set; }

    [ObservableProperty]
    public partial string VersionText { get; private set; }

    /// <summary>"older than HQ".</summary>
    [ObservableProperty]
    public partial string? VersionNote { get; private set; }

    /// <summary>Both version lines amber.</summary>
    [ObservableProperty]
    public partial bool IsVersionOlder { get; private set; }

    /// <summary>The dot colour (ReachabilityToBrushConverter) and the text colour.</summary>
    [ObservableProperty]
    public partial Reachability Reachability { get; private set; }

    /// <summary>False for a revoked peer: no dot.</summary>
    [ObservableProperty]
    public partial bool HasDot { get; private set; }

    /// <summary>Not running / not heard yet: a hollow grey ring.</summary>
    [ObservableProperty]
    public partial bool IsDotHollow { get; private set; }

    /// <summary>"Up · 4 s ago", "Degraded · 1 min", "Unreachable · 2 min", "Not running", "Not heard yet", "Revoked".</summary>
    [ObservableProperty]
    public partial string ReachableText { get; private set; }

    /// <summary>"app closed since 08:40" / the revoke date "12 Nov".</summary>
    [ObservableProperty]
    public partial string? ReachableNote { get; private set; }

    /// <summary>Unreachable: SemiBold red.</summary>
    [ObservableProperty]
    public partial bool IsReachableStrong { get; private set; }

    [ObservableProperty]
    public partial string RttText { get; private set; }

    [ObservableProperty]
    public partial string LossText { get; private set; }

    [ObservableProperty]
    public partial string JitterText { get; private set; }

    /// <summary>Null = normal text; Amber / Red SemiBold (§ 8 Q2). Always null for stale or missing values.</summary>
    [ObservableProperty]
    public partial Level? LossLevel { get; private set; }

    /// <summary>A coloured loss is SemiBold (mockup row 2).</summary>
    [ObservableProperty]
    public partial bool IsLossStrong { get; private set; }

    /// <summary>RTT, Loss and Jitter are "—" or stale: the grey of "—", never green.</summary>
    [ObservableProperty]
    public partial bool AreLiveValuesDisabled { get; private set; }

    /// <summary>The live values are older than their update interval (PRP 14's IsStale).</summary>
    [ObservableProperty]
    public partial bool AreLiveValuesStale { get; private set; }

    /// <summary>How old stale live values are ("3 min ago"), shown under the RTT; null when fresh.</summary>
    [ObservableProperty]
    public partial string? LiveAgeText { get; private set; }

    [ObservableProperty]
    public partial string ThroughputText { get; private set; }

    /// <summary>"today 09:12" / "yesterday" / "3 days ago" / "12 Nov".</summary>
    [ObservableProperty]
    public partial string? ThroughputWhen { get; private set; }

    /// <summary>No throughput run yet: "—" in the grey of missing values.</summary>
    [ObservableProperty]
    public partial bool IsThroughputMissing { get; private set; }

    /// <summary>The row is not Up: the last throughput is muted (mockup rows 3–4).</summary>
    [ObservableProperty]
    public partial bool IsThroughputOld { get; private set; }

    [ObservableProperty]
    public partial string ClockText { get; private set; }

    [ObservableProperty]
    public partial ClockStatusKind ClockKind { get; private set; }

    [ObservableProperty]
    public partial bool CanRunTest { get; private set; }

    /// <summary>PeerStatus.RunTestDisabledReason verbatim ("DR-Site's app is closed"): the disabled link's tooltip and help text.</summary>
    [ObservableProperty]
    public partial string? RunTestDisabledReason { get; private set; }

    public IAsyncRelayCommand OpenLinkDetailCommand { get; }

    public IAsyncRelayCommand RunTestCommand { get; }

    public IAsyncRelayCommand EditCommand { get; }

    /// <summary>Takes the latest engine view of this peer; only changed texts raise PropertyChanged.</summary>
    internal void Apply(PeerView view, RowContext context, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(view);
        ArgumentNullException.ThrowIfNull(context);
        if (view.Peer.Id != PeerId)
        {
            throw new ArgumentException("The view belongs to another peer.", nameof(view));
        }

        _view = view;
        _context = context;
        var peer = view.Peer;
        var status = peer.IsRevoked && view.Status.Reachability != Reachability.Revoked
            ? view.Status with { Reachability = Reachability.Revoked }
            : view.Status;

        Name = peer.Name;
        NameAutomationName = peer.Name + ", open history";
        IsRevoked = status.Reachability == Reachability.Revoked;

        var version = DeviceRowMapper.Version(peer.AppVersion, context.LocalVersion, context.LocalName);
        VersionText = version.Text;
        VersionNote = version.Note;
        IsVersionOlder = version.IsOlder;

        var clock = DeviceRowMapper.Clock(status.Clock, status.Reachability);
        ClockText = clock.Text;
        ClockKind = clock.Kind;

        CanRunTest = status.RunTestDisabledReason is null && !IsRevoked;
        RunTestDisabledReason = IsRevoked ? null : status.RunTestDisabledReason;
        RunTestCommand.NotifyCanExecuteChanged();

        ApplyTimed(peer, status, context, nowUtc);
    }

    /// <summary>The 1 s refresh: ages, "today"/"yesterday" and staleness re-worded from the last view.</summary>
    internal void Tick(DateTimeOffset nowUtc)
    {
        if (_view is not null && _context is not null)
        {
            Apply(_view, _context, nowUtc);
        }
    }

    private void ApplyTimed(PeerDevice peer, PeerStatus status, RowContext context, DateTimeOffset nowUtc)
    {
        var address = DeviceRowMapper.Address(peer, context.LocalName, nowUtc, context.LocalZone);
        AddressPrimary = address.Primary;
        AddressSecondary = address.Secondary;

        var reachable = DeviceRowMapper.Reachable(status, peer.RevokedUtc, nowUtc, context.LocalZone);
        Reachability = reachable.Reachability;
        HasDot = reachable.HasDot;
        IsDotHollow = reachable.IsHollow;
        ReachableText = reachable.Text;
        ReachableNote = reachable.Note;
        IsReachableStrong = reachable.IsStrong;

        var live = DeviceRowMapper.Live(status, nowUtc);
        RttText = live.Rtt;
        LossText = live.Loss;
        JitterText = live.Jitter;
        LossLevel = live.LossLevel;
        IsLossStrong = live.LossLevel is not null;
        AreLiveValuesDisabled = live.IsDisabled;
        AreLiveValuesStale = live.IsStale;
        LiveAgeText = live.AgeText;

        var throughput = DeviceRowMapper.LastThroughput(status, nowUtc, context.LocalZone);
        ThroughputText = throughput.Text;
        ThroughputWhen = throughput.When;
        IsThroughputMissing = throughput.IsMissing || IsRevoked;
        IsThroughputOld = throughput.IsMuted;
    }
}
