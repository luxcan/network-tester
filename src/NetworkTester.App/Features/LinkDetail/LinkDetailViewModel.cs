using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using NetworkTester.App.Controls;
using NetworkTester.App.Dialogs;
using NetworkTester.App.Infrastructure;
using NetworkTester.App.Navigation;
using NetworkTester.App.Shell;
using NetworkTester.Domain.Devices;
using NetworkTester.Domain.Formatting;
using NetworkTester.Domain.Runs;
using NetworkTester.Engine.Export;
using NetworkTester.Engine.Monitoring;
using NetworkTester.Engine.Peers;
using NetworkTester.Engine.Persistence;
using NetworkTester.Engine.Runs;

namespace NetworkTester.App.Features.LinkDetail;

/// <summary>
/// Link detail (LinkDetail.dc.html, FEATURES 2.5): the range picker over the pair's continuous-monitoring history, five KPI
/// cards, the RTT history chart with under-load spans, labelled gaps and timeline notes, and the Runs table whose Open goes
/// to Run detail. One query per range change, then once a minute for a relative range (G6, G13: the timer runs only while
/// the screen is shown); a custom range never refreshes. Export CSV writes the range, Copy summary its text.
/// </summary>
public sealed partial class LinkDetailViewModel : ViewModelBase
{
    public const string NoDataText = "No monitoring data in this range.";
    public const string RunsEmptyMessage = "No runs in this range.";

    internal static readonly TimeSpan RefreshInterval = TimeSpan.FromMinutes(1);

    private readonly IMonitoringService _monitoring;
    private readonly IRunQueries _queries;
    private readonly ITimelineNoteStore _notes;
    private readonly IPeerDirectory _peers;
    private readonly IDeviceStore _devices;
    private readonly IDialogService _dialogs;
    private readonly INavigationService _navigation;
    private readonly Func<CustomRangeViewModel> _customRange;
    private readonly Func<TimelineNoteViewModel> _noteModal;
    private readonly IRunExporter _exporter;
    private readonly SummaryTextBuilder _summary;
    private readonly IUiDispatcher _ui;
    private readonly TimeProvider _time;

    private DeviceId _peerId;
    private string _localName = string.Empty;
    private HistoryWindow? _custom;
    private LinkHistory? _history;
    private IReadOnlyList<RunListItem> _runItems = [];
    private IReadOnlyList<BreadcrumbPart> _breadcrumb = [];
    private ITimer? _refresh;
    private int _version;

    public LinkDetailViewModel(IMonitoringService monitoring, IRunQueries queries, ITimelineNoteStore notes, IPeerDirectory peers,
        IDeviceStore devices, IDialogService dialogs, INavigationService navigation, Func<CustomRangeViewModel> customRange,
        Func<TimelineNoteViewModel> noteModal, IRunExporter exporter, SummaryTextBuilder summary, ExportFeedback feedback,
        IUiDispatcher ui, TimeProvider time, ILogger<LinkDetailViewModel> logger)
        : base(logger)
    {
        ArgumentNullException.ThrowIfNull(monitoring);
        ArgumentNullException.ThrowIfNull(queries);
        ArgumentNullException.ThrowIfNull(notes);
        ArgumentNullException.ThrowIfNull(peers);
        ArgumentNullException.ThrowIfNull(devices);
        ArgumentNullException.ThrowIfNull(dialogs);
        ArgumentNullException.ThrowIfNull(navigation);
        ArgumentNullException.ThrowIfNull(customRange);
        ArgumentNullException.ThrowIfNull(noteModal);
        ArgumentNullException.ThrowIfNull(exporter);
        ArgumentNullException.ThrowIfNull(summary);
        ArgumentNullException.ThrowIfNull(feedback);
        ArgumentNullException.ThrowIfNull(ui);
        ArgumentNullException.ThrowIfNull(time);
        _monitoring = monitoring;
        _queries = queries;
        _notes = notes;
        _peers = peers;
        _devices = devices;
        _dialogs = dialogs;
        _navigation = navigation;
        _customRange = customRange;
        _noteModal = noteModal;
        _exporter = exporter;
        _summary = summary;
        _ui = ui;
        _time = time;
        Feedback = feedback;
        RangeOptions =
        [
            new(HistoryRange.LastHour, "1 h"),
            new(HistoryRange.Last24Hours, "24 h"),
            new(HistoryRange.Last7Days, "7 d"),
            new(HistoryRange.Last30Days, "30 d"),
            new(HistoryRange.Custom, "Custom…"),
        ];
        PeerName = string.Empty;
        ChartTitle = string.Empty;
        MeasuredFromText = string.Empty;
        ChartAutomationName = string.Empty;
        P50Legend = "p50 per minute";
        var empty = new KpiCardViewModel(string.Empty, DisplayText.Dash, null, null, null);
        Rtt = empty;
        Loss = empty;
        Jitter = empty;
        DelayVariation = empty;
        LastThroughput = empty;
        SelectRangeOption(HistoryRange.LastHour);
    }

