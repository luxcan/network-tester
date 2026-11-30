using NetworkTester.Engine.Runners.TcpThroughput;

namespace NetworkTester.Engine.Tests.Runners.TcpThroughput;

public sealed class ThroughputSenderTests
{
    [Theory]
    [InlineData(1, 10)]
    [InlineData(1_459, 400)]
    public void ChunkBytes_GrantedWriteBelowOneSegment_RaisedToOneSegment(int writeBytes, int rateMbps)
    {
        var depth = ThroughputSender.DepthBytes(ThroughputSender.RateBytesPerSecond(rateMbps));

        ThroughputSender.ChunkBytes(writeBytes, depth).Should().Be(1_460, "G2: a write is at least one segment, whatever was granted");
    }

    [Fact]
    public void ChunkBytes_WriteAboveDepth_CappedAtDepth()
    {
        var depth = ThroughputSender.DepthBytes(ThroughputSender.RateBytesPerSecond(400));

        ThroughputSender.ChunkBytes(128 * 1024, depth).Should().Be(100_000, "G2: 2 ms at 400 Mbit/s is smaller than a 128 KB write");
    }
}
