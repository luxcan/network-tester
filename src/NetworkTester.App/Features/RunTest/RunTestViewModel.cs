using System.ComponentModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using NetworkTester.App.Dialogs;
using NetworkTester.App.Infrastructure;
using NetworkTester.App.Navigation;
using NetworkTester.Domain.Devices;
using NetworkTester.Domain.Formatting;
using NetworkTester.Domain.Limits;
using NetworkTester.Domain.Profiles;
using NetworkTester.Domain.Runs;
using NetworkTester.Domain.Specs;
using NetworkTester.Engine.Peers;
using NetworkTester.Engine.Persistence;
using NetworkTester.Engine.Platform;
using NetworkTester.Engine.Runs;
using NetworkTester.Engine.Sessions;

namespace NetworkTester.App.Features.RunTest;

/// <summary>
/// The one Run test modal (TestModal.dc.html, FEATURES 2.4, 2.7.4): four profile cards, the typed durations and rate, "What
/// will run" from <see cref="ProfilePlanner"/>, the granted values from <see cref="IRunCoordinator.PreflightAsync"/>
/// (debounced 300 ms, G6), the load box and tick from <see cref="RunTestValidator"/> / <see cref="LoadBoxBuilder"/> —
/// this view model composes none of those texts — and Start, which closes the modal and opens the run's Run detail (G8).
/// </summary>
public sealed partial class RunTestViewModel : ModalViewModel<RunId?>
{
    internal static readonly TimeSpan PreflightDebounce = TimeSpan.FromMilliseconds(300);

    private static readonly TimeSpan s_lastTestLookBack = TimeSpan.FromDays(365);

    private readonly IRunCoordinator _coordinator;
    private readonly IRunQueries _queries;
    private readonly IPeerDirectory _peers;
    private readonly IDeviceStore _devices;
    private readonly ILocalSystemInfo _system;
    private readonly INavigationService _navigation;
    private readonly IUiDispatcher _ui;
    private readonly TimeProvider _time;

    private DeviceId _peerId;
    private string _title = "Run test";
    private string _peerName = "the other device";
    private string _peerVersion = string.Empty;
    private string _localName = "this device";
    private LinkSettings _link = LinkSettings.DefaultFor(default);
    private DateTimeOffset? _lastTestUtc;
    private RunTestValidation? _validation;
    private bool _loading;
    private bool _loaded;
    private bool _starting;
    private bool _closed;

    // What the last preflight found (G6): kept and shown until the next one answers.
    private ITimer? _debounce;
    private CancellationTokenSource? _preflightCancel;
    private RunPreflight? _preflight;
    private RunRequest? _preflightRequest;
    private bool _preflightReached;
    private string? _unreachableText;
    private BusyInfo? _localBusy;
    private BusyInfo? _preflightPeerBusy;
    private string? _heavyRefusalText;

    public RunTestViewModel(IRunCoordinator coordinator, IRunQueries queries, IPeerDirectory peers, IDeviceStore devices,
        ILocalSystemInfo system, INavigationService navigation, IUiDispatcher ui, TimeProvider time, ILogger<RunTestViewModel> logger)
        : base(logger)
    {
        ArgumentNullException.ThrowIfNull(coordinator);
        ArgumentNullException.ThrowIfNull(queries);
        ArgumentNullException.ThrowIfNull(peers);
        ArgumentNullException.ThrowIfNull(devices);
        ArgumentNullException.ThrowIfNull(system);
        ArgumentNullException.ThrowIfNull(navigation);
        ArgumentNullException.ThrowIfNull(ui);
        ArgumentNullException.ThrowIfNull(time);
        _coordinator = coordinator;
        _queries = queries;
        _peers = peers;
        _devices = devices;
        _system = system;
        _navigation = navigation;
        _ui = ui;
        _time = time;
        Profiles =
        [
            new(ProfileKind.QuickCheck, "Quick check", "Connect time and latency. No load on the link.", "about 30 s", isHeavy: false, Select),
            new(ProfileKind.Latency, "Latency", "Full UDP echo: RTT, loss by direction, jitter. You choose how long.", "1 min to 24 h",
                isHeavy: false, Select),
            new(ProfileKind.Throughput, "Throughput", "TCP, one direction after the other. You choose rate and time.",
                "10 s to 1 h each way · loads link", isHeavy: true, Select),
            new(ProfileKind.CommissionLink, "Commission link", "Everything, plus latency while loaded. You choose rate and times.",
                "about 2 min by default · loads link", isHeavy: true, Select),
        ];
        HeaderLine = string.Empty;
        LatencyDurationText = string.Empty;
        RateText = string.Empty;
        DurationPerDirectionText = string.Empty;
        RatePercentText = string.Empty;
        FooterHint = string.Empty;
        Phases = [];
        Closed += OnClosed;
    }

