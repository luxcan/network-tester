using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using NetworkTester.App.Controls;
using NetworkTester.App.Infrastructure;
using NetworkTester.App.Navigation;
using NetworkTester.App.Shell;
using NetworkTester.Domain;
using NetworkTester.Domain.Badges;
using NetworkTester.Domain.Formatting;
using NetworkTester.Domain.Latency;
using NetworkTester.Domain.Profiles;
using NetworkTester.Domain.Runs;
using NetworkTester.Domain.Samples;
using NetworkTester.Domain.Specs;
using NetworkTester.Domain.Throughput;
using NetworkTester.Engine.Export;
using NetworkTester.Engine.Persistence;
using NetworkTester.Engine.Platform;
using NetworkTester.Engine.Runs;

namespace NetworkTester.App.Features.RunDetail;

/// <summary>
/// One run, live or stored, in one layout (RunDetail.dc.html, FEATURES 2.4): the header, Phases, Findings with the
/// Not-tested line, Your notes, the RTT and throughput charts with their stats, and both devices' host rows. A live run's
/// <see cref="IRunSession.Updated"/> arrives on an engine thread and is applied once per post with the latest snapshot
/// (G1); when it ends the stored snapshot replaces it, so what was seen live is what history shows. Leaving the screen
/// never stops the run.
/// </summary>
public sealed partial class RunDetailViewModel : ViewModelBase
{
    private const double BitsPerMegabit = 1e6;
    private const double BitsPerByte = 8;
    private const double MicrosecondsPerMs = 1000;

    private readonly IRunCoordinator _coordinator;
    private readonly IRunQueries _queries;
    private readonly IRunStore _runs;
    private readonly ILocalSystemInfo _system;
    private readonly INavigationService _navigation;
    private readonly IUiDispatcher _ui;
    private readonly TimeProvider _time;

    private RunId _runId;
    private RunSnapshot? _snapshot;
    private RunSnapshot? _latest;
    private int _applyPending;
    private IRunSession? _session;
    private volatile bool _unloaded;
    private bool _notesLoaded;
    private IReadOnlyList<BreadcrumbPart> _breadcrumb = [];

    public RunDetailViewModel(IRunCoordinator coordinator, IRunQueries queries, IRunStore runs, ILocalSystemInfo system,
        INavigationService navigation, IRunExporter exporter, SummaryTextBuilder summary, ExportFeedback feedback, IUiDispatcher ui,
        TimeProvider time, ILogger<RunDetailViewModel> logger)
        : base(logger)
    {
        ArgumentNullException.ThrowIfNull(exporter);
        ArgumentNullException.ThrowIfNull(summary);
        ArgumentNullException.ThrowIfNull(feedback);
        ArgumentNullException.ThrowIfNull(coordinator);
        ArgumentNullException.ThrowIfNull(queries);
        ArgumentNullException.ThrowIfNull(runs);
        ArgumentNullException.ThrowIfNull(system);
        ArgumentNullException.ThrowIfNull(navigation);
        ArgumentNullException.ThrowIfNull(ui);
        ArgumentNullException.ThrowIfNull(time);
        _coordinator = coordinator;
        _queries = queries;
        _runs = runs;
        _system = system;
        _navigation = navigation;
        _ui = ui;
        _time = time;
        TitleText = string.Empty;
        StateText = string.Empty;
        SetupText = string.Empty;
        ClockText = string.Empty;
        NotTestedLine = string.Empty;
        RttAutomationName = string.Empty;
        RttPercentilesText = DisplayText.Dash;
        LossGapText = DisplayText.Dash;
        JitterText = DisplayText.Dash;
        LargePacketsText = DisplayText.Dash;
        ThroughputAutomationName = string.Empty;
        ForwardLegend = string.Empty;
        ReverseLegend = string.Empty;
        LocalHostHeader = string.Empty;
        PeerHostHeader = string.Empty;
        Feedback = feedback;

        // PRP 19: the shared Copy summary / Export CSV of the stored run (the buttons show once it has ended).
        CopySummaryCommand = new AsyncRelayCommand(ct => Feedback.CopyAsync(token => summary.ForRunAsync(_runId, token), ct));
        ExportCsvCommand = new AsyncRelayCommand(ct => Feedback.ExportAsync((folder, token) => exporter.ExportRunAsync(_runId, folder, token), ct));
    }

