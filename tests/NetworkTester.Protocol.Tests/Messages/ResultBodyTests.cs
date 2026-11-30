using System.Text.Json;
using NetworkTester.Domain.Specs;
using NetworkTester.Protocol.Framing;
using NetworkTester.Protocol.Messages;
using NetworkTester.Protocol.Serialization;
using NetworkTester.Protocol.Tests.Support;

namespace NetworkTester.Protocol.Tests.Messages;

public sealed class ResultBodyTests
{
    private const long OneSecondNs = 1_000_000_000;

    [Fact]
    public async Task ResultBody_MaxProbesPerChunk_FitsInOneFrame()
    {
        var chunk = WorstCase(ResultBody.MaxProbesPerChunk);
        chunk.Responder.ReceiveTimesNs.Should().HaveCount(5 * ResultBody.MaxProbesPerChunk, "about 1 s deltas are 5-byte varints");
        using var stream = new MemoryStream();

        await FrameCodec.WriteAsync(stream, MessageSerializer.Wrap(MessageTypes.Result, chunk, GoldenValues.TestRunId, 9), CancellationToken.None);

        stream.Length.Should().BeLessThanOrEqualTo(4 + FrameCodec.MaxFrameBytes);
        JsonSerializer.SerializeToUtf8Bytes(WorstCase(10_000), ProtocolJsonContext.Default.ResultBody).Length
            .Should().BeGreaterThan(FrameCodec.MaxFrameBytes, "10,000 probes would overflow the frame (G11)");
    }

    private static ResultBody WorstCase(int probes)
    {
        var bitmap = new byte[ResultEncoding.BitmapLength(probes)];
        var times = new long[probes];
        for (var i = 0; i < probes; i++)
        {
            ResultEncoding.SetReceived(bitmap, i);
            times[i] = (i + 1) * OneSecondNs;
        }

        var responder = new ResultResponderDto(probes, bitmap, ResultEncoding.EncodeReceiveTimes(times), uint.MaxValue - 5, 64, 0);
        return new ResultBody(TestKind.UdpEcho, responder, [], Chunk: 0, Last: true);
    }
}
