using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NetworkTester.App.Features.Devices;
using NetworkTester.App.Features.Pairing;
using NetworkTester.App.Navigation;
using NetworkTester.App.Shell;
using NetworkTester.App.Tests.Support;
using NetworkTester.Domain.Devices;
using NetworkTester.Domain.Profiles;
using NetworkTester.Engine.Hosting;
using NetworkTester.Engine.Peers;
using NetworkTester.Tests.Shared;

namespace NetworkTester.App.Tests.Features;

public sealed class DevicesViewModelTests
{
    [Fact]
    public async Task Load_NoPeers_ShowsEmptyStateAndThisDeviceLine()
    {
        await using var rig = await DevicesRig.CreateAsync();

        await rig.Screen.LoadAsync(new NavTarget.Devices(), CancellationToken.None);

        rig.Screen.HasPeers.Should().BeFalse();
        rig.Screen.IsListening.Should().BeTrue();
        rig.Screen.ThisDeviceName.Should().Be("BRANCH-05-PC");
        rig.Screen.ThisDeviceRest.Should().Be(" · listening on 10.50.0.9:47200");
        rig.Screen.EmptyTitle.Should().Be("No devices paired yet");
        rig.Screen.EmptyBody.Should().Be(
            "Pairing takes two people, one at each device, usually on a phone call. One person shows a code, the other enters it.");
        rig.Screen.EmptyCaption.Should().Be("Tests are chosen later, when you press Run test on a paired device.");
    }

    [Fact]
    public async Task Load_WithFirewallInfo_AppendsFirewallSegment()
    {
        await using var rig = await DevicesRig.CreateAsync();
        rig.Shell.Firewall.Status = NetworkTester.Engine.Tests.Support.Fakes.FakeFirewallInfo.Windows();

        await rig.Screen.LoadAsync(new NavTarget.Devices(), CancellationToken.None);

        rig.Screen.ThisDeviceRest.Should().Be(" · listening on 10.50.0.9:47200 · firewall: Windows Defender Firewall");
    }

    [Fact]
    public async Task Load_FirewallUnreadable_LeavesTheSegmentOut()
    {
        await using var rig = await DevicesRig.CreateAsync();
        rig.Shell.Firewall.FailWith = new InvalidOperationException("WMI is not available.");

        await rig.Screen.LoadAsync(new NavTarget.Devices(), CancellationToken.None);

        rig.Screen.ThisDeviceRest.Should().Be(" · listening on 10.50.0.9:47200");
        rig.Screen.ErrorText.Should().BeNull("the line just has no firewall segment");
    }

    [Fact]
    public async Task Load_ResponderNotListening_ShowsReason()
    {
        await using var rig = await DevicesRig.CreateAsync();
        rig.Shell.Engine.SetResponder(ResponderStatus.Failed(ResponderFailure.PortInUse, 47200, 47210));

        await rig.Screen.LoadAsync(new NavTarget.Devices(), CancellationToken.None);

        rig.Screen.IsListening.Should().BeFalse();
        rig.Screen.ThisDeviceRest.Should().Be(" · not listening: port 47200 is in use");
    }

    [Fact]
    public async Task ResponderChanged_OnEngineThread_AppliesThroughDispatcher()
    {
        await using var rig = await DevicesRig.CreateAsync();
        var posted = rig.Shell.Ui.Posted;

        await rig.Shell.Engine.SetResponderFromEngineThreadAsync(ResponderStatus.Failed(ResponderFailure.PortInUse, 47200, null));

        rig.Shell.Ui.Posted.Should().BeGreaterThan(posted);
        rig.Screen.IsListening.Should().BeFalse();
    }

    [Fact]
    public async Task PeersChanged_FirstPeerAdded_LeavesEmptyState()
    {
        await using var rig = await DevicesRig.CreateAsync();
        var posted = rig.Shell.Ui.Posted;

        rig.Shell.Peers.Add("Branch-05");

        rig.Shell.Ui.Posted.Should().BeGreaterThan(posted, "Changed is an engine event (G1)");
        rig.Screen.HasPeers.Should().BeTrue();
        rig.Screen.Rows.Should().ContainSingle().Which.Name.Should().Be("Branch-05");
    }

    [Fact]
    public async Task PairDevice_OpensOnShowTab()
    {
        await using var rig = await DevicesRig.CreateAsync();

        var open = rig.Screen.PairDeviceCommand.ExecuteAsync(null);

        var modal = rig.Shell.Dialogs.Current.Should().BeOfType<PairDeviceViewModel>().Subject;
        modal.SelectedTab.Should().Be(PairTab.ShowCode);
        rig.Pairing.OpenCalls.Should().Be(0, "the window opens only when Show a code is pressed");
        modal.Cancel();
        await open;
        rig.Shell.Dialogs.Current.Should().BeNull();
    }

