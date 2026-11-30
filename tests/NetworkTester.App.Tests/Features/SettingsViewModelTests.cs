using System.Net;
using NetworkTester.App.Features.Pairing;
using NetworkTester.App.Features.Settings;
using NetworkTester.App.Navigation;
using NetworkTester.App.Tests.Support;
using NetworkTester.Domain.Badges;
using NetworkTester.Domain.Clock;
using NetworkTester.Engine.Hosting;
using NetworkTester.Engine.Maintenance;
using NetworkTester.Engine.Pairing;
using NetworkTester.Engine.SelfTest;
using NetworkTester.Engine.Tests.Support.Fakes;
using NetworkTester.Tests.Shared;

namespace NetworkTester.App.Tests.Features;

public sealed class SettingsViewModelTests
{
    [Fact]
    public async Task SettingsViewModel_Load_FillsEveryCardFromFakes()
    {
        await using var rig = await SettingsRig.CreateAsync();
        rig.Shell.SystemInfo.Hostname = "HQ-PC01";
        rig.Shell.Engine.SetResponder(ResponderStatus.Listening(new IPEndPoint(IPAddress.Parse("10.1.2.3"), 47200), rig.Shell.Time.GetUtcNow()));
        rig.Shell.Clock.Set(new ClockStatus(ClockStatusKind.Synced, 0.8, null));
        rig.Shell.SelfTest.Last = SelfTest(rig.Shell.Time.GetUtcNow().AddMinutes(-70));
        rig.Shell.Firewall.Status = FakeFirewallInfo.Windows();
        var screen = rig.Screen;

        await screen.LoadAsync(new NavTarget.Settings(), CancellationToken.None);

        screen.ThisDevice.NameLabel.Should().Be("Device name (starts as this PC's name, HQ-PC01; rename if you like)");
        screen.ThisDevice.DeviceName.Should().Be("HQ");
        screen.ThisDevice.AdvertisedAddress.Should().Be("hq.example.lan");
        screen.ThisDevice.Interfaces.Select(i => i.Text).Should().Equal("All interfaces", "Ethernet · 10.1.2.3");
        screen.ThisDevice.ControlPortText.Should().Be("47200");
        screen.ThisDevice.StatusText.Should().Be("Responder listening on 10.1.2.3:47200 since 09:12");
        screen.ThisDevice.StatusLevel.Should().Be(Level.Green);
        screen.ThisDevice.Suggestions.Should().Equal("hq-pc01.example.lan", "10.1.2.3");
        screen.Pairing.WindowText.Should().Be("Pairing is off. It opens for 10 minutes only when someone shows a code, and closes after 5 wrong tries.");
        screen.Pairing.StatusText.Should().Be("Listening on ports 47200–47201");
        screen.Clock.StatusText.Should().Be("Synced ±0.8 ms");
        screen.Limits.MaxDurationText.Should().Be("1");
        screen.Limits.MaxDurationUnit.Text.Should().Be("hours");
        screen.Limits.MaxStreamsText.Should().Be("4");
        screen.Limits.HeavyTestsPerHourText.Should().Be("6");
        screen.Limits.MaxThroughputPlaceholder.Should().Be("Up to the link speed (100 Mbit/s if not set)");
        screen.Limits.Caption.Should().Be("This device enforces these limits itself. Each device's link speed and Allow throughput tests are in its Edit.");
        screen.Firewall.ManagedByText.Should().Be("Windows Defender Firewall");
        screen.Firewall.ReachableText.Should().Be("Yes · Branch-02 reached ports 47200–47201 at 09:31");
        screen.Firewall.PublicHint.Should().BeNull();
        screen.SelfTestStorage.FloorText.Should().Be("RTT ±0.05 ms · scheduling p99 0.08 ms");
        screen.SelfTestStorage.CanSendText.Should().Be("2.3 Gbit/s (upper bound)");
        screen.SelfTestStorage.LastSelfTestText.Should().Be("Today 08:02 · all green");
        screen.SelfTestStorage.DataText.Should().Be("data\\networktester.db, next to the app");
        screen.SelfTestStorage.DiskText.Should().Be("0 MB of 5 GB budget");
        screen.IsDirty.Should().BeFalse();
        screen.SaveHint.Should().BeNull();
        screen.SaveCommand.CanExecute(null).Should().BeTrue();
    }

