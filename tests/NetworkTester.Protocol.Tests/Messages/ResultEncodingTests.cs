using NetworkTester.Protocol.Messages;

namespace NetworkTester.Protocol.Tests.Messages;

public sealed class ResultEncodingTests
{
    [Fact]
    public void ResultEncoding_ReceiveTimes_RoundTripIncludingReorderedNegativeDelta()
    {
        long[] times = [1_000_000_000, 1_020_000_000, 1_015_000_000, 1_060_000_000, long.MaxValue / 2, 0, -5];

        var encoded = ResultEncoding.EncodeReceiveTimes(times);

        ResultEncoding.DecodeReceiveTimes(encoded, times.Length).Should().Equal(times);
        ResultEncoding.EncodeReceiveTimes([]).Should().BeEmpty();
        ResultEncoding.DecodeReceiveTimes([], 0).Should().BeEmpty();
    }

    [Fact]
    public void ResultEncoding_ReceiveTimes_ExtremesRoundTripOrAreRefusedByBothSides()
    {
        long[] extremes = [long.MinValue, -1, long.MaxValue - 1, 0, long.MaxValue];

        ResultEncoding.DecodeReceiveTimes(ResultEncoding.EncodeReceiveTimes(extremes), extremes.Length).Should().Equal(extremes);

        var overflowingDelta = () => ResultEncoding.EncodeReceiveTimes([long.MinValue, long.MaxValue]);
        overflowingDelta.Should().Throw<ArgumentException>().WithParameterName("receiveNs");
    }

    [Fact]
    public void ResultEncoding_ReceiveTimes_AreZigZagDeltasFromThePrevious()
    {
        // 1 → zigzag 2; then 1 - 1 = 0 → 0; then 0 - 1 = -1 → zigzag 1; then 64 → zigzag 128 → 0x80 0x01.
        ResultEncoding.EncodeReceiveTimes([1, 1, 0, 64]).Should().Equal(0x02, 0x00, 0x01, 0x80, 0x01);
    }

    [Fact]
    public void ResultEncoding_DecodeTruncatedOrOverlongVarint_ThrowsInvalidData()
    {
        var truncated = () => ResultEncoding.DecodeReceiveTimes([0x80], 1);
        var tooFewBytes = () => ResultEncoding.DecodeReceiveTimes([0x02], 2);
        var overlong = () => ResultEncoding.DecodeReceiveTimes([0x80, 0x80, 0x80, 0x80, 0x80, 0x80, 0x80, 0x80, 0x80, 0x80, 0x01], 1);
        var tenthByteTooBig = () => ResultEncoding.DecodeReceiveTimes([0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0x02], 1);
        var leftover = () => ResultEncoding.DecodeReceiveTimes([0x02, 0x02], 1);
        var overflow = () => ResultEncoding.DecodeReceiveTimes(ResultEncoding.EncodeReceiveTimes([long.MaxValue]).Concat(ResultEncoding.EncodeReceiveTimes([1])).ToArray(), 2);

        truncated.Should().Throw<InvalidDataException>();
        tooFewBytes.Should().Throw<InvalidDataException>();
        overlong.Should().Throw<InvalidDataException>();
        tenthByteTooBig.Should().Throw<InvalidDataException>();
        leftover.Should().Throw<InvalidDataException>();
        overflow.Should().Throw<InvalidDataException>();
    }

    [Fact]
    public void ResultEncoding_Bitmap_LsbFirst()
    {
        var bitmap = new byte[ResultEncoding.BitmapLength(10)];

        ResultEncoding.SetReceived(bitmap, 0);
        ResultEncoding.SetReceived(bitmap, 9);

        bitmap.Should().Equal(0x01, 0x02);
        ResultEncoding.IsReceived(bitmap, 0).Should().BeTrue();
        ResultEncoding.IsReceived(bitmap, 1).Should().BeFalse();
        ResultEncoding.IsReceived(bitmap, 9).Should().BeTrue();
        ResultEncoding.BitmapLength(0).Should().Be(0);
        ResultEncoding.BitmapLength(8).Should().Be(1);
        ResultEncoding.BitmapLength(9).Should().Be(2);
        var outside = () => ResultEncoding.SetReceived(bitmap, 16);
        outside.Should().Throw<ArgumentOutOfRangeException>();
    }
}
