using System.Net;
using NetworkTester.App.Features.CloseApp;
using NetworkTester.App.Navigation;
using NetworkTester.App.Tests.Support;
using NetworkTester.Engine.Hosting;
using NetworkTester.Engine.Peers;
using NetworkTester.Engine.Platform;
using NetworkTester.Tests.Shared;

namespace NetworkTester.App.Tests.Shell;

public sealed class ShellViewModelTests
{
    [Fact]
    public async Task RequestCloseAsync_NoPeers_StopsEngineWithoutModal()
    {
        await using var rig = await ShellHarness.CreateAsync();

        var close = await rig.Shell.RequestCloseAsync(CancellationToken.None);

        close.Should().BeTrue();
        rig.Dialogs.Current.Should().BeNull();
        rig.Engine.StopReasons.Should().Equal(EngineStopReason.AppClosing);
    }

    [Fact]
    public async Task RequestCloseAsync_OnlyRevokedPeers_StopsEngineWithoutModal()
    {
        await using var rig = await ShellHarness.CreateAsync();
        rig.Peers.Add("Branch-06", Reachability.Revoked, TestTimes.Start);

        var close = await rig.Shell.RequestCloseAsync(CancellationToken.None);

        close.Should().BeTrue();
        rig.Engine.StopReasons.Should().Equal(EngineStopReason.AppClosing);
    }

    [Fact]
    public async Task RequestCloseAsync_KeepOpen_DoesNotStopEngine()
    {
        await using var rig = await ShellHarness.CreateAsync();
        rig.Peers.Add("Branch-02");

        var close = rig.Shell.RequestCloseAsync(CancellationToken.None);
        var modal = rig.Dialogs.Current.Should().BeOfType<CloseAppViewModel>().Subject;
        modal.KeepOpenCommand.Execute(null);

        (await AsyncAssert.CompletesAsync(close)).Should().BeFalse();
        rig.Engine.StopReasons.Should().BeEmpty();
        rig.Dialogs.Current.Should().BeNull();
    }

    [Fact]
    public async Task RequestCloseAsync_CloseAnyway_StopsEngineWithAppClosing()
    {
        await using var rig = await ShellHarness.CreateAsync();
        rig.Peers.Add("Branch-02").Add("Branch-03").Add("Branch-06", Reachability.Revoked, TestTimes.Start);

        var close = rig.Shell.RequestCloseAsync(CancellationToken.None);
        var modal = rig.Dialogs.Current.Should().BeOfType<CloseAppViewModel>().Subject;
        modal.FirstLine.Should().StartWith("Branch-02 and Branch-03 can no longer test this device").And.Contain("to and from HQ pauses.");
        modal.CloseAnywayCommand.Execute(null);

        (await AsyncAssert.CompletesAsync(close)).Should().BeTrue();
        rig.Engine.StopReasons.Should().Equal(EngineStopReason.AppClosing);
    }

    [Fact]
    public async Task RequestCloseAsync_NoLocalDevice_NamesThisPcByHostname()
    {
        await using var rig = await ShellHarness.CreateAsync(localName: null);
        rig.Peers.Add("Branch-02");

        _ = rig.Shell.RequestCloseAsync(CancellationToken.None);

        rig.Dialogs.Current.Should().BeOfType<CloseAppViewModel>()
            .Which.FirstLine.Should().EndWith("to and from hq.example.lan pauses.");
    }

    [Fact]
    public async Task RequestCloseAsync_EngineHangs_ReturnsTrueWithinBudget()
    {
        await using var rig = await ShellHarness.CreateAsync();
        rig.Engine.HangOnStop = true;

        var close = rig.Shell.RequestCloseAsync(CancellationToken.None);
        close.IsCompleted.Should().BeFalse();
        rig.Time.Advance(TimeSpan.FromSeconds(2));

        (await AsyncAssert.CompletesAsync(close)).Should().BeTrue("a close never hangs on the engine");
    }

    [Fact]
    public async Task RequestCloseAsync_BlockedModalOpen_ReturnsFalse()
    {
        await using var rig = await ShellHarness.CreateAsync();
        var blocked = new TestModal { IsCloseBlocked = true };
        _ = rig.Dialogs.ShowAsync(blocked);

        var close = await rig.Shell.RequestCloseAsync(CancellationToken.None);

        close.Should().BeFalse();
        rig.Dialogs.Current.Should().BeSameAs(blocked);
        rig.Engine.StopReasons.Should().BeEmpty();
    }

