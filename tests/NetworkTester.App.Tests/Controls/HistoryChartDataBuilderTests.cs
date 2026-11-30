using NetworkTester.App.Controls;
using NetworkTester.App.Tests.Support;
using NetworkTester.Domain.Devices;
using NetworkTester.Engine.Monitoring;
using NetworkTester.Engine.Persistence;
using NetworkTester.Tests.Shared;

namespace NetworkTester.App.Tests.Controls;

/// <summary>Link detail's RTT history as chart data (U-10, PRP 19 G5): values as PRP 14 gave them, holes where gated, gaps labelled.</summary>
public sealed class HistoryChartDataBuilderTests
{
    private static readonly DeviceId s_peer = new(Guid.NewGuid());
    private static readonly DateTimeOffset s_from = TestTimes.Start.AddHours(-1);

    [Fact]
    public void FromHistory_GatedMinute_HasNoBandButKeepsP50()
    {
        var history = History(
            new LinkHistory.Point(s_from, 11.9, 12.4, 14.1, false, 600, 0, false, null),
            new LinkHistory.Point(s_from.AddMinutes(1), null, 12.6, null, true, 60, 1, true, null));

        var data = HistoryChartDataBuilder.FromHistory(history, [], TestTimes.Start);

        data.XIsWallClock.Should().BeTrue();
        data.BandLabel.Should().Be("p5–p95");
        data.AxisStartSeconds.Should().Be(s_from.ToUnixTimeSeconds());
        data.TotalSeconds.Should().Be(3600);
        data.P50Ms.Should().Equal(12.4, 12.6);
        data.BandLowMs[0].Should().Be(11.9);
        double.IsNaN(data.BandLowMs[1]).Should().BeTrue("a 1 pps minute is too few for p5 / p95: a hole, never interpolated (G5)");
        double.IsNaN(data.BandHighMs[1]).Should().BeTrue();
        data.LostAtSeconds.Should().Equal((double)s_from.AddMinutes(1).ToUnixTimeSeconds());
        data.UnderLoad.Should().Equal(((double)s_from.AddMinutes(1).ToUnixTimeSeconds(), (double)s_from.AddMinutes(2).ToUnixTimeSeconds()));
    }

    [Fact]
    public void FromHistory_OpenGapAndNotes_ClampedToNowWithMarkers()
    {
        var history = History() with
        {
            Gaps = [new Gap(1, s_peer, GapKind.Outage, s_from.AddMinutes(50), null, null)],
        };
        var note = new TimelineNote(1, s_peer, s_from.AddMinutes(10), s_from.AddMinutes(20), "Carrier maintenance", "a.lee");

        var data = HistoryChartDataBuilder.FromHistory(history, [note], TestTimes.Start);

        data.Gaps.Should().ContainSingle().Which.Should().Be(new RttChartGap(
            s_from.AddMinutes(50).ToUnixTimeSeconds(), TestTimes.Start.ToUnixTimeSeconds(), "Outage 10 min", IsOutage: true));
        data.Notes.Should().ContainSingle().Which.Should().Be(new RttChartNote(
            s_from.AddMinutes(10).ToUnixTimeSeconds(), s_from.AddMinutes(20).ToUnixTimeSeconds(), "Carrier maintenance"));
    }

    private static LinkHistory History(params LinkHistory.Point[] points) => new(s_peer, s_from, TestTimes.Start, TimeSpan.FromMinutes(1), points, [],
        FakeMonitoringService.EmptyTotals, "Measured from HQ · 10 pps · 72 B", IsMeasuredHere: true);
}
