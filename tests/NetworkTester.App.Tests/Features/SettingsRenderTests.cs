using System.Net;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using NetworkTester.App.Navigation;
using NetworkTester.App.Shell;
using NetworkTester.App.Tests.Support;
using NetworkTester.App.Tests.Support.Wpf;
using NetworkTester.Domain.Badges;
using NetworkTester.Domain.Clock;
using NetworkTester.Engine.Hosting;
using NetworkTester.Engine.SelfTest;
using NetworkTester.Engine.Tests.Support.Fakes;
using NetworkTester.Tests.Shared;
using static NetworkTester.App.Tests.Support.Wpf.ShellRender;

namespace NetworkTester.App.Tests.Features;

/// <summary>Settings (Settings.dc.html) and the Ports to open (for IT) modal at 1280 x 800 (U-14), PNGs under renders/.</summary>
[Collection(WpfCollection.Name)]
public sealed class SettingsRenderTests
{
    private static readonly string[] s_cardHeadings =
        ["ThisDeviceHeading", "PairingHeading", "ClockHeading", "LimitsHeading", "FirewallHeading", "SelfTestHeading"];

    [Fact]
    public async Task SettingsView_DefaultWindowSize_AllCardsAndSaveInsideWindow()
    {
        await using var rig = await RigAsync();
        MainWindow? window = null;

        var result = await OffscreenRenderer.RenderAsync(() => ContentOf(window = NewWindow(rig.Shell)),
            [.. s_cardHeadings, "SaveButton", "ResponderLine", "CheckNowButton", "CheckReachabilityButton", "PortsSheetButton", "RunSelfTestButton",
                "RemoveFromPcButton", "SelfTestCaption", "LimitsCaption", "ThisDeviceCaption", "DataPortField", "HeavyTestsPerHourField"],
            saveAs: "Settings");

        result.Missing.Should().BeEmpty();
        result.OutOfBounds.Should().BeEmpty();
        var layout = await WpfThread.InvokeAsync(() =>
        {
            var scroll = (ScrollViewer)Element(window!, "SettingsScroll");
            return (
                Scrollable: scroll.ScrollableHeight,
                Strip: BoundsIn(Element(window!, "StatusStrip")),
                SelfTest: BoundsIn(Element(window!, "SelfTestStoragePart")),
                Limits: BoundsIn(Element(window!, "LimitsPart")),
                ThisDevice: BoundsIn(Element(window!, "ThisDevicePart")),
                Clock: BoundsIn(Element(window!, "ClockPart")),
                Tabs: BoundsIn(Element(window!, "TabStrip")));
        });
        layout.Scrollable.Should().Be(0, "the default state fits at 1280 x 800 without scrolling (G11)");
        layout.SelfTest.Bottom.Should().BeLessThanOrEqualTo(layout.Strip.Top, "nothing is painted over the status strip");
        layout.ThisDevice.Top.Should().BeApproximately(layout.Clock.Top, 1, "three cards per row");
        layout.ThisDevice.Height.Should().BeApproximately(layout.Clock.Height, 1, "cards of one row share its height");
        layout.Limits.Top.Should().BeGreaterThan(layout.ThisDevice.Bottom);
        layout.Clock.Right.Should().BeLessThanOrEqualTo(1280 - 12 + 0.5);
        layout.Tabs.Height.Should().BeLessThanOrEqualTo(45, "Save sits on the one tab-strip row");
    }

