using System.Buffers.Binary;
using NetworkTester.Engine.Runners.TcpConnect;
using NetworkTester.Protocol.Probes;

namespace NetworkTester.Engine.Tests.Runners;

public sealed class StreamHelloTests
{
    [Fact]
    public void TryParse_ValidHello_ReturnsTokenIndexPurpose()
    {
        var token = SessionToken.NewRandom();
        var key = new byte[ProbeMac.KeyLength];
        key[0] = 7;
        var hello = TcpDataPortTests.Hello(token, key, StreamHello.PurposeThroughputForward, index: 0x0102_0304);

        StreamHello.TryParse(hello, out var parsedToken, out var index, out var purpose).Should().BeTrue();
        parsedToken.Should().Be(token);
        index.Should().Be(0x0102_0304u, "big-endian (P-12.4)");
        hello[16].Should().Be(0x01);
        purpose.Should().Be(StreamHello.PurposeThroughputForward);
        using var mac = new ProbeMac(key);
        StreamHello.Verify(hello, mac).Should().BeTrue();
        hello[30] ^= 1;
        StreamHello.Verify(hello, mac).Should().BeFalse();
    }

    [Fact]
    public void Write_ThenTryParse_RoundTrips()
    {
        var token = SessionToken.NewRandom();
        var key = new byte[ProbeMac.KeyLength];
        key[5] = 9;
        using var mac = new ProbeMac(key);
        var hello = new byte[StreamHello.Length];

        StreamHello.Write(hello, token, 3, StreamHello.PurposeThroughputReverse, mac);

        hello.Should().Equal(TcpDataPortTests.Hello(token, key, StreamHello.PurposeThroughputReverse, index: 3), "the P-12.4 layout, byte for byte");
        StreamHello.TryParse(hello, out var parsedToken, out var index, out var purpose).Should().BeTrue();
        (parsedToken, index, purpose).Should().Be((token, 3u, StreamHello.PurposeThroughputReverse));
        StreamHello.Verify(hello, mac).Should().BeTrue();
    }

    [Theory]
    [InlineData(31, 2u)]
    [InlineData(32, 0u)]
    [InlineData(32, 4u)]
    public void TryParse_WrongLengthOrPurpose_IsFalse(int length, uint purpose)
    {
        var hello = new byte[length];
        if (length >= 24)
        {
            BinaryPrimitives.WriteUInt32BigEndian(hello.AsSpan(20), purpose);
        }

        StreamHello.TryParse(hello, out _, out _, out _).Should().BeFalse();
    }
}
