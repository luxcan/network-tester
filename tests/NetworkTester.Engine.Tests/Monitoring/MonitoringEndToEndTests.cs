using NetworkTester.Domain;
using NetworkTester.Domain.Activity;
using NetworkTester.Engine.Monitoring;
using NetworkTester.Engine.Tests.Support.Echo;
using NetworkTester.Engine.Tests.Support.Impairment;
using NetworkTester.Engine.Tests.Support.Loopback;
using NetworkTester.Engine.Tests.Timing;
using NetworkTester.Engine.Timing;
using NetworkTester.Tests.Shared;

namespace NetworkTester.Engine.Tests.Monitoring;

/// <summary>Monitoring through the real echo core on loopback (PRP 22: the seeded impairment proxy gives the truth).</summary>
[Collection(MeasurementModeCollection.Name)]
public sealed class MonitoringEndToEndTests
{
    [Fact]
    [Trait("Category", "Timing")]
    public async Task ImpairmentProxy_OutageFiveSeconds_DetectedEndToEnd()
    {
        // 10 pps for 12 s: the proxy drops probes 30-79 on the way there, i.e. 5 s from 3.0 s.
        var dropped = Enumerable.Range(30, 50).ToHashSet();
        await using var echo = await EchoLoopback.StartAsync(forward: new ImpairmentProfile { DropIndexes = dropped }, seed: 14);
        var spec = MonitoringSegmentPlanner.SpecFor(10, TestTimes.Start, TestTimes.Start.AddSeconds(12), firstSegment: false) with
        {
            LateThreshold = TimeSpan.FromMilliseconds(500),
        };

        var run = await echo.RunAsync(spec);

        var detector = new OutageDetector(10, NetworkTesterDefaults.OutageMinDuration);
        var origin = run.Output.Samples[0].SendNs;
        var events = run.Output.Samples
            .Select(s => detector.Feed(s, TestTimes.Start.AddTicks((s.SendNs - origin) / TimeSpan.NanosecondsPerTick)))
            .OfType<OutageDetector.OutageEvent>()
            .ToList();
        events.Select(e => e.Opened).Should().Equal(true, false);
        var length = events[1].AtUtc - events[0].AtUtc;
        length.Should().BeCloseTo(TimeSpan.FromSeconds(5), TimeSpan.FromMilliseconds(500), "the proxy cut 50 probes at 10 pps");
        events[0].AtUtc.Should().BeCloseTo(TestTimes.Start.AddSeconds(3), TimeSpan.FromMilliseconds(500));
    }

    [Fact]
    [Trait("Category", "Timing")]
    public async Task MonitoringService_RealEcho_SegmentEchoesWithoutMeasurementMode()
    {
        await using var pair = await LoopbackPair.StartAsync(new LoopbackOptions
        {
            Monitoring = true,
            Runners = [],
            Responders = [],
            MonitoringFirstStartDelay = TimeSpan.FromSeconds(1.5),
            MonitoringSegmentLength = TimeSpan.FromSeconds(4),
        });
        var (designated, other) = MonitoringServiceTests.Roles(pair);
        var board = designated.Get<LiveLinkBoard>();

        await MonitoringServiceTests.Eventually(() => board.EchoOf(other.Id)?.LastEchoUtc is not null, "the real echo comes back over loopback");

        designated.Get<MeasurementModeScope.Factory>().ActiveCount.Should().Be(0, "monitoring alone never keeps the PC awake (keep-awake is for runs only)");
        other.Get<MeasurementModeScope.Factory>().ActiveCount.Should().Be(0, "nor does serving it");
        other.Sessions.LightSessionCount.Should().Be(0);
        var status = designated.Directory;
        status.Peers.Single(p => p.Peer.Id == other.Id).Status.Reachability.Should().Be(Engine.Peers.Reachability.Up);
        designated.Activity.Entries.Should().NotContain(e => e.Kind == ActivityKind.Test);
        other.Runs.Runs.Should().BeEmpty();
    }
}
