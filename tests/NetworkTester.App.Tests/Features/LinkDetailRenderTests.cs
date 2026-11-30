using System.Windows;
using System.Windows.Controls;
using Microsoft.Extensions.DependencyInjection;
using NetworkTester.App.Features.Activity;
using NetworkTester.App.Features.LinkDetail;
using NetworkTester.App.Navigation;
using NetworkTester.App.Shell;
using NetworkTester.App.Tests.Support;
using NetworkTester.App.Tests.Support.Wpf;
using NetworkTester.Domain.Activity;
using NetworkTester.Domain.Badges;
using NetworkTester.Domain.Clock;
using NetworkTester.Domain.Devices;
using NetworkTester.Domain.Profiles;
using NetworkTester.Domain.Runs;
using NetworkTester.Domain.Statistics;
using NetworkTester.Engine.Monitoring;
using NetworkTester.Engine.Peers;
using NetworkTester.Engine.Persistence;
using NetworkTester.Tests.Shared;
using static NetworkTester.App.Tests.Support.Wpf.ShellRender;

namespace NetworkTester.App.Tests.Features;

/// <summary>Link detail (LinkDetail.dc.html) and Activity (Activity.dc.html) at 1280 x 800 (U-14), PNGs under renders/.</summary>
[Collection(WpfCollection.Name)]
public sealed class LinkDetailRenderTests
{
    private static readonly DateTimeOffset s_now = TestTimes.Start;

    [Fact]
    public async Task LinkDetailView_At1280x800_ToolbarOnOneRow_KpisChartAndRunsInsideWindow()
    {
        LinkDetailViewModel? screen = null;
        await using var shell = await ShellAsync(services =>
            services.AddKeyedSingleton<ViewModelBase>(typeof(NavTarget.LinkDetail), (_, _) => screen!));
        screen = shell.NewLinkDetail();
        var peer = shell.Peers.Find("Branch-02").Peer;
        shell.Monitoring.History = MockupHistory(peer.Id);
        shell.RunQueries.Listed.AddRange(
        [
            Item(s_now.AddMinutes(-5), ProfileKind.CommissionLink, "12.4 ms p50 · 0 % loss · 482 / 471 Mbit/s · +6 ms under load", "All green", Level.Green,
                "a.lee (reported by HQ)", "Completed", Level.Green),
            Item(s_now.AddMinutes(-17), ProfileKind.QuickCheck, "12.6 ms p50 · 0 % loss", "All green", Level.Green, "a.lee (reported by HQ)",
                "Stopped by a.lee at 0:14 · partial", Level.Amber),
            Item(s_now.AddMinutes(-40), ProfileKind.Throughput, "402 / 469 Mbit/s", "Sender CPU-bound (one core 97 %)", Level.Amber,
                "r.singh (reported by Branch-02)", "Completed", Level.Green),
        ]);
        await shell.Notes.AddAsync(new TimelineNote(0, peer.Id, s_now.AddMinutes(-15), null, "Carrier maintenance", "a.lee"), CancellationToken.None);
        await await WpfThread.InvokeAsync(() => shell.Navigation.NavigateAsync(new NavTarget.LinkDetail(peer.Id)));
        MainWindow? window = null;

        var result = await OffscreenRenderer.RenderAsync(() => ContentOf(window = NewWindow(shell)),
            ["RangePicker", "EditDeviceButton", "LinkExportCsvButton", "LinkCopySummaryButton", "LinkRunTestButton", "KpiCards", "RttKpi", "ThroughputKpi",
                "ChartCard", "ChartTitleText", "MeasuredFromLine", "AddNoteLink", "HistoryChartHost", "NoteLinks", "RunsCard", "RunsGrid", "OpenRunLink"],
            saveAs: "LinkDetail");

        result.Missing.Should().BeEmpty();
        result.OutOfBounds.Should().BeEmpty();
        var layout = await WpfThread.InvokeAsync(() =>
        {
            var scroll = (ScrollViewer)Element(window!, "LinkScroll");
            var grid = (DataGrid)Element(window!, "RunsGrid");
            return (
                TabStrip: BoundsIn(Element(window!, "TabStrip")),
                Picker: BoundsIn(Element(window!, "RangePicker")),
                RunTest: BoundsIn(Element(window!, "LinkRunTestButton")),
                Chart: BoundsIn(Element(window!, "HistoryChartHost")),
                HorizontalBar: scroll.ComputedHorizontalScrollBarVisibility,
                Rows: grid.Items.Count);
        });
        layout.TabStrip.Height.Should().BeLessThanOrEqualTo(45, "the tab strip stays one 44 px row at 1280 (U-3)");
        layout.Picker.Top.Should().BeApproximately(layout.RunTest.Top, 2, "the toolbar is on one row");
        layout.Chart.Height.Should().BeApproximately(200, 1, "U-10: the history chart is 200 high (pixels are not asserted, PRP 18 G2)");
        layout.HorizontalBar.Should().Be(Visibility.Collapsed);
        layout.Rows.Should().Be(3);
    }

