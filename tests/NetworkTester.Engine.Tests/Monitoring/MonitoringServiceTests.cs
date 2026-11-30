using NetworkTester.Domain.Activity;
using NetworkTester.Domain.Devices;
using NetworkTester.Domain.Latency;
using NetworkTester.Domain.Limits;
using NetworkTester.Domain.Profiles;
using NetworkTester.Domain.Runs;
using NetworkTester.Domain.Specs;
using NetworkTester.Engine.Hosting;
using NetworkTester.Engine.Monitoring;
using NetworkTester.Engine.Persistence;
using NetworkTester.Engine.Platform;
using NetworkTester.Engine.Runs;
using NetworkTester.Engine.Tests.Support.Fakes;
using NetworkTester.Engine.Tests.Support.Loopback;
using NetworkTester.Engine.Tests.Support.Monitoring;
using NetworkTester.Protocol.Messages;
using NetworkTester.Protocol.Serialization;
using NetworkTester.Tests.Shared;

namespace NetworkTester.Engine.Tests.Monitoring;

/// <summary>
/// Monitoring between two engines on loopback (PRP 14 § 6): who monitors, pauses, metered, unticked, the gaps, sharing.
/// Fake runners and responders; real peer links. Monitoring segments start 1.5 s after the monitor and last 30 s.
/// </summary>
public sealed class MonitoringServiceTests
{
    [Fact]
    public async Task MonitoringService_DesignatedInitiator_StartsMonitoringOnLinkUp()
    {
        var responder = new FakeTestResponder(TestKind.UdpEcho) { UntilCancelled = true };
        await using var pair = await LoopbackPair.StartAsync(Options(responder));
        var (designated, other) = Roles(pair);

        await Eventually(() => responder.Sessions.Any(s => s.Armed.Profile == ProfileKind.Monitoring), "the designated initiator's first segment is served");

        var session = responder.Sessions.First(s => s.Armed.Profile == ProfileKind.Monitoring);
        session.Armed.Peer.Should().Be(designated.Id, "the designated initiator's peer serves it");
        var spec = (UdpEchoSpec)session.Armed.Granted;
        spec.RatePps.Should().Be(10);
        spec.SmallPayloadBytes.Should().Be(72);
        spec.LargeEvery.Should().Be(0);
        designated.Monitoring.MonitorOf(other.Id).Should().NotBeNull();
        other.Sessions.LightSessionCount.Should().Be(0, "monitoring is counted outside the 8 light sessions (G1)");
    }

    [Fact]
    public async Task MonitoringService_NotDesignated_DoesNotSend()
    {
        var responder = new FakeTestResponder(TestKind.UdpEcho) { UntilCancelled = true };
        await using var pair = await LoopbackPair.StartAsync(Options(responder));
        var (designated, other) = Roles(pair);

        await Eventually(() => responder.Sessions.Any(s => s.Armed.Profile == ProfileKind.Monitoring), "monitoring runs");
        await Task.Delay(TimeSpan.FromSeconds(1));

        other.Monitoring.MonitorOf(designated.Id).Should().BeNull("only one side of a pair monitors it (M-22)");
        responder.Sessions.Where(s => s.Armed.Profile == ProfileKind.Monitoring).Should().OnlyContain(s => s.Armed.Peer == designated.Id);
    }

