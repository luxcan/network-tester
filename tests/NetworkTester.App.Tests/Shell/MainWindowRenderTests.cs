using System.Windows.Media.Imaging;
using Microsoft.Extensions.Logging.Abstractions;
using NetworkTester.App.Features.CloseApp;
using NetworkTester.App.Shell;
using NetworkTester.App.Tests.Support;
using NetworkTester.App.Tests.Support.Wpf;
using static NetworkTester.App.Tests.Support.Wpf.ShellRender;

namespace NetworkTester.App.Tests.Shell;

[Collection(WpfCollection.Name)]
public sealed class MainWindowRenderTests
{
    private static readonly string[] s_shellElements =
    [
        "TitleBar", "MinimiseButton", "MaximiseButton", "CloseButton",
        "TabStrip", "DevicesTab", "ActivityTab", "SettingsTab",
        "Screen", "StatusStrip", "ResponderLine", "SettingsLink",
    ];

    private static readonly string[] s_closeAppElements = ["ModalCard", "CloseAppTitle", "CloseAnywayButton", "KeepOpenButton"];

    [Fact]
    public async Task MainWindowContent_At1280x800_StripsAndCaptionButtonsInsideBounds()
    {
        await using var rig = await StartedShellAsync();
        MainWindow? window = null;

        var result = await OffscreenRenderer.RenderAsync(() => ContentOf(window = NewWindow(rig)), s_shellElements, saveAs: "MainWindow");

        result.Missing.Should().BeEmpty();
        result.OutOfBounds.Should().BeEmpty();
        (result.Width, result.Height).Should().Be((1280, 800));
        var heights = await WpfThread.InvokeAsync(() => (
            TitleBar: Element(window!, "TitleBar").ActualHeight,
            TabStrip: Element(window!, "TabStrip").ActualHeight,
            StatusStrip: Element(window!, "StatusStrip").ActualHeight,
            Content: Element(window!, "ContentArea").ActualHeight,
            Toolbar: Element(window!, "Toolbar").ActualWidth));
        heights.TitleBar.Should().Be(32);
        heights.TabStrip.Should().BeGreaterThanOrEqualTo(44);
        heights.StatusStrip.Should().BeGreaterThanOrEqualTo(26);
        heights.Content.Should().BeGreaterThanOrEqualTo(600);
        heights.Toolbar.Should().Be(0, "a screen without a Toolbar.<Vm> template leaves the slot empty, never draws itself there");
        var pixels = await WpfThread.InvokeAsync(() =>
        {
            var frame = BitmapFrame.Create(new Uri(result.SavedPngPath!), BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            return (frame.PixelWidth, frame.PixelHeight);
        });
        pixels.Should().Be((1280, 800), "the saved PNG is read on WpfThread like every WPF object (T-6)");
    }

    [Fact]
    public async Task CloseAppModal_At1280x800_ButtonsInsideCard()
    {
        await using var rig = await StartedShellAsync();
        var modal = new CloseAppViewModel(NullLogger<CloseAppViewModel>.Instance);
        modal.Initialize(["Branch-02", "Branch-03", "Branch-04"], "HQ");
        _ = rig.Dialogs.ShowAsync(modal);
        MainWindow? window = null;

        var result = await OffscreenRenderer.RenderAsync(() => ContentOf(window = NewWindow(rig)), s_closeAppElements, saveAs: "CloseApp");

        result.Missing.Should().BeEmpty();
        result.OutOfBounds.Should().BeEmpty();
        var layout = await WpfThread.InvokeAsync(() =>
        {
            var card = BoundsIn(Element(window!, "ModalCard"));
            return (Card: card, Close: BoundsIn(Element(window!, "CloseAnywayButton")), Keep: BoundsIn(Element(window!, "KeepOpenButton")));
        });
        layout.Card.Width.Should().BeApproximately(522, 1, "520 wide plus the 1 px border on each side");
        layout.Card.Left.Should().BeApproximately((1280 - layout.Card.Width) / 2, 1, "the card is centred");
        layout.Card.Contains(layout.Close).Should().BeTrue();
        layout.Card.Contains(layout.Keep).Should().BeTrue();
        layout.Keep.Left.Should().BeGreaterThan(layout.Close.Left, "Close anyway (secondary) then Keep open (primary)");
    }

    private static async Task<ShellHarness> StartedShellAsync()
    {
        var rig = await ShellHarness.CreateAsync();
        await StartAsync(rig);
        return rig;
    }
}
