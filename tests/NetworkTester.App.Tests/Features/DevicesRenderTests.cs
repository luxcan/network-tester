using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NetworkTester.App.Features.Devices;
using NetworkTester.App.Features.EditDevice;
using NetworkTester.App.Features.Pairing;
using NetworkTester.App.Navigation;
using NetworkTester.App.Shell;
using NetworkTester.App.Tests.Support;
using NetworkTester.App.Tests.Support.Wpf;
using NetworkTester.Domain.Clock;
using NetworkTester.Domain.Devices;
using NetworkTester.Engine.Peers;
using static NetworkTester.App.Tests.Support.Wpf.ShellRender;

namespace NetworkTester.App.Tests.Features;

/// <summary>The Devices table (Main.dc.html) and the Edit device modal (DeviceModal.dc.html) at 1280 x 800 (U-14), PNGs under renders/.</summary>
[Collection(WpfCollection.Name)]
public sealed class DevicesRenderTests
{
    private static readonly DateTimeOffset s_now = new(2026, 11, 28, 9, 30, 0, TimeSpan.Zero);

    [Fact]
    public async Task Table_FourMockupRows_At1280x800_NoHorizontalScrollAndActionsVisible()
    {
        await using var rig = await DevicesShellAsync();
        MainWindow? window = null;

        var result = await OffscreenRenderer.RenderAsync(() => ContentOf(window = NewWindow(rig.Shell)),
            ["DevicesHeading", "DevicesCaption", "DevicesCard", "DevicesGrid", "DevicesFootnote", "NameLink", "ReachableCell", "RunTestLink",
                "EditLink", "PairDeviceButton"],
            saveAs: "DevicesTable");

        result.Missing.Should().BeEmpty();
        result.OutOfBounds.Should().BeEmpty();
        var layout = await WpfThread.InvokeAsync(() =>
        {
            var grid = (DataGrid)Element(window!, "DevicesGrid");
            var scroll = (ScrollViewer)Element(window!, "DevicesScroll");
            return (
                Card: BoundsIn(Element(window!, "DevicesCard")),
                Footnote: BoundsIn(Element(window!, "DevicesFootnote")),
                Rows: grid.Items.Count,
                HorizontalBar: scroll.ComputedHorizontalScrollBarVisibility,
                Edits: Named(grid, "EditLink").Select(BoundsIn).ToList(),
                RunTests: Named(grid, "RunTestLink").Select(link => (Bounds: BoundsIn(link), link.IsEnabled)).OrderBy(r => r.Bounds.Top).ToList(),
                Texts: Texts(grid));
        });
        layout.Rows.Should().Be(4);
        layout.HorizontalBar.Should().Be(Visibility.Collapsed, "the card is wider than the table's 1,100 px minimum at 1280 (G3, G4)");
        layout.Edits.Should().HaveCount(4).And.OnlyContain(edit => layout.Card.Contains(edit));
        layout.RunTests.Select(r => r.IsEnabled).Should().Equal(true, true, false, false);
        layout.RunTests.Should().OnlyContain(r => layout.Card.Contains(r.Bounds));
        layout.Footnote.Top.Should().BeGreaterThanOrEqualTo(layout.Card.Bottom).And.BeLessThan(layout.Card.Bottom + 20,
            "with four rows the footnote sits right under the card (Main.dc.html)");
        layout.Texts.Should().Contain(["Up · 4 s ago", "via NAT · tests run from HQ", "0.42 %", "Not running", "app closed since 08:40",
            "older than HQ", "Unreachable · 2 min", "Unverified", "482 / 471 Mbit/s", "12 Nov", "±1.1 ms"]);
    }