    [Fact]
    public async Task ShowCode_OpensOnShowTab()
    {
        await using var rig = await DevicesRig.CreateAsync();

        var open = rig.Screen.ShowCodeCommand.ExecuteAsync(null);

        rig.Shell.Dialogs.Current.Should().BeOfType<PairDeviceViewModel>().Which.SelectedTab.Should().Be(PairTab.ShowCode);
        rig.Shell.Dialogs.Current!.Cancel();
        await open;
    }

    [Fact]
    public async Task EnterCode_OpensPairModalOnEnterTab()
    {
        await using var rig = await DevicesRig.CreateAsync();

        var open = rig.Screen.EnterCodeCommand.ExecuteAsync(null);

        rig.Shell.Dialogs.Current.Should().BeOfType<PairDeviceViewModel>().Which.SelectedTab.Should().Be(PairTab.EnterCode);
        rig.Shell.Dialogs.Current!.Cancel();
        await open;
        rig.Screen.ErrorText.Should().BeNull();
    }

    [Fact]
    public async Task PairDevice_RunQuickCheck_OpensRunTestOnQuickCheck()
    {
        var runTest = new TestModal();
        await using var rig = await DevicesRig.CreateAsync(
            services => services.AddKeyedSingleton<ViewModelBase>(typeof(NavTarget.RunTest), (_, _) => runTest));
        var open = rig.Screen.EnterCodeCommand.ExecuteAsync(null);
        var modal = (PairDeviceViewModel)rig.Shell.Dialogs.Current!;
        modal.Address = "branch05.example.lan";
        modal.Code = "4829 1375";
        await modal.PairCommand.ExecuteAsync(null);

        modal.RunQuickCheckCommand.Execute(null);
        await AsyncAssert.CompletesAsync(WaitForModalAsync(rig, runTest));

        var target = runTest.LastTarget.Should().BeOfType<NavTarget.RunTest>().Subject;
        target.Profile.Should().Be(ProfileKind.QuickCheck, "§ 8 Q4: the modal on Quick check, not a direct start");
        target.Again.Should().BeNull();
        runTest.Cancel();
        await open;
        rig.Screen.ErrorText.Should().BeNull();
    }

    [Fact]
    public async Task RunSelfTest_StartsServiceAndNavigatesToSettings()
    {
        await using var rig = await DevicesRig.CreateAsync();
        rig.Shell.SelfTest.Gate = new TaskCompletionSource<NetworkTester.Engine.SelfTest.SelfTestResult?>();

        await rig.Screen.RunSelfTestCommand.ExecuteAsync(null);

        rig.Shell.SelfTest.Started.Should().Equal("a.lee");
        rig.Shell.Navigation.Current.Should().Be(new NavTarget.Settings("self-test"));
        rig.Screen.ErrorText.Should().BeNull();
        rig.Shell.SelfTest.Gate.SetResult(null);
    }

    [Fact]
    public async Task RunSelfTest_Refused_ShowsReasonAndStays()
    {
        await using var rig = await DevicesRig.CreateAsync();
        rig.Shell.SelfTest.Refusal = "A run is active; the self-test runs when it ends.";

        await rig.Screen.RunSelfTestCommand.ExecuteAsync(null);

        rig.Screen.ErrorText.Should().Be("Could not run the self-test: A run is active; the self-test runs when it ends.");
        rig.Shell.Navigation.Current.Should().NotBe(new NavTarget.Settings("self-test"));
    }

    [Fact]
    public async Task ChangeInSettings_NavigatesToThisDeviceSection()
    {
        await using var rig = await DevicesRig.CreateAsync();

        await rig.Screen.ChangeInSettingsCommand.ExecuteAsync(null);

        rig.Shell.Navigation.Current.Should().Be(new NavTarget.Settings("this-device"));
    }

