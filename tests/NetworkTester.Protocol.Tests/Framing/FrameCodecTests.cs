using System.Buffers.Binary;
using System.Text.Json;
using NetworkTester.Protocol.Framing;
using NetworkTester.Protocol.Messages;
using NetworkTester.Protocol.Serialization;
using NetworkTester.Protocol.Tests.Support;

namespace NetworkTester.Protocol.Tests.Framing;

public sealed class FrameCodecTests
{
    [Fact]
    public async Task FrameCodec_ReadAsync_ZeroLength_ThrowsFrameTooLarge()
    {
        var act = async () => await FrameCodec.ReadAsync(new MemoryStream(new byte[4]), CancellationToken.None);

        (await act.Should().ThrowAsync<FrameTooLargeException>()).Which.Length.Should().Be(0);
    }

    [Fact]
    public async Task FrameCodec_ReadAsync_LengthAboveLimit_ThrowsBeforeReadingBody()
    {
        var head = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(head, FrameCodec.MaxFrameBytes + 1);

        var act = async () => await FrameCodec.ReadAsync(new MemoryStream(head), CancellationToken.None);

        (await act.Should().ThrowAsync<FrameTooLargeException>()).Which.Length.Should().Be(FrameCodec.MaxFrameBytes + 1);
    }

    [Fact]
    public async Task FrameCodec_WriteAsync_EnvelopeOverLimit_ThrowsAndWritesNothing()
    {
        var envelope = MessageSerializer.Wrap(MessageTypes.Error, new ErrorBody("BadMessage"), null, 1);
        using var document = JsonDocument.Parse("{\"detail\":\"" + new string('x', FrameCodec.MaxFrameBytes) + "\"}");
        var huge = envelope with { Body = document.RootElement.Clone() };
        using var stream = new MemoryStream();

        var act = async () => await FrameCodec.WriteAsync(stream, huge, CancellationToken.None);

        await act.Should().ThrowAsync<FrameTooLargeException>();
        stream.Length.Should().Be(0);
    }

    [Fact]
    public async Task FrameCodec_ReadAsync_TruncatedHeaderOrBody_ThrowsEndOfStream()
    {
        var frame = FrameBytes.Of(GoldenFrames.Named("Ping").Wrap());

        var header = async () => await FrameCodec.ReadAsync(new MemoryStream(frame[..2]), CancellationToken.None);
        var body = async () => await FrameCodec.ReadAsync(new MemoryStream(frame[..(4 + ((frame.Length - 4) / 2))]), CancellationToken.None);

        await header.Should().ThrowAsync<EndOfStreamException>();
        await body.Should().ThrowAsync<EndOfStreamException>();
    }

    [Fact]
    public async Task FrameCodec_ReadAsync_CleanEofBetweenFrames_ReturnsNull()
    {
        var stream = new MemoryStream(FrameBytes.Of(GoldenFrames.Named("Ping").Wrap()));

        (await FrameCodec.ReadAsync(stream, CancellationToken.None)).Should().NotBeNull();
        (await FrameCodec.ReadAsync(stream, CancellationToken.None)).Should().BeNull();
    }

    [Fact]
    public async Task FrameCodec_ReadAsync_GarbageJson_ThrowsJsonException()
    {
        var act = async () => await FrameCodec.ReadAsync(new MemoryStream(FrameBytes.OfJson("{\"type\":\"Ping\",")), CancellationToken.None);

        await act.Should().ThrowAsync<JsonException>();
    }

    [Theory]
    [InlineData("{\"type\":\"Ping\",\"v\":1,\"runId\":null,\"seq\":0,\"body\":{\"reply\":false}}")]
    [InlineData("{\"type\":\"\",\"v\":1,\"runId\":null,\"seq\":1,\"body\":{\"reply\":false}}")]
    [InlineData("{\"type\":\"Ping\",\"v\":0,\"runId\":null,\"seq\":1,\"body\":{\"reply\":false}}")]
    [InlineData("{\"type\":\"Ping\",\"v\":1,\"runId\":null,\"seq\":1,\"body\":[]}")]
    public async Task FrameCodec_ReadAsync_EnvelopeSeqZeroOrEmptyType_ThrowsInvalidData(string json)
    {
        var act = async () => await FrameCodec.ReadAsync(new MemoryStream(FrameBytes.OfJson(json)), CancellationToken.None);

        await act.Should().ThrowAsync<InvalidDataException>();
    }

    [Fact]
    public async Task FrameCodec_ReadAsync_BodySurvivesBufferReuse()
    {
        var hello = FrameBytes.Of(GoldenFrames.Named("Hello").Wrap());
        var helloAck = FrameBytes.Of(GoldenFrames.Named("HelloAck").Wrap());
        var stream = new MemoryStream([.. hello, .. helloAck]);

        var first = await FrameCodec.ReadAsync(stream, CancellationToken.None);
        var second = await FrameCodec.ReadAsync(stream, CancellationToken.None);

        second.Should().NotBeNull();
        MessageSerializer.Unwrap<HelloBody>(first!).DeviceName.Should().Be(GoldenValues.LocalName);
        FrameBytes.Of(first!).Should().Equal(hello);
    }

    [Fact]
    public async Task FrameCodec_WriteAsync_IssuesOneWrite()
    {
        using var stream = new CountingStream();

        await FrameCodec.WriteAsync(stream, GoldenFrames.Named("Hello").Wrap(), CancellationToken.None);

        stream.Writes.Should().Be(1);
    }

    [Fact]
    public void FrameCodec_EnsureSeqIncreasing_EqualOrLower_Throws()
    {
        var equal = () => FrameCodec.EnsureSeqIncreasing(5, 5);
        var lower = () => FrameCodec.EnsureSeqIncreasing(5, 4);
        var next = () => FrameCodec.EnsureSeqIncreasing(5, 6);

        equal.Should().Throw<InvalidDataException>();
        lower.Should().Throw<InvalidDataException>();
        next.Should().NotThrow();
    }

    [Fact]
    public void Envelope_OutsideARun_WritesRunIdNull()
    {
        var payload = FrameBytes.Payload(FrameBytes.Of(GoldenFrames.Named("Ping").Wrap()));

        payload.Should().StartWith("{\"type\":\"Ping\",\"v\":1,\"runId\":null,\"seq\":5,\"body\":");
    }
}
