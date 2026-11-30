using NetworkTester.App.Features.Devices;
using NetworkTester.App.Navigation;
using NetworkTester.App.Tests.Support;
using NetworkTester.Domain.Clock;
using NetworkTester.Domain.Devices;
using NetworkTester.Engine.Peers;
using NetworkTester.Engine.Sessions;

namespace NetworkTester.App.Tests.Features;

public sealed class DeviceRowViewModelTests
{
    private static readonly DateTimeOffset s_now = new(2026, 11, 28, 9, 30, 0, TimeSpan.Zero);
    private static readonly RowContext s_context = new("HQ", new Version(1, 0, 0), TimeZoneInfo.Utc);

    [Fact]
    public void RunTest_DisabledReason_DisablesWithTooltip()
    {
        var (row, _) = Row(FakePeerDirectory.NewPeer("DR-Site"),
            FakePeerDirectory.NewStatus(Reachability.NotRunning) with { RunTestDisabledReason = "DR-Site's app is closed" });

        row.CanRunTest.Should().BeFalse();
        row.RunTestDisabledReason.Should().Be("DR-Site's app is closed");
        row.RunTestCommand.CanExecute(null).Should().BeFalse();
    }

    [Fact]
    public void RunTest_PeerBusy_StaysEnabled()
    {
        var (row, _) = Row(FakePeerDirectory.NewPeer("Branch-02"),
            FakePeerDirectory.NewStatus() with { Busy = new BusyInfo("r.singh", "Branch-03", s_now.AddMinutes(2)) });

        row.CanRunTest.Should().BeTrue("busy disables only heavy profiles inside the modal (FEATURES 2.4)");
        row.RunTestDisabledReason.Should().BeNull();
        row.RunTestCommand.CanExecute(null).Should().BeTrue();
    }

    [Fact]
    public void Revoked_NoRunTestAndGreyWithDate()
    {
        var revoked = new DateTimeOffset(2026, 11, 12, 14, 0, 0, TimeSpan.Zero);
        var (row, _) = Row(FakePeerDirectory.NewPeer("Branch-06", revoked), FakePeerDirectory.NewStatus(Reachability.Revoked));

        row.IsRevoked.Should().BeTrue();
        row.ReachableText.Should().Be("Revoked");
        row.ReachableNote.Should().Be("12 Nov");
        row.HasDot.Should().BeFalse();
        row.CanRunTest.Should().BeFalse();
        row.RunTestDisabledReason.Should().BeNull("the Run test link is not shown at all");
        row.AreLiveValuesDisabled.Should().BeTrue();
        row.IsThroughputMissing.Should().BeTrue();
        row.ClockKind.Should().Be(ClockStatusKind.Unknown);
        row.EditCommand.CanExecute(null).Should().BeTrue("Edit stays and shows the facts (§ 8 Q3)");
    }

    [Fact]
    public void Revoked_PeerRevokedButStatusLagging_StillRevoked()
    {
        var (row, _) = Row(FakePeerDirectory.NewPeer("Branch-06", s_now.AddDays(-1)), FakePeerDirectory.NewStatus());

        row.IsRevoked.Should().BeTrue();
        row.ReachableText.Should().Be("Revoked");
    }

    [Fact]
    public void Apply_MockupRowOne_AllCells()
    {
        var peer = FakePeerDirectory.NewPeer("Branch-02") with { AdvertisedAddress = "branch02.example.lan", LastResolvedAddress = "10.20.0.5" };
        var live = new LiveLinkSummary(12.4, 0, 0, 3000, 0.9, 482, 471, new DateTimeOffset(2026, 11, 28, 9, 12, 0, TimeSpan.Zero),
            s_now.AddSeconds(-5), false, "HQ");
        var status = new PeerStatus(Reachability.Up, s_now.AddSeconds(-4), new ClockStatus(ClockStatusKind.Synced, 1.1, null), null, live, null);

        var (row, _) = Row(peer, status);

        row.Name.Should().Be("Branch-02");
        row.NameAutomationName.Should().Be("Branch-02, open history");
        (row.AddressPrimary, row.AddressSecondary).Should().Be(("branch02.example.lan", "10.20.0.5"));
        (row.VersionText, row.VersionNote, row.IsVersionOlder).Should().Be(("1.0.0", null, false));
        (row.Reachability, row.ReachableText, row.IsDotHollow).Should().Be((Reachability.Up, "Up · 4 s ago", false));
        (row.RttText, row.LossText, row.JitterText).Should().Be(("12.4 ms", "0.00 %", "0.9 ms"));
        (row.ThroughputText, row.ThroughputWhen).Should().Be(("482 / 471 Mbit/s", "today 09:12"));
        (row.ClockText, row.ClockKind).Should().Be(("±1.1 ms", ClockStatusKind.Synced));
        row.CanRunTest.Should().BeTrue();
    }

    [Fact]
    public void Tick_OneSecondLater_RewordsTheAgeOnly()
    {
        var (row, _) = Row(FakePeerDirectory.NewPeer("Branch-02"), FakePeerDirectory.NewStatus() with { LastHeardUtc = s_now.AddSeconds(-4) });
        var changed = new List<string?>();
        row.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        row.Tick(s_now.AddSeconds(1));

        row.ReachableText.Should().Be("Up · 5 s ago");
        changed.Should().Equal(nameof(DeviceRowViewModel.ReachableText));
    }

    [Fact]
    public async Task Commands_NavigateToTheirTargets()
    {
        var (row, targets) = Row(FakePeerDirectory.NewPeer("Branch-02"), FakePeerDirectory.NewStatus());

        await row.OpenLinkDetailCommand.ExecuteAsync(null);
        await row.RunTestCommand.ExecuteAsync(null);
        await row.EditCommand.ExecuteAsync(null);

        targets.Should().Equal(new NavTarget.LinkDetail(row.PeerId), new NavTarget.RunTest(row.PeerId), new NavTarget.EditDevice(row.PeerId));
    }

    [Fact]
    public void Apply_AnotherPeersView_Throws()
    {
        var (row, _) = Row(FakePeerDirectory.NewPeer("Branch-02"), FakePeerDirectory.NewStatus());
        var other = FakePeerDirectory.NewPeer("Branch-03");

        var act = () => row.Apply(new PeerView(other, LinkSettings.DefaultFor(other.Id), FakePeerDirectory.NewStatus()), s_context, s_now);

        act.Should().Throw<ArgumentException>();
    }

    private static (DeviceRowViewModel Row, List<NavTarget> Targets) Row(PeerDevice peer, PeerStatus status)
    {
        var targets = new List<NavTarget>();
        var row = new DeviceRowViewModel(peer.Id, target =>
        {
            targets.Add(target);
            return Task.CompletedTask;
        });
        row.Apply(new PeerView(peer, LinkSettings.DefaultFor(peer.Id), status), s_context, s_now);
        return (row, targets);
    }
}
