using System.Windows;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NetworkTester.App.Features.Devices;
using NetworkTester.App.Features.Pairing;
using NetworkTester.App.Navigation;
using NetworkTester.App.Shell;
using NetworkTester.App.Tests.Support;
using NetworkTester.App.Tests.Support.Wpf;
using NetworkTester.Engine.Pairing;
using static NetworkTester.App.Tests.Support.Wpf.ShellRender;

namespace NetworkTester.App.Tests.Features;

/// <summary>The Devices empty state and the Pair device modal at the default window size (U-14), PNGs under renders/.</summary>
[Collection(WpfCollection.Name)]
public sealed class PairingRenderTests
{
    private static readonly HashSet<string> s_footerButtons =
        ["CopyButton", "NewCodeButton", "StopPairingButton", "CancelButton", "PairButton", "DoneButton", "RunQuickCheckButton"];

    public static TheoryData<string> ModalStates() => ["Off", "WaitingWrongTry", "EnterEmpty", "EnterFailure", "Paired"];

    [Fact]
    public async Task EmptyState_At1280x800_ButtonsCentredAndVisible()
    {
        await using var rig = await DevicesShellAsync();
        MainWindow? window = null;

        var result = await OffscreenRenderer.RenderAsync(() => ContentOf(window = NewWindow(rig.Shell)),
            ["ThisDeviceText", "ChangeInSettingsLink", "EmptyState", "EmptyTitle", "EmptyShowCodeButton", "EmptyEnterCodeButton", "PairDeviceButton"],
            saveAs: "DevicesEmptyState");

        result.Missing.Should().BeEmpty();
        result.OutOfBounds.Should().BeEmpty();
        var layout = await WpfThread.InvokeAsync(() => (
            Content: BoundsIn(Element(window!, "ContentArea")),
            TabStrip: BoundsIn(Element(window!, "TabStrip")),
            Show: BoundsIn(Element(window!, "EmptyShowCodeButton")),
            Enter: BoundsIn(Element(window!, "EmptyEnterCodeButton")),
            Pair: BoundsIn(Element(window!, "PairDeviceButton")),
            ShowHeight: Element(window!, "EmptyShowCodeButton").ActualHeight));
        layout.Content.Contains(layout.Show).Should().BeTrue();
        layout.Content.Contains(layout.Enter).Should().BeTrue();
        layout.TabStrip.Contains(layout.Pair).Should().BeTrue("Pair device sits in the tab strip's toolbar slot");
        var centre = (layout.Show.Left + layout.Enter.Right) / 2;
        centre.Should().BeApproximately(layout.Content.Left + (layout.Content.Width / 2), 2, "the empty state is centred");
        layout.ShowHeight.Should().Be(36, "Button.LargePrimary is the 36 px primary");
    }

    [Theory]
    [MemberData(nameof(ModalStates))]
    public async Task PairModal_EachStateAt1280x800_FooterInsideCard(string state)
    {
        await using var rig = await DevicesShellAsync();
        var (modal, footerButtons) = await ModalInStateAsync(rig, state);
        _ = rig.Shell.Dialogs.ShowAsync(modal);
        MainWindow? window = null;

        var result = await OffscreenRenderer.RenderAsync(() => ContentOf(window = NewWindow(rig.Shell)),
            ["ModalCard", "PairTabs", .. footerButtons], saveAs: "PairModal-" + state);

        result.Missing.Should().BeEmpty();
        result.OutOfBounds.Should().BeEmpty();
        var layout = await WpfThread.InvokeAsync(() => (
            Card: BoundsIn(Element(window!, "ModalCard")),
            Hint: BoundsIn(Element(window!, "FooterHint")),
            Elements: footerButtons.Select(name => BoundsIn(Element(window!, name))).ToList(),
            Footer: footerButtons.Where(s_footerButtons.Contains).Select(name => BoundsIn(Element(window!, name))).ToList()));
        layout.Card.Width.Should().BeApproximately(562, 1, "560 wide plus the 1 px border on each side");
        new Rect(0, 0, 1280, 800).Contains(layout.Card).Should().BeTrue();
        layout.Elements.Should().OnlyContain(element => layout.Card.Contains(element));
        layout.Footer.Where(button => layout.Hint.Width > 0 && layout.Hint.Right > button.Left + 0.5)
            .Should().BeEmpty("the footer hint wraps beside the buttons, never under them");
    }