    /// <summary>"Devices › Branch-02" ("Devices" goes back).</summary>
    public override IReadOnlyList<BreadcrumbPart> Breadcrumb => _breadcrumb;

    public IReadOnlyList<RangeOptionViewModel> RangeOptions { get; }

    public string RangeGroupName { get; } = "Time range";

    public ExportFeedback Feedback { get; }

    [ObservableProperty]
    public partial HistoryRange Range { get; private set; }

    [ObservableProperty]
    public partial string PeerName { get; private set; }

    [ObservableProperty]
    public partial KpiCardViewModel Rtt { get; private set; }

    [ObservableProperty]
    public partial KpiCardViewModel Loss { get; private set; }

    [ObservableProperty]
    public partial KpiCardViewModel Jitter { get; private set; }

    [ObservableProperty]
    public partial KpiCardViewModel DelayVariation { get; private set; }

    [ObservableProperty]
    public partial KpiCardViewModel LastThroughput { get; private set; }

    [ObservableProperty]
    public partial RttChartData? Chart { get; private set; }

    /// <summary>"Round-trip time, HQ ↔ Branch-02".</summary>
    [ObservableProperty]
    public partial string ChartTitle { get; private set; }

    /// <summary>"p50 per minute" up to 24 h, "p50 per hour" beyond (PRP 14's resolution).</summary>
    [ObservableProperty]
    public partial string P50Legend { get; private set; }

    public string BandLegend { get; } = HistoryChartDataBuilder.BandLabel;

    public string UnderLoadLegend { get; } = "under load (excluded from baseline)";

    public string AddNoteText { get; } = "Add note…";

    public string RunsHeading { get; } = "Runs";

    public string OpenText { get; } = "Open";

    /// <summary>PRP 14's caption, verbatim: "Measured from HQ · 10 pps · 72 B", "Measured from Branch-02 · 1 pps · 72 B".</summary>
    [ObservableProperty]
    public partial string MeasuredFromText { get; private set; }

    /// <summary>"RTT over the last hour: median 12.4 ms, p95 14.1 ms, 1 outage" (U-15).</summary>
    [ObservableProperty]
    public partial string ChartAutomationName { get; private set; }

    /// <summary>Why there is nothing to draw (G12): monitoring off, kept on the peer, or no data in range; null = the chart.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasChart))]
    public partial string? EmptyText { get; private set; }

    public bool HasChart => EmptyText is null;

    public ObservableCollection<RunRowViewModel> Runs { get; } = [];

    public ObservableCollection<NoteRowViewModel> Notes { get; } = [];

    [ObservableProperty]
    public partial bool HasNotes { get; private set; }

