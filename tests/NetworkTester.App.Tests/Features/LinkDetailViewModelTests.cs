using NetworkTester.App.Features.LinkDetail;
using NetworkTester.App.Navigation;
using NetworkTester.App.Tests.Support;
using NetworkTester.Domain.Badges;
using NetworkTester.Domain.Devices;
using NetworkTester.Domain.Profiles;
using NetworkTester.Domain.Runs;
using NetworkTester.Domain.Statistics;
using NetworkTester.Engine.Monitoring;
using NetworkTester.Engine.Peers;
using NetworkTester.Engine.Persistence;
using NetworkTester.Tests.Shared;

namespace NetworkTester.App.Tests.Features;

/// <summary>Link detail (LinkDetail.dc.html, PRP 19 § 5): range, KPI wording, empty states, Runs, export and copy, refresh.</summary>
public sealed class LinkDetailViewModelTests
{
    private static readonly DateTimeOffset s_now = TestTimes.Start;

    [Fact]
    public async Task LinkDetailViewModel_Open_DefaultsToLastHourAndQueriesThatRange()
    {
        await using var rig = await LinkRig.CreateAsync();

        await rig.OpenAsync();

        rig.Screen.Range.Should().Be(HistoryRange.LastHour);
        rig.Screen.RangeOptions.Single(o => o.IsSelected).Text.Should().Be("1 h");
        rig.Shell.Monitoring.Queries.Should().ContainSingle().Which.Should().Be((rig.PeerId, s_now.AddHours(-1), s_now));
        rig.Screen.Breadcrumb.Select(p => p.Text).Should().Equal("Devices", "Branch-02");
        rig.Screen.Breadcrumb[0].Target.Should().Be(new NavTarget.Devices());
        rig.Screen.Breadcrumb[1].Target.Should().BeNull();
    }

    [Fact]
    public async Task LinkDetailViewModel_SelectRange_RequeriesAndRetitlesKpi()
    {
        await using var rig = await LinkRig.CreateAsync();
        await rig.OpenAsync();

        await rig.Screen.SelectRangeCommand.ExecuteAsync(rig.Option(HistoryRange.Last7Days));

        rig.Screen.Range.Should().Be(HistoryRange.Last7Days);
        rig.Shell.Monitoring.Queries[^1].Should().Be((rig.PeerId, s_now.AddDays(-7), s_now));
        rig.Screen.Rtt.Title.Should().Be("RTT p50 · last 7 days");
        rig.Screen.RangeOptions.Where(o => o.IsSelected).Select(o => o.Text).Should().Equal("7 d");
    }

    [Fact]
    public async Task LinkDetailViewModel_Kpis_MatchMockupWording()
    {
        await using var rig = await LinkRig.CreateAsync();
        rig.Shell.Monitoring.History = MockupHistory(rig.PeerId);

        await rig.OpenAsync();

        rig.Screen.Rtt.Should().Be(new KpiCardViewModel("RTT p50 · last hour", "12.4 ms", "min 11.9 · p95 14.1 · p99 18.9", null, null));
        rig.Screen.Loss.Should().Be(new KpiCardViewModel("Loss", "0.00 %", "0 of 36,000 · HQ → Branch-02 0 · Branch-02 → HQ 0", null, null));
        rig.Screen.Jitter.Should().Be(new KpiCardViewModel("RTT jitter", "0.9 ms", "Delay spread 6.5 ms", null, null));
        rig.Screen.DelayVariation.Should().Be(new KpiCardViewModel("Delay variation by direction", null, "HQ → Branch-02 —", "Branch-02 → HQ —", null),
            "PRP 14 leaves the directional delay of monitoring history null (its Deviation 7)");
        rig.Screen.LastThroughput.Should().Be(new KpiCardViewModel("Last throughput · 09:12", null, "HQ → Branch-02 482 Mbit/s", "Branch-02 → HQ 471 Mbit/s", null));
        rig.Screen.ChartTitle.Should().Be("Round-trip time, HQ ↔ Branch-02");
        rig.Screen.P50Legend.Should().Be("p50 per minute");
        rig.Screen.BandLegend.Should().Be("p5–p95");
        rig.Screen.UnderLoadLegend.Should().Be("under load (excluded from baseline)");
        rig.Screen.MeasuredFromText.Should().Be("Measured from HQ · 10 pps · 72 B");
        rig.Screen.ChartAutomationName.Should().Be("RTT over the last hour: median 12.4 ms, p95 14.1 ms, 0 outages");
        rig.Screen.EmptyText.Should().BeNull();
    }