    /// <summary>"Run test · HQ ↔ Branch-02".</summary>
    public override string Title => _title;

    public IReadOnlyList<ProfileCardViewModel> Profiles { get; }

    public IReadOnlyList<DurationUnitOption> LatencyUnits { get; } =
        [new(DurationUnit.Minutes, "minutes"), new(DurationUnit.Hours, "hours")];

    public IReadOnlyList<DurationUnitOption> DurationPerDirectionUnits { get; } =
        [new(DurationUnit.Seconds, "seconds"), new(DurationUnit.Minutes, "minutes"), new(DurationUnit.Hours, "hours")];

    /// <summary>The peer line under the title (PRP 18 § 5 header table).</summary>
    [ObservableProperty]
    public partial string HeaderLine { get; private set; }

    [ObservableProperty]
    public partial PeerReadiness Readiness { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(LatencyLabel), nameof(LatencyHelp))]
    public partial ProfileKind SelectedProfile { get; private set; }

    [ObservableProperty]
    public partial bool ShowsLatencyDuration { get; private set; }

    /// <summary>"Run for" (Latency) / "Latency part for" (Commission link).</summary>
    public string LatencyLabel => SelectedProfile == ProfileKind.CommissionLink ? "Latency part for" : "Run for";

    public string LatencyHelp => SelectedProfile == ProfileKind.CommissionLink
        ? "the idle latency part, before the load"
        : "no load on the link · about 0.1 Mbit/s each way · keep the app open at both ends";

    [ObservableProperty]
    public partial string LatencyDurationText { get; set; }

    [ObservableProperty]
    public partial DurationUnit LatencyDurationUnit { get; set; }

    /// <summary>"Enter 1 minute to 24 hours." (RunTestValidator) or null.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsLatencyDurationInvalid))]
    public partial string? LatencyDurationError { get; private set; }

    public bool IsLatencyDurationInvalid => LatencyDurationError is not null;

    [ObservableProperty]
    public partial bool ShowsHeavyFields { get; private set; }

    /// <summary>Default: half the link speed (<see cref="LinkSettings.DefaultRateMbps"/>).</summary>
    [ObservableProperty]
    public partial string RateText { get; set; }

    /// <summary>"50 % of the 800 Mbit/s link speed" (+ " · above half"), "link speed 800 Mbit/s" while invalid (LoadBoxBuilder.RateNote).</summary>
    [ObservableProperty]
    public partial string RatePercentText { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsRateInvalid))]
    public partial bool IsRateAboveHalf { get; private set; }

    /// <summary>"Enter 1 to 800 Mbit/s (the link speed set in Edit device)." or null.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsRateInvalid))]
    public partial string? RateError { get; private set; }

    /// <summary>The rate box border is red while invalid and while above half (TestModal.dc.html <c>rateInputStyle</c>).</summary>
    public bool IsRateInvalid => RateError is not null || IsRateAboveHalf;

    [ObservableProperty]
    public partial string DurationPerDirectionText { get; set; }

    [ObservableProperty]
    public partial DurationUnit DurationPerDirectionUnit { get; set; }

    /// <summary>"Enter 5 seconds to 1 hour." or null.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsDurationPerDirectionInvalid))]
    public partial string? DurationPerDirectionError { get; private set; }

    public bool IsDurationPerDirectionInvalid => DurationPerDirectionError is not null;

    /// <summary>The responder's reasons for what it granted ("Branch-02 allows at most 600 Mbit/s, so the test runs at that.") and any refusal.</summary>
    [ObservableProperty]
    public partial string? GrantText { get; private set; }

    [ObservableProperty]
    public partial IReadOnlyList<PhaseLineViewModel> Phases { get; private set; }

    /// <summary>The amber / red box (LoadBoxBuilder, with the granted values when the responder lowered them); null when not shown.</summary>
    [ObservableProperty]
    public partial LoadBox? LoadBox { get; private set; }

    [ObservableProperty]
    public partial bool IsConfirmed { get; set; }

    /// <summary>"Could not start: …" — the modal stays open with every value kept.</summary>
    [ObservableProperty]
    public partial string? StartErrorText { get; private set; }

    /// <summary>RunTestValidation.FooterHint ("Total about 30 s · …", "Tick the confirmation above to start", "Start is off: …").</summary>
    [ObservableProperty]
    public partial string FooterHint { get; private set; }

    protected override RunId? CancelResult => null;

    public override async Task LoadAsync(NavTarget target, CancellationToken ct)
    {
        if (target is not NavTarget.RunTest runTest)
        {
            throw new ArgumentException("The Run test modal opens for a NavTarget.RunTest.", nameof(target));
        }

        var local = await _devices.GetLocalAsync(ct).ConfigureAwait(true)
            ?? throw new InvalidOperationException("This device has no identity yet.");
        var view = FindPeer(runTest.PeerId) ?? throw new InvalidOperationException("That device is no longer paired.");
        _peerId = view.Peer.Id;
        _peerName = view.Peer.Name;
        _peerVersion = view.Peer.AppVersion;
        _localName = local.Name;
        _link = view.Link;
        _title = "Run test · " + DisplayText.Pair(_localName, _peerName);
        OnPropertyChanged(nameof(Title));
        _lastTestUtc = await LastTestAsync(ct).ConfigureAwait(true);

        var defaults = RunTestInput.Default(_link);
        _loading = true;
        LatencyDurationText = defaults.LatencyText;
        LatencyDurationUnit = defaults.LatencyUnit;
        RateText = defaults.RateText;
        DurationPerDirectionText = defaults.DurationPerDirectionText;
        DurationPerDirectionUnit = defaults.DurationPerDirectionUnit;
        if (runTest.Again is { } again)
        {
            FillFrom(again);
        }

        Select(InitialProfile(runTest, defaults.Profile));
        IsConfirmed = false;
        _loading = false;
        _loaded = true;
        Recompute(schedulePreflight: false);
        if (CanPreflight())
        {
            _ = PreflightNowAsync();
        }
    }

    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnPropertyChanged(e);
        if (e.PropertyName == nameof(IsCloseBlocked))
        {
            CloseModalCommand.NotifyCanExecuteChanged();
        }
    }

    /// <summary>Opens on Run again's profile, else the requested light profile, else the last light one, else Quick check.</summary>
    private static ProfileKind InitialProfile(NavTarget.RunTest target, ProfileKind lastLight)
    {
        if (target.Again is { } again && ProfilePlanner.IsUserProfile(again.Profile))
        {
            return again.Profile;
        }

        return target.Profile is { } requested && ProfilePlanner.IsUserProfile(requested) && !IsHeavy(requested) ? requested : lastLight;
    }

    private static bool IsHeavy(ProfileKind profile) => profile is ProfileKind.Throughput or ProfileKind.CommissionLink;

    private static bool UsesLatencyDuration(ProfileKind profile) => profile is ProfileKind.Latency or ProfileKind.CommissionLink;

    private static (string Text, DurationUnit Unit) TypedDuration(TimeSpan duration, bool allowSeconds)
    {
        var seconds = (long)Math.Round(duration.TotalSeconds);
        if (seconds > 0 && seconds % 3600 == 0)
        {
            return ((seconds / 3600).ToString(CultureInfo.InvariantCulture), DurationUnit.Hours);
        }

        if (!allowSeconds || (seconds > 0 && seconds % 60 == 0))
        {
            return ((seconds / 60.0).ToString(CultureInfo.InvariantCulture), DurationUnit.Minutes);
        }

        return (seconds.ToString(CultureInfo.InvariantCulture), DurationUnit.Seconds);
    }

    /// <summary>Run again: the same values (FEATURES 2.4); the tick stays cleared.</summary>
    private void FillFrom(RunRequest again)
    {
        if (again.LatencyDuration is { } latency)
        {
            (LatencyDurationText, LatencyDurationUnit) = TypedDuration(latency, allowSeconds: false);
        }

        if (again.RateMbps is { } rate)
        {
            RateText = rate.ToString(CultureInfo.InvariantCulture);
        }

        if (again.DurationPerDirection is { } perDirection)
        {
            (DurationPerDirectionText, DurationPerDirectionUnit) = TypedDuration(perDirection, allowSeconds: true);
        }
    }

    private void Select(ProfileKind profile)
    {
        SelectedProfile = profile;
        foreach (var card in Profiles)
        {
            card.IsSelected = card.Profile == profile;
        }
    }

    partial void OnSelectedProfileChanged(ProfileKind value) => FieldChanged(clearsTick: true);

    partial void OnLatencyDurationTextChanged(string value) => FieldChanged(clearsTick: false);

    partial void OnLatencyDurationUnitChanged(DurationUnit value) => FieldChanged(clearsTick: false);

    partial void OnRateTextChanged(string value) => FieldChanged(clearsTick: true);

    partial void OnDurationPerDirectionTextChanged(string value) => FieldChanged(clearsTick: true);

    partial void OnDurationPerDirectionUnitChanged(DurationUnit value) => FieldChanged(clearsTick: true);

    partial void OnIsConfirmedChanged(bool value)
    {
        if (!_loading && _loaded)
        {
            Recompute(schedulePreflight: false);
        }
    }

    /// <summary>G5: the rate, the duration each way, its unit and the profile clear the tick; the latency duration does not.</summary>
    private void FieldChanged(bool clearsTick)
    {
        if (_loading || !_loaded)
        {
            return;
        }

        if (clearsTick)
        {
            IsConfirmed = false;
        }

        StartErrorText = null;
        Recompute(schedulePreflight: true);
    }

    private PeerView? FindPeer(DeviceId id) => _peers.Peers.FirstOrDefault(view => view.Peer.Id == id);

    private RunTestInput CurrentInput() => new(SelectedProfile, LatencyDurationText, LatencyDurationUnit, RateText,
        DurationPerDirectionText, DurationPerDirectionUnit, IsConfirmed);

    /// <summary>The request from the typed values that parsed; an invalid one falls back to the profile default (null).</summary>
    private RunRequest CurrentRequest()
    {
        var validation = _validation ?? throw new InvalidOperationException("The modal is not loaded.");
        var heavy = IsHeavy(SelectedProfile);
        return new RunRequest(
            _peerId,
            SelectedProfile,
            UsesLatencyDuration(SelectedProfile) ? validation.LatencyDuration : null,
            heavy ? validation.RateMbps : null,
            heavy ? validation.DurationPerDirection : null,
            new ReportedUser(_system.UserName, _localName));
    }

    private void Recompute(bool schedulePreflight)
    {
        var status = FindPeer(_peerId)?.Status ?? new PeerStatus(Reachability.Unknown, null, Domain.Clock.ClockStatus.Unknown, null, null, null);
        var header = RunTestHeader.For(new RunTestHeaderInputs(_peerName, _peerVersion, _localName, status, _lastTestUtc,
            _preflightReached, _unreachableText, _localBusy, _preflightPeerBusy, _heavyRefusalText, _time.GetUtcNow(), _time.LocalTimeZone));
        HeaderLine = header.Text;
        Readiness = header.Readiness;
        foreach (var card in Profiles)
        {
            card.IsEnabled = header.BlockAllReason is null && !(card.IsHeavy && header.BlockHeavyReason is not null);
        }

        var heavy = IsHeavy(SelectedProfile);
        var blockedByPeer = header.BlockAllReason ?? (heavy ? header.BlockHeavyReason : null);
        var provisional = RunTestValidator.Validate(CurrentInput(), _link, _localName, _peerName, blockedByPeer);
        _validation = provisional;
        var request = CurrentRequest();
        var refusal = blockedByPeer is null ? SelectionRefusal(request) : null;
        _validation = refusal is null
            ? provisional
            : RunTestValidator.Validate(CurrentInput(), _link, _localName, _peerName, refusal.TrimEnd('.'));

        var shown = blockedByPeer is null;
        ShowsLatencyDuration = shown && UsesLatencyDuration(SelectedProfile);
        ShowsHeavyFields = shown && heavy;
        LatencyDurationError = _validation.ErrorFor(RunTestValidator.LatencyField);
        RateError = heavy ? _validation.ErrorFor(RunTestValidator.RateField) : null;
        DurationPerDirectionError = heavy ? _validation.ErrorFor(RunTestValidator.DurationPerDirectionField) : null;
        RatePercentText = LoadBoxBuilder.RateNote(_validation.RateMbps, _link);
        IsRateAboveHalf = heavy && _validation.LoadBox is { IsRed: true };
        Phases = [.. ProfilePlanner.Plan(request, _localName, _peerName, _link).Phases
            .Select((phase, i) => new PhaseLineViewModel((i + 1).ToString(CultureInfo.InvariantCulture), phase.DisplayName, phase.Detail))];
        GrantText = shown ? GrantSentences(refusal) : null;
        LoadBox = shown && heavy ? GrantedLoadBox(request) ?? _validation.LoadBox : null;
        FooterHint = _validation.FooterHint;
        StartCommand.NotifyCanExecuteChanged();

        if (schedulePreflight)
        {
            SchedulePreflight();
        }
    }

    /// <summary>The responder's own reasons, then a refusal of the current request (a Latency run already on the pair, a missing capability).</summary>
    private string? GrantSentences(string? refusal)
    {
        var reasons = (_preflight?.Grants ?? []).SelectMany(grant => grant.Reasons).Distinct(StringComparer.Ordinal).ToList();
        if (refusal is not null)
        {
            reasons.Add(refusal);
        }

        return reasons.Count == 0 ? null : string.Join(" ", reasons);
    }

    /// <summary>A refusal the last preflight gave for exactly this request, other than the busy and not-allowed cases the header carries.</summary>
    private string? SelectionRefusal(RunRequest request)
    {
        if (_preflight is not { } preflight || _preflightRequest != request)
        {
            return null;
        }

        return preflight.MissingCapabilityText
            ?? preflight.Grants.FirstOrDefault(grant => grant.Reject is { } reject && reject != TestRejectReason.NotAllowed
                && !(reject == TestRejectReason.Busy && preflight.PeerBusy is not null))?.RejectText;
    }

    /// <summary>The load box from the granted throughput spec when the responder lowered the request (only for the request it answered).</summary>
    private LoadBox? GrantedLoadBox(RunRequest request)
    {
        if (_preflight is not { } preflight || _preflightRequest != request)
        {
            return null;
        }

        var granted = preflight.Grants.Select(grant => grant.Granted).OfType<TcpThroughputSpec>().FirstOrDefault();
        var requested = preflight.Grants.Select(grant => grant.Requested).OfType<TcpThroughputSpec>().FirstOrDefault();
        if (granted is null || requested is null
            || (granted.RateMbps >= requested.RateMbps && granted.DurationPerDirection >= requested.DurationPerDirection))
        {
            return null;
        }

        return LoadBoxBuilder.Build(granted.RateMbps, granted.DurationPerDirection, _link, _localName, _peerName);
    }

    private bool CanPreflight()
    {
        var status = FindPeer(_peerId)?.Status;
        return !_closed && _validation is { Errors.Count: 0 }
            && status is not { Reachability: Reachability.NotRunning } && status?.RunTestDisabledReason is null;
    }

    /// <summary>G6: 300 ms after the last change; the previous call is cancelled when the next one starts.</summary>
    private void SchedulePreflight()
    {
        _debounce?.Dispose();
        _debounce = null;
        if (CanPreflight())
        {
            _debounce = _time.CreateTimer(_ => _ui.Post(() => _ = PreflightNowAsync()), null, PreflightDebounce, Timeout.InfiniteTimeSpan);
        }
    }

    private async Task PreflightNowAsync()
    {
        if (!CanPreflight())
        {
            return;
        }

        _preflightCancel?.Cancel();
        _preflightCancel?.Dispose();
        var cancel = new CancellationTokenSource();
        _preflightCancel = cancel;
        var request = CurrentRequest();
        try
        {
            var result = await _coordinator.PreflightAsync(request, cancel.Token).ConfigureAwait(true);
            if (!cancel.IsCancellationRequested && !_closed)
            {
                ApplyPreflight(request, result);
            }
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested)
        {
            // A newer preflight replaced this one.
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            LogPreflightFailed(Logger, ex);
            if (!cancel.IsCancellationRequested && !_closed)
            {
                _unreachableText = $"Could not reach {_peerName}: {ex.Message}";
                _preflightReached = false;
                Recompute(schedulePreflight: false);
            }
        }
    }

    private void ApplyPreflight(RunRequest request, RunPreflight result)
    {
        _preflight = result;
        _preflightRequest = request;
        _preflightReached = result.Failure is null && result.FailureText is null;
        _unreachableText = _preflightReached ? null : result.FailureText ?? $"Could not reach {_peerName}.";
        _localBusy = result.LocalBusy;
        _preflightPeerBusy = result.PeerBusy;
        if (result.Plan.IsHeavy && _preflightReached)
        {
            _heavyRefusalText = result.Grants.FirstOrDefault(grant => grant.Reject == TestRejectReason.NotAllowed)?.RejectText;
        }

        Recompute(schedulePreflight: false);
    }

    private async Task<DateTimeOffset?> LastTestAsync(CancellationToken ct)
    {
        var now = _time.GetUtcNow();
        var runs = await _queries.ListForPeerAsync(_peerId, now - s_lastTestLookBack, now, ct).ConfigureAwait(true);
        return runs.Count == 0 ? null : runs.Max(run => run.StartedUtc);
    }

    private bool CanStart() => _loaded && !_starting && _validation is { CanStart: true };

    /// <summary>G7: one run per press; G8: the modal is down before Run detail is shown.</summary>
    [RelayCommand(CanExecute = nameof(CanStart))]
    private async Task StartAsync(CancellationToken ct)
    {
        if (!CanStart())
        {
            return;
        }

        _starting = true;
        IsCloseBlocked = true;
        StartErrorText = null;
        StartCommand.NotifyCanExecuteChanged();
        var profile = SelectedProfile;
        IRunSession? session = null;
        try
        {
            session = await _coordinator.StartAsync(CurrentRequest(), ct).ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is not OperationCanceledException and not OutOfMemoryException)
        {
            LogRunStartFailed(Logger, profile, ex);
            StartErrorText = "Could not start: " + ex.Message;
        }
        finally
        {
            _starting = false;
            IsCloseBlocked = false;
            StartCommand.NotifyCanExecuteChanged();
        }

        if (session is null)
        {
            return;
        }

        if (!IsHeavy(profile))
        {
            await SaveLastLightProfileAsync(profile).ConfigureAwait(true);
        }

        Close(session.Id);
        await Completion.ConfigureAwait(true);
        await _navigation.NavigateAsync(new NavTarget.RunDetail(session.Id), CancellationToken.None).ConfigureAwait(true);
    }

    /// <summary>The modal next time opens on this light profile; a failure only costs that convenience (logged).</summary>
    private async Task SaveLastLightProfileAsync(ProfileKind profile)
    {
        try
        {
            var link = FindPeer(_peerId)?.Link ?? _link;
            await _peers.SaveLinkSettingsAsync(link with { LastLightProfile = profile }, CancellationToken.None).ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            LogLastProfileNotSaved(Logger, ex);
        }
    }

    private bool CanCloseModal() => !IsCloseBlocked;

    /// <summary>The ×: refused while a start is in flight (G7).</summary>
    [RelayCommand(CanExecute = nameof(CanCloseModal))]
    private void CloseModal() => Cancel();

    private void OnClosed(object? sender, EventArgs e)
    {
        _closed = true;
        _debounce?.Dispose();
        _debounce = null;
        _preflightCancel?.Cancel();
        _preflightCancel?.Dispose();
        _preflightCancel = null;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Run start failed ({Profile})")]
    private static partial void LogRunStartFailed(ILogger logger, ProfileKind profile, Exception exception);

    [LoggerMessage(Level = LogLevel.Information, Message = "Run test preflight failed")]
    private static partial void LogPreflightFailed(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The last light profile could not be saved")]
    private static partial void LogLastProfileNotSaved(ILogger logger, Exception exception);
}
