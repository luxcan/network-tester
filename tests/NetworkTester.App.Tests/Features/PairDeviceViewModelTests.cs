using System.Net;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using NetworkTester.App.Features.Pairing;
using NetworkTester.App.Infrastructure;
using NetworkTester.App.Tests.Support;
using NetworkTester.Domain.Devices;
using NetworkTester.Engine.Hosting;
using NetworkTester.Engine.Pairing;
using NetworkTester.Engine.Tests.Support.Fakes;
using NetworkTester.Engine.Tests.Support.Logging;
using NetworkTester.Tests.Shared;

namespace NetworkTester.App.Tests.Features;

public sealed class PairDeviceViewModelTests
{
    private const string BranchAddress = "branch05.example.lan";

    [Fact]
    public async Task Initialize_ShowTab_StartsOffWithoutOpeningWindow()
    {
        var rig = await PairRig.CreateAsync();

        rig.Pairing.SetWindow(new PairingWindowState.Expired());

        rig.Modal.Title.Should().Be("Pair device");
        rig.Modal.SelectedTab.Should().Be(PairTab.ShowCode);
        rig.Modal.ShowState.Should().Be(PairShowState.Off, "a window this modal did not open is never shown");
        rig.Modal.IsShowOffVisible.Should().BeTrue();
        rig.Modal.ListeningText.Should().Be("Listening on ports 47200–47201");
        rig.Modal.IsListening.Should().BeTrue();
        rig.Modal.FooterHint.Should().BeEmpty();
        rig.Pairing.OpenCalls.Should().Be(0);
    }

    [Fact]
    public async Task Initialize_EnterTab_ShowsFormWithDefaultPortLabel()
    {
        var rig = await PairRig.CreateAsync(PairTab.EnterCode);

        rig.Modal.IsEnterTab.Should().BeTrue();
        rig.Modal.IsEnterFormVisible.Should().BeTrue();
        rig.Modal.AddressLabel.Should().Be("Address of the other device (name or IP; add :port if not 47200)");
        rig.Pairing.OpenCalls.Should().Be(0);
    }

    [Fact]
    public async Task ShowCode_Waiting_ShowsAddressCodeAndCountdown()
    {
        var rig = await PairRig.CreateAsync();

        await rig.Modal.ShowCodeCommand.ExecuteAsync(null);

        rig.Pairing.OpenCalls.Should().Be(1);
        rig.Modal.ShowState.Should().Be(PairShowState.Waiting);
        rig.Modal.IsShowCodeVisible.Should().BeTrue();
        rig.Modal.AddressText.Should().Be("hq.example.lan");
        rig.Modal.CodeText.Should().Be("4829 1375");
        rig.Modal.CodeAutomationName.Should().Be("Code 4829 1375");
        rig.Modal.ExpiresText.Should().Be("in 10:00 · works once");
        rig.Modal.StatusText.Should().Be("Waiting for the other device…");
        rig.Modal.FooterHint.Should().Be("Only one device can pair with this code.");
    }

    [Fact]
    public async Task ShowCode_NonDefaultControlPort_AddressIncludesPort()
    {
        var rig = await PairRig.CreateAsync();
        rig.Pairing.ControlPort = 47300;

        await rig.Modal.ShowCodeCommand.ExecuteAsync(null);

        rig.Modal.AddressText.Should().Be("hq.example.lan:47300");
    }

    [Fact]
    public async Task Countdown_AdvanceFakeTime_UpdatesEverySecond()
    {
        var rig = await PairRig.CreateAsync();
        await rig.Modal.ShowCodeCommand.ExecuteAsync(null);

        rig.Time.Advance(TimeSpan.FromSeconds(18));

        rig.Modal.ExpiresText.Should().Be("in 9:42 · works once");
    }

    [Fact]
    public async Task Countdown_PastExpiry_ShowsExpiredWithoutEngineEvent()
    {
        var rig = await PairRig.CreateAsync();
        await rig.Modal.ShowCodeCommand.ExecuteAsync(null);

        rig.Time.Advance(TimeSpan.FromMinutes(10));

        rig.Pairing.Window.Should().BeOfType<PairingWindowState.Waiting>("the engine said nothing yet");
        rig.Modal.ShowState.Should().Be(PairShowState.Expired);
        rig.Modal.ShowNoticeText.Should().Be("The code expired before anyone used it. Press New code to show another.");
        rig.Modal.RestartText.Should().Be("New code");
    }