    [Fact]
    public async Task SettingsView_RemovePanelOpen_PanelReachableInScrollExtent()
    {
        await using var rig = await RigAsync();
        rig.Screen.SelfTestStorage.Remove.StartCommand.Execute(null);
        MainWindow? window = null;

        var result = await OffscreenRenderer.RenderAsync(() => ContentOf(window = NewWindow(rig.Shell)),
            ["RemoveTitle", "RemoveConfirmation", "KeepButton"], saveAs: "Settings-RemovePanel");

        result.Missing.Should().BeEmpty();
        var layout = await WpfThread.InvokeAsync(() =>
        {
            var scroll = (ScrollViewer)Element(window!, "SettingsScroll");
            var panel = Element(window!, "RemovePanel");
            var inScroll = panel.TransformToAncestor((Visual)scroll.Content).TransformBounds(new Rect(panel.RenderSize));
            return (Extent: scroll.ExtentHeight, Viewport: scroll.ViewportHeight, Panel: inScroll, Confirm: Element(window!, "ConfirmRemoveButton").RenderSize.Height);
        });
        layout.Panel.Bottom.Should().BeLessThanOrEqualTo(layout.Extent + 0.5, "the expanded panel can be scrolled to (G11)");
        layout.Confirm.Should().BeGreaterThan(0, "the confirmation's buttons are laid out");
    }

    [Fact]
    public async Task SettingsView_ErrorsAndFailedResponder_RenderUnderTheirFields()
    {
        await using var rig = await RigAsync(listening: false);
        rig.Screen.ThisDevice.DataPortText = "80";
        rig.Screen.Limits.MaxStreamsText = "x";
        MainWindow? window = null;

        var result = await OffscreenRenderer.RenderAsync(() => ContentOf(window = NewWindow(rig.Shell)),
            ["DataPortError", "SaveHint", "SaveButton"], saveAs: "Settings-Errors");

        result.Missing.Should().BeEmpty();
        result.OutOfBounds.Should().BeEmpty();
        var saveEnabled = await WpfThread.InvokeAsync(() => Element(window!, "SaveButton").IsEnabled);
        saveEnabled.Should().BeFalse();
    }

    [Fact]
    public async Task PortsSheetView_DefaultWindowSize_ModalCentredAndInside()
    {
        await using var rig = await RigAsync();
        var sheet = rig.NewPortsSheet();
        await await WpfThread.InvokeAsync(() => sheet.InitializeAsync(CancellationToken.None));
        _ = await WpfThread.InvokeAsync(() => rig.Shell.Dialogs.ShowAsync(sheet));
        MainWindow? window = null;

        var result = await OffscreenRenderer.RenderAsync(() => ContentOf(window = NewWindow(rig.Shell)),
            ["ModalCard", "PortsSheetHeading", "PortsSheetLines", "CopyButton", "ClosePortsSheetButton"], saveAs: "PortsSheet");

        result.Missing.Should().BeEmpty();
        result.OutOfBounds.Should().BeEmpty();
        var card = await WpfThread.InvokeAsync(() => BoundsIn(Element(window!, "ModalCard")));
        ((card.Left + card.Right) / 2).Should().BeApproximately(640, 2, "the modal is centred (U-7)");
        card.Width.Should().BeApproximately(560, 2);
        await WpfThread.InvokeAsync(sheet.Cancel);
    }

    private static async Task<SettingsRig> RigAsync(bool listening = true)
    {
        var rig = await SettingsRig.CreateAsync();
        rig.Shell.SystemInfo.Hostname = "HQ-PC01";
        rig.Shell.Clock.Set(new ClockStatus(ClockStatusKind.Synced, 0.8, null));
        rig.Shell.SelfTest.Last = new SelfTestResult(TestTimes.Start.AddMinutes(-70), "1.0.0", "10.0.26300.0", "127.0.0.1", 0.12, 0.05, 0.08, 0.08,
            2_300, 1_000, 0, "Balanced", "normal", [], Level.Green, [], 0);
        rig.Shell.Firewall.Status = FakeFirewallInfo.Windows();
        await StartAsync(rig.Shell);
        if (!listening)
        {
            rig.Shell.Engine.SetResponder(ResponderStatus.Failed(ResponderFailure.PortInUse, 47200, 47202));
        }
        else
        {
            rig.Shell.Engine.SetResponder(ResponderStatus.Listening(new IPEndPoint(IPAddress.Parse("10.1.2.3"), 47200), TestTimes.Start.AddMinutes(-70)));
        }

        await await WpfThread.InvokeAsync(() => rig.Shell.Navigation.NavigateAsync(new NavTarget.Settings()));
        return rig;
    }
}
