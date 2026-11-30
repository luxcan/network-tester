using Microsoft.Extensions.Logging.Abstractions;
using NetworkTester.App.Features.EditDevice;
using NetworkTester.App.Navigation;
using NetworkTester.App.Tests.Support;
using NetworkTester.Domain.Devices;
using NetworkTester.Domain.Profiles;
using NetworkTester.Engine.Peers;

namespace NetworkTester.App.Tests.Features;

/// <summary>DeviceModal.dc.html wording and rules (PRP 17 § 5 "Edit device texts"), over the shell harness (HQ, a.lee, UTC).</summary>
public sealed class EditDeviceViewModelTests
{
    [Fact]
    public async Task Load_ShowsConnectionFacts()
    {
        await using var rig = await Rig.CreateAsync();

        var modal = await rig.OpenAsync("Branch-02");

        modal.Title.Should().Be("Edit Branch-02");
        modal.Address.Should().Be("branch02.example.lan");
        modal.AddressError.Should().BeNull();
        modal.NameText.Should().Be("Branch-02 (PC name BRANCH02-PC) · renamed on that device in its Settings");
        (modal.PairedText + modal.FingerprintText).Should().Be("12 Nov 14:31 by a.lee · fingerprint 9C11-07D2-A4E8");
        modal.VersionText.Should().Be("1.0.0 · last resolved 10.20.0.5");
        modal.WhoCanStartText.Should().Be("Both devices");
        modal.AllowThroughputLabel.Should().Be("Allow throughput tests from Branch-02");
        modal.MeteredLabel.Should().Be("Metered link (4G/5G backup): slower monitoring and stronger warnings");
        modal.RevokedText.Should().BeNull();
        modal.IsEditable.Should().BeTrue();
        modal.SaveCommand.CanExecute(null).Should().BeTrue();
    }

    [Fact]
    public async Task Load_NameEqualsHostname_UsesPcNameWording()
    {
        await using var rig = await Rig.CreateAsync();
        rig.Edit("Branch-02", view => view with { Peer = view.Peer with { Name = "BRANCH02-PC" } });

        var modal = await rig.OpenAsync("BRANCH02-PC");

        modal.NameText.Should().Be("BRANCH02-PC · its PC name, renamed on that device in its Settings");
    }

    [Fact]
    public async Task Load_PairedLastYear_AddsTheYear()
    {
        await using var rig = await Rig.CreateAsync();
        rig.Edit("Branch-02", view => view with { Peer = view.Peer with { PairedUtc = new DateTimeOffset(2025, 11, 12, 14, 31, 0, TimeSpan.Zero) } });

        var modal = await rig.OpenAsync("Branch-02");

        modal.PairedText.Should().StartWith("12 Nov 2025 14:31 by a.lee");
    }

