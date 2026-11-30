using NetworkTester.Domain.Latency;
using NetworkTester.Domain.Statistics;
using Xunit.Abstractions;

namespace NetworkTester.Domain.Tests.Latency;

public class RttJitterEstimatorTests(ITestOutputHelper output)
{
    private const long IntervalNs = 20_000_000;

    private static long[] SendTimes(int count) => Enumerable.Range(0, count).Select(i => i * IntervalNs).ToArray();

    [Fact]
    public void WorkedExample_10_12_11_15()
    {
        double[] rtts = [10, 12, 11, 15];

        var series = RttJitterEstimator.Series(rtts);
        var summary = RttJitterEstimator.Compute(SendTimes(4), rtts, 0);

        series[0].Should().Be(0);
        series[1].Should().BeApproximately(0.125, 1e-12);
        series[2].Should().BeApproximately(0.1797, 1e-4);
        series[3].Should().BeApproximately(0.4185, 1e-4);
        summary.MeanMs!.Value.Should().BeApproximately(0.241, 1e-3);
        summary.WorstSecondMs!.Value.Should().BeApproximately(0.4185, 1e-4);
        summary.MeanAbsIpdvMs!.Value.Should().BeApproximately(7.0 / 3, 1e-12);
        summary.Pairs.Should().Be(3);
    }

    [Fact]
    public void SpikeInLastSecondOnly_WorstShowsIt_MeanDoesNot()
    {
        const int count = 3_000;
        var rtts = Enumerable.Range(0, count)
            .Select(i => i >= count - 50 ? (i % 2 == 0 ? 10.0 : 40.0) : 10 + (i % 2 == 0 ? 0.05 : -0.05))
            .ToArray();

        var summary = RttJitterEstimator.Compute(SendTimes(count), rtts, 0);

        output.WriteLine($"Review M2: mean J {summary.MeanMs:F3} ms, worst second {summary.WorstSecondMs:F3} ms");
        summary.WorstSecondMs!.Value.Should().BeGreaterThanOrEqualTo(5);
        summary.MeanMs!.Value.Should().BeLessThanOrEqualTo(1);
    }

    [Fact]
    public void FinalJIsNotTheHeadline()
    {
        var rtts = Enumerable.Range(0, 500).Select(i => i >= 490 ? (i % 2 == 0 ? 10.0 : 30.0) : 10.0).ToArray();

        var summary = RttJitterEstimator.Compute(SendTimes(rtts.Length), rtts, 0);
        var finalJ = RttJitterEstimator.Series(rtts)[^1];

        summary.MeanMs!.Value.Should().NotBeApproximately(finalJ, 0.1);
        summary.MeanMs.Value.Should().BeLessThan(finalJ / 10);
    }

    [Fact]
    public void OneValue_AllNull()
    {
        var summary = RttJitterEstimator.Compute([0], [12.0], 0);

        summary.Should().Be(new JitterSummary(null, null, null, PercentileValue.None, PercentileValue.None, 0));
        RttJitterEstimator.Series([12.0]).Should().Equal(0);
    }

    [Fact]
    public void IpdvP99_Below1000Pairs_TooFew()
    {
        var few = RttJitterEstimator.Compute(SendTimes(1_000), Enumerable.Repeat(10.0, 1_000).ToArray(), 0);
        var enough = RttJitterEstimator.Compute(SendTimes(1_001), Enumerable.Repeat(10.0, 1_001).ToArray(), 0);

        few.IpdvP99Ms.Should().Be(PercentileValue.TooFew);
        few.IpdvP1Ms.Should().Be(PercentileValue.TooFew);
        enough.IpdvP99Ms.Should().Be(PercentileValue.Of(0));
    }

    [Fact]
    public void Compute_LengthMismatch_Throws()
    {
        var act = () => RttJitterEstimator.Compute([0, 1], [10.0], 0);

        act.Should().Throw<ArgumentException>();
    }
}