    [Fact]
    public async Task WindowContact_WithName_ShowsIsPairing()
    {
        var rig = await PairRig.CreateAsync();
        await rig.Modal.ShowCodeCommand.ExecuteAsync(null);
        var code = rig.Pairing.CodeFor(FakePairingService.FirstDigits);

        rig.Pairing.SetWindow(new PairingWindowState.Contact(code, "10.50.0.9", "Branch-05"));
        var named = rig.Modal.StatusText;
        rig.Pairing.SetWindow(new PairingWindowState.Contact(code, "10.50.0.9", null));

        named.Should().Be("Branch-05 (10.50.0.9) is pairing…");
        rig.Modal.StatusText.Should().Be("10.50.0.9 is pairing…");
        rig.Modal.ShowState.Should().Be(PairShowState.Contact);
        rig.Modal.IsShowCodeVisible.Should().BeTrue();
    }

    [Theory]
    [InlineData(4, "A wrong code was tried from 10.50.0.9 · 4 tries left. After 5, pairing closes.")]
    [InlineData(1, "A wrong code was tried from 10.50.0.9 · 1 try left. After 5, pairing closes.")]
    public async Task WindowWrongTry_ShowsTriesLeftNotice(int triesLeft, string expected)
    {
        var rig = await PairRig.CreateAsync();
        await rig.Modal.ShowCodeCommand.ExecuteAsync(null);

        rig.Pairing.SetWindow(new PairingWindowState.WrongTry(rig.Pairing.CodeFor(FakePairingService.FirstDigits), "10.50.0.9", triesLeft));

        rig.Modal.WrongTryText.Should().Be(expected);
        rig.Modal.ShowState.Should().Be(PairShowState.Waiting);
        rig.Modal.CodeText.Should().Be("4829 1375", "the code and countdown stay");
    }

    [Fact]
    public async Task WindowClosed_ShowsClosedNotice()
    {
        var rig = await PairRig.CreateAsync();
        await rig.Modal.ShowCodeCommand.ExecuteAsync(null);

        rig.Pairing.SetWindow(new PairingWindowState.Closed(5));

        rig.Modal.ShowState.Should().Be(PairShowState.Closed);
        rig.Modal.IsShowEndedVisible.Should().BeTrue();
        rig.Modal.ShowNoticeText.Should().Be("Pairing closed after 5 wrong codes. Press Show a code to start again.");
        rig.Modal.RestartText.Should().Be("Show a code");
        rig.Modal.FooterHint.Should().BeEmpty();
    }

    [Fact]
    public async Task WindowExpired_ShowsExpiredNotice()
    {
        var rig = await PairRig.CreateAsync();
        await rig.Modal.ShowCodeCommand.ExecuteAsync(null);

        rig.Pairing.SetWindow(new PairingWindowState.Expired());

        rig.Modal.ShowState.Should().Be(PairShowState.Expired);
        rig.Modal.ShowNoticeText.Should().Be("The code expired before anyone used it. Press New code to show another.");
    }

    [Fact]
    public async Task WindowPaired_ShowsSuccessBlock()
    {
        var rig = await PairRig.CreateAsync();
        await rig.Modal.ShowCodeCommand.ExecuteAsync(null);

        rig.Pairing.SetWindow(new PairingWindowState.Paired(FakePairingService.PairedBranch05()));

        rig.Modal.IsPaired.Should().BeTrue();
        rig.Modal.ShowState.Should().Be(PairShowState.Paired);
        rig.Modal.IsShowCodeVisible.Should().BeFalse();
        rig.Modal.PairedHeading.Should().Be("Paired with Branch-05 · v1.0.0");
        rig.Modal.FingerprintText.Should().Be("2B90-44AF-1C7D");
        rig.Modal.FingerprintNote.Should().Be("(should match the one on Branch-05's screen)");
        rig.Modal.WhoCanStartText.Should().Be("Both devices");
        rig.Modal.NatText.Should().BeNull();
        rig.Modal.FooterHint.Should().Be("Branch-05 now appears on Devices.");
        rig.Modal.CanSwitchTab.Should().BeFalse();
    }

    [Fact]
    public async Task WindowPaired_OneDirection_UsesThisDevicesName()
    {
        var rig = await PairRig.CreateAsync();
        await rig.Modal.ShowCodeCommand.ExecuteAsync(null);

        rig.Pairing.SetWindow(new PairingWindowState.Paired(FakePairingService.PairedBranch05(directions: DialDirections.ThisToPeer)));

        rig.Modal.WhoCanStartText.Should().Be("HQ only");
    }

