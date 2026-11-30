using NetworkTester.Platform.Windows.Network;

namespace NetworkTester.Engine.Tests.PlatformWindows.Network;

public sealed class IpStatisticsReaderTests
{
    [Fact]
    public void Delta_CounterWrapped_IsSmallPositive()
    {
        IpStatisticsReader.Delta(uint.MaxValue - 2, 4).Should().Be(7, "32-bit counters wrap: max − 2 → 4 is 7 increments");
        IpStatisticsReader.Delta(10, 15).Should().Be(5);
        IpStatisticsReader.Delta(15, 15).Should().Be(0);
    }

    [Theory]
    [InlineData(5, 1_000, 0.5)]
    [InlineData(0, 0, 0)]
    [InlineData(3, 0, 0)]
    public void RetransmitPercent_OfSegmentsSent(long retransmitted, long sent, double expected)
    {
        IpStatisticsReader.RetransmitPercent(retransmitted, sent).Should().BeApproximately(expected, 1e-9);
    }

    [Fact]
    public void Deltas_ThisPc_SameReadIsZeroThenNonNegative()
    {
        var reader = new IpStatisticsReader();

        var first = reader.Read();
        IpStatisticsReader.Deltas(first, first).Should().Be((0L, 0.0), "the first read is the baseline");
        var (drops, retransmitPct) = IpStatisticsReader.Deltas(first, reader.Read());
        drops.Should().BeGreaterThanOrEqualTo(0);
        retransmitPct.Should().BeInRange(0, 100);
    }
}