    /// <summary>Copy summary / Export CSV feedback (status line, PRP 19).</summary>
    public ExportFeedback Feedback { get; }

    /// <summary>Devices › Branch-02 › Commission link · today 09:12.</summary>
    public override IReadOnlyList<BreadcrumbPart> Breadcrumb => _breadcrumb;

    public string NotesCaption { get; } = "Only the label and notes can change. Measured values never do.";

    /// <summary>"Large packets (1,300 B)".</summary>
    public string LargePacketsHeading { get; } = "Large packets (" + DisplayText.Bytes(NetworkTesterDefaults.EchoLargePayloadBytes) + ")";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEnded), nameof(ShowsCopySummary), nameof(ShowsExportCsv))]
    public partial bool HasRun { get; private set; }

    /// <summary>"Commission link · HQ ↔ Branch-02".</summary>
    [ObservableProperty]
    public partial string TitleText { get; private set; }

    [ObservableProperty]
    public partial RunState State { get; private set; }

    /// <summary>DisplayText.RunStateHeader: "Running", "Completed", "Stopped by a.lee · partial", "Failed: …".</summary>
    [ObservableProperty]
    public partial string StateText { get; private set; }

    [ObservableProperty]
    public partial string SetupText { get; private set; }

    /// <summary>"1:18 of about 1:45" while running, "finished 09:14" once ended.</summary>
    [ObservableProperty]
    public partial string ClockText { get; private set; }

    [ObservableProperty]
    public partial double ProgressPercent { get; private set; }

    /// <summary>The run is being watched as it runs ("● LIVE").</summary>
    [ObservableProperty]
    public partial bool IsLive { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEnded), nameof(ShowsCopySummary), nameof(ShowsExportCsv))]
    [NotifyCanExecuteChangedFor(nameof(StopCommand))]
    public partial bool IsRunning { get; private set; }

    public bool IsEnded => HasRun && !IsRunning;

    /// <summary>PRP 19 sets it; the button is collapsed while null (§ 8 Q6).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsCopySummary))]
    public partial IAsyncRelayCommand? CopySummaryCommand { get; set; }

    /// <summary>PRP 19 sets it; the button is collapsed while null (§ 8 Q6).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsExportCsv))]
    public partial IAsyncRelayCommand? ExportCsvCommand { get; set; }

    public bool ShowsCopySummary => IsEnded && CopySummaryCommand is not null;

    public bool ShowsExportCsv => IsEnded && ExportCsvCommand is not null;

    public ObservableCollection<PhaseRowViewModel> Phases { get; } = [];

    public ObservableCollection<FindingRowViewModel> Findings { get; } = [];

    /// <summary>"Not tested: QoS classes, other times of day (see monitoring)." (CoverageLine, M-18).</summary>
    [ObservableProperty]
    public partial string NotTestedLine { get; private set; }

    [ObservableProperty]
    public partial string? Label { get; set; }

    [ObservableProperty]
    public partial string? Notes { get; set; }

    [ObservableProperty]
    public partial bool ShowsLatency { get; private set; }

    [ObservableProperty]
    public partial bool ShowsThroughput { get; private set; }

    [ObservableProperty]
    public partial RttChartData? Rtt { get; private set; }

    /// <summary>The chart's text summary (U-15).</summary>
    [ObservableProperty]
    public partial string RttAutomationName { get; private set; }

    /// <summary>"12.4 / 14.1 / 18.9 ms" (small probes; "—" for a gated percentile, M-3).</summary>
    [ObservableProperty]
    public partial string RttPercentilesText { get; private set; }

    /// <summary>"1 of 2,900 · 20 ms".</summary>
    [ObservableProperty]
    public partial string LossGapText { get; private set; }

    /// <summary>"0.9 / 2.4 ms".</summary>
    [ObservableProperty]
    public partial string JitterText { get; private set; }

    /// <summary>"0 of 290 lost".</summary>
    [ObservableProperty]
    public partial string LargePacketsText { get; private set; }

    [ObservableProperty]
    public partial Level? LargePacketsLevel { get; private set; }

    [ObservableProperty]
    public partial ThroughputChartData? Throughput { get; private set; }

    [ObservableProperty]
    public partial string ThroughputAutomationName { get; private set; }

    /// <summary>"HQ → Branch-02".</summary>
    [ObservableProperty]
    public partial string ForwardLegend { get; private set; }

    /// <summary>"Branch-02 → HQ".</summary>
    [ObservableProperty]
    public partial string ReverseLegend { get; private set; }

    /// <summary>"rate 400 Mbit/s"; null without a chosen rate.</summary>
    [ObservableProperty]
    public partial string? RateLegend { get; private set; }

    /// <summary>"now: HQ → Branch-02 399 Mbit/s" while running, "result: 399 / 398 Mbit/s" once ended.</summary>
    [ObservableProperty]
    public partial string? ThroughputNowText { get; private set; }

    public ObservableCollection<StreamRowViewModel> Streams { get; } = [];

    /// <summary>"HQ (this device)".</summary>
    [ObservableProperty]
    public partial string LocalHostHeader { get; private set; }

    /// <summary>"Branch-02".</summary>
    [ObservableProperty]
    public partial string PeerHostHeader { get; private set; }

    public ObservableCollection<HostMetricRowViewModel> HostRows { get; } = [];

    public override Task LoadAsync(NavTarget target, CancellationToken ct)
    {
        if (target is not NavTarget.RunDetail detail)
        {
            throw new ArgumentException("Run detail opens for a NavTarget.RunDetail.", nameof(target));
        }

        _runId = detail.RunId;
        return RunSafeAsync(LoadCoreAsync, "Could not open the run", ct);
    }

    /// <summary>Unsubscribes; NEVER stops the run (FEATURES 2.4, U-11).</summary>
    public override void Unload()
    {
        _unloaded = true;
        if (_session is { } session)
        {
            session.Updated -= OnUpdated;
        }
    }

    private static string Direction(RunSnapshot snapshot, TestDirection direction) => direction == TestDirection.InitiatorToResponder
        ? DisplayText.Direction(snapshot.LocalName, snapshot.PeerName)
        : DisplayText.Direction(snapshot.PeerName, snapshot.LocalName);

    private static string? Clean(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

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

    private static IReadOnlyList<StreamRowViewModel> StreamRows(ThroughputSummary? summary)
    {
        var forward = summary?.Forward;
        var reverse = summary?.Reverse;
        var count = Math.Max(forward?.StreamMbps.Count ?? 0, reverse?.StreamMbps.Count ?? 0);
        return
        [
            .. Enumerable.Range(0, count).Select(i =>
            {
                var (forwardMbps, forwardRetransmits, forwardRtt) = StreamCells(forward, i);
                var (reverseMbps, reverseRetransmits, reverseRtt) = StreamCells(reverse, i);
                return new StreamRowViewModel(DisplayText.Count(i + 1), forwardMbps, forwardRetransmits, forwardRtt,
                    reverseMbps, reverseRetransmits, reverseRtt);
            }),
        ];
    }

    private static (string Mbps, string Retransmits, string Rtt) StreamCells(DirectionThroughput? direction, int index)
    {
        if (direction is null || index >= direction.StreamMbps.Count)
        {
            return (DisplayText.Dash, DisplayText.Dash, DisplayText.Dash);
        }

        var stats = direction.StreamStats.OrderBy(s => s.Stream).ElementAtOrDefault(index);
        return (
            DisplayText.Mbps(direction.StreamMbps[index]),
            stats is { BytesSent: > 0 } ? DisplayText.Percent(stats.RetransmittedBytes * 100.0 / stats.BytesSent, 2) : DisplayText.Dash,
            stats is null ? DisplayText.Dash : DisplayText.MsWhole(stats.RttUs / MicrosecondsPerMs));
    }

    private async Task LoadCoreAsync(CancellationToken ct)
    {
        if (_coordinator.ActiveRuns.FirstOrDefault(s => s.Id == _runId) is { } session)
        {
            _session = session;
            session.Updated += OnUpdated;
            Apply(session.Current);
            _ = WatchCompletionAsync(session);
            return;
        }

        var stored = await _queries.LoadSnapshotAsync(_runId, ct).ConfigureAwait(true)
            ?? throw new InvalidOperationException("No run with that id is stored on this device.");
        Apply(stored);
    }

    /// <summary>G1: keep the latest snapshot; post one apply only while none is pending.</summary>
    private void OnUpdated(object? sender, RunUpdatedEventArgs e)
    {
        if (_unloaded)
        {
            return;
        }

        Volatile.Write(ref _latest, e.Snapshot);
        if (Interlocked.Exchange(ref _applyPending, 1) == 0)
        {
            _ui.Post(ApplyLatest);
        }
    }

    private void ApplyLatest()
    {
        Interlocked.Exchange(ref _applyPending, 0);
        if (!_unloaded && Volatile.Read(ref _latest) is { } latest && _session is not null)
        {
            Apply(latest);
        }
    }

    /// <summary>G12: a faulted completion is logged; the stored run (a failed run is stored too) replaces the live one either way.</summary>
    private async Task WatchCompletionAsync(IRunSession session)
    {
        try
        {
            await session.Completion.ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            LogRunEndedWithError(Logger, ex);
        }

        RunSnapshot? stored = null;
        try
        {
            stored = await _queries.LoadSnapshotAsync(session.Id, CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            LogStoredRunNotLoaded(Logger, ex);
        }

        _ui.Post(() =>
        {
            session.Updated -= OnUpdated;
            _session = null;
            if (!_unloaded)
            {
                Apply(stored ?? session.Current with { IsLive = false });
            }
        });
    }

    private void Apply(RunSnapshot snapshot)
    {
        var first = _snapshot is null;
        _snapshot = snapshot;
        HasRun = true;
        var running = RunDetailText.IsRunning(snapshot.Outcome);
        var zone = _time.LocalTimeZone;
        TitleText = RunListItem.ProfileName(snapshot.Profile) + " · " + snapshot.PairText;
        State = snapshot.Outcome.State;
        StateText = DisplayText.RunStateHeader(snapshot.Outcome);
        SetupText = snapshot.SetupText;
        ClockText = RunDetailText.Clock(snapshot, zone);
        ProgressPercent = Math.Clamp(snapshot.ProgressFraction, 0, 1) * 100;
        IsLive = running && snapshot.IsLive;
        IsRunning = running;
        if (first)
        {
            _breadcrumb =
            [
                new("Devices", new NavTarget.Devices()),
                new(snapshot.PeerName, new NavTarget.LinkDetail(snapshot.PeerId)),
                new(RunListItem.ProfileName(snapshot.Profile) + " · " + DisplayText.WallTimeInline(snapshot.StartedUtc, _time.GetUtcNow(), zone), null),
            ];
            OnPropertyChanged(nameof(Breadcrumb));
        }

        if (!_notesLoaded || !snapshot.IsLive)
        {
            Label = snapshot.Label;
            Notes = snapshot.Notes;
            _notesLoaded = true;
        }

        Replace(Phases, [.. snapshot.Phases.Select(p => new PhaseRowViewModel(p.DisplayName, p.ValueText, p.State))]);
        Replace(Findings, [.. snapshot.Findings.Select(f => new FindingRowViewModel(f.Text, f.Level))]);
        NotTestedLine = snapshot.NotTestedLine;
        ApplyLatency(snapshot);
        ApplyThroughput(snapshot, running);
        LocalHostHeader = snapshot.LocalName + " (this device)";
        PeerHostHeader = snapshot.PeerName;
        Replace(HostRows, HostMetricRows.Build(snapshot.LocalHost, snapshot.PeerHost));
        StopCommand.NotifyCanExecuteChanged();
    }

    private void ApplyLatency(RunSnapshot snapshot)
    {
        ShowsLatency = snapshot.Profile != ProfileKind.Throughput;
        if (!ShowsLatency)
        {
            Rtt = null;
            return;
        }

        Rtt = RttChartDataBuilder.FromRun(snapshot);
        var latency = snapshot.Summary.Latency;
        RttPercentilesText = latency is null
            ? DisplayText.Dash
            : DisplayText.MsSeries(latency.Small.P50Ms, latency.Small.P95Ms.Value, latency.Small.P99Ms.Value);
        LossGapText = latency is null ? DisplayText.Dash : LossGap(latency.SmallLoss);
        JitterText = latency is null ? DisplayText.Dash : DisplayText.MsSeries(latency.Jitter.MeanMs, latency.Jitter.WorstSecondMs);
        (LargePacketsText, LargePacketsLevel) = latency?.LargeLoss is { } large
            ? (DisplayText.CountOf(large.Lost + large.Late, large.Denominator) + " lost", large.Lost + large.Late == 0 ? Level.Green : Level.Amber)
            : (DisplayText.Dash, (Level?)null);
        RttAutomationName = "Round-trip time per second: p50 / p95 / p99 " + RttPercentilesText + ", loss " + LossGapText;
    }

    private static string LossGap(LossSummary loss) =>
        DisplayText.CountOf(loss.Lost + loss.Late, loss.Denominator) + " · " + DisplayText.MsShort(loss.LongestGapMs);

    private void ApplyThroughput(RunSnapshot snapshot, bool running)
    {
        ShowsThroughput = snapshot.Profile is ProfileKind.Throughput or ProfileKind.CommissionLink;
        if (!ShowsThroughput)
        {
            Throughput = null;
            Replace(Streams, []);
            return;
        }

        var rate = snapshot.Request.RateMbps;
        Throughput = ThroughputChartDataBuilder.FromRun(snapshot, rate);
        ForwardLegend = Direction(snapshot, TestDirection.InitiatorToResponder);
        ReverseLegend = Direction(snapshot, TestDirection.ResponderToInitiator);
        RateLegend = rate is { } chosen ? "rate " + DisplayText.Mbps(chosen) : null;
        ThroughputNowText = running ? NowText(snapshot) : ResultText(snapshot.Summary.Throughput);
        ThroughputAutomationName = "Throughput per second: " + (ThroughputNowText ?? DisplayText.Dash);
        Replace(Streams, StreamRows(snapshot.Summary.Throughput));
    }

    /// <summary>"now: HQ → Branch-02 399 Mbit/s" — the latest measured second (the reverse direction once it started).</summary>
    private static string? NowText(RunSnapshot snapshot)
    {
        var latest = snapshot.ThroughputSeconds
            .Where(i => !i.IsOmit)
            .OrderBy(i => i.Direction == TestDirection.ResponderToInitiator)
            .ThenBy(i => i.Second)
            .Cast<ThroughputInterval?>()
            .LastOrDefault();
        return latest is { } second
            ? "now: " + Direction(snapshot, second.Direction) + " " + DisplayText.Mbps(second.ReceivedBytes * BitsPerByte / BitsPerMegabit)
            : null;
    }

    /// <summary>"result: 399 / 398 Mbit/s" (forward / reverse goodput, M-13).</summary>
    private static string? ResultText(ThroughputSummary? summary) => summary switch
    {
        { Forward: { } forward, Reverse: { } reverse } => "result: " + DisplayText.MbpsPair(forward.GoodputMbps, reverse.GoodputMbps),
        { Forward: { } forward } => "result: " + DisplayText.Mbps(forward.GoodputMbps),
        { Reverse: { } reverse } => "result: " + DisplayText.Mbps(reverse.GoodputMbps),
        _ => null,
    };

    private bool CanStop() => _session is not null && IsRunning;

    /// <summary>Ends the run within 1 s and keeps the partial result (IRunSession.StopAsync); the button is off while it runs.</summary>
    [RelayCommand(CanExecute = nameof(CanStop))]
    private Task StopAsync(CancellationToken ct) =>
        _session is { } session
            ? RunSafeAsync(token => session.StopAsync(_system.UserName, token), "Could not stop the run", ct)
            : Task.CompletedTask;

    /// <summary>The Run test modal with this run's values; the tick stays cleared (FEATURES 2.4).</summary>
    [RelayCommand]
    private Task RunAgainAsync() =>
        _snapshot is { } snapshot
            ? RunSafeAsync(
                ct => _navigation.NavigateAsync(new NavTarget.RunTest(snapshot.PeerId, snapshot.Profile, Again: snapshot.Request), ct),
                "Could not open Run test",
                CancellationToken.None)
            : Task.CompletedTask;

    /// <summary>Only the label and the notes are written (IRunStore.SaveNotesAsync); measured values never change.</summary>
    [RelayCommand]
    private Task SaveNotesAsync(CancellationToken ct) =>
        RunSafeAsync(token => _runs.SaveNotesAsync(_runId, Clean(Label), Clean(Notes), token), "Could not save the notes", ct);

    [LoggerMessage(Level = LogLevel.Information, Message = "Run ended with an error")]
    private static partial void LogRunEndedWithError(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The stored run could not be read after it ended")]
    private static partial void LogStoredRunNotLoaded(ILogger logger, Exception exception);
}