    [Fact]
    public async Task WindowChanged_OnEngineThread_AppliesThroughDispatcher()
    {
        var ui = new QueuedUiDispatcher();
        var rig = await PairRig.CreateAsync(ui: ui);
        await rig.Modal.ShowCodeCommand.ExecuteAsync(null);
        ui.RunPending();
        var changed = new List<string?>();
        rig.Modal.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        await rig.Pairing.SetWindowFromEngineThreadAsync(
            new PairingWindowState.Contact(rig.Pairing.CodeFor(FakePairingService.FirstDigits), "10.50.0.9", "Branch-05"));

        ui.PendingCount.Should().BeGreaterThan(0);
        changed.Should().BeEmpty("nothing changes before the UI thread runs the post (G1)");
        rig.Modal.StatusText.Should().Be("Waiting for the other device…");

        ui.RunPending();

        rig.Modal.StatusText.Should().Be("Branch-05 (10.50.0.9) is pairing…");
    }

    [Fact]
    public async Task Cancel_WhileWaiting_ClosesPairingWindow()
    {
        var rig = await PairRig.CreateAsync();
        await rig.Modal.ShowCodeCommand.ExecuteAsync(null);

        rig.Modal.CloseModalCommand.Execute(null);

        rig.Pairing.CloseCalls.Should().Be(1, "a code nobody watches must not stay valid (G3)");
        (await rig.Modal.Completion).Should().Be(PairDeviceResult.Cancelled);
    }

    [Fact]
    public async Task Cancel_WindowNeverOpened_DoesNotCloseAnything()
    {
        var rig = await PairRig.CreateAsync();

        rig.Modal.Cancel();

        rig.Pairing.CloseCalls.Should().Be(0);
    }

    [Fact]
    public async Task Done_AfterPaired_DoesNotCloseAgain()
    {
        var rig = await PairRig.CreateAsync();
        await rig.Modal.ShowCodeCommand.ExecuteAsync(null);
        rig.Pairing.SetWindow(new PairingWindowState.Paired(FakePairingService.PairedBranch05()));

        rig.Modal.DoneCommand.Execute(null);
        rig.Modal.Cancel();

        rig.Pairing.CloseCalls.Should().Be(0, "the engine closed the window when it paired");
        (await rig.Modal.Completion).Should().Be(new PairDeviceResult(FakePairingService.PairedBranch05().Peer.Id, false));
    }

    [Fact]
    public async Task StopPairing_ClosesWindowAndReturnsToOff()
    {
        var rig = await PairRig.CreateAsync();
        await rig.Modal.ShowCodeCommand.ExecuteAsync(null);

        await rig.Modal.StopPairingCommand.ExecuteAsync(null);
        rig.Modal.Cancel();

        rig.Pairing.CloseCalls.Should().Be(1, "Stop pairing closed it; the modal does not close it twice");
        rig.Modal.ShowState.Should().Be(PairShowState.Off);
    }

    [Fact]
    public async Task NewCode_WhileWaiting_ReplacesCode()
    {
        var rig = await PairRig.CreateAsync();
        await rig.Modal.ShowCodeCommand.ExecuteAsync(null);
        rig.Pairing.SetWindow(new PairingWindowState.WrongTry(rig.Pairing.CodeFor(FakePairingService.FirstDigits), "10.50.0.9", 4));

        await rig.Modal.ShowCodeCommand.ExecuteAsync(null);

        rig.Pairing.OpenCalls.Should().Be(2);
        rig.Modal.CodeText.Should().Be("5173 6204");
        rig.Modal.WrongTryText.Should().BeNull();
    }

    [Fact]
    public async Task CopyAddressAndCode_UsesSensitiveClipboard()
    {
        var rig = await PairRig.CreateAsync();
        await rig.Modal.ShowCodeCommand.ExecuteAsync(null);

        await rig.Modal.CopyAddressAndCodeCommand.ExecuteAsync(null);

        rig.Clipboard.SensitiveTexts.Should().Equal("Address: hq.example.lan\r\nCode: 4829 1375");
        rig.Clipboard.Texts.Should().BeEmpty("the code never goes through the plain copy");
        rig.Modal.ShowNoticeText.Should().BeNull();
    }

