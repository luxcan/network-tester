using System.Windows;
using NetworkTester.App.Controls;

namespace NetworkTester.App.Tests.Controls;

public sealed class SparklineTests
{
    private static readonly Size s_default = new(100, 18);

    [Fact]
    public void PointsFor_RisingValues_SpanTheWidthBottomToTop()
    {
        var points = Sparkline.PointsFor([0, 5, 10], maximum: null, s_default);

        points.Should().HaveCount(3);
        points[0].Should().Be(new Point(0.75, 17.25), "the smallest value sits on the bottom edge, inset by half the stroke");
        points[2].Should().Be(new Point(99.25, 0.75), "the largest value reaches the top when Maximum is null");
        points[1].X.Should().BeApproximately(50, 0.001);
    }

    [Fact]
    public void PointsFor_FixedMaximum_ClampsAboveIt()
    {
        var points = Sparkline.PointsFor([50, 200], maximum: 100, s_default);

        points[0].Y.Should().BeApproximately(9, 0.001);
        points[1].Y.Should().Be(0.75);
    }

    [Theory]
    [InlineData(new double[0])]
    [InlineData(new[] { 3.0 })]
    [InlineData(new[] { double.NaN, 4.0 })]
    public void PointsFor_FewerThanTwoFiniteValues_DrawsNothing(double[] values)
    {
        Sparkline.PointsFor(values, null, s_default).Should().BeEmpty();
    }
}