    [Fact]
    public async Task LinkDetailViewModel_TooFewSamples_ShowsDashWithTooltip()
    {
        await using var rig = await LinkRig.CreateAsync();
        var history = MockupHistory(rig.PeerId);
        rig.Shell.Monitoring.History = history with
        {
            Summary = history.Summary with { P99 = PercentileValue.TooFew, DelaySpreadMs = PercentileValue.TooFew, Sent = 600 },
        };

        await rig.OpenAsync();

        rig.Screen.Rtt.SubLine.Should().Be("min 11.9 · p95 14.1 · p99 —");
        rig.Screen.Rtt.ToolTip.Should().Be("Too few samples for p99");
        rig.Screen.Jitter.SubLine.Should().Be("Delay spread —");
        rig.Screen.Jitter.ToolTip.Should().Be("Too few samples for p99");
    }

    [Fact]
    public async Task LinkDetailViewModel_MonitoringOff_ShowsOffText()
    {
        await using var rig = await LinkRig.CreateAsync(link => link with { MonitoringEnabled = false });

        await rig.OpenAsync();

        rig.Screen.EmptyText.Should().Be("Continuous monitoring is off for Branch-02. Turn it on in Edit device.");
        rig.Screen.HasChart.Should().BeFalse();
    }

    [Fact]
    public async Task LinkDetailViewModel_HistoryKeptOnPeer_ShowsWhereText()
    {
        await using var rig = await LinkRig.CreateAsync();
        rig.Shell.Monitoring.History = EmptyHistory(rig.PeerId) with { IsMeasuredHere = false, MeasuredText = "Measured from Branch-02 · 10 pps · 72 B" };

        await rig.OpenAsync();

        rig.Screen.EmptyText.Should().Be("Monitoring for this pair runs from Branch-02, so its history is kept there.");
    }

    [Fact]
    public async Task LinkDetailViewModel_NoData_ShowsNoDataText()
    {
        await using var rig = await LinkRig.CreateAsync();

        await rig.OpenAsync();

        rig.Screen.EmptyText.Should().Be("No monitoring data in this range.");
        rig.Screen.Rtt.Value.Should().Be("—");
        rig.Screen.Loss.Value.Should().Be("—");
        rig.Screen.LastThroughput.Should().Be(new KpiCardViewModel("Last throughput", null, "No throughput test yet", null, null));
    }

    [Fact]
    public async Task LinkDetailViewModel_SharedRollups_ShowsMeasuredFromPeerTextFromHistory()
    {
        await using var rig = await LinkRig.CreateAsync();
        rig.Shell.Monitoring.History = MockupHistory(rig.PeerId) with { IsMeasuredHere = false, MeasuredText = "Measured from Branch-02" };

        await rig.OpenAsync();

        rig.Screen.MeasuredFromText.Should().Be("Measured from Branch-02");
        rig.Screen.Loss.SubLine.Should().Be("0 of 36,000 · Branch-02 → HQ 0 · HQ → Branch-02 0", "loss is split from the measuring side");
        rig.Screen.EmptyText.Should().BeNull("shared rollups are drawn");
    }

    [Fact]
    public async Task LinkDetailViewModel_GapsAndUnderLoad_MapToChartSpansWithLabels()
    {
        await using var rig = await LinkRig.CreateAsync();
        var start = s_now.AddHours(-1);
        rig.Shell.Monitoring.History = MockupHistory(rig.PeerId) with
        {
            Gaps =
            [
                new Gap(1, rig.PeerId, GapKind.AppClosed, start.AddMinutes(5), start.AddMinutes(10), "DR-Site"),
                new Gap(2, null, GapKind.HostDown, start.AddMinutes(15), start.AddMinutes(16), "HQ"),
                new Gap(3, rig.PeerId, GapKind.LatencyRun, start.AddMinutes(20), start.AddMinutes(25), null),
                new Gap(4, rig.PeerId, GapKind.Outage, start.AddMinutes(30), start.AddMinutes(33), null),
                new Gap(5, rig.PeerId, GapKind.UnderLoad, start.AddMinutes(40), start.AddMinutes(41), null),
            ],
        };

        await rig.OpenAsync();

        var chart = rig.Screen.Chart!;
        chart.Gaps.Select(g => g.Label).Should().Equal("app closed at DR-Site", "measuring host down", "Latency run in progress", "Outage 3 min");
        chart.Gaps.Select(g => g.IsOutage).Should().Equal(false, false, false, true);
        chart.UnderLoad.Should().Contain(((double)start.AddMinutes(40).ToUnixTimeSeconds(), (double)start.AddMinutes(41).ToUnixTimeSeconds()));
        rig.Screen.ChartAutomationName.Should().EndWith(", 1 outage");
    }