    [Fact]
    public async Task CopyAddressAndCode_ClipboardBusy_ShowsNotice()
    {
        var rig = await PairRig.CreateAsync();
        await rig.Modal.ShowCodeCommand.ExecuteAsync(null);
        rig.Clipboard.IsBusy = true;

        await rig.Modal.CopyAddressAndCodeCommand.ExecuteAsync(null);

        rig.Modal.ShowNoticeText.Should().Be("Could not copy: another program is using the clipboard. Try again.");
    }

    [Fact]
    public async Task Pair_EmptyFields_CannotExecuteWithHint()
    {
        var rig = await PairRig.CreateAsync(PairTab.EnterCode);

        rig.Modal.PairCommand.CanExecute(null).Should().BeFalse();
        rig.Modal.FooterHint.Should().Be("Enter the address and the 8-digit code");
        rig.Modal.IsAddressInvalid.Should().BeFalse("no red on an empty form");
        rig.Modal.IsPairButtonVisible.Should().BeTrue();
    }

    [Theory]
    [InlineData("48291375", true)]
    [InlineData("4829 1375", true)]
    [InlineData("4829-1375", true)]
    [InlineData("4829137", false)]
    [InlineData("482913751", false)]
    [InlineData("4829 137a", false)]
    [InlineData("", false)]
    public async Task Pair_CodeForms_ValidityTheory(string code, bool valid)
    {
        var rig = await PairRig.CreateAsync(PairTab.EnterCode);

        rig.Modal.Address = BranchAddress;
        rig.Modal.Code = code;

        rig.Modal.PairCommand.CanExecute(null).Should().Be(valid);
        rig.Modal.FooterHint.Should().Be(valid ? string.Empty : "Enter the address and the 8-digit code");
    }

    [Fact]
    public async Task Pair_DashedCode_PassesTheDigitsOnly()
    {
        var rig = await PairRig.CreateAsync(PairTab.EnterCode);
        rig.Modal.Address = "  " + BranchAddress + " ";
        rig.Modal.Code = "4829-1375";

        await rig.Modal.PairCommand.ExecuteAsync(null);

        rig.Pairing.PairCalls.Should().Equal((BranchAddress, "48291375"));
    }

    [Theory]
    [InlineData("branch 05")]
    [InlineData("branch05.example.lan:0")]
    [InlineData("branch05.example.lan:99999")]
    [InlineData("[fd00::5")]
    public async Task Pair_InvalidAddress_CannotExecute(string address)
    {
        var rig = await PairRig.CreateAsync(PairTab.EnterCode);

        rig.Modal.Address = address;
        rig.Modal.Code = "4829 1375";

        rig.Modal.PairCommand.CanExecute(null).Should().BeFalse();
        rig.Modal.IsAddressInvalid.Should().BeTrue();
    }

    [Fact]
    public async Task Pair_Contacting_LocksFieldsBlocksCloseAndShowsHint()
    {
        var rig = await PairRig.CreateAsync(PairTab.EnterCode);
        var gate = rig.BlockPairing();
        rig.FillForm();

        var running = rig.Modal.PairCommand.ExecuteAsync(null);

        rig.Modal.IsContacting.Should().BeTrue();
        rig.Modal.EnterState.Should().Be(PairEnterState.Contacting);
        rig.Modal.IsCloseBlocked.Should().BeTrue();
        rig.Modal.CloseModalCommand.CanExecute(null).Should().BeFalse("the × is refused like Esc (G4)");
        rig.Modal.FooterHint.Should().Be("Contacting branch05.example.lan…");
        rig.Modal.IsPairButtonVisible.Should().BeFalse();
        rig.Modal.IsStopButtonVisible.Should().BeTrue();
        rig.Modal.CanSwitchTab.Should().BeFalse();
        rig.Modal.IsShowTabEnabled.Should().BeFalse();
        rig.Modal.IsEnterTabEnabled.Should().BeTrue();

        gate.SetResult(new PairingOutcome.Failed(PairingFailure.TimedOut, "No answer.", null));
        await running;
        rig.Modal.IsCloseBlocked.Should().BeFalse();
        rig.Modal.CloseModalCommand.CanExecute(null).Should().BeTrue();
    }

    [Fact]
    public async Task Pair_Stop_ReturnsToFormWithoutFailureText()
    {
        var rig = await PairRig.CreateAsync(PairTab.EnterCode);
        rig.BlockPairing();
        rig.FillForm();
        var running = rig.Modal.PairCommand.ExecuteAsync(null);

        rig.Modal.PairCancelCommand.Execute(null);
        await running;

        rig.Modal.EnterState.Should().Be(PairEnterState.Form);
        rig.Modal.EnterFailureText.Should().BeNull();
        rig.Modal.Address.Should().Be(BranchAddress);
        rig.Modal.Code.Should().Be("4829 1375");
        rig.Modal.IsCloseBlocked.Should().BeFalse();
    }