    [Fact]
    public async Task SettingsViewModel_FieldInvalid_SaveDisabledWithHint()
    {
        await using var rig = await LoadedAsync();
        var screen = rig.Screen;

        screen.ThisDevice.ControlPortText = "80";

        screen.ThisDevice.ControlPortError.Should().Be("Enter a port from 1024 to 65535.");
        screen.ThisDevice.IsControlPortInvalid.Should().BeTrue();
        screen.SaveHint.Should().Be("Fix the fields marked in red to save.");
        screen.SaveCommand.CanExecute(null).Should().BeFalse();
        screen.IsDirty.Should().BeTrue();
        screen.SaveAutomationName.Should().Be("Save, unsaved changes");

        screen.ThisDevice.ControlPortText = "47200";

        screen.SaveHint.Should().BeNull();
        screen.SaveCommand.CanExecute(null).Should().BeTrue();
        screen.IsDirty.Should().BeFalse();
    }

    [Fact]
    public async Task SettingsViewModel_EveryEngineMessage_ShownUnderItsField()
    {
        await using var rig = await LoadedAsync();
        rig.LocalSettings.Rules = _ =>
        [
            new(nameof(LocalDeviceEdit.DeviceName), "N"), new(nameof(LocalDeviceEdit.AdvertisedAddress), "A"),
            new(nameof(LocalDeviceEdit.InterfaceAddress), "I"), new(nameof(LocalDeviceEdit.DataPortText), "D"),
            new(nameof(LocalDeviceEdit.MaxThroughputText), "T"), new(nameof(LocalDeviceEdit.MaxDurationValueText), "M"),
            new(nameof(LocalDeviceEdit.MaxStreamsText), "S"), new(nameof(LocalDeviceEdit.HeavyTestsPerHourText), "H"),
            new(nameof(LocalDeviceEdit.TimeServerOverrideText), "C"),
        ];
        var screen = rig.Screen;

        screen.Limits.MaxStreamsText = "99";

        (screen.ThisDevice.NameError, screen.ThisDevice.AddressError, screen.ThisDevice.InterfaceError, screen.ThisDevice.DataPortError)
            .Should().Be(("N", "A", "I", "D"));
        (screen.Limits.MaxThroughputError, screen.Limits.MaxDurationError, screen.Limits.MaxStreamsError, screen.Limits.HeavyTestsPerHourError)
            .Should().Be(("T", "M", "S", "H"));
        screen.Clock.TimeServerError.Should().Be("C");
    }

    [Fact]
    public async Task SettingsViewModel_UseSuggestedPort_FillsFieldAndClearsError()
    {
        await using var rig = await LoadedAsync();
        rig.LocalSettings.OnSave = _ => new SaveOutcome(false,
            [new(nameof(LocalDeviceEdit.ControlPortText), "Port 47300 is in use by another program. 47302 is free.")], 47302, null, [], ResponderStatus.NotStarted);
        var screen = rig.Screen;
        screen.ThisDevice.ControlPortText = "47300";

        await screen.SaveCommand.ExecuteAsync(null);

        screen.ThisDevice.ControlPortError.Should().Be("Port 47300 is in use by another program. 47302 is free.");
        screen.ThisDevice.UseControlPortText.Should().Be("Use 47302");
        screen.SaveCommand.CanExecute(null).Should().BeTrue("a port that was busy may be free on the next try");

        screen.ThisDevice.UseSuggestedControlPortCommand.Execute(null);

        screen.ThisDevice.ControlPortText.Should().Be("47302");
        screen.ThisDevice.ControlPortError.Should().BeNull();
        screen.ThisDevice.UseControlPortText.Should().BeNull();
    }

    [Fact]
    public async Task SettingsViewModel_Save_SendsTheEditAndKeepsTheSavedValues()
    {
        await using var rig = await LoadedAsync();
        var screen = rig.Screen;
        screen.Limits.HeavyTestsPerHourText = "4";
        screen.Clock.TimeServerText = "time.example.lan";

        await screen.SaveCommand.ExecuteAsync(null);

        var (edit, savedBy) = rig.LocalSettings.Saves.Should().ContainSingle().Subject;
        savedBy.Should().Be("a.lee");
        edit.HeavyTestsPerHourText.Should().Be("4");
        edit.TimeServerOverrideText.Should().Be("time.example.lan");
        screen.IsDirty.Should().BeFalse();

        await screen.LoadAsync(new NavTarget.Settings(), CancellationToken.None);
        screen.Limits.HeavyTestsPerHourText.Should().Be("4");
    }