    [Fact]
    public async Task LinkDetailViewModel_RunsTable_RowsFromRunListItems()
    {
        await using var rig = await LinkRig.CreateAsync();
        rig.Shell.RunQueries.Listed.Add(Item(s_now.AddMinutes(-20), ProfileKind.CommissionLink, "Completed", Level.Green));
        rig.Shell.RunQueries.Listed.Add(Item(s_now.AddMinutes(-40), ProfileKind.QuickCheck, "Stopped by a.lee at 0:14 · partial", Level.Amber));

        await rig.OpenAsync();

        rig.Screen.Runs.Should().HaveCount(2);
        var first = rig.Screen.Runs[0];
        first.Started.Should().Be("Today 08:52");
        first.Profile.Should().Be("Commission link");
        first.Summary.Should().Be("12.4 ms p50 · 0 % loss · 482 / 471 Mbit/s · +6 ms under load");
        first.Trust.Should().Be("All green");
        first.TrustLevel.Should().Be(Level.Green);
        first.StartedBy.Should().Be("a.lee (reported by HQ)");
        first.Outcome.Should().Be("Completed");
        first.OutcomeTone.Should().Be(Domain.Activity.OutcomeTone.Normal);
        rig.Screen.Runs[1].OutcomeTone.Should().Be(Domain.Activity.OutcomeTone.Warn);
        rig.Screen.RunsEmptyText.Should().BeNull();
    }

    [Fact]
    public async Task LinkDetailViewModel_NoRuns_ShowsRunsEmptyText()
    {
        await using var rig = await LinkRig.CreateAsync();

        await rig.OpenAsync();

        rig.Screen.RunsEmptyText.Should().Be("No runs in this range.");
    }

    [Fact]
    public async Task LinkDetailViewModel_OpenRun_NavigatesToRunDetail()
    {
        await using var rig = await LinkRig.CreateAsync();
        var item = Item(s_now.AddMinutes(-20), ProfileKind.QuickCheck, "Completed", Level.Green);
        rig.Shell.RunQueries.Listed.Add(item);
        await rig.OpenAsync();

        await rig.Screen.OpenRunCommand.ExecuteAsync(rig.Screen.Runs[0]);

        rig.Shell.Navigation.Current.Should().Be(new NavTarget.RunDetail(item.RunId));
    }

    [Fact]
    public async Task LinkDetailViewModel_RunTestDisabled_ExposesReason()
    {
        await using var rig = await LinkRig.CreateAsync(status: FakePeerDirectory.NewStatus(Reachability.NotRunning) with
        {
            RunTestDisabledReason = "Branch-02's app is closed",
        });

        await rig.OpenAsync();

        rig.Screen.CanRunTest.Should().BeFalse();
        rig.Screen.RunTestDisabledReason.Should().Be("Branch-02's app is closed");
        rig.Screen.RunTestCommand.CanExecute(null).Should().BeFalse();
    }

