using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NetworkTester.App.Features.RunDetail;
using NetworkTester.App.Features.RunTest;
using NetworkTester.App.Navigation;
using NetworkTester.App.Shell;
using NetworkTester.App.Tests.Support;
using NetworkTester.App.Tests.Support.Wpf;
using NetworkTester.Domain.Clock;
using NetworkTester.Domain.Devices;
using NetworkTester.Domain.Profiles;
using NetworkTester.Engine.Peers;
using NetworkTester.Engine.Runs;
using NetworkTester.Tests.Shared;
using static NetworkTester.App.Tests.Support.Wpf.ShellRender;

namespace NetworkTester.App.Tests.Features;

/// <summary>The Run test modal (TestModal.dc.html) and Run detail (RunDetail.dc.html) at 1280 x 800 (U-14), PNGs under renders/.</summary>
[Collection(WpfCollection.Name)]
public sealed class RunRenderTests
{
    [Fact]
    public async Task RunTest_CommissionHeavyRed_At1280x800_StartVisibleBodyScrolls()
    {
        await using var shell = await ShellAsync();
        var peer = shell.Peers.Find("Branch-02").Peer.Id;
        var modal = NewRunTest(shell);
        await modal.LoadAsync(new NavTarget.RunTest(peer, ProfileKind.CommissionLink,
            new RunRequest(peer, ProfileKind.CommissionLink, TimeSpan.FromMinutes(1), 600, TimeSpan.FromSeconds(10), SnapshotBuilder.StartedBy)),
            CancellationToken.None);
        _ = shell.Dialogs.ShowAsync(modal);
        MainWindow? window = null;

        var result = await OffscreenRenderer.RenderAsync(() => ContentOf(window = NewWindow(shell)),
            ["ModalCard", "RunTestTitle", "PeerLineText", "ProfileCards", "StartButton", "CancelButton", "FooterHintLine"],
            saveAs: "RunTest-CommissionRed");

        result.Missing.Should().BeEmpty();
        result.OutOfBounds.Should().BeEmpty();
        var layout = await WpfThread.InvokeAsync(() =>
        {
            var frame = Element(window!, "RunTestFrame");
            var body = Descendants<ScrollViewer>(frame).First(viewer => ReferenceEquals(viewer.TemplatedParent, frame));
            return (
                Card: BoundsIn(Element(window!, "ModalCard")),
                Start: BoundsIn(Element(window!, "StartButton")),
                Extent: body.ExtentHeight,
                Viewport: body.ViewportHeight,
                StartEnabled: Element(window!, "StartButton").IsEnabled);
        });
        layout.Card.Width.Should().BeApproximately(762, 1, "760 wide plus the 1 px border on each side");
        layout.Card.Contains(layout.Start).Should().BeTrue();
        layout.Extent.Should().BeGreaterThan(layout.Viewport, "Commission link with the load box is taller than the window: the body scrolls (G9)");
        layout.StartEnabled.Should().BeFalse("the tick is not set");
    }

    [Fact]
    public async Task RunTest_QuickCheck_At1280x800_FitsWithoutScrolling()
    {
        await using var shell = await ShellAsync();
        var modal = NewRunTest(shell);
        await modal.LoadAsync(new NavTarget.RunTest(shell.Peers.Find("Branch-02").Peer.Id), CancellationToken.None);
        _ = shell.Dialogs.ShowAsync(modal);
        MainWindow? window = null;

        var result = await OffscreenRenderer.RenderAsync(() => ContentOf(window = NewWindow(shell)),
            ["ModalCard", "ProfileCards", "WhatWillRun", "StartButton"], saveAs: "RunTest-QuickCheck");

        result.Missing.Should().BeEmpty();
        result.OutOfBounds.Should().BeEmpty();
        var enabled = await WpfThread.InvokeAsync(() => Element(window!, "StartButton").IsEnabled);
        enabled.Should().BeTrue();
    }

