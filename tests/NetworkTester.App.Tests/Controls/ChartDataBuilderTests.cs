using NetworkTester.App.Controls;
using NetworkTester.App.Tests.Support;
using NetworkTester.Domain.Devices;
using NetworkTester.Domain.Profiles;
using NetworkTester.Domain.Specs;

namespace NetworkTester.App.Tests.Controls;

/// <summary>The pure chart-data builders behind RttChart and ThroughputChart (U-10, G2: correctness lives here, not in pixels).</summary>
public sealed class ChartDataBuilderTests
{
    private static readonly DeviceId s_peer = new(Guid.NewGuid());

    [Fact]
    public void RttFromRun_SecondsWithLoss_MapsP50BandAndLostTicks()
    {
        var snapshot = SnapshotBuilder.ForProfile(s_peer, ProfileKind.Latency, running: false) with
        {
            RttSeconds = [SnapshotBuilder.Second(0, 12.3, 11.9, 13.3), SnapshotBuilder.Second(1, 12.5, 12.1, 13.5, lost: 2), SnapshotBuilder.Second(2, 12.4, 12.0, 13.4)],
        };

        var data = RttChartDataBuilder.FromRun(snapshot);

        data.Seconds.Should().Equal(0, 1, 2);
        data.P50Ms.Should().Equal(12.3, 12.5, 12.4);
        data.BandLowMs.Should().Equal(11.9, 12.1, 12.0);
        data.BandHighMs.Should().Equal(13.3, 13.5, 13.4);
        data.BandLabel.Should().Be("min–max");
        data.LostAtSeconds.Should().Equal(1);
        data.UnderLoad.Should().BeEmpty();
        data.Gaps.Should().BeEmpty();
        data.XIsWallClock.Should().BeFalse();
    }

    [Fact]
    public void RttFromRun_LoadedSpans_MapsToUnderLoad()
    {
        var snapshot = SnapshotBuilder.ForProfile(s_peer, ProfileKind.CommissionLink, running: false) with
        {
            RttSeconds =
            [
                SnapshotBuilder.Second(0, 12, 11, 13),
                SnapshotBuilder.Second(30, 18, 17, 20, underLoad: TestDirection.InitiatorToResponder),
                SnapshotBuilder.Second(31, 18, 17, 20, underLoad: TestDirection.InitiatorToResponder),
                SnapshotBuilder.Second(32, 18, 17, 20, underLoad: TestDirection.InitiatorToResponder),
                SnapshotBuilder.Second(40, 18, 17, 20, underLoad: TestDirection.ResponderToInitiator),
                SnapshotBuilder.Second(41, 18, 17, 20, underLoad: TestDirection.ResponderToInitiator),
                SnapshotBuilder.Second(50, 12, 11, 13),
            ],
        };

        var data = RttChartDataBuilder.FromRun(snapshot);

        data.UnderLoad.Should().Equal((30.0, 33.0), (40.0, 42.0));
        data.Seconds.Should().Equal(0, 30, 31, 32, 40, 41, 50);
    }

    [Fact]
    public void RttFromRun_NoIntervals_EmptySeries()
    {
        var snapshot = SnapshotBuilder.ForProfile(s_peer, ProfileKind.Latency, running: true) with
        {
            RttSeconds = [],
            Elapsed = TimeSpan.FromSeconds(3),
            EstimatedTotal = TimeSpan.FromMinutes(1),
        };

        var data = RttChartDataBuilder.FromRun(snapshot);

        data.Seconds.Should().BeEmpty();
        data.P50Ms.Should().BeEmpty();
        data.TotalSeconds.Should().Be(60);
    }

    [Fact]
    public void RttFromRun_NeverAveragesPercentiles()
    {
        var snapshot = SnapshotBuilder.CommissionCompleted(s_peer);

        var data = RttChartDataBuilder.FromRun(snapshot);

        var delivered = snapshot.RttSeconds.Select(s => s.P50Ms!.Value).ToList();
        data.P50Ms.Should().OnlyContain(p50 => delivered.Contains(p50), "each point is an interval's own p50 (G3)");
        data.P50Ms.Should().HaveCount(delivered.Count);
    }

    [Fact]
    public void RttFromRun_SecondWithoutReceivedProbes_IsNotAPoint()
    {
        var empty = SnapshotBuilder.Second(1, 0, 0, 0, lost: 50) with { MinMs = null, P50Ms = null, MaxMs = null };
        var snapshot = SnapshotBuilder.ForProfile(s_peer, ProfileKind.Latency, running: false) with
        {
            RttSeconds = [SnapshotBuilder.Second(0, 12, 11, 13), empty],
        };

        var data = RttChartDataBuilder.FromRun(snapshot);

        data.Seconds.Should().Equal(0);
        data.LostAtSeconds.Should().Equal(1);
    }

    [Fact]
    public void ThroughputFromRun_BytesPerSecond_ToMbpsAndOmitFlags()
    {
        var snapshot = SnapshotBuilder.ForProfile(s_peer, ProfileKind.Throughput, running: false) with
        {
            ThroughputSeconds =
            [
                SnapshotBuilder.Throughput(TestDirection.InitiatorToResponder, 0, 25_000_000, omit: true),
                SnapshotBuilder.Throughput(TestDirection.InitiatorToResponder, 1, 50_000_000),
                SnapshotBuilder.Throughput(TestDirection.ResponderToInitiator, 0, 12_500_000, omit: true),
                SnapshotBuilder.Throughput(TestDirection.ResponderToInitiator, 1, 49_875_000),
            ],
        };

        var data = ThroughputChartDataBuilder.FromRun(snapshot, 400);

        data.ForwardSeconds.Should().Equal(0, 1);
        data.ForwardMbps.Should().Equal(200, 400);
        data.ForwardIsOmit.Should().Equal(true, false);
        data.ReverseSeconds.Should().Equal([2.0, 3.0], "the reverse direction follows the forward one");
        data.ReverseMbps.Should().Equal(100, 399);
        data.ReverseIsOmit.Should().Equal(true, false);
        data.RateMbps.Should().Be(400);
        data.TotalSeconds.Should().Be(24, "2 x (10 s + 2 s warm-up)");
    }

    [Fact]
    public void ThroughputFromRun_NoSeconds_EmptySeriesNoRate()
    {
        var snapshot = SnapshotBuilder.ForProfile(s_peer, ProfileKind.Throughput, running: true) with { ThroughputSeconds = [] };

        var data = ThroughputChartDataBuilder.FromRun(snapshot, null);

        data.ForwardSeconds.Should().BeEmpty();
        data.ReverseSeconds.Should().BeEmpty();
        data.RateMbps.Should().BeNull();
    }
}