    [Fact]
    public async Task LinkDetailViewModel_ExportFirstTime_AsksFolderAndRemembersIt()
    {
        await using var rig = await LinkRig.CreateAsync();
        var folder = rig.NewExportFolder();
        rig.Shell.FolderPicker.Answer = folder;
        await rig.OpenAsync();

        await rig.Screen.ExportCsvCommand.ExecuteAsync(null);

        rig.Shell.FolderPicker.OpenedAt.Should().Equal(rig.Shell.Paths.AppDirectory);
        rig.Shell.Settings.Values[SettingKeys.ExportFolder].Should().Be(folder);
        rig.Shell.Exporter.Calls.Should().ContainSingle().Which.Should().Be(("range", folder, (object)(rig.PeerId, s_now.AddHours(-1), s_now)));
        rig.Screen.Feedback.Text.Should().Be("Exported 36,000 rows to " + Path.Combine(folder, "range.csv"));
        rig.Screen.Feedback.IsSuccess.Should().BeTrue();
        rig.Screen.Feedback.ShowsChangeFolder.Should().BeTrue();
        rig.Screen.Feedback.ChangeFolderText.Should().Be("Change folder…");
    }

    [Fact]
    public async Task LinkDetailViewModel_ExportSecondTime_UsesRememberedFolder()
    {
        await using var rig = await LinkRig.CreateAsync();
        var folder = rig.NewExportFolder();
        rig.Shell.Settings.Set(SettingKeys.ExportFolder, folder);
        await rig.OpenAsync();

        await rig.Screen.ExportCsvCommand.ExecuteAsync(null);

        rig.Shell.FolderPicker.OpenedAt.Should().BeEmpty();
        rig.Shell.Exporter.Calls.Should().ContainSingle().Which.Folder.Should().Be(folder);
    }

    [Fact]
    public async Task LinkDetailViewModel_ExportCancelled_NoNotice()
    {
        await using var rig = await LinkRig.CreateAsync();
        rig.Shell.FolderPicker.Answer = null;
        await rig.OpenAsync();

        await rig.Screen.ExportCsvCommand.ExecuteAsync(null);

        rig.Shell.Exporter.Calls.Should().BeEmpty();
        rig.Screen.Feedback.Text.Should().BeNull();
        rig.Shell.Settings.Values.Should().NotContainKey(SettingKeys.ExportFolder);
    }

    [Fact]
    public async Task LinkDetailViewModel_ExportAccessDenied_ShowsErrorNotice()
    {
        await using var rig = await LinkRig.CreateAsync();
        var folder = rig.NewExportFolder();
        rig.Shell.Settings.Set(SettingKeys.ExportFolder, folder);
        rig.Shell.Exporter.Failure = new UnauthorizedAccessException("Access to the path is denied.");
        await rig.OpenAsync();

        await rig.Screen.ExportCsvCommand.ExecuteAsync(null);

        rig.Screen.Feedback.Text.Should().Be("Could not write to " + folder + ": access is denied. Choose another folder.");
        rig.Screen.Feedback.IsError.Should().BeTrue();
        rig.Screen.Feedback.ShowsChangeFolder.Should().BeTrue();
        rig.Screen.Feedback.IsExporting.Should().BeFalse();
        rig.Screen.Feedback.ExportButtonText.Should().Be("Export CSV");
    }

    [Fact]
    public async Task LinkDetailViewModel_ChangeFolder_AsksAgainAndExportsThere()
    {
        await using var rig = await LinkRig.CreateAsync();
        var first = rig.NewExportFolder();
        rig.Shell.Settings.Set(SettingKeys.ExportFolder, first);
        await rig.OpenAsync();
        await rig.Screen.ExportCsvCommand.ExecuteAsync(null);
        var second = rig.NewExportFolder();
        rig.Shell.FolderPicker.Answer = second;

        await rig.Screen.Feedback.ChangeFolderCommand.ExecuteAsync(null);

        rig.Shell.FolderPicker.OpenedAt.Should().Equal(first);
        rig.Shell.Exporter.Calls.Select(c => c.Folder).Should().Equal(first, second);
        rig.Shell.Settings.Values[SettingKeys.ExportFolder].Should().Be(second);
    }

    [Fact]
    public async Task LinkDetailViewModel_CopySummary_PutsRangeTextOnClipboard()
    {
        await using var rig = await LinkRig.CreateAsync();
        rig.Shell.Monitoring.History = MockupHistory(rig.PeerId);
        await rig.OpenAsync();

        await rig.Screen.CopySummaryCommand.ExecuteAsync(null);

        rig.Shell.Clipboard.Texts.Should().ContainSingle().Which.Should().StartWith("Network Tester · Link HQ ↔ Branch-02 · continuous monitoring");
        rig.Screen.Feedback.Text.Should().Be("Summary copied to the clipboard.");
        rig.Screen.Feedback.ShowsChangeFolder.Should().BeFalse();
    }

