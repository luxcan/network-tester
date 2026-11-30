using NetworkTester.Domain;
using NetworkTester.Engine.Monitoring;
using NetworkTester.Engine.Tests.Support.Monitoring;
using NetworkTester.Tests.Shared;

namespace NetworkTester.Engine.Tests.Monitoring;

/// <summary>M-22 Outage: ≥ 3 s of 100 % loss among SENT probes, start = first lost send, end = first answered send.</summary>
public sealed class OutageDetectorTests
{
    [Fact]
    public void OutageDetector_FiveSecondsTotalLoss_OpensAndClosesOutageGap()
    {
        var detector = new OutageDetector(10, NetworkTesterDefaults.OutageMinDuration);
        var samples = MonitoringSamples.Run(100, 10, lost: i => i is >= 20 and < 70);

        var events = Feed(detector, samples);

        events.Should().HaveCount(2);
        events[0].Opened.Should().BeTrue();
        events[0].AtUtc.Should().Be(TestTimes.Start.AddSeconds(2), "the first lost probe was sent at 2.0 s");
        events[1].Opened.Should().BeFalse();
        events[1].AtUtc.Should().Be(TestTimes.Start.AddSeconds(7), "the first answered probe after it was sent at 7.0 s");
        detector.IsOpen.Should().BeFalse();
    }

    [Fact]
    public void OutageDetector_TwoSecondsTotalLoss_NoOutage()
    {
        var detector = new OutageDetector(10, NetworkTesterDefaults.OutageMinDuration);

        var events = Feed(detector, MonitoringSamples.Run(100, 10, lost: i => i is >= 20 and < 40));

        events.Should().BeEmpty("20 lost at 10 pps is 2 s, under the 3 s of M-22");
    }

    [Fact]
    public void OutageDetector_ThreeLostAtOnePps_IsOutage()
    {
        var detector = new OutageDetector(1, NetworkTesterDefaults.OutageMinDuration);

        var events = Feed(detector, MonitoringSamples.Run(10, 1, lost: i => i is >= 4 and < 7));

        events.Select(e => e.Opened).Should().Equal(true, false);
        events[0].AtUtc.Should().Be(TestTimes.Start.AddSeconds(4));
        events[1].AtUtc.Should().Be(TestTimes.Start.AddSeconds(7));
    }

    [Fact]
    public void OutageDetector_ProbesNotSent_AreNotLoss()
    {
        var detector = new OutageDetector(10, NetworkTesterDefaults.OutageMinDuration);

        // 10 lost, then the host is suspended for 30 s (nothing is sent), then 10 more lost and the path answers again.
        var before = MonitoringSamples.Run(20, 10, lost: i => i >= 10);
        var after = MonitoringSamples.Run(20, 10, fromNs: 32 * MonitoringSamples.NsPerSecond, firstSeq: 1_020, lost: i => i < 10);
        var events = Feed(detector, [.. before, .. after]);

        events.Should().BeEmpty("only 2 s of SENT probes went unanswered; the 30 s without sends is not an outage");
    }

    [Fact]
    public void OutageDetector_StoppedDuringOutage_ClosesOneIntervalAfterLastLost()
    {
        var detector = new OutageDetector(10, NetworkTesterDefaults.OutageMinDuration);
        Feed(detector, MonitoringSamples.Run(60, 10, lost: i => i >= 10));

        var closed = detector.Close();

        closed.Should().NotBeNull();
        closed!.Value.Opened.Should().BeFalse();
        closed.Value.AtUtc.Should().Be(TestTimes.Start.AddSeconds(6), "the last lost probe went at 5.9 s");
    }

    private static List<OutageDetector.OutageEvent> Feed(OutageDetector detector, IEnumerable<Domain.Samples.EchoSample> samples)
    {
        var events = new List<OutageDetector.OutageEvent>();
        foreach (var sample in samples)
        {
            if (detector.Feed(sample, TestTimes.Start.AddTicks(sample.SendNs / TimeSpan.NanosecondsPerTick)) is { } e)
            {
                events.Add(e);
            }
        }

        return events;
    }
}