    [Fact]
    public async Task SettingsViewModel_LeaveAndReturn_KeepsUnsavedEdits()
    {
        await using var rig = await LoadedAsync();
        var screen = rig.Screen;
        screen.ThisDevice.DeviceName = "HQ-Main";

        screen.Unload();
        await screen.LoadAsync(new NavTarget.Settings(), CancellationToken.None);

        screen.ThisDevice.DeviceName.Should().Be("HQ-Main", "G12: edits live in the view model until Save");
        screen.IsDirty.Should().BeTrue();
    }

    [Fact]
    public async Task SettingsViewModel_ResponderFailedAtStart_FieldMessageWithSuggestion()
    {
        await using var rig = await SettingsRig.CreateAsync();
        rig.Shell.Engine.SetResponder(ResponderStatus.Failed(ResponderFailure.PortInUse, 47200, 47202));
        rig.LocalSettings.ResponderProblems.Add(new(nameof(LocalDeviceEdit.ControlPortText), "Port 47200 is in use by another program. 47202 is free."));

        await rig.Screen.LoadAsync(new NavTarget.Settings("this-device"), CancellationToken.None);

        rig.Screen.ThisDevice.StatusText.Should().Be("Responder not listening: port 47200 is in use by another program.");
        rig.Screen.ThisDevice.StatusLevel.Should().Be(Level.Red);
        rig.Screen.ThisDevice.ControlPortError.Should().Be("Port 47200 is in use by another program. 47202 is free.");
        rig.Screen.ThisDevice.UseControlPortText.Should().Be("Use 47202");
        rig.Screen.Pairing.StatusText.Should().Be("Not listening: fix the ports in This device");
    }

    [Fact]
    public async Task SettingsViewModel_ResponderStatusChanged_UpdatesStatusLineViaDispatcher()
    {
        await using var rig = await LoadedAsync();

        await rig.Shell.Engine.SetResponderFromEngineThreadAsync(ResponderStatus.Failed(ResponderFailure.ExcludedRange, 47201, 50000));

        rig.Screen.ThisDevice.StatusText.Should().Be("Responder not listening: port 47201 is reserved by Windows (excluded range).");
        rig.Shell.Ui.Posted.Should().BeGreaterThan(0, "the engine event reached the view model through IUiDispatcher");
    }

    [Fact]
    public async Task PairingSectionViewModel_ShowACode_OpensPairModalOnShowTab()
    {
        await using var rig = await LoadedAsync();

        var open = rig.Screen.Pairing.ShowCodeCommand.ExecuteAsync(null);

        var modal = rig.Shell.Dialogs.Current.Should().BeOfType<PairDeviceViewModel>().Subject;
        modal.IsShowTab.Should().BeTrue();
        modal.Cancel();
        await AsyncAssert.CompletesAsync(open);
    }

    [Fact]
    public async Task PairingSectionViewModel_EnterACode_OpensOnEnterTab()
    {
        await using var rig = await LoadedAsync();

        var open = rig.Screen.Pairing.EnterCodeCommand.ExecuteAsync(null);

        var modal = rig.Shell.Dialogs.Current.Should().BeOfType<PairDeviceViewModel>().Subject;
        modal.IsEnterTab.Should().BeTrue();
        modal.Cancel();
        await AsyncAssert.CompletesAsync(open);
    }

    [Fact]
    public async Task PairingSectionViewModel_WindowOpen_CountdownText()
    {
        await using var rig = await LoadedAsync();
        var code = rig.Pairing.CodeFor(FakePairingService.FirstDigits) with { ExpiresUtc = rig.Shell.Time.GetUtcNow().AddSeconds(582) };

        rig.Pairing.SetWindow(new PairingWindowState.Waiting(code));

        rig.Screen.Pairing.WindowText.Should().Be("Pairing is on: the code expires in 9:42.");
        rig.Shell.Time.Advance(TimeSpan.FromSeconds(2));
        rig.Screen.Pairing.WindowText.Should().Be("Pairing is on: the code expires in 9:40.", "the 1 s ticker counts down while the tab is shown");
    }