    [Fact]
    public async Task ActivityView_At1280x800_FiltersOnOneRow_TableInsideWindow()
    {
        ActivityViewModel? screen = null;
        await using var shell = await ShellAsync(services =>
            services.AddKeyedSingleton<ViewModelBase>(typeof(NavTarget.Activity), (_, _) => screen!));
        screen = shell.NewActivity();
        foreach (var entry in MockupRows())
        {
            await shell.Activity.AppendAsync(entry, CancellationToken.None);
        }

        await await WpfThread.InvokeAsync(() => shell.Navigation.NavigateAsync(new NavTarget.Activity()));
        MainWindow? window = null;

        var result = await OffscreenRenderer.RenderAsync(() => ContentOf(window = NewWindow(shell)),
            ["DeviceFilter", "KindFilter", "WhenFilter", "ActivityExportCsvButton", "ActivityCard", "ActivityGrid"],
            saveAs: "Activity");

        result.Missing.Should().BeEmpty();
        result.OutOfBounds.Should().BeEmpty();
        var layout = await WpfThread.InvokeAsync(() =>
        {
            var grid = (DataGrid)Element(window!, "ActivityGrid");
            return (
                TabStrip: BoundsIn(Element(window!, "TabStrip")),
                Device: BoundsIn(Element(window!, "DeviceFilter")),
                Export: BoundsIn(Element(window!, "ActivityExportCsvButton")),
                Card: BoundsIn(Element(window!, "ActivityCard")),
                Links: Descendants<Button>(grid).Count(b => b.Name == "EventLink" && b.Visibility == Visibility.Visible),
                Rows: grid.Items.Count);
        });
        layout.TabStrip.Height.Should().BeLessThanOrEqualTo(45, "the filters fit on the tab strip at 1280 (U-3)");
        layout.Device.Top.Should().BeApproximately(layout.Export.Top, 2, "the filters and Export CSV are on one row");
        layout.Card.Right.Should().BeLessThanOrEqualTo(1280);
        layout.Rows.Should().Be(8);
        layout.Links.Should().Be(3, "the three test rows' events are links to Run detail");
    }

    [Fact]
    public async Task LinkDetailModals_At1280x800_FieldsAndFooterInsideCard()
    {
        await using var shell = await ShellAsync(_ => { });
        var peer = shell.Peers.Find("Branch-02").Peer;
        var note = new TimelineNoteViewModel(shell.Notes, shell.SystemInfo, shell.Time,
            Microsoft.Extensions.Logging.Abstractions.NullLogger<TimelineNoteViewModel>.Instance);
        note.Initialize(new TimelineNote(7, peer.Id, s_now.AddMinutes(-15), s_now.AddMinutes(-5), "Carrier maintenance", "a.lee"));
        _ = shell.Dialogs.ShowAsync(note);
        MainWindow? window = null;

        var result = await OffscreenRenderer.RenderAsync(() => ContentOf(window = NewWindow(shell)),
            ["ModalCard", "NoteFromField", "NoteUntilField", "NoteTextField", "DeleteNoteButton", "CancelNoteButton", "SaveNoteButton"],
            saveAs: "TimelineNote-Edit");

        result.Missing.Should().BeEmpty();
        result.OutOfBounds.Should().BeEmpty();
        note.Cancel();

        var range = new CustomRangeViewModel(shell.Time, Microsoft.Extensions.Logging.Abstractions.NullLogger<CustomRangeViewModel>.Instance);
        range.Initialize(s_now.AddHours(-1), s_now);
        range.ToText = "2026-01-15 07:00";
        _ = shell.Dialogs.ShowAsync(range);

        var rangeResult = await OffscreenRenderer.RenderAsync(() => ContentOf(window = NewWindow(shell)),
            ["ModalCard", "FromField", "ToField", "ToErrorText", "CancelRangeButton", "ShowRangeButton"], saveAs: "CustomRange-Error");

        rangeResult.Missing.Should().BeEmpty();
        rangeResult.OutOfBounds.Should().BeEmpty();
        range.Cancel();
    }

    private static IEnumerable<T> Descendants<T>(DependencyObject root)
        where T : DependencyObject
    {
        var pending = new Stack<DependencyObject>([root]);
        while (pending.Count > 0)
        {
            var node = pending.Pop();
            if (node is T match)
            {
                yield return match;
            }

            for (var i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(node); i++)
            {
                pending.Push(System.Windows.Media.VisualTreeHelper.GetChild(node, i));
            }
        }
    }