    [Fact]
    public async Task MonitoringService_LatencyRunStartsOnPair_PausesWithinOneSecondAndRecordsLatencyRunGap()
    {
        var runner = new FakeTestRunner(TestKind.UdpEcho) { UntilCancelled = true };
        await using var pair = await LoopbackPair.StartAsync(Options(runner: runner));
        var (designated, other) = Roles(pair);
        await Eventually(() => designated.Monitoring.MonitorOf(other.Id) is not null, "monitoring runs");

        var run = await designated.Coordinator.StartAsync(Request(designated, other, ProfileKind.Latency), CancellationToken.None);
        var started = DateTime.UtcNow;
        await Eventually(() => designated.Monitoring.MonitorOf(other.Id) is null, "monitoring pauses for the Latency run");

        (DateTime.UtcNow - started).Should().BeLessThan(TimeSpan.FromSeconds(1));
        designated.Monitoring.IsPausedFor(other.Id, out var reason).Should().BeTrue();
        reason.Should().Be("Latency run in progress");
        var gap = (await Gaps(designated, other.Id)).Should().ContainSingle(g => g.Kind == GapKind.LatencyRun).Subject;
        gap.EndUtc.Should().BeNull("open while the run lasts");

        await run.StopAsync("a.lee", CancellationToken.None);
        await AsyncAssert.CompletesAsync(run.Completion);
        await Eventually(() => designated.Monitoring.MonitorOf(other.Id) is not null, "monitoring resumes after the run");
        designated.Monitoring.IsPausedFor(other.Id, out _).Should().BeFalse();
        (await Gaps(designated, other.Id)).Single(g => g.Kind == GapKind.LatencyRun).EndUtc.Should().NotBeNull();
    }

    [Fact]
    public async Task MonitoringService_LatencyRunStartedByPeer_AlsoPauses()
    {
        var runner = new FakeTestRunner(TestKind.UdpEcho) { UntilCancelled = true };
        await using var pair = await LoopbackPair.StartAsync(Options(runner: runner));
        var (designated, other) = Roles(pair);
        await Eventually(() => designated.Monitoring.MonitorOf(other.Id) is not null, "monitoring runs");

        var run = await other.Coordinator.StartAsync(Request(other, designated, ProfileKind.Latency), CancellationToken.None);
        await Eventually(() => designated.Monitoring.MonitorOf(other.Id) is null, "the responder side's Latency run pauses it too");

        designated.Monitoring.IsPausedFor(other.Id, out var reason).Should().BeTrue();
        reason.Should().Be("Latency run in progress");
        await run.StopAsync("r.singh", CancellationToken.None);
        await AsyncAssert.CompletesAsync(run.Completion);
    }

    [Fact]
    public async Task MonitoringService_LatencyRunEnds_ResumesAtNextMinuteBoundary()
    {
        var runner = new FakeTestRunner(TestKind.UdpEcho) { UntilCancelled = true };
        await using var pair = await LoopbackPair.StartAsync(Options(runner: runner) with { MonitoringFirstStartDelay = null });
        var (designated, other) = Roles(pair);
        await Eventually(() => designated.Monitoring.MonitorOf(other.Id)?.LastGrant is not null, "the first segment is granted");

        var run = await designated.Coordinator.StartAsync(Request(designated, other, ProfileKind.Latency), CancellationToken.None);
        await Eventually(() => designated.Monitoring.MonitorOf(other.Id) is null, "paused");
        await run.StopAsync("a.lee", CancellationToken.None);
        var ended = DateTimeOffset.UtcNow;
        await AsyncAssert.CompletesAsync(run.Completion);
        await Eventually(() => designated.Monitoring.MonitorOf(other.Id)?.LastGrant is not null, "a new segment is granted");

        var start = designated.Monitoring.MonitorOf(other.Id)!.LastGrant!.StartUtc;
        start.Should().BeAfter(ended);
        (start - MinuteRollupBuilder.MinuteOf(start)).Should().BeLessThan(TimeSpan.FromMilliseconds(100), "the next minute boundary plus the pair's phase");
    }

    [Fact]
    public async Task MonitoringService_LatencyRunOnOtherPair_DoesNotPause()
    {
        await using var pair = await LoopbackPair.StartAsync(Options());
        var (designated, other) = Roles(pair);
        await Eventually(() => designated.Monitoring.MonitorOf(other.Id) is not null, "monitoring runs");
        var monitor = designated.Monitoring.MonitorOf(other.Id);

        // A Latency run with a third device registers on this device's registry like any other run.
        designated.Get<RunRegistry>().TryAdd(RunId.New(), DeviceId.New(), ProfileKind.Latency, isInitiator: true).Should().BeTrue();
        await Task.Delay(TimeSpan.FromSeconds(1));

        designated.Monitoring.IsPausedFor(other.Id, out _).Should().BeFalse();
        designated.Monitoring.MonitorOf(other.Id).Should().BeSameAs(monitor, "another pair's Latency run leaves this pair alone");
    }