    [Fact]
    public async Task RequestCloseAsync_OpenModalNotBlocked_CancelsItThenPrompts()
    {
        await using var rig = await ShellHarness.CreateAsync();
        rig.Peers.Add("Branch-02");
        var open = new TestModal();
        var result = rig.Dialogs.ShowAsync(open);

        _ = rig.Shell.RequestCloseAsync(CancellationToken.None);

        (await AsyncAssert.CompletesAsync(result)).Should().Be("cancelled");
        rig.Dialogs.Current.Should().BeOfType<CloseAppViewModel>();
    }

    [Fact]
    public async Task RequestCloseAsync_PromptAlreadyOpen_ReturnsFalse()
    {
        await using var rig = await ShellHarness.CreateAsync();
        rig.Peers.Add("Branch-02");
        _ = rig.Shell.RequestCloseAsync(CancellationToken.None);

        var second = await rig.Shell.RequestCloseAsync(CancellationToken.None);

        second.Should().BeFalse("a second Alt+F4 while asking changes nothing");
        rig.Dialogs.Current.Should().BeOfType<CloseAppViewModel>();
    }

    [Fact]
    public async Task InitializeAsync_ResponderListening_OpensDevices()
    {
        await using var rig = await ShellHarness.CreateAsync();
        var listening = ResponderStatus.Listening(new IPEndPoint(IPAddress.Parse("10.1.2.3"), 47200), TestTimes.Start);

        await rig.Shell.InitializeAsync(new(LocationCheckResult.Ok, listening, null), CancellationToken.None);

        rig.Navigation.Current.Should().Be(new NavTarget.Devices());
        rig.Shell.IsDevicesSelected.Should().BeTrue();
        rig.Shell.StartupProblemText.Should().BeNull();
        rig.Shell.AreTabsEnabled.Should().BeTrue();
        rig.StatusStrip.ThisDeviceText.Should().Be("This device: HQ");
    }

    [Fact]
    public async Task InitializeAsync_ResponderPortInUse_OpensSettingsWithReason()
    {
        await using var rig = await ShellHarness.CreateAsync();
        var failed = ResponderStatus.Failed(ResponderFailure.PortInUse, 47200, 47210);

        await rig.Shell.InitializeAsync(new(LocationCheckResult.Ok, failed, null), CancellationToken.None);

        rig.Navigation.Current.Should().Be(new NavTarget.Settings("this-device"));
        rig.Shell.IsSettingsSelected.Should().BeTrue();
        rig.Shell.StartupProblemText.Should().Be("Not listening: port 47200 is in use. Change the port in Settings › This device.");
    }

    [Fact]
    public async Task InitializeAsync_OptionsInvalid_OpensSettingsWithReason()
    {
        await using var rig = await ShellHarness.CreateAsync();

        await rig.Shell.InitializeAsync(new(LocationCheckResult.Ok, ResponderStatus.NotStarted, "Settings in the database are not valid: x"),
            CancellationToken.None);

        rig.Navigation.Current.Should().Be(new NavTarget.Settings("this-device"));
        rig.Shell.StartupProblemText.Should().Be("Settings in the database are not valid: x");
    }

    [Fact]
    public async Task InitializeAsync_LocationNotOk_ShowsReasonAndDisablesTabs()
    {
        await using var rig = await ShellHarness.CreateAsync();
        var refused = new LocationCheckResult(LocationCheckKind.ProgramFiles, "Network Tester cannot run from Program Files: …");

        await rig.Shell.InitializeAsync(new(refused, null, null), CancellationToken.None);

        rig.Shell.AreTabsEnabled.Should().BeFalse();
        rig.Shell.StartupProblemText.Should().Be("Network Tester cannot run from Program Files: …");
        rig.Navigation.Current.Should().BeNull("no screen that needs the database opens");
        rig.Shell.ShowDevicesCommand.CanExecute(null).Should().BeFalse();
        rig.StatusStrip.ThisDeviceText.Should().BeNull("the database was never opened");
    }

    [Fact]
    public async Task CurrentModal_FollowsDialogService()
    {
        await using var rig = await ShellHarness.CreateAsync();
        var changed = new List<string?>();
        rig.Shell.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        var modal = new TestModal();

        _ = rig.Dialogs.ShowAsync(modal);
        rig.Shell.IsModalOpen.Should().BeTrue();
        rig.Shell.CancelModalCommand.Execute(null);

        rig.Shell.IsModalOpen.Should().BeFalse();
        rig.Shell.CurrentModal.Should().BeNull();
        changed.Should().Contain(nameof(rig.Shell.IsModalOpen));
    }
}
