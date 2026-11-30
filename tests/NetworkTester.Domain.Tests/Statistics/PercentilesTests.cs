using NetworkTester.Domain.Statistics;

namespace NetworkTester.Domain.Tests.Statistics;

public class PercentilesTests
{
    private static double[] OneTo(int n) => Enumerable.Range(1, n).Select(i => (double)i).ToArray();

    [Fact]
    public void NearestRank_1000Values_P95IsX950_P99IsX990_P50IsX500()
    {
        var values = OneTo(1000);

        Percentiles.NearestRank(values, 95).Should().Be(950);
        Percentiles.NearestRank(values, 99).Should().Be(990);
        Percentiles.NearestRank(values, 50).Should().Be(500);
    }

    [Fact]
    public void NearestRank_EvenCount_P50IsLowerMiddle()
    {
        Percentiles.NearestRank(OneTo(20), 50).Should().Be(10);
    }

    [Fact]
    public void NearestRank_P999Of10000_IsX9990()
    {
        Percentiles.NearestRank(OneTo(10_000), 99.9).Should().Be(9_990);
    }

    [Fact]
    public void NearestRank_EmptyOrOutOfRange_Throws()
    {
        var empty = () => Percentiles.NearestRank([], 50);
        var zero = () => Percentiles.NearestRank(OneTo(3), 0);
        var above = () => Percentiles.NearestRank(OneTo(3), 100.1);

        empty.Should().Throw<ArgumentException>();
        zero.Should().Throw<ArgumentOutOfRangeException>();
        above.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void Gated_99Samples_P95TooFew_100Samples_P95Valued()
    {
        Percentiles.Gated(OneTo(99), 95).Should().Be(PercentileValue.TooFew);
        Percentiles.Gated(OneTo(100), 95).Should().Be(PercentileValue.Of(95));
    }

    [Fact]
    public void Gated_Empty_IsNone()
    {
        var value = Percentiles.Gated([], 95);

        value.Should().Be(PercentileValue.None);
        value.TooFewSamples.Should().BeFalse();
    }

    [Theory]
    [InlineData(50, 1)]
    [InlineData(10, 1)]
    [InlineData(90, 1)]
    [InlineData(95, 100)]
    [InlineData(5, 100)]
    [InlineData(99, 1_000)]
    [InlineData(1, 1_000)]
    [InlineData(99.9, 10_000)]
    public void MinSamplesFor_TableOfM3(double p, int expected)
    {
        Percentiles.MinSamplesFor(p).Should().Be(expected);
    }
}