    [Fact]
    public async Task Dismiss_WhileContacting_StopsExchangeThenCloses()
    {
        var rig = await PairRig.CreateAsync(PairTab.EnterCode);
        var cancelled = false;
        var gate = new TaskCompletionSource<PairingOutcome>(TaskCreationOptions.RunContinuationsAsynchronously);
        rig.Pairing.PairHandler = (_, _, ct) =>
        {
            ct.Register(() =>
            {
                cancelled = true;
                gate.TrySetCanceled(ct);
            });
            return gate.Task;
        };
        rig.FillForm();
        _ = rig.Modal.PairCommand.ExecuteAsync(null);

        await rig.Modal.DismissCommand.ExecuteAsync(null);

        cancelled.Should().BeTrue();
        (await rig.Modal.Completion).Should().Be(PairDeviceResult.Cancelled);
    }

    [Theory]
    [MemberData(nameof(EveryFailure))]
    public async Task Pair_EachFailure_ShowsEngineTextAndKeepsFields(PairingFailure failure)
    {
        var rig = await PairRig.CreateAsync(PairTab.EnterCode);
        var text = "Engine text for " + failure + ".";
        rig.Pairing.PairHandler = (_, _, _) => Task.FromResult<PairingOutcome>(new PairingOutcome.Failed(failure, text, 4));
        rig.FillForm();

        await rig.Modal.PairCommand.ExecuteAsync(null);

        rig.Modal.EnterFailureText.Should().Be(text);
        rig.Modal.EnterState.Should().Be(PairEnterState.Form);
        rig.Modal.Address.Should().Be(BranchAddress);
        rig.Modal.Code.Should().Be("4829 1375");
        rig.Modal.IsCloseBlocked.Should().BeFalse();
        rig.Modal.IsPaired.Should().BeFalse();
    }

    [Fact]
    public async Task Pair_UnexpectedException_ShowsItInlineAndKeepsFields()
    {
        var rig = await PairRig.CreateAsync(PairTab.EnterCode);
        rig.Pairing.PairHandler = (_, _, _) => throw new InvalidOperationException("The engine is not running.");
        rig.FillForm();

        await rig.Modal.PairCommand.ExecuteAsync(null);

        rig.Modal.EnterFailureText.Should().Be("Pairing failed: The engine is not running.");
        rig.Modal.Address.Should().Be(BranchAddress);
    }

    [Fact]
    public async Task Pair_FailureThenEdit_ClearsFailureText()
    {
        var rig = await PairRig.CreateAsync(PairTab.EnterCode);
        rig.Pairing.PairHandler = (_, _, _) => Task.FromResult<PairingOutcome>(new PairingOutcome.Failed(PairingFailure.WrongCode, "Wrong.", 4));
        rig.FillForm();
        await rig.Modal.PairCommand.ExecuteAsync(null);
        rig.Modal.EnterFailureText.Should().NotBeNull();

        rig.Modal.Code = "4829 1376";
        var afterCode = rig.Modal.EnterFailureText;
        await rig.Modal.PairCommand.ExecuteAsync(null);
        rig.Modal.Address = BranchAddress + ":47200";

        afterCode.Should().BeNull();
        rig.Modal.EnterFailureText.Should().BeNull();
    }

    [Fact]
    public async Task Pair_Success_ShowsSuccessAndNat()
    {
        var rig = await PairRig.CreateAsync(PairTab.EnterCode);
        rig.Pairing.PairHandler = (_, _, _) =>
            Task.FromResult<PairingOutcome>(new PairingOutcome.Succeeded(FakePairingService.PairedBranch05(viaNat: true)));
        rig.FillForm();

        await rig.Modal.PairCommand.ExecuteAsync(null);

        rig.Modal.EnterState.Should().Be(PairEnterState.Paired);
        rig.Modal.IsPaired.Should().BeTrue();
        rig.Modal.IsEnterFormVisible.Should().BeFalse();
        rig.Modal.PairedHeading.Should().Be("Paired with Branch-05 · v1.0.0");
        rig.Modal.NatText.Should().Be("This link goes through NAT.");
        rig.Modal.FooterHint.Should().Be("Branch-05 now appears on Devices.");
        rig.Modal.PairCommand.CanExecute(null).Should().BeFalse();
    }