    [Fact]
    public async Task EditDevice_RevokePanelOpen_At1280x800_FooterInsideWindow()
    {
        await using var rig = await DevicesShellAsync();
        var modal = new EditDeviceViewModel(rig.Shell.Peers, rig.Shell.Devices, rig.Shell.SystemInfo, rig.Shell.Time,
            NullLogger<EditDeviceViewModel>.Instance);
        await modal.LoadAsync(new NavTarget.EditDevice(rig.Shell.Peers.Find("Branch-02").Peer.Id), CancellationToken.None);
        modal.LinkSpeedText = "800";
        modal.StartRevokeCommand.Execute(null);
        _ = rig.Shell.Dialogs.ShowAsync(modal);
        MainWindow? window = null;

        var result = await OffscreenRenderer.RenderAsync(() => ContentOf(window = NewWindow(rig.Shell)),
            ["ModalCard", "AddressField", "PairedValue", "LinkSpeedField", "LinkSpeedHelp", "MeteredBox", "RevokePanel", "ConfirmField",
                "KeepButton", "RevokeButton"],
            saveAs: "EditDevice-Revoke");

        result.Missing.Should().BeEmpty();
        result.OutOfBounds.Should().BeEmpty();
        var layout = await WpfThread.InvokeAsync(() => (
            Card: BoundsIn(Element(window!, "ModalCard")),
            Keep: BoundsIn(Element(window!, "KeepButton")),
            Revoke: BoundsIn(Element(window!, "RevokeButton")),
            RevokeEnabled: Element(window!, "RevokeButton").IsEnabled));
        layout.Card.Width.Should().BeApproximately(562, 1, "560 wide plus the 1 px border on each side");
        layout.Card.Height.Should().BeLessThanOrEqualTo(800 - 48, "the scrim keeps 24 px around the modal");
        layout.Card.Contains(layout.Keep).Should().BeTrue();
        layout.Card.Contains(layout.Revoke).Should().BeTrue();
        layout.Revoke.Left.Should().BeGreaterThan(layout.Keep.Right, "Keep left, Revoke right (DeviceModal.dc.html)");
        layout.RevokeEnabled.Should().BeFalse("the name has not been typed");
    }

    [Fact]
    public async Task EditDevice_Default_At1280x800_FooterInsideWindow()
    {
        await using var rig = await DevicesShellAsync();
        var modal = new EditDeviceViewModel(rig.Shell.Peers, rig.Shell.Devices, rig.Shell.SystemInfo, rig.Shell.Time,
            NullLogger<EditDeviceViewModel>.Instance);
        await modal.LoadAsync(new NavTarget.EditDevice(rig.Shell.Peers.Find("Branch-02").Peer.Id), CancellationToken.None);
        modal.LinkSpeedText = "800";
        _ = rig.Shell.Dialogs.ShowAsync(modal);
        MainWindow? window = null;

        var result = await OffscreenRenderer.RenderAsync(() => ContentOf(window = NewWindow(rig.Shell)),
            ["ModalCard", "AddressField", "NameValue", "WhoCanStartValue", "MonitoringBox", "StartRevokeButton", "CancelButton", "SaveButton"],
            saveAs: "EditDevice");

        result.Missing.Should().BeEmpty();
        result.OutOfBounds.Should().BeEmpty();
        var layout = await WpfThread.InvokeAsync(() => (
            Card: BoundsIn(Element(window!, "ModalCard")),
            Revoke: BoundsIn(Element(window!, "StartRevokeButton")),
            Cancel: BoundsIn(Element(window!, "CancelButton")),
            Save: BoundsIn(Element(window!, "SaveButton"))));
        layout.Card.Contains(layout.Save).Should().BeTrue();
        layout.Revoke.Right.Should().BeLessThan(layout.Cancel.Left, "Revoke… left, then Cancel and Save right");
        layout.Cancel.Right.Should().BeLessThan(layout.Save.Left);
    }

    /// <summary>The shell with the real Devices screen on HQ, holding Main.dc.html's four rows.</summary>
    private static async Task<Rig> DevicesShellAsync()
    {
        DevicesViewModel? screen = null;
        var shell = await ShellHarness.CreateAsync(
            services => services.AddKeyedSingleton<ViewModelBase>(typeof(NavTarget.Devices), (_, _) => screen!));
        shell.Time.SetUtcNow(s_now);
        AddMockupRows(shell.Peers);
        shell.Clock.Set(new ClockStatus(ClockStatusKind.Synced, 0.8, null));
        var rig = new Rig(shell);
        screen = rig.Screen;
        await StartAsync(shell);
        return rig;
    }