    private static async Task<ShellHarness> ShellAsync(Action<IServiceCollection> configure)
    {
        var shell = await ShellHarness.CreateAsync(configure);
        var peer = FakePeerDirectory.NewPeer("Branch-02");
        shell.Peers.Add(new PeerView(peer, LinkSettings.DefaultFor(peer.Id) with { MonitoringEnabled = true },
            FakePeerDirectory.NewStatus() with { LastHeardUtc = s_now.AddSeconds(-4) }));
        await shell.Devices.UpsertPeerAsync(peer, CancellationToken.None);
        shell.Clock.Set(new ClockStatus(ClockStatusKind.Synced, 0.8, null));
        await StartAsync(shell);
        return shell;
    }

    /// <summary>The mockup's hour: steady around 12.4 ms with a spike and a short under-load span.</summary>
    private static LinkHistory MockupHistory(DeviceId peer)
    {
        var from = s_now.AddHours(-1);
        var points = Enumerable.Range(0, 60).Select(i => new LinkHistory.Point(
            from.AddMinutes(i), 11.9, i == 27 ? 14.8 : 12.4 + (i % 5 * 0.05), 14.1, false, 600, 0, i is 50 or 51, null)).ToList();
        return new LinkHistory(peer, from, s_now, TimeSpan.FromMinutes(1), points, [],
            new LinkHistory.Totals(11.9, PercentileValue.Of(12.4), PercentileValue.Of(14.1), PercentileValue.Of(18.9), PercentileValue.Of(6.5),
                36_000, 0, 0, 0, 0.9, null, s_now, 482, 471),
            "Measured from HQ · 10 pps · 72 B", IsMeasuredHere: true);
    }

    private static RunListItem Item(DateTimeOffset started, ProfileKind profile, string summary, string trust, Level trustLevel, string startedBy,
        string outcome, Level outcomeLevel) =>
        new(RunId.New(), started, profile, RunListItem.ProfileName(profile), summary, trust, trustLevel, startedBy, outcome, outcomeLevel);

    /// <summary>The eight rows of Activity.dc.html (placeholder names).</summary>
    private static IEnumerable<ActivityEntry> MockupRows()
    {
        ActivityEntry Row(TimeSpan ago, ActivityKind kind, string eventText, string devices, string startedBy, string granted, long? volume,
            string outcome, OutcomeTone tone, bool run = false) =>
            new(0, s_now - ago, kind, eventText, devices, startedBy, granted, volume, outcome, tone, run ? RunId.New() : null, null);

        yield return Row(TimeSpan.FromMinutes(1), ActivityKind.Test, "Commission link", "HQ ↔ Branch-02", "a.lee on HQ",
            "400 Mbit/s · 10 s each way · 4 streams", 1_000_000_000, "Completed", OutcomeTone.Normal, run: true);
        yield return Row(TimeSpan.FromMinutes(17), ActivityKind.Test, "Quick check", "HQ ↔ Branch-02", "a.lee on HQ", "50 pps · 30 s", 100_000,
            "Stopped by a.lee at 0:14 · partial", OutcomeTone.Warn, run: true);
        yield return Row(TimeSpan.FromMinutes(32), ActivityKind.AppClosed, "App closed", "DR-Site", string.Empty, string.Empty, null,
            "Not running (app closed)", OutcomeTone.Muted);
        yield return Row(TimeSpan.FromMinutes(67), ActivityKind.RefusedConnections, "Refused connections", "from 203.0.113.7", "not a paired device",
            string.Empty, null, "14 refused in 5 min, dropped silently", OutcomeTone.Error);
        yield return Row(TimeSpan.FromHours(15.5), ActivityKind.Test, "Throughput", "HQ ↔ Branch-02", "r.singh on Branch-02",
            "Asked 800 Mbit/s, granted 400 Mbit/s · 20 s", 2_000_000_000, "Completed", OutcomeTone.Normal, run: true);
        yield return Row(TimeSpan.FromHours(18.2), ActivityKind.LimitsChanged, "Limits changed", "HQ", "a.lee", "Heavy tests per hour 4 → 6", null,
            "Saved", OutcomeTone.Normal);
        yield return Row(TimeSpan.FromHours(18.7), ActivityKind.Paired, "Paired", "HQ ↔ Branch-03", "a.lee", "Fingerprint 2B90-44AF-1C7D", null,
            "Paired", OutcomeTone.Normal);
        yield return Row(TimeSpan.FromDays(3), ActivityKind.Revoked, "Revoked", "Branch-06", "a.lee", "Identity added to deny list", null,
            "Revoked", OutcomeTone.Normal);
    }
}