    [Fact]
    public async Task RunDetail_CommissionRunning_At1280x800_HeaderStopPhasesInsideWindow()
    {
        RunDetailViewModel? screen = null;
        await using var shell = await ShellAsync(services =>
            services.AddKeyedSingleton<ViewModelBase>(typeof(NavTarget.RunDetail), (_, _) => screen!));
        screen = NewRunDetail(shell);
        var peer = shell.Peers.Find("Branch-02").Peer.Id;
        var session = new FakeRunSession(SnapshotBuilder.CommissionRunning(peer));
        shell.Runs.Active.Add(session);
        await await WpfThread.InvokeAsync(() => shell.Navigation.NavigateAsync(new NavTarget.RunDetail(session.Id)));
        MainWindow? window = null;

        var result = await OffscreenRenderer.RenderAsync(() => ContentOf(window = NewWindow(shell)),
            ["StopButton", "RunTitle", "StateTextLine", "ClockLine", "RunProgress", "PhasesCard", "PhaseRow", "RttCard", "RttChartHost", "LiveBadge"],
            saveAs: "RunDetail-CommissionRunning");

        result.Missing.Should().BeEmpty();
        result.OutOfBounds.Should().BeEmpty();
        var layout = await WpfThread.InvokeAsync(() =>
        {
            var scroll = (ScrollViewer)Element(window!, "RunScroll");
            return (
                Extent: scroll.ExtentHeight,
                Viewport: scroll.ViewportHeight,
                HorizontalBar: scroll.ComputedHorizontalScrollBarVisibility,
                Rtt: BoundsIn(Element(window!, "RttChartHost")),
                RunAgain: Element(window!, "RunAgainButton").Visibility);
        });
        layout.Extent.Should().BeGreaterThan(layout.Viewport, "the page is taller than 800: the content scrolls under the header (G10)");
        layout.HorizontalBar.Should().Be(Visibility.Collapsed, "both columns fit at 1280 (G11)");
        layout.Rtt.Height.Should().BeApproximately(150, 1, "chart pixels are not asserted (G2), only the host's bounds");
        layout.RunAgain.Should().Be(Visibility.Collapsed, "Run again only once the run has ended");
    }

    [Fact]
    public async Task RunDetail_StoredCompleted_At1280x800_RunAgainAndNotesVisible()
    {
        RunDetailViewModel? screen = null;
        await using var shell = await ShellAsync(services =>
            services.AddKeyedSingleton<ViewModelBase>(typeof(NavTarget.RunDetail), (_, _) => screen!));
        screen = NewRunDetail(shell);
        var stored = SnapshotBuilder.CommissionCompleted(shell.Peers.Find("Branch-02").Peer.Id);
        shell.RunQueries.Snapshots[stored.Id] = stored;
        await await WpfThread.InvokeAsync(() => shell.Navigation.NavigateAsync(new NavTarget.RunDetail(stored.Id)));
        MainWindow? window = null;

        var result = await OffscreenRenderer.RenderAsync(() => ContentOf(window = NewWindow(shell)),
            ["RunAgainButton", "RunTitle", "StateTextLine", "PhasesCard", "FindingsCard", "RttCard", "ThroughputCard", "StreamsGrid"],
            saveAs: "RunDetail-CommissionCompleted");

        result.Missing.Should().BeEmpty();
        result.OutOfBounds.Should().BeEmpty();
        var layout = await WpfThread.InvokeAsync(() => (
            Stop: Element(window!, "StopButton").Visibility,
            Notes: Element(window!, "NotesCard").Visibility,
            Save: Element(window!, "SaveNotesButton").IsEnabled));
        layout.Stop.Should().Be(Visibility.Collapsed);
        layout.Notes.Should().Be(Visibility.Visible, "Your notes shows once the run has ended (below the fold: the content scrolls)");
        layout.Save.Should().BeTrue();
    }

    private static RunTestViewModel NewRunTest(ShellHarness shell)
    {
        shell.Runs.OnPreflight = (request, _) => Task.FromResult(new RunPreflight(
            ProfilePlanner.Plan(request, "HQ", "Branch-02", shell.Peers.Find("Branch-02").Link), [], null, null, null, null, null, true));
        return new RunTestViewModel(shell.Runs, shell.RunQueries, shell.Peers, shell.Devices, shell.SystemInfo, shell.Navigation, shell.Ui,
            shell.Time, NullLogger<RunTestViewModel>.Instance);
    }

    private static RunDetailViewModel NewRunDetail(ShellHarness shell) => shell.NewRunDetail(new NetworkTester.Engine.Tests.Support.Fakes.InMemoryRunStore());

    private static async Task<ShellHarness> ShellAsync(Action<IServiceCollection>? configure = null)
    {
        var shell = await ShellHarness.CreateAsync(configure);
        var peer = FakePeerDirectory.NewPeer("Branch-02");
        shell.Peers.Add(new PeerView(peer, LinkSettings.DefaultFor(peer.Id) with { LinkSpeedMbps = 800 },
            FakePeerDirectory.NewStatus() with { LastHeardUtc = TestTimes.Start.AddSeconds(-4) }));
        shell.Clock.Set(new ClockStatus(ClockStatusKind.Synced, 0.8, null));
        await StartAsync(shell);
        return shell;
    }

    private static IEnumerable<T> Descendants<T>(DependencyObject root)
        where T : DependencyObject
    {
        var pending = new Stack<DependencyObject>([root]);
        while (pending.Count > 0)
        {
            var node = pending.Pop();
            if (node is T match && !ReferenceEquals(node, root))
            {
                yield return match;
            }

            for (var i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
            {
                pending.Push(VisualTreeHelper.GetChild(node, i));
            }
        }
    }
}