    [Fact]
    public async Task MonitoringService_LocalMetered_RateOnePps()
    {
        var responder = new FakeTestResponder(TestKind.UdpEcho) { UntilCancelled = true };
        await using var pair = await LoopbackPair.StartAsync(Options(responder) with { StartEngines = false });
        var (designated, other) = Roles(pair);
        await designated.Devices.SaveLinkSettingsAsync(LinkSettings.DefaultFor(other.Id) with { Metered = true }, CancellationToken.None);
        await StartBothAsync(pair);

        await Eventually(() => designated.Monitoring.MonitorOf(other.Id)?.LastGrant is not null, "a segment is granted");

        designated.Monitoring.MonitorOf(other.Id)!.RatePps.Should().Be(1, "this side marks the link metered (M-22)");
        designated.Monitoring.MonitorOf(other.Id)!.LastGrant!.RatePps.Should().Be(1);
    }

    [Fact]
    public async Task MonitoringService_PeerMarksMetered_ResponderClampsToOnePps()
    {
        await using var pair = await LoopbackPair.StartAsync(Options() with { StartEngines = false });
        var (designated, other) = Roles(pair);
        await other.Devices.SaveLinkSettingsAsync(LinkSettings.DefaultFor(designated.Id) with { Metered = true }, CancellationToken.None);
        await StartBothAsync(pair);

        await Eventually(() => designated.Monitoring.MonitorOf(other.Id)?.LastGrant is not null, "a segment is granted");

        var grant = designated.Monitoring.MonitorOf(other.Id)!.LastGrant!;
        designated.Monitoring.MonitorOf(other.Id)!.RatePps.Should().Be(10, "this side asked for 10 pps");
        grant.RatePps.Should().Be(1, "the responder decides (P-9)");
        grant.Reasons.Should().Contain($"{other.Name} marks this link metered, so monitoring runs at 1 pps");
    }

    [Fact]
    public async Task MonitoringService_MonitoringUnticked_StopsAndPeerRefuses()
    {
        await using var pair = await LoopbackPair.StartAsync(Options());
        var (designated, other) = Roles(pair);
        await Eventually(() => designated.Monitoring.MonitorOf(other.Id) is not null, "monitoring runs");

        await other.Directory.SaveLinkSettingsAsync(LinkSettings.DefaultFor(designated.Id) with { MonitoringEnabled = false }, CancellationToken.None);
        await Eventually(() => designated.Monitoring.MonitorOf(other.Id) is null, "the peer's PeerStatus says monitoring off: no segment");

        // Even a request sent anyway is refused by the peer's own tick.
        var spec = MonitoringSegmentPlanner.SpecFor(10, DateTimeOffset.UtcNow.AddSeconds(5), DateTimeOffset.UtcNow.AddSeconds(35), firstSegment: false);
        var request = new TestRequestBody(PhaseKind.Latency, spec, ProfileKind.Monitoring, new RequestedByDto("monitoring", designated.Name), false, DateTimeOffset.UtcNow);
        var reply = await designated.Links.RequestAsync(other.Id, MessageTypes.TestRequest, request, RunId.New(), [MessageTypes.TestAccept, MessageTypes.TestReject], TimeSpan.FromSeconds(5), CancellationToken.None);
        reply!.Type.Should().Be(MessageTypes.TestReject);
        var reject = MessageSerializer.Unwrap<TestRejectBody>(reply);
        reject.Reason.Should().Be(TestRejectReason.Disabled);
        reject.Detail.Should().Be($"{other.Name} has turned monitoring off for this pair");

        await other.Directory.SaveLinkSettingsAsync(LinkSettings.DefaultFor(designated.Id), CancellationToken.None);
        await designated.Directory.SaveLinkSettingsAsync(LinkSettings.DefaultFor(other.Id) with { MonitoringEnabled = false }, CancellationToken.None);
        await Task.Delay(TimeSpan.FromSeconds(1));
        designated.Monitoring.MonitorOf(other.Id).Should().BeNull("this side's own tick is off too");
    }