    [Fact]
    public async Task PeersChanged_OnEngineThread_UpdatesRowsInPlace()
    {
        await using var rig = await DevicesRig.CreateAsync(localName: "HQ");
        rig.Shell.Peers.Add("Branch-02").Add("Branch-03");
        await rig.Screen.LoadAsync(new NavTarget.Devices(), CancellationToken.None);
        var before = rig.Screen.Rows.ToList();
        var branch03 = rig.Shell.Peers.Find("Branch-03");
        rig.Shell.Peers.Set(branch03 with { Status = branch03.Status with { Reachability = Reachability.NotRunning } });
        var posted = rig.Shell.Ui.Posted;

        await rig.Shell.Peers.RaiseChangedOnPoolThreadAsync();

        rig.Shell.Ui.Posted.Should().BeGreaterThan(posted, "Changed is an engine event (G12)");
        rig.Screen.Rows.Should().Equal(before, (a, b) => ReferenceEquals(a, b), "rows are updated in place, never rebuilt (G1)");
        rig.Screen.Rows[1].ReachableText.Should().Be("Not running");
    }

    [Fact]
    public async Task PeersChanged_NewOrder_MovesRowsKeepingInstances()
    {
        await using var rig = await DevicesRig.CreateAsync(localName: "HQ");
        rig.Shell.Peers.Add("Branch-02").Add("Branch-03").Add("DR-Site");
        var byName = rig.Screen.Rows.ToDictionary(r => r.Name);

        rig.Shell.Peers.Reorder("Branch-03", "DR-Site", "Branch-02");
        await rig.Shell.Peers.RaiseChangedOnPoolThreadAsync();

        rig.Screen.Rows.Select(r => r.Name).Should().Equal("Branch-03", "DR-Site", "Branch-02");
        rig.Screen.Rows.Should().OnlyContain(row => ReferenceEquals(byName[row.Name], row));
    }

    [Fact]
    public async Task PeersChanged_PeerRemoved_RemovesRow()
    {
        await using var rig = await DevicesRig.CreateAsync(localName: "HQ");
        rig.Shell.Peers.Add("Branch-02").Add("Branch-03");

        rig.Shell.Peers.Remove(rig.Shell.Peers.Find("Branch-02").Peer.Id);

        rig.Screen.Rows.Select(r => r.Name).Should().Equal("Branch-03");
    }

    [Fact]
    public async Task PeersChanged_PeerAdded_InsertsRow()
    {
        await using var rig = await DevicesRig.CreateAsync(localName: "HQ");
        rig.Shell.Peers.Add("Branch-02");
        var first = rig.Screen.Rows[0];

        rig.Shell.Peers.Add("Branch-03");

        rig.Screen.Rows.Select(r => r.Name).Should().Equal("Branch-02", "Branch-03");
        rig.Screen.Rows[0].Should().BeSameAs(first);
    }

    [Fact]
    public async Task Tick_AdvanceOneSecond_UpdatesAges()
    {
        await using var rig = await DevicesRig.CreateAsync(localName: "HQ");
        AddUp(rig, "Branch-02", heardSecondsAgo: 4);
        await rig.Screen.LoadAsync(new NavTarget.Devices(), CancellationToken.None);
        rig.Screen.Rows[0].ReachableText.Should().Be("Up · 4 s ago");

        rig.Shell.Time.Advance(TimeSpan.FromSeconds(1));

        rig.Screen.Rows[0].ReachableText.Should().Be("Up · 5 s ago");
    }

    [Fact]
    public async Task Unload_StopsTheAgeTicker_LoadRestartsIt()
    {
        await using var rig = await DevicesRig.CreateAsync(localName: "HQ");
        AddUp(rig, "Branch-02", heardSecondsAgo: 4);
        await rig.Screen.LoadAsync(new NavTarget.Devices(), CancellationToken.None);

        rig.Screen.Unload();
        rig.Shell.Time.Advance(TimeSpan.FromSeconds(3));
        rig.Screen.Rows[0].ReachableText.Should().Be("Up · 4 s ago");

        await rig.Screen.LoadAsync(new NavTarget.Devices(), CancellationToken.None);
        rig.Screen.Rows[0].ReachableText.Should().Be("Up · 7 s ago");
        rig.Shell.Time.Advance(TimeSpan.FromSeconds(1));
        rig.Screen.Rows[0].ReachableText.Should().Be("Up · 8 s ago");
    }

    [Fact]
    public async Task Caption_CountsNonRevoked_Singular()
    {
        await using var rig = await DevicesRig.CreateAsync(localName: "HQ");
        rig.Shell.Peers.Add("Branch-02").Add("Branch-06", Reachability.Revoked, TestTimes.Start);

        await rig.Screen.LoadAsync(new NavTarget.Devices(), CancellationToken.None);

        rig.Screen.CaptionText.Should().Be("1 device · measured from HQ · live values cover the last 5 minutes");
        rig.Shell.Peers.Add("Branch-03").Add("Branch-04").Add("DR-Site");
        rig.Screen.CaptionText.Should().Be("4 devices · measured from HQ · live values cover the last 5 minutes");
    }