    [Fact]
    public async Task ClockSectionViewModel_CheckNow_CallsServiceAndRefreshes()
    {
        await using var rig = await LoadedAsync();
        rig.Shell.Clock.Set(new ClockStatus(ClockStatusKind.Unverified, null, "no check yet"));
        rig.Screen.Clock.StatusText.Should().Be("Unverified");
        rig.Shell.Clock.Set(new ClockStatus(ClockStatusKind.Synced, 0.8, null));

        await rig.Screen.Clock.CheckNowCommand.ExecuteAsync(null);

        rig.Screen.Clock.StatusText.Should().Be("Synced ±0.8 ms");
        rig.Screen.Clock.StatusKind.Should().Be(ClockStatusKind.Synced);
        rig.Screen.Clock.IsChecking.Should().BeFalse();
    }

    [Fact]
    public async Task FirewallSectionViewModel_PublicProfile_ShowsPublicHint()
    {
        await using var rig = await SettingsRig.CreateAsync();
        rig.Shell.Firewall.Status = FakeFirewallInfo.Windows(publicProfile: true);

        await rig.Screen.LoadAsync(new NavTarget.Settings(), CancellationToken.None);

        rig.Screen.Firewall.PublicHint.Should().Be("The network is Public: other devices may not reach this one.");
    }

    [Fact]
    public async Task FirewallSectionViewModel_CheckReachability_ShowsResultAndDisablesWithoutPeer()
    {
        await using var rig = await LoadedAsync();
        rig.Reachability.CheckResult = rig.Reachability.Current with { CheckText = "Branch-02 reached ports 47200–47201 just now." };

        await rig.Screen.Firewall.CheckReachabilityCommand.ExecuteAsync(null);

        rig.Screen.Firewall.CheckText.Should().Be("Branch-02 reached ports 47200–47201 just now.");
        rig.Screen.Firewall.CheckLevel.Should().Be(Level.Green);

        rig.Reachability.Current = rig.Reachability.Current with
        {
            CanCheck = false,
            CannotCheckReason = "No paired device that can reach this one is online. Check reachability needs one.",
        };
        rig.Reachability.Raise();

        rig.Screen.Firewall.CheckReachabilityCommand.CanExecute(null).Should().BeFalse();
        rig.Screen.Firewall.CannotCheckReason.Should().Be("No paired device that can reach this one is online. Check reachability needs one.");
    }

    [Fact]
    public async Task FirewallSectionViewModel_PortsSheet_OpensModalAndCopies()
    {
        await using var rig = await LoadedAsync();

        var open = rig.Screen.Firewall.OpenPortsSheetCommand.ExecuteAsync(null);

        var sheet = rig.Shell.Dialogs.Current.Should().BeOfType<PortsSheetViewModel>().Subject;
        sheet.Heading.Should().Be("Network Tester on HQ (hq.example.lan)");
        sheet.Lines.Should().HaveCount(6);
        await sheet.CopyCommand.ExecuteAsync(null);
        rig.Clipboard.Texts.Should().Equal(rig.LocalSettings.Sheet.Text);
        sheet.CopyText.Should().Be("Copied.");
        sheet.CloseSheetCommand.Execute(null);
        await AsyncAssert.CompletesAsync(open);
    }

    [Fact]
    public async Task RemoveFromPcPanelViewModel_Keep_ClosesPanelWithoutCallingService()
    {
        await using var rig = await LoadedAsync();
        var panel = rig.Screen.SelfTestStorage.Remove;

        panel.StartCommand.Execute(null);
        panel.IsOpen.Should().BeTrue();
        panel.IsConfirming.Should().BeTrue();
        panel.Title.Should().Be("Remove Network Tester from this PC?");
        panel.ConfirmationText.Should().StartWith("This deletes every Windows Firewall rule whose program is this NetworkTester.exe");
        panel.KeepCommand.Execute(null);

        panel.IsOpen.Should().BeFalse();
        rig.Remove.Requests.Should().BeEmpty();
    }

    [Fact]
    public async Task RemoveFromPcPanelViewModel_Remove_ShowsResultLines()
    {
        await using var rig = await LoadedAsync();
        var panel = rig.Screen.SelfTestStorage.Remove;
        rig.Remove.Gate = new TaskCompletionSource();
        panel.StartCommand.Execute(null);

        var removing = panel.RemoveCommand.ExecuteAsync(null);

        panel.ProgressText.Should().Be("Waiting for administrator approval…");
        panel.KeepCommand.CanExecute(null).Should().BeFalse();
        rig.Screen.SaveCommand.CanExecute(null).Should().BeTrue("Save and the rest of the page stay usable");
        rig.Remove.Gate.SetResult();
        await AsyncAssert.CompletesAsync(removing);
        panel.ProgressText.Should().BeNull();
        panel.ResultLines.Should().Equal(rig.Remove.Result.Lines);
        panel.ResultLevel.Should().Be(Level.Green);
        panel.ShowsClose.Should().BeTrue();
        rig.Remove.Requests.Should().Equal("a.lee");
    }