    private static void AddMockupRows(FakePeerDirectory peers)
    {
        var at = (int hour, int minute) => new DateTimeOffset(2026, 11, 28, hour, minute, 0, TimeSpan.Zero);
        var branch02 = FakePeerDirectory.NewPeer("Branch-02") with
        {
            Hostname = "BRANCH02-PC",
            AdvertisedAddress = "branch02.example.lan",
            LastResolvedAddress = "10.20.0.5",
            Fingerprint = Fingerprint.FromHex("9C1107D2A4E8" + new string('0', 52)),
            PairedUtc = new DateTimeOffset(2026, 11, 12, 14, 31, 0, TimeSpan.Zero),
        };
        peers.Add(new PeerView(branch02, LinkSettings.DefaultFor(branch02.Id) with { LinkSpeedMbps = 1000 }, new PeerStatus(Reachability.Up,
            s_now.AddSeconds(-4), new ClockStatus(ClockStatusKind.Synced, 1.1, null), null,
            new LiveLinkSummary(12.4, 0, 0, 3000, 0.9, 482, 471, at(9, 12), s_now.AddSeconds(-5), false, "HQ"), null)));

        var branch03 = FakePeerDirectory.NewPeer("Branch-03") with
        {
            AdvertisedAddress = "10.30.0.8",
            ViaNat = true,
            DialDirections = DialDirections.ThisToPeer,
        };
        peers.Add(new PeerView(branch03, LinkSettings.DefaultFor(branch03.Id), new PeerStatus(Reachability.Up, s_now.AddSeconds(-6),
            new ClockStatus(ClockStatusKind.Synced, 2.4, null), null,
            new LiveLinkSummary(38.7, 0.42, 13, 3000, 6.3, 91, 88, s_now.AddDays(-1), s_now.AddSeconds(-5), false, "HQ"), null)));

        var drSite = FakePeerDirectory.NewPeer("DR-Site") with { AdvertisedAddress = "dr.example.lan" };
        peers.Add(new PeerView(drSite, LinkSettings.DefaultFor(drSite.Id), new PeerStatus(Reachability.NotRunning, at(8, 40),
            ClockStatus.Unknown, null, new LiveLinkSummary(null, null, 0, 0, null, 950, 948, s_now.AddDays(-3), at(8, 40), true, "HQ"),
            "DR-Site's app is closed")));

        var branch04 = FakePeerDirectory.NewPeer("Branch-04") with { AdvertisedAddress = "10.40.0.3", AppVersion = "0.9.2" };
        peers.Add(new PeerView(branch04, LinkSettings.DefaultFor(branch04.Id), new PeerStatus(Reachability.Unreachable, s_now.AddMinutes(-2),
            new ClockStatus(ClockStatusKind.Unverified, null, "No time server"), null,
            new LiveLinkSummary(null, null, 0, 0, null, 310, 120, new DateTimeOffset(2026, 11, 12, 9, 0, 0, TimeSpan.Zero), s_now.AddMinutes(-2),
                true, "HQ"), "Branch-04 has not answered for 2 min")));
    }

    private static List<FrameworkElement> Named(DependencyObject root, string name)
    {
        var found = new List<FrameworkElement>();
        Walk(root, node =>
        {
            if (node is FrameworkElement { Name: var n } element && n == name)
            {
                found.Add(element);
            }
        });
        return found;
    }

    private static List<string> Texts(DependencyObject root)
    {
        var texts = new List<string>();
        Walk(root, node =>
        {
            if (node is TextBlock { Text: { Length: > 0 } text })
            {
                texts.Add(text);
            }
        });
        return texts;
    }

    private static void Walk(DependencyObject root, Action<DependencyObject> visit)
    {
        var pending = new Stack<DependencyObject>([root]);
        while (pending.Count > 0)
        {
            var node = pending.Pop();
            visit(node);
            for (var i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
            {
                pending.Push(VisualTreeHelper.GetChild(node, i));
            }
        }
    }

    private sealed class Rig : IAsyncDisposable
    {
        public Rig(ShellHarness shell)
        {
            Shell = shell;
            var pairing = new FakePairingService(shell.Time);
            Screen = new DevicesViewModel(shell.Peers, shell.Devices, shell.Engine, shell.Dialogs, shell.Navigation,
                () => new PairDeviceViewModel(pairing, shell.Devices, shell.Engine, new FakeClipboardService(), shell.Ui, shell.Time,
                    NullLogger<PairDeviceViewModel>.Instance),
                shell.Ui, shell.Time, shell.SelfTest, shell.SystemInfo, shell.Firewall, NullLogger<DevicesViewModel>.Instance);
        }

        public ShellHarness Shell { get; }

        public DevicesViewModel Screen { get; }

        public async ValueTask DisposeAsync()
        {
            Screen.Dispose();
            await Shell.DisposeAsync();
        }
    }
}