    [Fact]
    public async Task MonitoringService_PeerByeAppClosing_AppClosedGapNamedForPeer()
    {
        await using var pair = await LoopbackPair.StartAsync(Options());
        var (designated, other) = Roles(pair);
        await Eventually(() => designated.Monitoring.MonitorOf(other.Id) is not null, "monitoring runs");

        await other.Host.StopAsync(EngineStopReason.AppClosing, CancellationToken.None);
        await Eventually(() => Gaps(designated, other.Id).Result.Any(g => g.Kind == GapKind.AppClosed), "the peer's Bye opens the gap");

        var gap = (await Gaps(designated, other.Id)).Single(g => g.Kind == GapKind.AppClosed);
        gap.DeviceName.Should().Be(other.Name, "\"app closed at Branch-02\"");
        gap.PeerId.Should().Be(other.Id);
        (await Gaps(designated, other.Id)).Should().NotContain(g => g.Kind == GapKind.Outage, "a closed app is not an outage");
        designated.Monitoring.MonitorOf(other.Id).Should().BeNull();
    }

    [Fact]
    public async Task MonitoringService_OwnClose_AppClosedGapNamedForSelf()
    {
        await using var pair = await LoopbackPair.StartAsync(Options());
        var (designated, other) = Roles(pair);
        await Eventually(() => designated.Monitoring.MonitorOf(other.Id) is not null, "monitoring runs");

        await designated.Host.StopAsync(EngineStopReason.AppClosing, CancellationToken.None);

        var gap = (await Gaps(designated, other.Id)).Single(g => g.Kind == GapKind.AppClosed);
        gap.DeviceName.Should().Be(designated.Name, "\"app closed at HQ\": this device's own close");
        gap.EndUtc.Should().BeNull("it ends at the next start");
    }

    [Fact]
    public async Task MonitoringService_SuspendResume_HostDownGap()
    {
        var power = new FakePowerEventsSource();
        await using var pair = await LoopbackPair.StartAsync(Options() with { Power = power });
        var (designated, _) = Roles(pair);
        var suspended = DateTimeOffset.UtcNow;

        power.Raise(PowerEventKind.Suspend, suspended);
        power.Raise(PowerEventKind.Resume, suspended.AddMinutes(2));
        await Eventually(() => Gaps(designated, null).Result.Any(g => g.Kind == GapKind.HostDown && g.EndUtc is not null), "resume closes it");

        var gap = (await Gaps(designated, null)).Single(g => g.Kind == GapKind.HostDown);
        gap.StartUtc.Should().Be(suspended);
        gap.EndUtc.Should().Be(suspended.AddMinutes(2));
        gap.PeerId.Should().BeNull("measuring host down is device-wide");
        gap.DeviceName.Should().Be(designated.Name);
    }

    [Fact]
    public async Task MonitoringService_StartAfterReboot_HostDownThenAppClosedGaps()
    {
        await using var pair = await LoopbackPair.StartAsync(Options() with { StartEngines = false, Uptime = () => TimeSpan.FromMinutes(30) });
        var (designated, other) = Roles(pair);
        var now = DateTimeOffset.UtcNow;
        var lastMinute = MinuteRollupBuilder.MinuteOf(now.AddHours(-2));
        await designated.Rollups.AppendAsync(new MinuteRollup(other.Id, lastMinute, 600, 600, 0, 0, 10_000, [0], 400, 0, false, null, false), CancellationToken.None);

        await StartBothAsync(pair);

        var gaps = await Gaps(designated, other.Id);
        var hostDown = gaps.Single(g => g.Kind == GapKind.HostDown);
        hostDown.StartUtc.Should().Be(lastMinute.AddMinutes(1), "from the end of the last minute measured");
        hostDown.EndUtc!.Value.Should().BeCloseTo(now.AddMinutes(-30), TimeSpan.FromSeconds(5), "to the boot (now − uptime)");
        var appClosed = gaps.Single(g => g.Kind == GapKind.AppClosed);
        appClosed.StartUtc.Should().Be(hostDown.EndUtc!.Value);
        appClosed.EndUtc!.Value.Should().BeCloseTo(now, TimeSpan.FromSeconds(5));
        appClosed.DeviceName.Should().Be(designated.Name);
    }