    private static async Task<(PairDeviceViewModel Modal, string[] FooterButtons)> ModalInStateAsync(Rig rig, string state)
    {
        var modal = rig.NewModal();
        switch (state)
        {
            case "Off":
                await modal.InitializeAsync(PairTab.ShowCode, CancellationToken.None);
                return (modal, ["ShowCodeButton"]);
            case "WaitingWrongTry":
                await modal.InitializeAsync(PairTab.ShowCode, CancellationToken.None);
                await modal.ShowCodeCommand.ExecuteAsync(null);
                rig.Pairing.SetWindow(new PairingWindowState.WrongTry(rig.Pairing.CodeFor(FakePairingService.FirstDigits), "10.50.0.9", 4));
                return (modal, ["CodeValue", "WrongTryNotice", "CopyButton", "NewCodeButton", "StopPairingButton"]);
            case "EnterEmpty":
                await modal.InitializeAsync(PairTab.EnterCode, CancellationToken.None);
                return (modal, ["AddressField", "CodeField", "CancelButton", "PairButton"]);
            case "EnterFailure":
                await modal.InitializeAsync(PairTab.EnterCode, CancellationToken.None);
                rig.Pairing.PairHandler = (_, _, _) => Task.FromResult<PairingOutcome>(new PairingOutcome.Failed(PairingFailure.TimedOut,
                    "No answer on port 47200 after 5 s. This is usually a firewall drop, not a wrong code. Ask the other person to check the line under their code.", null));
                modal.Address = "branch05.example.lan";
                modal.Code = "4829 1375";
                await modal.PairCommand.ExecuteAsync(null);
                return (modal, ["AddressField", "CodeField", "EnterFailureNotice", "CancelButton", "PairButton"]);
            default:
                await modal.InitializeAsync(PairTab.ShowCode, CancellationToken.None);
                await modal.ShowCodeCommand.ExecuteAsync(null);
                rig.Pairing.SetWindow(new PairingWindowState.Paired(FakePairingService.PairedBranch05()));
                return (modal, ["PairedHeading", "DoneButton", "RunQuickCheckButton"]);
        }
    }

    /// <summary>The shell with the real Devices screen (first launch: no peers) on a device called BRANCH-05-PC.</summary>
    private static async Task<Rig> DevicesShellAsync()
    {
        DevicesViewModel? screen = null;
        var shell = await ShellHarness.CreateAsync(
            services => services.AddKeyedSingleton<ViewModelBase>(typeof(NavTarget.Devices), (_, _) => screen!),
            localName: "BRANCH-05-PC");
        var rig = new Rig(shell);
        screen = rig.Screen;
        await StartAsync(shell, endpoint: "10.50.0.9");
        return rig;
    }

    private sealed class Rig : IAsyncDisposable
    {
        public Rig(ShellHarness shell)
        {
            Shell = shell;
            Pairing = new FakePairingService(shell.Time);
            Screen = new DevicesViewModel(shell.Peers, shell.Devices, shell.Engine, shell.Dialogs, shell.Navigation, NewModal, shell.Ui,
                shell.Time, shell.SelfTest, shell.SystemInfo, shell.Firewall, NullLogger<DevicesViewModel>.Instance);
        }

        public ShellHarness Shell { get; }

        public FakePairingService Pairing { get; }

        public DevicesViewModel Screen { get; }

        public PairDeviceViewModel NewModal() => new(Pairing, Shell.Devices, Shell.Engine, new FakeClipboardService(), Shell.Ui, Shell.Time,
            NullLogger<PairDeviceViewModel>.Instance);

        public async ValueTask DisposeAsync()
        {
            Screen.Dispose();
            await Shell.DisposeAsync();
        }
    }
}