    [Fact]
    public async Task LinkDetailViewModel_CopySummary_ClipboardBusy_ShowsRetryNotice()
    {
        await using var rig = await LinkRig.CreateAsync();
        rig.Shell.Clipboard.IsBusy = true;
        await rig.OpenAsync();

        await rig.Screen.CopySummaryCommand.ExecuteAsync(null);

        rig.Screen.Feedback.Text.Should().Be("Could not copy: another app is using the clipboard. Try again.");
        rig.Screen.Feedback.IsError.Should().BeTrue();
    }

    [Fact]
    public async Task LinkDetailViewModel_RelativeRange_RefreshesEveryMinute_CustomDoesNot()
    {
        await using var rig = await LinkRig.CreateAsync();
        await rig.OpenAsync();

        rig.Shell.Time.Advance(TimeSpan.FromSeconds(60));
        rig.Shell.Monitoring.Queries.Should().HaveCount(2, "a relative range re-queries once a minute (G6)");
        rig.Shell.Monitoring.Queries[^1].To.Should().Be(s_now.AddMinutes(1));

        var select = rig.Screen.SelectRangeCommand.ExecuteAsync(rig.Option(HistoryRange.Custom));
        var modal = rig.Shell.Dialogs.Current.Should().BeOfType<CustomRangeViewModel>().Subject;
        modal.FromText = "2026-01-14 09:00";
        modal.ToText = "2026-01-14 10:00";
        modal.ShowCommand.Execute(null);
        await select;
        var custom = rig.Shell.Monitoring.Queries.Count;

        rig.Shell.Time.Advance(TimeSpan.FromMinutes(5));

        rig.Shell.Monitoring.Queries.Should().HaveCount(custom, "a custom range never refreshes");
        rig.Shell.Monitoring.Queries[^1].From.Should().Be(new DateTimeOffset(2026, 1, 14, 9, 0, 0, TimeSpan.Zero));
        rig.Screen.Rtt.Title.Should().Be("RTT p50 · 14 Jan 09:00 – 14 Jan 10:00");
        rig.Screen.Range.Should().Be(HistoryRange.Custom);
    }

    [Fact]
    public async Task LinkDetailViewModel_CustomRangeCancelled_KeepsTheRange()
    {
        await using var rig = await LinkRig.CreateAsync();
        await rig.OpenAsync();

        var select = rig.Screen.SelectRangeCommand.ExecuteAsync(rig.Option(HistoryRange.Custom));
        rig.Shell.Dialogs.Current!.Cancel();
        await select;

        rig.Screen.Range.Should().Be(HistoryRange.LastHour);
        rig.Screen.RangeOptions.Where(o => o.IsSelected).Select(o => o.Text).Should().Equal("1 h");
        rig.Shell.Monitoring.Queries.Should().ContainSingle();
    }

    [Fact]
    public async Task LinkDetailViewModel_Deactivated_StopsRefreshTimer()
    {
        await using var rig = await LinkRig.CreateAsync();
        await rig.OpenAsync();

        rig.Screen.Unload();
        rig.Shell.Time.Advance(TimeSpan.FromMinutes(3));

        rig.Shell.Monitoring.Queries.Should().ContainSingle("no timer outlives the screen (G13)");
    }

    [Fact]
    public async Task LinkDetailViewModel_AddNote_OpensNoteModalAndRefreshesWithMarker()
    {
        await using var rig = await LinkRig.CreateAsync();
        await rig.OpenAsync();
        rig.Shell.Time.Advance(TimeSpan.FromSeconds(30));

        var add = rig.Screen.AddNoteCommand.ExecuteAsync(null);
        var modal = rig.Shell.Dialogs.Current.Should().BeOfType<TimelineNoteViewModel>().Subject;
        modal.IsEditing.Should().BeFalse();
        modal.FromText.Should().Be("2026-01-15 09:12");
        modal.NoteText = "Carrier maintenance";
        await modal.SaveCommand.ExecuteAsync(null);
        await add;

        rig.Screen.Notes.Should().ContainSingle().Which.Text.Should().Be("Today 09:12 Carrier maintenance");
        rig.Screen.HasNotes.Should().BeTrue();
        rig.Screen.Chart!.Notes.Should().ContainSingle().Which.Text.Should().Be("Carrier maintenance");
    }