    [Fact]
    public async Task MonitoringService_WallClockStall_RecordsHostDownNotOutage()
    {
        var time = TestTimes.NewFakeTime();
        await using var pair = await LoopbackPair.StartAsync(Options() with { Monitoring = false, StartEngines = false, Time = time });
        var (designated, other) = Roles(pair);
        await designated.Monitoring.StartAsync(CancellationToken.None);
        var before = time.GetUtcNow().AddSeconds(1);

        await designated.Monitoring.OnTickAsync(before);
        await designated.Monitoring.OnTickAsync(before.AddSeconds(30));
        await designated.Monitoring.StopAsync(EngineStopReason.AppClosing, CancellationToken.None);

        var gaps = await Gaps(designated, other.Id);
        var gap = gaps.Should().ContainSingle(g => g.Kind == GapKind.HostDown).Subject;
        gap.StartUtc.Should().Be(before);
        gap.EndUtc.Should().Be(before.AddSeconds(30), "30 s with no tick: this process did not run (G2)");
        gaps.Should().NotContain(g => g.Kind == GapKind.Outage);
    }

    [Fact]
    public async Task MonitoringService_WritesNoActivityAndNoListedRun()
    {
        var runner = new FakeTestRunner(TestKind.UdpEcho);
        await using var pair = await LoopbackPair.StartAsync(Options(runner: runner));
        var (designated, other) = Roles(pair);
        await Eventually(() => !runner.Granted.IsEmpty, "a segment ran");
        await Task.Delay(TimeSpan.FromSeconds(1));

        designated.Activity.Entries.Should().NotContain(e => e.Kind == ActivityKind.Test);
        other.Activity.Entries.Should().NotContain(e => e.Kind == ActivityKind.Test);
        (await designated.Runs.ListForPeerAsync(other.Id, DateTimeOffset.MinValue, DateTimeOffset.MaxValue, CancellationToken.None)).Should().BeEmpty();
        (await other.Runs.ListForPeerAsync(designated.Id, DateTimeOffset.MinValue, DateTimeOffset.MaxValue, CancellationToken.None)).Should().BeEmpty();
        designated.Runs.Runs.Should().ContainSingle().Which.Profile.Should().Be(ProfileKind.Monitoring, "only the hidden pseudo-run row (G8)");
        other.Runs.Runs.Should().BeEmpty("the responder keeps no copy of a monitoring segment");
    }

    [Fact]
    public async Task MonitoringService_MinuteShared_PeerStoresRollupMeasuredFromInitiator()
    {
        await using var pair = await LoopbackPair.StartAsync(Options() with { Monitoring = false });
        var (designated, other) = Roles(pair);
        await pair.WaitForPeerLinkAsync();
        var minute = MinuteRollupBuilder.MinuteOf(DateTimeOffset.UtcNow.AddMinutes(-1));
        var rollup = new MinuteRollup(
            designated.Id, minute, 600, 597, 2, 1, 11_800, MonitoringSamples.Histogram(Enumerable.Repeat(12.0, 597)), 420, 300, false, null, false);

        (await designated.Links.TrySendAsync(other.Id, MessageTypes.MonitoringMinute, MonitoringPeerLinkHandler.ToBody(rollup, 10), CancellationToken.None)).Should().BeTrue();
        await Eventually(() => other.Rollups.ListAsync(designated.Id, minute, minute.AddMinutes(1), CancellationToken.None).Result.Count == 1, "the peer stores the minute");

        var stored = (await other.Rollups.ListAsync(designated.Id, minute, minute.AddMinutes(1), CancellationToken.None)).Single();
        stored.PeerId.Should().Be(designated.Id, "the receiver keys the row by the device it heard it from");
        stored.LostForward.Should().Be(2);
        var history = await other.Monitoring.GetHistoryAsync(designated.Id, minute.AddMinutes(-5), minute.AddMinutes(5), CancellationToken.None);
        history.IsMeasuredHere.Should().BeFalse();
        history.MeasuredText.Should().Be($"Measured from {designated.Name} · 10 pps · 72 B");
        history.Points.Should().ContainSingle().Which.P50Ms.Should().BeApproximately(12.0, 0.05);
        await Eventually(() => other.Directory.Peers.Single(p => p.Peer.Id == designated.Id).Status.Live is not null, "the Devices row shows it");
        other.Directory.Peers.Single(p => p.Peer.Id == designated.Id).Status.Live!.MeasuredByDevice.Should().Be(designated.Name);

        // The other way round, a minute from the side that is not the initiator, is dropped.
        (await other.Links.TrySendAsync(designated.Id, MessageTypes.MonitoringMinute, MonitoringPeerLinkHandler.ToBody(rollup with { PeerId = other.Id }, 10), CancellationToken.None)).Should().BeTrue();
        await Task.Delay(TimeSpan.FromMilliseconds(500));
        (await designated.Rollups.ListAsync(other.Id, minute, minute.AddMinutes(1), CancellationToken.None)).Should().BeEmpty();
    }