    [Fact]
    public async Task Heading_UsesLocalName()
    {
        await using var rig = await DevicesRig.CreateAsync(localName: "HQ");

        await rig.Screen.LoadAsync(new NavTarget.Devices(), CancellationToken.None);

        rig.Screen.HeadingText.Should().Be("Devices paired with HQ");
        rig.Screen.FootnoteText.Should().Be("Click a name for its history. ↑ = HQ to the device, ↓ = the device to HQ. "
            + "A hollow grey dot means the other device's app is closed, which never raises a link alert.");
    }

    [Fact]
    public async Task RowCommands_Navigate()
    {
        var edit = new TestModal();
        var runTest = new TestModal();
        await using var rig = await DevicesRig.CreateAsync(services =>
        {
            services.AddKeyedSingleton<ViewModelBase>(typeof(NavTarget.EditDevice), (_, _) => edit);
            services.AddKeyedSingleton<ViewModelBase>(typeof(NavTarget.RunTest), (_, _) => runTest);
        }, "HQ");
        rig.Shell.Peers.Add("Branch-02");
        var row = rig.Screen.Rows[0];

        await row.OpenLinkDetailCommand.ExecuteAsync(null);
        rig.Shell.Navigation.Current.Should().Be(new NavTarget.LinkDetail(row.PeerId));

        var openRunTest = row.RunTestCommand.ExecuteAsync(null);
        runTest.LastTarget.Should().Be(new NavTarget.RunTest(row.PeerId));
        runTest.Cancel();
        await openRunTest;

        var openEdit = row.EditCommand.ExecuteAsync(null);
        rig.Shell.Dialogs.Current.Should().BeSameAs(edit);
        edit.LastTarget.Should().Be(new NavTarget.EditDevice(row.PeerId));
        edit.Cancel();
        await openEdit;
        rig.Screen.ErrorText.Should().BeNull();
    }

    [Fact]
    public async Task RowCommands_RunTestNotRegisteredYet_NothingOpensNoError()
    {
        await using var rig = await DevicesRig.CreateAsync(localName: "HQ");
        rig.Shell.Peers.Add("Branch-02");

        await rig.Screen.Rows[0].RunTestCommand.ExecuteAsync(null);

        rig.Shell.Dialogs.Current.Should().BeNull("PRP 18 registers the Run test modal");
        rig.Screen.ErrorText.Should().BeNull();
    }

    private static async Task WaitForModalAsync(DevicesRig rig, TestModal modal)
    {
        while (!ReferenceEquals(rig.Shell.Dialogs.Current, modal))
        {
            await Task.Yield();
        }
    }

    private static void AddUp(DevicesRig rig, string name, int heardSecondsAgo)
    {
        var peer = FakePeerDirectory.NewPeer(name);
        var status = FakePeerDirectory.NewStatus() with { LastHeardUtc = rig.Shell.Time.GetUtcNow().AddSeconds(-heardSecondsAgo) };
        rig.Shell.Peers.Add(new PeerView(peer, LinkSettings.DefaultFor(peer.Id), status));
    }

    private sealed class DevicesRig : IAsyncDisposable
    {
        private DevicesRig(ShellHarness shell)
        {
            Shell = shell;
            Pairing = new FakePairingService(shell.Time);
            Shell.Engine.SetResponder(ResponderStatus.Listening(new IPEndPoint(IPAddress.Parse("10.50.0.9"), 47200), TestTimes.Start));
            Screen = new DevicesViewModel(shell.Peers, shell.Devices, shell.Engine, shell.Dialogs, shell.Navigation, NewModal, shell.Ui,
                shell.Time, shell.SelfTest, shell.SystemInfo, shell.Firewall, NullLogger<DevicesViewModel>.Instance);
        }

        public ShellHarness Shell { get; }

        public FakePairingService Pairing { get; }

        public DevicesViewModel Screen { get; }

        public static async Task<DevicesRig> CreateAsync(Action<IServiceCollection>? configure = null, string localName = "BRANCH-05-PC") =>
            new(await ShellHarness.CreateAsync(configure, localName));

        public async ValueTask DisposeAsync()
        {
            Screen.Dispose();
            await Shell.DisposeAsync();
        }

        private PairDeviceViewModel NewModal() => new(Pairing, Shell.Devices, Shell.Engine, new FakeClipboardService(), Shell.Ui, Shell.Time,
            NullLogger<PairDeviceViewModel>.Instance);
    }
}