    [Fact]
    public async Task LinkDetailViewModel_EditNote_OpensSameModalInEditMode()
    {
        await using var rig = await LinkRig.CreateAsync();
        await rig.Shell.Notes.AddAsync(new TimelineNote(0, rig.PeerId, s_now.AddMinutes(-10), null, "Router swap", "a.lee"), CancellationToken.None);
        await rig.OpenAsync();

        var edit = rig.Screen.EditNoteCommand.ExecuteAsync(rig.Screen.Notes[0]);
        var modal = rig.Shell.Dialogs.Current.Should().BeOfType<TimelineNoteViewModel>().Subject;
        modal.IsEditing.Should().BeTrue();
        modal.NoteText.Should().Be("Router swap");
        modal.Cancel();
        await edit;
    }

    private static LinkHistory EmptyHistory(DeviceId peer) => new(peer, s_now.AddHours(-1), s_now, TimeSpan.FromMinutes(1), [], [],
        FakeMonitoringService.EmptyTotals, "Measured from HQ · 10 pps · 72 B", IsMeasuredHere: true);

    /// <summary>The mockup's hour: 12.4 ms p50 (min 11.9, p95 14.1, p99 18.9), 0 of 36,000 lost, jitter 0.9, spread 6.5, last throughput 09:12.</summary>
    private static LinkHistory MockupHistory(DeviceId peer) => EmptyHistory(peer) with
    {
        Points =
        [
            new LinkHistory.Point(s_now.AddMinutes(-2), 11.9, 12.4, 14.1, false, 600, 0, false, null),
            new LinkHistory.Point(s_now.AddMinutes(-1), 12.0, 12.5, 14.0, false, 600, 0, false, null),
        ],
        Summary = new LinkHistory.Totals(11.9, PercentileValue.Of(12.4), PercentileValue.Of(14.1), PercentileValue.Of(18.9), PercentileValue.Of(6.5),
            36_000, 0, 0, 0, 0.9, null, s_now, 482, 471),
    };

    private static RunListItem Item(DateTimeOffset started, ProfileKind profile, string outcome, Level outcomeLevel) =>
        new(RunId.New(), started, profile, RunListItem.ProfileName(profile), "12.4 ms p50 · 0 % loss · 482 / 471 Mbit/s · +6 ms under load",
            "All green", Level.Green, "a.lee (reported by HQ)", outcome, outcomeLevel);

    private sealed class LinkRig : IAsyncDisposable
    {
        private int _folders;

        private LinkRig(ShellHarness shell, DeviceId peerId)
        {
            Shell = shell;
            PeerId = peerId;
            Screen = shell.NewLinkDetail();
        }

        public ShellHarness Shell { get; }

        public DeviceId PeerId { get; }

        public LinkDetailViewModel Screen { get; }

        public static async Task<LinkRig> CreateAsync(Func<LinkSettings, LinkSettings>? link = null, PeerStatus? status = null)
        {
            var shell = await ShellHarness.CreateAsync();
            var peer = FakePeerDirectory.NewPeer("Branch-02");
            var settings = LinkSettings.DefaultFor(peer.Id) with { MonitoringEnabled = true };
            shell.Peers.Add(new PeerView(peer, link?.Invoke(settings) ?? settings, status ?? FakePeerDirectory.NewStatus()));
            await shell.Devices.UpsertPeerAsync(peer, CancellationToken.None);
            return new LinkRig(shell, peer.Id);
        }

        public Task OpenAsync() => Screen.LoadAsync(new NavTarget.LinkDetail(PeerId), CancellationToken.None);

        public RangeOptionViewModel Option(HistoryRange range) => Screen.RangeOptions.Single(o => o.Range == range);

        public string NewExportFolder()
        {
            var folder = Path.Combine(Shell.Sandbox.Root, "exports" + _folders++);
            Directory.CreateDirectory(folder);
            return folder;
        }

        public async ValueTask DisposeAsync()
        {
            Screen.Unload();
            await Shell.DisposeAsync();
        }
    }
}
