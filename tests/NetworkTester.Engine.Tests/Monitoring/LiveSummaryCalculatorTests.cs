using NetworkTester.Domain.Devices;
using NetworkTester.Domain.Latency;
using NetworkTester.Engine.Monitoring;
using NetworkTester.Engine.Tests.Support.Monitoring;
using NetworkTester.Tests.Shared;

namespace NetworkTester.Engine.Tests.Monitoring;

/// <summary>The Devices row's live values: the last 5 minutes from merged rollups (G6), stale after 2 min.</summary>
public sealed class LiveSummaryCalculatorTests
{
    private static readonly DeviceId s_peer = new(Guid.Parse("33333333-3333-3333-3333-333333333333"));

    [Fact]
    public void LiveSummaryCalculator_LastFiveMinutes_MergesHistogramsAndExcludesUnderLoadRtt()
    {
        var now = TestTimes.Start.AddMinutes(10).AddSeconds(5);
        List<MinuteRollup> rollups =
        [
            Minute(3, 20.0, sent: 600, received: 600, jitterUs: 9_000),
            Minute(5, 12.0, sent: 600, received: 594, jitterUs: 400),
            Minute(6, 12.0, sent: 600, received: 600, jitterUs: 400),
            Minute(7, 99.0, sent: 600, received: 600, jitterUs: 30_000, underLoad: true),
            Minute(8, 12.0, sent: 600, received: 600, jitterUs: 400),
            Minute(9, 12.0, sent: 600, received: 600, jitterUs: 400),
        ];
        var throughput = new LiveSummaryCalculator.LastThroughput(TestTimes.Start, 482, 471);

        var live = LiveSummaryCalculator.Compute(rollups, throughput, now, "HQ")!;

        live.RttP50Ms.Should().BeApproximately(12.0, 0.05, "the under-load minute is left out of RTT, and minute 3 is older than the last five");
        live.Sent.Should().Be(3_000, "five minutes of loss, the under-load one included");
        live.Lost.Should().Be(6);
        live.LossPercent.Should().BeApproximately(0.2, 1e-9);
        live.JitterMs.Should().BeApproximately(0.4, 1e-9, "the received-weighted mean of the minutes' means, under load left out");
        live.AsOfUtc.Should().Be(TestTimes.Start.AddMinutes(10), "the newest minute's end");
        live.IsStale.Should().BeFalse();
        live.LastForwardMbps.Should().Be(482);
        live.LastReverseMbps.Should().Be(471);
        live.MeasuredByDevice.Should().Be("HQ");
    }

    [Fact]
    public void LiveSummaryCalculator_NoRollupForThreeMinutes_IsStale()
    {
        var rollups = new[] { Minute(0, 12.0, sent: 600, received: 600, jitterUs: 400) };

        var fresh = LiveSummaryCalculator.Compute(rollups, null, TestTimes.Start.AddMinutes(2).AddSeconds(30), "HQ")!;
        var stale = LiveSummaryCalculator.Compute(rollups, null, TestTimes.Start.AddMinutes(4), "HQ")!;

        fresh.IsStale.Should().BeFalse("1 min 30 s since the minute ended");
        stale.IsStale.Should().BeTrue("3 min since the last rollup: never shown green (FEATURES 2.2)");
    }

    [Fact]
    public void LiveSummaryCalculator_NothingRecent_IsNull()
    {
        var old = new[] { Minute(0, 12.0, sent: 600, received: 600, jitterUs: 400) };

        LiveSummaryCalculator.Compute(old, null, TestTimes.Start.AddHours(1), "HQ").Should().BeNull();
    }

    private static MinuteRollup Minute(int minute, double rttMs, int sent, int received, long jitterUs, bool underLoad = false) => new(
        s_peer,
        TestTimes.Start.AddMinutes(minute),
        sent,
        received,
        sent - received,
        0,
        (long)(rttMs * 1_000),
        MonitoringSamples.Histogram(Enumerable.Repeat(rttMs, received)),
        jitterUs,
        0,
        underLoad,
        null,
        IsHourly: false);
}