    [Fact]
    public async Task RunQuickCheck_CompletesWithPeerAndFlag()
    {
        var rig = await PairRig.CreateAsync(PairTab.EnterCode);
        rig.FillForm();
        await rig.Modal.PairCommand.ExecuteAsync(null);

        rig.Modal.RunQuickCheckCommand.Execute(null);

        (await rig.Modal.Completion).Should().Be(new PairDeviceResult(FakePairingService.PairedBranch05().Peer.Id, true));
    }

    [Fact]
    public async Task Responder_NotListening_ShowsReason()
    {
        var rig = await PairRig.CreateAsync();

        await rig.Engine.SetResponderFromEngineThreadAsync(ResponderStatus.Failed(ResponderFailure.PortInUse, 47200, null));

        rig.Modal.IsListening.Should().BeFalse();
        rig.Modal.ListeningText.Should().Be("Not listening: port 47200 is in use");
    }

    [Fact]
    public async Task Logging_NeverContainsCodeOrAddress()
    {
        var rig = await PairRig.CreateAsync(PairTab.EnterCode);
        await rig.Modal.ShowCodeCommand.ExecuteAsync(null);
        rig.Pairing.PairHandler = (_, _, _) => Task.FromResult<PairingOutcome>(new PairingOutcome.Failed(PairingFailure.WrongCode,
            "The code did not match. Check the 8 digits with the other person and press Pair again (4 tries left).", 4));
        rig.FillForm();
        await rig.Modal.PairCommand.ExecuteAsync(null);
        rig.Pairing.PairHandler = (_, _, _) => Task.FromResult<PairingOutcome>(new PairingOutcome.Succeeded(FakePairingService.PairedBranch05()));
        await rig.Modal.PairCommand.ExecuteAsync(null);

        rig.Modal.IsPaired.Should().BeTrue();
        rig.Logs.Lines.Should().NotBeEmpty("the failure is logged by its enum");
        rig.Logs.Lines.Should().NotContain(line => line.Contains("48291375", StringComparison.Ordinal)
            || line.Contains("4829 1375", StringComparison.Ordinal)
            || line.Contains(BranchAddress, StringComparison.Ordinal)
            || line.Contains("hq.example.lan", StringComparison.Ordinal));
    }

    public static TheoryData<PairingFailure> EveryFailure() => [.. Enum.GetValues<PairingFailure>()];

    private sealed class PairRig
    {
        private PairRig(IUiDispatcher ui)
        {
            Time = TestTimes.NewFakeTime();
            Time.SetLocalTimeZone(TimeZoneInfo.Utc);
            Pairing = new FakePairingService(Time);
            Engine.SetResponder(ResponderStatus.Listening(new IPEndPoint(IPAddress.Parse("10.20.0.5"), 47200), TestTimes.Start));
            Modal = new PairDeviceViewModel(Pairing, Devices, Engine, Clipboard, ui, Time, new Logger<PairDeviceViewModel>(Logs));
        }

        public FakeTimeProvider Time { get; }

        public FakePairingService Pairing { get; }

        public FakeDeviceStore Devices { get; } = new();

        public FakeEngineHost Engine { get; } = new();

        public FakeClipboardService Clipboard { get; } = new();

        public CapturingLoggerProvider Logs { get; } = new();

        public PairDeviceViewModel Modal { get; }

        public static async Task<PairRig> CreateAsync(PairTab tab = PairTab.ShowCode, IUiDispatcher? ui = null)
        {
            var rig = new PairRig(ui ?? new ImmediateUiDispatcher());
            await rig.Devices.SaveLocalAsync(
                new LocalDevice(new DeviceId(Guid.NewGuid()), "HQ", "hq", "hq.example.lan", null, 47200, 47201), CancellationToken.None);
            await rig.Modal.InitializeAsync(tab, CancellationToken.None);
            return rig;
        }

        public void FillForm()
        {
            Modal.Address = BranchAddress;
            Modal.Code = "4829 1375";
        }

        /// <summary>PairAsync waits on the returned source; a cancelled token cancels it.</summary>
        public TaskCompletionSource<PairingOutcome> BlockPairing()
        {
            var gate = new TaskCompletionSource<PairingOutcome>(TaskCreationOptions.RunContinuationsAsynchronously);
            Pairing.PairHandler = (_, _, ct) =>
            {
                ct.Register(() => gate.TrySetCanceled(ct));
                return gate.Task;
            };
            return gate;
        }
    }
}