    [ObservableProperty]
    public partial string? RunsEmptyText { get; private set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RunTestCommand))]
    public partial bool CanRunTest { get; private set; }

    /// <summary>The disabled Run test's tooltip ("DR-Site's app is closed").</summary>
    [ObservableProperty]
    public partial string? RunTestDisabledReason { get; private set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CopySummaryCommand))]
    public partial bool HasHistory { get; private set; }

    public override Task LoadAsync(NavTarget target, CancellationToken ct)
    {
        if (target is not NavTarget.LinkDetail detail)
        {
            throw new ArgumentException("Link detail opens for a NavTarget.LinkDetail.", nameof(target));
        }

        var samePeer = detail.PeerId == _peerId && _breadcrumb.Count > 0;
        _peerId = detail.PeerId;
        if (!samePeer)
        {
            _custom = null;
            Range = HistoryRange.LastHour;
            SelectRangeOption(Range);
            Feedback.Clear();
        }

        _peers.Changed -= OnPeersChanged;
        _peers.Changed += OnPeersChanged;
        StartRefreshTimer();
        return RunSafeAsync(OpenAsync, "Could not open the link", ct);
    }

    /// <summary>Stops the minute refresh and the directory subscription (G13).</summary>
    public override void Unload()
    {
        _peers.Changed -= OnPeersChanged;
        StopRefreshTimer();
    }

    /// <summary>The range now shown, [from, to).</summary>
    internal HistoryWindow CurrentWindow()
    {
        var now = _time.GetUtcNow();
        return Range switch
        {
            HistoryRange.LastHour => new(now - TimeSpan.FromHours(1), now),
            HistoryRange.Last24Hours => new(now - TimeSpan.FromHours(24), now),
            HistoryRange.Last7Days => new(now - TimeSpan.FromDays(7), now),
            HistoryRange.Last30Days => new(now - TimeSpan.FromDays(30), now),
            _ => _custom ?? new(now - TimeSpan.FromHours(1), now),
        };
    }

    [RelayCommand]
    private async Task SelectRangeAsync(RangeOptionViewModel? option)
    {
        if (option is null)
        {
            return;
        }

        if (option.Range == HistoryRange.Custom)
        {
            var modal = _customRange();
            var shown = CurrentWindow();
            modal.Initialize(shown.FromUtc, shown.ToUtc);
            var window = await _dialogs.ShowAsync(modal).ConfigureAwait(true);
            if (window is null)
            {
                SelectRangeOption(Range);
                return;
            }

            _custom = window;
        }

        Range = option.Range;
        SelectRangeOption(Range);
        StartRefreshTimer();
        await RunSafeAsync(LoadRangeAsync, "Could not load the history", CancellationToken.None).ConfigureAwait(true);
    }

    [RelayCommand]
    private Task EditDeviceAsync() =>
        RunSafeAsync(async ct =>
        {
            await _navigation.NavigateAsync(new NavTarget.EditDevice(_peerId), ct).ConfigureAwait(true);
            await LoadRangeAsync(ct).ConfigureAwait(true);
        }, "Could not open Edit device", CancellationToken.None);

    [RelayCommand(CanExecute = nameof(CanRunTest))]
    private Task RunTestAsync() =>
        RunSafeAsync(ct => _navigation.NavigateAsync(new NavTarget.RunTest(_peerId), ct), "Could not open Run test", CancellationToken.None);

    [RelayCommand]
    private Task OpenRunAsync(RunRowViewModel? row) =>
        row is null
            ? Task.CompletedTask
            : RunSafeAsync(ct => _navigation.NavigateAsync(new NavTarget.RunDetail(row.Id), ct), "Could not open the run", CancellationToken.None);

    [RelayCommand]
    private Task ExportCsvAsync(CancellationToken ct)
    {
        var window = CurrentWindow();
        var peer = _peerId;
        return Feedback.ExportAsync((folder, token) => _exporter.ExportRangeAsync(peer, window.FromUtc, window.ToUtc, folder, token), ct);
    }

    [RelayCommand(CanExecute = nameof(HasHistory))]
    private Task CopySummaryAsync(CancellationToken ct)
    {
        var history = _history;
        var runs = _runItems;
        return history is null ? Task.CompletedTask : Feedback.CopyAsync(token => _summary.ForRangeAsync(history, runs, token), ct);
    }

    [RelayCommand]
    private async Task AddNoteAsync()
    {
        var modal = _noteModal();
        modal.Initialize(_peerId, _time.GetUtcNow());
        await ShowNoteAsync(modal).ConfigureAwait(true);
    }

    /// <summary>The same note modal, opened on a stored note (one modal per concept, § 8 Q2).</summary>
    [RelayCommand]
    private async Task EditNoteAsync(NoteRowViewModel? row)
    {
        if (row is null)
        {
            return;
        }

        var modal = _noteModal();
        modal.Initialize(row.Note);
        await ShowNoteAsync(modal).ConfigureAwait(true);
    }

    private async Task ShowNoteAsync(TimelineNoteViewModel modal)
    {
        if (await _dialogs.ShowAsync(modal).ConfigureAwait(true))
        {
            await RunSafeAsync(LoadRangeAsync, "Could not load the history", CancellationToken.None).ConfigureAwait(true);
        }
    }

    private async Task OpenAsync(CancellationToken ct)
    {
        var local = await _devices.GetLocalAsync(ct).ConfigureAwait(true);
        _localName = local?.Name ?? "This device";
        ApplyPeer();
        await LoadRangeAsync(ct).ConfigureAwait(true);
    }

    /// <summary>The one place every refresh goes through (range change, the minute timer, a saved note, Edit device).</summary>
    private async Task LoadRangeAsync(CancellationToken ct)
    {
        var version = Interlocked.Increment(ref _version);
        var window = CurrentWindow();
        var historyTask = _monitoring.GetHistoryAsync(_peerId, window.FromUtc, window.ToUtc, ct);
        var runsTask = _queries.ListForPeerAsync(_peerId, window.FromUtc, window.ToUtc, ct);
        var notesTask = _notes.ListAsync(_peerId, window.FromUtc, window.ToUtc, ct);
        await Task.WhenAll(historyTask, runsTask, notesTask).ConfigureAwait(true);
        if (version != Volatile.Read(ref _version))
        {
            return;
        }

        Apply(await historyTask.ConfigureAwait(true), await runsTask.ConfigureAwait(true), await notesTask.ConfigureAwait(true));
    }

    private void Apply(LinkHistory history, IReadOnlyList<RunListItem> runs, IReadOnlyList<TimelineNote> notes)
    {
        var now = _time.GetUtcNow();
        var zone = _time.LocalTimeZone;
        var view = PeerView();
        var measuring = history.IsMeasuredHere ? _localName : PeerName;
        var other = history.IsMeasuredHere ? PeerName : _localName;
        var words = RangeWords(zone, now);
        _history = history;
        _runItems = runs;
        HasHistory = true;

        Rtt = LinkDetailKpis.Rtt(history.Summary, words);
        Loss = LinkDetailKpis.Loss(history.Summary, measuring, other);
        Jitter = LinkDetailKpis.Jitter(history.Summary);
        DelayVariation = LinkDetailKpis.DelayVariation(history.Summary, measuring, other);
        LastThroughput = LinkDetailKpis.LastThroughput(history.Summary, _localName, PeerName, now, zone);

        ChartTitle = "Round-trip time, " + DisplayText.Pair(_localName, PeerName);
        P50Legend = history.Resolution >= TimeSpan.FromHours(1) ? "p50 per hour" : "p50 per minute";
        MeasuredFromText = history.MeasuredText;
        EmptyText = history.Points.Count > 0
            ? null
            : view is { Link.MonitoringEnabled: false }
                ? "Continuous monitoring is off for " + PeerName + ". Turn it on in Edit device."
                : !history.IsMeasuredHere
                    ? "Monitoring for this pair runs from " + PeerName + ", so its history is kept there."
                    : NoDataText;
        Chart = HistoryChartDataBuilder.FromHistory(history, notes, now);
        ChartAutomationName = AutomationText(history, words);

        Replace(Runs, [.. runs.Select(r => RunRowViewModel.From(r, now, zone))]);
        RunsEmptyText = runs.Count == 0 ? RunsEmptyMessage : null;
        Replace(Notes, [.. notes.Select(n => new NoteRowViewModel(n, DisplayText.WallTime(n.AtUtc, now, zone) + " " + n.Text))]);
        HasNotes = Notes.Count > 0;
    }

    /// <summary>"RTT over the last hour: median 12.4 ms, p95 14.1 ms, 1 outage".</summary>
    private static string AutomationText(LinkHistory history, string words)
    {
        var totals = history.Summary;
        var outages = history.Gaps.Count(g => g.Kind == GapKind.Outage);
        return "RTT over the " + words + ": median " + (totals.P50.Value is { } p50 ? DisplayText.Ms(p50) : DisplayText.Dash)
            + ", p95 " + (totals.P95.Value is { } p95 ? DisplayText.Ms(p95) : DisplayText.Dash)
            + ", " + DisplayText.Count(outages) + (outages == 1 ? " outage" : " outages");
    }

    /// <summary>"last hour", "last 24 hours", "last 7 days", "last 30 days", or "12 Nov 09:00 – 13 Nov 09:00".</summary>
    private string RangeWords(TimeZoneInfo zone, DateTimeOffset now) => Range switch
    {
        HistoryRange.LastHour => "last hour",
        HistoryRange.Last24Hours => "last 24 hours",
        HistoryRange.Last7Days => "last 7 days",
        HistoryRange.Last30Days => "last 30 days",
        _ => _custom is { } custom
            ? DisplayText.Date(custom.FromUtc, now, zone) + " " + DisplayText.TimeOfDay(custom.FromUtc, zone) + " – "
                + DisplayText.Date(custom.ToUtc, now, zone) + " " + DisplayText.TimeOfDay(custom.ToUtc, zone)
            : "last hour",
    };

    private PeerView? PeerView() => _peers.Peers.FirstOrDefault(p => p.Peer.Id == _peerId);

    private void ApplyPeer()
    {
        var view = PeerView();
        var name = view?.Peer.Name ?? PeerName;
        if (name != PeerName || _breadcrumb.Count == 0)
        {
            PeerName = name;
            _breadcrumb = [new("Devices", new NavTarget.Devices()), new(name, null)];
            OnPropertyChanged(nameof(Breadcrumb));
        }

        var reason = view is null ? "This device is no longer paired."
            : view.Peer.IsRevoked ? PeerName + " is revoked."
            : view.Status.RunTestDisabledReason;
        RunTestDisabledReason = reason;
        CanRunTest = reason is null;
    }

    private void OnPeersChanged(object? sender, EventArgs e) => _ui.Post(ApplyPeer);

    private void SelectRangeOption(HistoryRange range)
    {
        foreach (var option in RangeOptions)
        {
            option.IsSelected = option.Range == range;
            option.Refresh();
        }
    }

    /// <summary>A relative range re-queries once a minute while shown; a custom one never does (G6, G13).</summary>
    private void StartRefreshTimer()
    {
        StopRefreshTimer();
        if (Range != HistoryRange.Custom)
        {
            _refresh = _time.CreateTimer(_ => _ui.Post(OnRefreshTick), null, RefreshInterval, RefreshInterval);
        }
    }

    private void StopRefreshTimer()
    {
        _refresh?.Dispose();
        _refresh = null;
    }

    private void OnRefreshTick() => _ = RunSafeAsync(LoadRangeAsync, "Could not refresh the history", CancellationToken.None);

    private static void Replace<T>(ObservableCollection<T> target, IReadOnlyList<T> items)
    {
        if (target.SequenceEqual(items))
        {
            return;
        }

        target.Clear();
        foreach (var item in items)
        {
            target.Add(item);
        }
    }
}