    [Fact]
    public async Task RemoveFromPcPanelViewModel_Cancelled_NoClose()
    {
        await using var rig = await LoadedAsync();
        rig.Remove.Result = new RemoveFromPcResult(false, true, Level.Amber, ["Administrator approval was not given, so nothing was removed."], false);
        var panel = rig.Screen.SelfTestStorage.Remove;
        panel.StartCommand.Execute(null);

        await panel.RemoveCommand.ExecuteAsync(null);

        panel.ResultLines.Should().Equal("Administrator approval was not given, so nothing was removed.");
        panel.ShowsClose.Should().BeFalse();
        panel.CloseAppCommand.CanExecute(null).Should().BeFalse();
    }

    [Fact]
    public async Task RemoveFromPcPanelViewModel_Close_StopsEngineWithoutClosePrompt()
    {
        await using var rig = await LoadedAsync();
        var panel = rig.Screen.SelfTestStorage.Remove;
        panel.StartCommand.Execute(null);
        await panel.RemoveCommand.ExecuteAsync(null);

        await panel.CloseAppCommand.ExecuteAsync(null);

        rig.Exit.Exits.Should().Be(1);
        rig.Shell.Dialogs.Current.Should().BeNull("no Close Network Tester? prompt");
    }

    [Fact]
    public async Task ShellViewModel_ExitWithoutPrompt_StopsEngineAndRaisesExit()
    {
        await using var shell = await ShellHarness.CreateAsync();
        var exited = 0;
        shell.Shell.ExitRequested += (_, _) => exited++;

        await shell.Shell.ExitWithoutPromptAsync(CancellationToken.None);

        shell.Engine.StopReasons.Should().Equal(EngineStopReason.AppClosing);
        exited.Should().Be(1);
    }

    [Fact]
    public async Task SelfTestStorageSectionViewModel_Running_ShowsProgressAndStop()
    {
        await using var rig = await LoadedAsync();
        rig.Shell.SelfTest.Gate = new TaskCompletionSource<SelfTestResult?>();
        var section = rig.Screen.SelfTestStorage;
        section.LastSelfTestText.Should().Be("Not run yet");

        var run = section.RunOrStopCommand.ExecuteAsync(null);
        rig.Shell.Time.Advance(TimeSpan.FromSeconds(7));

        section.LastSelfTestText.Should().Be("Running · 0:07 of about 0:16");
        section.RunButtonText.Should().Be("Stop self-test");
        section.RunOrStopCommand.CanExecute(null).Should().BeTrue();
        rig.Shell.SelfTest.Started.Should().Equal("a.lee");

        rig.Shell.SelfTest.Gate.SetResult(null);
        await AsyncAssert.CompletesAsync(run);
        section.RunButtonText.Should().Be("Run self-test");
    }

    [Fact]
    public async Task SelfTestStorageSectionViewModel_StartedElsewhere_ButtonOffWithReason()
    {
        await using var rig = await LoadedAsync();
        rig.Shell.SelfTest.Gate = new TaskCompletionSource<SelfTestResult?>();
        _ = rig.Shell.SelfTest.RunAsync("a.lee", CancellationToken.None);

        rig.Shell.SelfTest.RaiseChanged();

        rig.Screen.SelfTestStorage.RunOrStopCommand.CanExecute(null).Should().BeFalse();
        rig.Screen.SelfTestStorage.RunDisabledReason.Should().Be("A self-test is running; it ends within about 16 s.");
        rig.Shell.SelfTest.Gate.SetResult(null);
    }

    private static async Task<SettingsRig> LoadedAsync()
    {
        var rig = await SettingsRig.CreateAsync();
        rig.Shell.Engine.SetResponder(ResponderStatus.Listening(new IPEndPoint(IPAddress.Parse("10.1.2.3"), 47200), rig.Shell.Time.GetUtcNow()));
        await rig.Screen.LoadAsync(new NavTarget.Settings(), CancellationToken.None);
        return rig;
    }

    private static SelfTestResult SelfTest(DateTimeOffset at) => new(
        at, "1.0.0", "10.0.26300.0", "127.0.0.1", 0.12, 0.05, 0.08, 0.08, 2_300, 1_000, 0, "Balanced", "normal", [], Level.Green, [], 0);
}
