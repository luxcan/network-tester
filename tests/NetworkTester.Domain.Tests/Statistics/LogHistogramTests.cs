using NetworkTester.Domain.Statistics;

namespace NetworkTester.Domain.Tests.Statistics;

public class LogHistogramTests
{
    private static LogHistogram Of(IEnumerable<long> valuesUs)
    {
        var histogram = new LogHistogram();
        foreach (var value in valuesUs)
        {
            histogram.Record(value);
        }

        return histogram;
    }

    [Fact]
    public void BucketIndex_ExactBelow2048_AndContinuousAbove()
    {
        LogHistogram.BucketIndex(1).Should().Be(1);
        LogHistogram.BucketIndex(2047).Should().Be(2047);
        LogHistogram.BucketIndex(2048).Should().Be(2048);
        LogHistogram.BucketIndex(4095).Should().Be(3071);
        LogHistogram.BucketIndex(4096).Should().Be(3072);
        LogHistogram.BucketIndex(LogHistogram.MaxValueUs).Should().BeLessThan(LogHistogram.BucketCount);
    }

    [Fact]
    public void BucketMidpoint_IsLowerBoundPlusHalfWidth()
    {
        LogHistogram.BucketMidpointUs(100).Should().Be(100.5);
        LogHistogram.BucketMidpointUs(2048).Should().Be(2049);
        LogHistogram.BucketMidpointUs(3072).Should().Be(4098);
    }

    [Fact]
    public void ValueAtPercentile_WithinPointOnePercent()
    {
        var random = new Random(20260302);
        var values = Enumerable.Range(0, 100_000)
            .Select(_ => (long)Math.Exp(random.NextDouble() * Math.Log(10_000_000)))
            .Select(v => Math.Max(1, v))
            .ToArray();
        var histogram = Of(values);
        var sorted = values.Select(v => (double)v).Order().ToArray();

        foreach (var p in new[] { 50.0, 95.0, 99.0 })
        {
            var exact = Percentiles.NearestRank(sorted, p);
            histogram.ValueAtPercentile(p)!.Value.Should().BeApproximately(exact, exact * 0.001 + 0.5, $"p{p}");
        }
    }

    [Fact]
    public void Merge_EqualsRecordingAll()
    {
        var random = new Random(7);
        var minutes = Enumerable.Range(0, 60)
            .Select(_ => Enumerable.Range(0, 600).Select(_ => (long)random.Next(1, 500_000)).ToArray())
            .ToArray();
        var merged = new LogHistogram();
        foreach (var minute in minutes)
        {
            merged.Merge(LogHistogram.FromBytes(Of(minute).ToBytes()));
        }

        merged.ToBytes().Should().Equal(Of(minutes.SelectMany(m => m)).ToBytes());
        merged.TotalCount.Should().Be(36_000);
    }

    [Fact]
    public void HourlyP95_FromMergedMinutes_NotAverageOfMinuteP95s()
    {
        // 59 quiet minutes at 10 ms and one minute at 500 ms: the hour's p95 stays 10 ms,
        // while the mean of the minute p95s reads about 18 ms.
        var minutes = Enumerable.Range(0, 60)
            .Select(m => Of(Enumerable.Repeat(m == 59 ? 500_000L : 10_000L, 600)))
            .ToArray();
        var merged = new LogHistogram();
        foreach (var minute in minutes)
        {
            merged.Merge(minute);
        }

        var hourly = merged.ValueAtPercentile(95)!.Value;
        var averageOfP95s = minutes.Average(m => m.ValueAtPercentile(95)!.Value);

        hourly.Should().BeApproximately(10_000, 10);
        averageOfP95s.Should().BeGreaterThan(18_000);
    }

    [Fact]
    public void ToBytes_GoldenBytes()
    {
        var histogram = new LogHistogram();
        histogram.Record(1, 3);
        histogram.Record(2048);

        histogram.ToBytes().Should().Equal(0x02, 0x01, 0x03, 0x80, 0x10, 0x01);
        new LogHistogram().ToBytes().Should().Equal(0x00);
    }

    [Fact]
    public void FromBytes_RoundTrips()
    {
        var histogram = Of([5, 5, 70_000, 1_000_000_000]);

        var copy = LogHistogram.FromBytes(histogram.ToBytes());

        copy.TotalCount.Should().Be(4);
        copy.ToBytes().Should().Equal(histogram.ToBytes());
        LogHistogram.FromBytes([0x00]).TotalCount.Should().Be(0);
    }

    [Theory]
    [InlineData(new byte[] { })]
    [InlineData(new byte[] { 0x02, 0x01, 0x03, 0x80 })]
    [InlineData(new byte[] { 0x02, 0x05, 0x01, 0x03, 0x01 })]
    [InlineData(new byte[] { 0x01, 0x05, 0x00 })]
    [InlineData(new byte[] { 0x01, 0x00, 0x01 })]
    [InlineData(new byte[] { 0x01, 0x05, 0x01, 0xFF })]
    [InlineData(new byte[] { 0x01, 0xFF, 0xFF, 0x7F, 0x01 })]
    [InlineData(new byte[] { 0x80, 0x80, 0x80, 0x80, 0x80, 0x80, 0x80, 0x80, 0x80, 0x80, 0x01 })]
    [InlineData(new byte[] { 0x01, 0x05, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0x02 })]
    public void FromBytes_TruncatedOrDescending_ThrowsFormatException(byte[] bytes)
    {
        var read = () => LogHistogram.FromBytes(bytes);

        read.Should().Throw<FormatException>();
    }

    [Fact]
    public void MergeBytes_EqualsMergingTheDecodedHistogram()
    {
        var accumulator = Of([500, 3_000]);
        var expected = Of([500, 3_000]);
        var minute = Of([500, 70_000, 70_000]);

        accumulator.MergeBytes(minute.ToBytes());
        expected.Merge(minute);

        accumulator.TotalCount.Should().Be(5);
        accumulator.ToBytes().Should().Equal(expected.ToBytes());
    }

    [Fact]
    public void MergeBytes_Malformed_ThrowsAndLeavesTheHistogramUnchanged()
    {
        var accumulator = Of([500]);
        var before = accumulator.ToBytes();

        var merge = () => accumulator.MergeBytes([0x02, 0x05, 0x01, 0x03, 0x01]);

        merge.Should().Throw<FormatException>();
        accumulator.ToBytes().Should().Equal(before);
    }

    [Fact]
    public void Record_ClampsZeroAndHuge()
    {
        var histogram = Of([0, 10_000_000_000]);

        histogram.ValueAtPercentile(1).Should().Be(1.5);
        LogHistogram.BucketIndex(10_000_000_000).Should().Be(LogHistogram.BucketIndex(LogHistogram.MaxValueUs));
        LogHistogram.BucketIndex(-5).Should().Be(1);
    }

    [Fact]
    public void Empty_ValueIsNull_GatedIsNone_ThenTooFew()
    {
        var histogram = new LogHistogram();

        histogram.ValueAtPercentile(95).Should().BeNull();
        histogram.GatedValueAtPercentile(95).Should().Be(PercentileValue.None);
        histogram.Record(1_000, 60);
        histogram.GatedValueAtPercentile(95).Should().Be(PercentileValue.TooFew);
        histogram.GatedValueAtPercentile(50).Should().Be(PercentileValue.Of(1_000.5));
    }
}