    [Fact]
    public async Task LinkSpeedHelp_ValueAndBlank()
    {
        await using var rig = await Rig.CreateAsync();
        var modal = await rig.OpenAsync("Branch-02");

        modal.LinkSpeedText = "800";
        modal.LinkSpeedHelp.Should().Be("Run test suggests half of it (400 Mbit/s) and warns above that. Left blank, tests are capped at 100 Mbit/s.");

        modal.LinkSpeedText = "";
        modal.LinkSpeedHelp.Should().Be("Run test suggests half of the link speed and warns above that. Left blank, tests are capped at 100 Mbit/s.");
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-5")]
    [InlineData("12.5")]
    [InlineData("abc")]
    [InlineData("100001")]
    public async Task LinkSpeed_InvalidForms_DisableSave(string text)
    {
        await using var rig = await Rig.CreateAsync();
        var modal = await rig.OpenAsync("Branch-02");

        modal.LinkSpeedText = text;

        modal.LinkSpeedError.Should().Be("Enter 1 to 100,000 Mbit/s, or leave it blank.");
        modal.IsLinkSpeedInvalid.Should().BeTrue();
        modal.SaveCommand.CanExecute(null).Should().BeFalse();
    }

    [Theory]
    [InlineData("1,000", 1000)]
    [InlineData("1 000", 1000)]
    [InlineData(" 800 ", 800)]
    [InlineData("100000", 100_000)]
    [InlineData("", null)]
    public void LinkSpeed_ValidForms_Parse(string text, int? expected)
    {
        EditDeviceViewModel.TryParseLinkSpeed(text, out var speed).Should().BeTrue();
        speed.Should().Be(expected);
    }

    [Fact]
    public async Task Address_Invalid_DisablesSaveWithError()
    {
        await using var rig = await Rig.CreateAsync();
        var modal = await rig.OpenAsync("Branch-02");

        modal.Address = "branch 02";

        modal.AddressError.Should().Be("Enter a name or IPv4 address, optionally :port.");
        modal.IsAddressInvalid.Should().BeTrue();
        modal.SaveCommand.CanExecute(null).Should().BeFalse();
        modal.Address = "10.20.0.5:47300";
        modal.SaveCommand.CanExecute(null).Should().BeTrue();
    }

    [Fact]
    public async Task MonitoringLabel_MeteredToggles_Volume()
    {
        await using var rig = await Rig.CreateAsync();
        var modal = await rig.OpenAsync("Branch-02");

        modal.MonitoringLabel.Should().Be("Continuous monitoring (RTT, loss, jitter · about 5 GB a month)");
        modal.Metered = true;
        modal.MonitoringLabel.Should().Be("Continuous monitoring (RTT, loss, jitter · about 520 MB a month)");
        modal.Metered = false;
        modal.MonitoringLabel.Should().Be("Continuous monitoring (RTT, loss, jitter · about 5 GB a month)");
    }

    [Fact]
    public async Task Save_ChangedFields_RoundTripsThroughDirectory()
    {
        await using var rig = await Rig.CreateAsync();
        var modal = await rig.OpenAsync("Branch-02");
        // Something else changed meanwhile: Save must keep it (G9).
        rig.Edit("Branch-02", view => view with { Link = view.Link with { LastLightProfile = ProfileKind.Latency, MeteredReportedByWindows = true } });
        var latest = rig.Shell.Peers.Find("Branch-02").Link;

        modal.LinkSpeedText = "800";
        modal.MonitoringEnabled = false;
        modal.AllowThroughput = false;
        modal.Metered = true;
        await modal.SaveCommand.ExecuteAsync(null);

        rig.Shell.Peers.SavedLinks.Should().ContainSingle().Which.Should().Be(latest with
        {
            LinkSpeedMbps = 800,
            MonitoringEnabled = false,
            AllowThroughputFromPeer = false,
            Metered = true,
        });
        rig.Shell.Peers.AddressUpdates.Should().BeEmpty("the address did not change");
        modal.Completion.IsCompletedSuccessfully.Should().BeTrue();
        (await modal.Completion).Should().BeTrue();
    }

    [Fact]
    public async Task Save_AddressChanged_UpdatesAddressThenSettings()
    {
        await using var rig = await Rig.CreateAsync();
        var modal = await rig.OpenAsync("Branch-02");

        modal.Address = " 10.20.0.9 ";
        await modal.SaveCommand.ExecuteAsync(null);

        rig.Shell.Peers.AddressUpdates.Should().Equal((rig.Shell.Peers.Find("Branch-02").Peer.Id, "10.20.0.9"));
        rig.Shell.Peers.SavedLinks.Should().ContainSingle();
    }

    [Fact]
    public async Task Save_PeerRevokedMeanwhile_DoesNotSave()
    {
        await using var rig = await Rig.CreateAsync();
        var modal = await rig.OpenAsync("Branch-02");
        rig.Edit("Branch-02", view => view with
        {
            Peer = view.Peer with { RevokedUtc = rig.Shell.Time.GetUtcNow() },
            Status = view.Status with { Reachability = Reachability.Revoked },
        });

        await modal.SaveCommand.ExecuteAsync(null);

        modal.ErrorText.Should().Be("Branch-02 was revoked or removed meanwhile. Nothing was saved.");
        rig.Shell.Peers.SavedLinks.Should().BeEmpty();
        rig.Shell.Peers.AddressUpdates.Should().BeEmpty();
        modal.Completion.IsCompleted.Should().BeFalse();
        modal.SaveCommand.CanExecute(null).Should().BeFalse();
        modal.CancelEditCommand.Execute(null);
        (await modal.Completion).Should().BeFalse();
    }

    [Fact]
    public async Task Save_DirectoryThrows_ShowsErrorKeepsModal()
    {
        await using var rig = await Rig.CreateAsync();
        var modal = await rig.OpenAsync("Branch-02");
        rig.Shell.Peers.Failure = new IOException("database is locked");

        await modal.SaveCommand.ExecuteAsync(null);

        modal.ErrorText.Should().Be("Could not save: database is locked");
        modal.Completion.IsCompleted.Should().BeFalse();
    }

    [Fact]
    public async Task Cancel_ChangesNothing()
    {
        await using var rig = await Rig.CreateAsync();
        var modal = await rig.OpenAsync("Branch-02");
        modal.LinkSpeedText = "800";

        modal.CancelEditCommand.Execute(null);

        (await modal.Completion).Should().BeFalse();
        rig.Shell.Peers.SavedLinks.Should().BeEmpty();
        rig.Shell.Peers.AddressUpdates.Should().BeEmpty();
        rig.Shell.Peers.Revokes.Should().BeEmpty();
    }

    [Fact]
    public async Task Revoke_PanelText_ListsOtherPeers()
    {
        await using var rig = await Rig.CreateAsync();
        rig.Shell.Peers.Add("Branch-03").Add("Branch-04").Add("Branch-06", Reachability.Revoked, rig.Shell.Time.GetUtcNow());
        var modal = await rig.OpenAsync("Branch-02");

        modal.StartRevokeCommand.Execute(null);

        modal.RevokeTitle.Should().Be("Revoke Branch-02");
        modal.RevokeText.Should().Be("HQ will refuse Branch-02 from now on and stop its monitoring. Pairing again needs a new code. "
            + "Branch-03 and Branch-04 still trust Branch-02; revoke it there too if needed.");
        modal.ConfirmLabel.Should().Be("Type Branch-02 to confirm");
        modal.KeepLabel.Should().Be("Keep Branch-02");
        modal.RevokeButtonLabel.Should().Be("Revoke Branch-02");
    }

    [Fact]
    public async Task Revoke_PanelText_OneOtherPeerSingular_NoneOmitted()
    {
        await using var rig = await Rig.CreateAsync();
        var alone = await rig.OpenAsync("Branch-02");
        alone.StartRevokeCommand.Execute(null);
        alone.RevokeText.Should().Be("HQ will refuse Branch-02 from now on and stop its monitoring. Pairing again needs a new code.");

        rig.Shell.Peers.Add("Branch-03");
        var modal = await rig.OpenAsync("Branch-02");
        modal.StartRevokeCommand.Execute(null);

        modal.RevokeText.Should().EndWith(" Branch-03 still trusts Branch-02; revoke it there too if needed.");
    }

    [Theory]
    [InlineData("Branch-02", true)]
    [InlineData(" Branch-02 ", true)]
    [InlineData("branch-02", false)]
    [InlineData("Branch-0", false)]
    [InlineData("", false)]
    public async Task Revoke_ConfirmGating_Theory(string typed, bool enabled)
    {
        await using var rig = await Rig.CreateAsync();
        var modal = await rig.OpenAsync("Branch-02");
        modal.StartRevokeCommand.Execute(null);

        modal.ConfirmText = typed;

        modal.RevokeCommand.CanExecute(null).Should().Be(enabled);
    }

    [Fact]
    public async Task Revoke_Confirmed_CallsDirectoryWithLocalUser()
    {
        await using var rig = await Rig.CreateAsync();
        var modal = await rig.OpenAsync("Branch-02");
        rig.Shell.Peers.RevokeGate = new TaskCompletionSource();
        modal.StartRevokeCommand.Execute(null);
        modal.IsRevokePanelOpen.Should().BeTrue();
        modal.IsCloseBlocked.Should().BeTrue("Esc, × and the window close wait while the confirmation is open (U-7)");
        modal.ConfirmText = "Branch-02";

        var revoking = modal.RevokeCommand.ExecuteAsync(null);

        rig.Shell.Peers.Revokes.Should().Equal((rig.Shell.Peers.Find("Branch-02").Peer.Id, "a.lee"));
        modal.IsCloseBlocked.Should().BeTrue();
        modal.KeepPeerCommand.CanExecute(null).Should().BeFalse("the revoke is in flight");
        rig.Shell.Peers.RevokeGate.SetResult();
        await revoking;
        (await modal.Completion).Should().BeTrue();
    }

    [Fact]
    public async Task Revoke_DirectoryThrows_ShowsErrorKeepsPanel()
    {
        await using var rig = await Rig.CreateAsync();
        var modal = await rig.OpenAsync("Branch-02");
        modal.StartRevokeCommand.Execute(null);
        modal.ConfirmText = "Branch-02";
        rig.Shell.Peers.Failure = new IOException("database is locked");

        await modal.RevokeCommand.ExecuteAsync(null);

        modal.ErrorText.Should().Be("Could not revoke: database is locked");
        modal.IsRevokePanelOpen.Should().BeTrue();
        modal.Completion.IsCompleted.Should().BeFalse();
    }

    [Fact]
    public async Task KeepPeer_ClosesPanelAndClearsText()
    {
        await using var rig = await Rig.CreateAsync();
        var modal = await rig.OpenAsync("Branch-02");
        modal.StartRevokeCommand.Execute(null);
        modal.ConfirmText = "Branch-0";
        modal.SaveCommand.CanExecute(null).Should().BeFalse("the footer shows Keep / Revoke while the panel is open");

        modal.KeepPeerCommand.Execute(null);

        modal.IsRevokePanelOpen.Should().BeFalse();
        modal.ConfirmText.Should().BeEmpty();
        modal.IsCloseBlocked.Should().BeFalse();
        modal.KeepPeerCommand.CanExecute(null).Should().BeFalse("Esc now cancels the modal through the shell");
        modal.SaveCommand.CanExecute(null).Should().BeTrue();
        modal.Completion.IsCompleted.Should().BeFalse();
    }

    [Fact]
    public async Task CloseModal_RefusedWhileRevokePanelOpen()
    {
        await using var rig = await Rig.CreateAsync();
        var modal = await rig.OpenAsync("Branch-02");
        modal.CloseModalCommand.CanExecute(null).Should().BeTrue();

        modal.StartRevokeCommand.Execute(null);

        modal.CloseModalCommand.CanExecute(null).Should().BeFalse();
    }

    [Fact]
    public async Task Load_RevokedPeer_ShowsFactsReadOnly()
    {
        await using var rig = await Rig.CreateAsync();
        rig.Edit("Branch-02", view => view with
        {
            Peer = view.Peer with { RevokedUtc = new DateTimeOffset(2026, 1, 12, 10, 0, 0, TimeSpan.Zero) },
            Status = view.Status with { Reachability = Reachability.Revoked },
        });

        var modal = await rig.OpenAsync("Branch-02");

        modal.RevokedText.Should().Be("Revoked 12 Jan");
        modal.IsEditable.Should().BeFalse();
        modal.AreFieldsReadOnly.Should().BeTrue();
        modal.IsSaveVisible.Should().BeFalse();
        modal.IsStartRevokeVisible.Should().BeFalse();
        modal.SaveCommand.CanExecute(null).Should().BeFalse();
        modal.StartRevokeCommand.CanExecute(null).Should().BeFalse();
    }

    [Fact]
    public async Task Load_PeerGone_SaysSoAndCannotSave()
    {
        await using var rig = await Rig.CreateAsync();
        var modal = rig.NewModal();

        await modal.LoadAsync(new NavTarget.EditDevice(new DeviceId(Guid.NewGuid())), CancellationToken.None);

        modal.Title.Should().Be("Edit device");
        modal.ErrorText.Should().Be("This device is no longer paired.");
        modal.SaveCommand.CanExecute(null).Should().BeFalse();
    }

    [Fact]
    public async Task Load_WrongTarget_Throws()
    {
        await using var rig = await Rig.CreateAsync();

        var act = () => rig.NewModal().LoadAsync(new NavTarget.Devices(), CancellationToken.None);

        await act.Should().ThrowAsync<ArgumentException>();
    }

    private sealed class Rig : IAsyncDisposable
    {
        private Rig(ShellHarness shell)
        {
            Shell = shell;
            var peer = FakePeerDirectory.NewPeer("Branch-02") with
            {
                Hostname = "BRANCH02-PC",
                AdvertisedAddress = "branch02.example.lan",
                LastResolvedAddress = "10.20.0.5",
                Fingerprint = Fingerprint.FromHex("9C1107D2A4E8" + new string('0', 52)),
                PairedUtc = new DateTimeOffset(2026, 11, 12, 14, 31, 0, TimeSpan.Zero),
            };
            shell.Time.SetUtcNow(new DateTimeOffset(2026, 11, 28, 9, 30, 0, TimeSpan.Zero));
            shell.Peers.Add(new PeerView(peer, LinkSettings.DefaultFor(peer.Id), FakePeerDirectory.NewStatus()));
        }

        public ShellHarness Shell { get; }

        public static async Task<Rig> CreateAsync() => new(await ShellHarness.CreateAsync());

        public EditDeviceViewModel NewModal() =>
            new(Shell.Peers, Shell.Devices, Shell.SystemInfo, Shell.Time, NullLogger<EditDeviceViewModel>.Instance);

        public async Task<EditDeviceViewModel> OpenAsync(string name)
        {
            var modal = NewModal();
            await modal.LoadAsync(new NavTarget.EditDevice(Shell.Peers.Find(name).Peer.Id), CancellationToken.None);
            return modal;
        }

        public void Edit(string name, Func<PeerView, PeerView> change) => Shell.Peers.Set(change(Shell.Peers.Find(name)));

        public ValueTask DisposeAsync() => Shell.DisposeAsync();
    }
}
