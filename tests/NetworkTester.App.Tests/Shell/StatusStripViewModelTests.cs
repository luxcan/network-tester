using System.Net;
using NetworkTester.App.Navigation;
using NetworkTester.App.Tests.Support;
using NetworkTester.Domain.Clock;
using NetworkTester.Engine.Hosting;

namespace NetworkTester.App.Tests.Shell;

public sealed class StatusStripViewModelTests
{
    [Fact]
    public async Task Refresh_Listening_ShowsListeningSince()
    {
        await using var rig = await ShellHarness.CreateAsync();
        var since = new DateTimeOffset(2026, 1, 15, 8, 2, 0, TimeSpan.Zero);
        rig.Engine.SetResponder(ResponderStatus.Listening(new IPEndPoint(IPAddress.Parse("10.1.2.3"), 47200), since));

        await rig.StatusStrip.RefreshAsync(CancellationToken.None);

        rig.StatusStrip.ResponderText.Should().Be("Listening on 10.1.2.3:47200 since 08:02");
        rig.StatusStrip.IsListening.Should().BeTrue();
        rig.StatusStrip.ThisDeviceText.Should().Be("This device: HQ");
    }

    [Fact]
    public async Task Refresh_Listening_UsesTheViewersZone()
    {
        await using var rig = await ShellHarness.CreateAsync();
        rig.Time.SetLocalTimeZone(TimeZoneInfo.CreateCustomTimeZone("UTC+2", TimeSpan.FromHours(2), "UTC+2", "UTC+2"));
        rig.Engine.SetResponder(ResponderStatus.Listening(new IPEndPoint(IPAddress.Parse("10.1.2.3"), 47200),
            new DateTimeOffset(2026, 1, 15, 6, 2, 0, TimeSpan.Zero)));

        await rig.StatusStrip.RefreshAsync(CancellationToken.None);

        rig.StatusStrip.ResponderText.Should().EndWith("since 08:02");
    }

    [Theory]
    [InlineData(ResponderFailure.PortInUse, "Not listening: port 47200 is in use")]
    [InlineData(ResponderFailure.ExcludedRange, "Not listening: port 47200 is reserved by Windows (excluded range)")]
    [InlineData(ResponderFailure.AddressUnavailable, "Not listening: the chosen address is not on this PC")]
    public async Task Refresh_PortInUse_ShowsNotListening(ResponderFailure failure, string expected)
    {
        await using var rig = await ShellHarness.CreateAsync();
        rig.Engine.SetResponder(ResponderStatus.Failed(failure, 47200, null));

        await rig.StatusStrip.RefreshAsync(CancellationToken.None);

        rig.StatusStrip.ResponderText.Should().Be(expected);
        rig.StatusStrip.IsListening.Should().BeFalse();
    }

    [Fact]
    public async Task Refresh_RawSamplesPaused_ShowsLowDiskBadge()
    {
        await using var rig = await ShellHarness.CreateAsync();
        rig.StatusStrip.LowDiskText.Should().BeNull("raw samples are kept");

        rig.RawSamples.KeepRawSamples = false;
        await rig.StatusStrip.RefreshAsync(CancellationToken.None);

        rig.StatusStrip.LowDiskText.Should().Be("Low disk: raw samples paused");
    }

    [Fact]
    public async Task LowDisk_PolledEveryTenSeconds()
    {
        await using var rig = await ShellHarness.CreateAsync();

        rig.RawSamples.KeepRawSamples = false;
        rig.Time.Advance(TimeSpan.FromSeconds(10));

        rig.StatusStrip.LowDiskText.Should().Be("Low disk: raw samples paused");
    }

    [Fact]
    public async Task ResponderStatusChanged_OnEngineThread_AppliesThroughDispatcher()
    {
        await using var rig = await ShellHarness.CreateAsync();
        var postedBefore = rig.Ui.Posted;

        await rig.Engine.SetResponderFromEngineThreadAsync(ResponderStatus.Failed(ResponderFailure.PortInUse, 47200, null));

        rig.Ui.Posted.Should().BeGreaterThan(postedBefore, "engine events reach properties only through IUiDispatcher (U-11)");
        rig.StatusStrip.ResponderText.Should().Be("Not listening: port 47200 is in use");
    }

    [Fact]
    public async Task OpenSettings_GoesToThisDeviceSection()
    {
        await using var rig = await ShellHarness.CreateAsync();

        await rig.StatusStrip.OpenSettingsCommand.ExecuteAsync(null);

        rig.Navigation.Current.Should().Be(new NavTarget.Settings("this-device"));
    }

    [Fact]
    public async Task RunningRunSlot_NoActiveRun_CollapsedAndNotClickable()
    {
        await using var rig = await ShellHarness.CreateAsync();

        rig.StatusStrip.RunningRunText.Should().BeNull();
        rig.StatusStrip.OpenRunningRunCommand.CanExecute(null).Should().BeFalse();
    }