    [Fact]
    public async Task MonitoringService_ThroughputRunOnPair_RecordsUnderLoadGapOnBothSides()
    {
        await using var pair = await LoopbackPair.StartAsync(Options() with { Monitoring = false });
        await pair.WaitForPeerLinkAsync();

        await pair.RunAsync(pair.Request(ProfileKind.Throughput));
        await Eventually(() => Gaps(pair.Initiator, pair.Responder.Id).Result.Any(g => g.Kind == GapKind.UnderLoad && g.EndUtc is not null), "the run's own side");
        await Eventually(() => Gaps(pair.Responder, pair.Initiator.Id).Result.Any(g => g.Kind == GapKind.UnderLoad && g.EndUtc is not null), "the serving side");
    }

    internal static LoopbackOptions Options(FakeTestResponder? responder = null, FakeTestRunner? runner = null) => new()
    {
        Monitoring = true,
        Runners = [runner ?? new FakeTestRunner(TestKind.UdpEcho) { UntilCancelled = true }, .. new[] { TestKind.TcpConnect, TestKind.TcpThroughput, TestKind.PathMtu }.Select(k => new FakeTestRunner(k))],
        Responders = [responder ?? new FakeTestResponder(TestKind.UdpEcho) { UntilCancelled = true }, .. new[] { TestKind.TcpConnect, TestKind.TcpThroughput, TestKind.PathMtu }.Select(k => new FakeTestResponder(k))],
    };

    /// <summary>The pair's designated initiator (the side that dials the link: both can, so the lower id) and the other side.</summary>
    internal static (LoopbackEngine Designated, LoopbackEngine Other) Roles(LoopbackPair pair) =>
        pair.Initiator.Id.CompareTo(pair.Responder.Id) < 0 ? (pair.Initiator, pair.Responder) : (pair.Responder, pair.Initiator);

    internal static async Task Eventually(Func<bool> condition, string because, TimeSpan? timeout = null)
    {
        var until = DateTime.UtcNow + (timeout ?? TimeSpan.FromSeconds(15));
        while (!condition())
        {
            if (DateTime.UtcNow > until)
            {
                throw new TimeoutException("Not reached: " + because);
            }

            await Task.Delay(20);
        }
    }

    private static async Task StartBothAsync(LoopbackPair pair)
    {
        await pair.Initiator.StartAsync();
        await pair.Responder.StartAsync();
    }

    private static RunRequest Request(LoopbackEngine from, LoopbackEngine to, ProfileKind profile) =>
        new(to.Id, profile, TimeSpan.FromMinutes(1), null, null, new ReportedUser("a.lee", from.Name));

    private static Task<IReadOnlyList<Gap>> Gaps(LoopbackEngine engine, DeviceId? peer) =>
        engine.Gaps.ListAsync(peer, DateTimeOffset.MinValue, DateTimeOffset.MaxValue, CancellationToken.None);
}
