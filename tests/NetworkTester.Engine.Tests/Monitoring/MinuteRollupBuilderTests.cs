using NetworkTester.Domain;
using NetworkTester.Domain.Devices;
using NetworkTester.Domain.Latency;
using NetworkTester.Domain.Samples;
using NetworkTester.Domain.Statistics;
using NetworkTester.Engine.Monitoring;
using NetworkTester.Engine.Tests.Support.Monitoring;
using NetworkTester.Protocol.Messages;
using NetworkTester.Tests.Shared;

namespace NetworkTester.Engine.Tests.Monitoring;

/// <summary>Monitoring minutes (M-11, M-22, PRP 14 G3-G7): direction split, late threshold, merge, merged percentiles.</summary>
public sealed class MinuteRollupBuilderTests
{
    private static readonly DeviceId s_peer = new(Guid.Parse("33333333-3333-3333-3333-333333333333"));
    private static readonly DateTimeOffset s_minute = TestTimes.Start;

    private static DateTimeOffset Hour => new(2026, 1, 15, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void MinuteRollupBuilder_ResponderBitmap_SplitsLossByDirection()
    {
        var builder = NewBuilder();
        var segment = builder.StartSegment();
        int[] forward = [5, 6, 7];
        int[] reverse = [100, 200];
        Add(builder, segment, MonitoringSamples.Run(600, 10, lost: i => forward.Contains(i) || reverse.Contains(i)));

        // The responder's chunk 0: every seq but the three that never reached it.
        builder.AddResponderChunk(segment, 1_000, Bitmap(600, missing: forward), s_minute.AddMinutes(1));
        var rollup = builder.TakeFinished(s_minute.AddMinutes(1).AddSeconds(4)).Should().ContainSingle().Subject;

        rollup.Sent.Should().Be(600);
        rollup.Received.Should().Be(595);
        rollup.LostForward.Should().Be(3, "missing at the responder: lost on the way there");
        rollup.LostReverse.Should().Be(2, "in the responder's set but no echo: lost on the way back");
        rollup.MinuteUtc.Should().Be(s_minute);
    }

    [Fact]
    public void MinuteRollupBuilder_ChunkMissing_WritesDirectionUnknown()
    {
        var builder = NewBuilder();
        var segment = builder.StartSegment();
        Add(builder, segment, MonitoringSamples.Run(600, 10, lost: i => i is 10 or 11));

        builder.TakeFinished(s_minute.AddMinutes(1).AddSeconds(4)).Should().BeEmpty("the responder's chunk may still come (up to 10 s)");
        builder.TakeFinished(s_minute.AddMinutes(1).AddSeconds(13.9)).Should().BeEmpty();
        var rollup = builder.TakeFinished(s_minute.AddMinutes(1).AddSeconds(14)).Should().ContainSingle().Subject;

        rollup.Sent.Should().Be(600);
        rollup.Received.Should().Be(598, "the counts are exact either way (§8 Q3)");
        rollup.LostForward.Should().BeNull("which way the two were lost is unknown");
        rollup.LostReverse.Should().BeNull();
    }

    [Fact]
    public void MinuteRollupBuilder_NoLoss_NeedsNoChunk()
    {
        var builder = NewBuilder();
        Add(builder, builder.StartSegment(), MonitoringSamples.Run(600, 10));

        var rollup = builder.TakeFinished(s_minute.AddMinutes(1).AddSeconds(4)).Should().ContainSingle().Subject;

        rollup.LostForward.Should().Be(0);
        rollup.LostReverse.Should().Be(0);
    }

    [Fact]
    public void MinuteRollupBuilder_SameMinuteTwice_MergesNotDuplicates()
    {
        var builder = NewBuilder();
        var earlier = IntervalAggregator.Minute(s_peer, s_minute, MonitoringSamples.Run(300, 10), 0, 0, underLoad: false, label: null);
        builder.Seed([earlier]);

        // A segment realigned after a restart sends the second half of the same minute.
        Add(builder, builder.StartSegment(), MonitoringSamples.Run(300, 10, fromNs: 30 * MonitoringSamples.NsPerSecond, firstSeq: 9_000));
        var rollup = builder.TakeFinished(s_minute.AddMinutes(1).AddSeconds(4)).Should().ContainSingle().Subject;

        rollup.MinuteUtc.Should().Be(s_minute);
        rollup.Sent.Should().Be(600, "the stored half and the new half are one minute (G5)");
        LogHistogram.FromBytes(rollup.HistogramBytes).TotalCount.Should().Be(600);
        rollup.IsHourly.Should().BeFalse();
    }

    [Fact]
    public void MinuteRollupBuilder_InFlightProbes_NotCountedBeforeLateThreshold()
    {
        var builder = NewBuilder();
        var segment = builder.StartSegment();
        Add(builder, segment, MonitoringSamples.Run(600, 10));
        builder.AddResponderChunk(segment, 1_000, Bitmap(600, missing: []), s_minute.AddMinutes(1));

        builder.TakeFinished(s_minute.AddMinutes(1).AddSeconds(2.9)).Should().BeEmpty("a probe sent at 59.9 s is in flight until 62.9 s (G4)");
        builder.TakeFinished(s_minute.AddMinutes(1).AddSeconds(3)).Should().BeEmpty("the runner reports the settled probes once a second");
        builder.OpenMinutes.Should().Be(1);
        builder.TakeFinished(s_minute.AddMinutes(1).AddSeconds(4)).Should().ContainSingle();
        builder.OpenMinutes.Should().Be(0);
    }

    [Fact]
    public void MinuteRollupBuilder_UnderLoadSpan_TagsOverlappedMinutesOnly()
    {
        var builder = NewBuilder();
        Add(builder, builder.StartSegment(), MonitoringSamples.Run(1_800, 10));
        builder.MarkUnderLoad(s_minute.AddSeconds(70));
        builder.EndUnderLoad(s_minute.AddSeconds(110));

        var minutes = builder.TakeFinished(s_minute.AddMinutes(3).AddSeconds(4));

        minutes.Select(m => m.UnderLoad).Should().Equal(false, true, false);
    }

    [Fact]
    public void MinuteRollups_MergedHistograms_GiveHourlyP95()
    {
        // Six minutes carry a 10 % burst at 80 ms: their own p95 is 80 ms, the hour's is not.
        var all = new List<double>();
        var minutes = new List<MinuteRollup>();
        for (var k = 0; k < 60; k++)
        {
            var values = Enumerable.Range(0, 600).Select(i => k < 6 && i % 10 == 0 ? 80.0 : 10.0 + (i * 0.01) + (k * 0.05)).ToList();
            all.AddRange(values);
            minutes.Add(new MinuteRollup(s_peer, Hour.AddMinutes(k), 600, 600, 0, 0, 10_000, MonitoringSamples.Histogram(values), 500, 0, false, null, false));
        }

        var hour = IntervalAggregator.MergeToHour(minutes);
        var mergedP95 = LogHistogram.FromBytes(hour.HistogramBytes).ValueAtPercentile(95)!.Value / 1_000;

        all.Sort();
        var exactP95 = Percentiles.NearestRank(all.ToArray(), 95);
        mergedP95.Should().BeApproximately(exactP95, exactP95 * 0.001, "merged histograms give the hour's p95 within 0.1 % (M-2.2)");
        var meanOfMinuteP95 = minutes.Average(m => LogHistogram.FromBytes(m.HistogramBytes).ValueAtPercentile(95)!.Value / 1_000);
        meanOfMinuteP95.Should().NotBeApproximately(exactP95, exactP95 * 0.05, "averaging percentiles is wrong, and the test shows it");
    }

    [Fact]
    public void MinuteRollups_OnePps_P95TooFewSamples()
    {
        var builder = NewBuilder();
        Add(builder, builder.StartSegment(), MonitoringSamples.Run(60, 1));
        var minute = builder.TakeFinished(s_minute.AddMinutes(1).AddSeconds(4)).Should().ContainSingle().Subject;

        var history = LinkHistoryBuilder.Build(s_peer, s_minute, s_minute.AddHours(1), [minute], [], null, "HQ", 1, isMeasuredHere: true);

        var point = history.Points.Should().ContainSingle().Subject;
        point.P95Ms.Should().BeNull("60 samples cannot give a p95 (M-3)");
        point.TooFewSamples.Should().BeTrue();
        point.P50Ms.Should().NotBeNull();
        history.Summary.P95.TooFewSamples.Should().BeTrue();
        history.MeasuredText.Should().Be("Measured from HQ · 1 pps · 72 B");
    }

    private static MinuteRollupBuilder NewBuilder() => new(
        s_peer, NetworkTesterDefaults.EchoLateThreshold, NetworkTesterDefaults.MonitoringSettleSlack, NetworkTesterDefaults.MonitoringChunkWait);

    private static void Add(MinuteRollupBuilder builder, int segment, IEnumerable<EchoSample> samples)
    {
        foreach (var sample in samples)
        {
            builder.Add(segment, sample, s_minute.AddTicks(sample.SendNs / TimeSpan.NanosecondsPerTick));
        }
    }

    private static byte[] Bitmap(int count, int[] missing)
    {
        var bitmap = new byte[ResultEncoding.BitmapLength(count)];
        for (var i = 0; i < count; i++)
        {
            if (!missing.Contains(i))
            {
                ResultEncoding.SetReceived(bitmap, i);
            }
        }

        return bitmap;
    }
}