    [Fact]
    public async Task RunStarted_ShowsRunningRunAndTarget()
    {
        await using var rig = await ShellHarness.CreateAsync();
        var session = new FakeRunSession(LatencyRun(TimeSpan.FromSeconds(10)));
        var posted = rig.Ui.Posted;

        await Task.Run(() => rig.Runs.Raise(session, started: true));
        await session.PublishOnPoolThreadAsync(LatencyRun(new TimeSpan(0, 42, 10)));

        rig.Ui.Posted.Should().BeGreaterThan(posted, "run events are engine events");
        rig.StatusStrip.RunningRunText.Should().Be("Latency · Branch-02 · 0:42:10 of 1:00:00");
        rig.StatusStrip.RunningRunTarget.Should().Be(new NavTarget.RunDetail(session.Id));
        await rig.StatusStrip.OpenRunningRunCommand.ExecuteAsync(null);
        rig.Navigation.Current.Should().Be(new NavTarget.RunDetail(session.Id));
    }

    [Fact]
    public async Task RunEnded_ClearsIt()
    {
        await using var rig = await ShellHarness.CreateAsync();
        var session = new FakeRunSession(LatencyRun(TimeSpan.FromSeconds(10)));
        rig.Runs.Raise(session, started: true);

        rig.Runs.Raise(session, started: false);

        rig.StatusStrip.RunningRunText.Should().BeNull();
        rig.StatusStrip.RunningRunTarget.Should().BeNull();
        session.SubscriberCount.Should().Be(0);
    }

    [Fact]
    public async Task RunEnded_AnotherStillActive_ShowsThatOne()
    {
        await using var rig = await ShellHarness.CreateAsync();
        var first = new FakeRunSession(LatencyRun(TimeSpan.FromSeconds(10)));
        var second = new FakeRunSession(LatencyRun(TimeSpan.FromSeconds(20)));
        rig.Runs.Raise(first, started: true);
        rig.Runs.Raise(second, started: true);
        rig.StatusStrip.RunningRunTarget.Should().Be(new NavTarget.RunDetail(second.Id), "§ 8 Q7: the most recently started");

        rig.Runs.Raise(second, started: false);

        rig.StatusStrip.RunningRunTarget.Should().Be(new NavTarget.RunDetail(first.Id));
        rig.StatusStrip.RunningRunText.Should().Be("Latency · Branch-02 · 0:00:10 of 1:00:00");
    }

    private static NetworkTester.Engine.Runs.RunSnapshot LatencyRun(TimeSpan elapsed) =>
        SnapshotBuilder.ForProfile(new NetworkTester.Domain.Devices.DeviceId(Guid.NewGuid()), NetworkTester.Domain.Profiles.ProfileKind.Latency, running: true)
            with
        { Elapsed = elapsed, EstimatedTotal = TimeSpan.FromHours(1) };

    [Fact]
    public async Task Clock_Synced_ShowsLowerCasedStatus()
    {
        await using var rig = await ShellHarness.CreateAsync();
        rig.StatusStrip.ClockText.Should().Be("Clock: not checked yet");

        await Task.Run(() => rig.Clock.Set(new ClockStatus(ClockStatusKind.Synced, 0.8, null)));

        rig.StatusStrip.ClockText.Should().Be("Clock: synced ±0.8 ms");
        rig.Clock.Set(new ClockStatus(ClockStatusKind.Unverified, null, "No time server is configured on this PC."));
        rig.StatusStrip.ClockText.Should().Be("Clock: unverified");
        rig.Clock.Set(new ClockStatus(ClockStatusKind.OutOfSync, 40, "Off by 40 ms"));
        rig.StatusStrip.ClockText.Should().Be("Clock: out of sync");
    }

    [Fact]
    public async Task Clock_ChangedOnEngineThread_AppliesThroughDispatcher()
    {
        await using var rig = await ShellHarness.CreateAsync();
        var posted = rig.Ui.Posted;

        await Task.Run(() => rig.Clock.Set(new ClockStatus(ClockStatusKind.Synced, 1.2, null)));

        rig.Ui.Posted.Should().BeGreaterThan(posted, "IClockCheckService.Changed is an engine event (G12)");
    }

    [Fact]
    public async Task Dispose_StopsListeningToTheEngine()
    {
        await using var rig = await ShellHarness.CreateAsync();
        rig.StatusStrip.Dispose();
        var posted = rig.Ui.Posted;

        await rig.Engine.SetResponderFromEngineThreadAsync(ResponderStatus.Failed(ResponderFailure.PortInUse, 47200, null));
        rig.Time.Advance(TimeSpan.FromSeconds(30));
        rig.Clock.Set(new ClockStatus(ClockStatusKind.Synced, 0.8, null));

        rig.Ui.Posted.Should().Be(posted);
    }
}
