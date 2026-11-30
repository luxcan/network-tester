using NetworkTester.Domain.Runs;
using NetworkTester.Domain.Samples;
using NetworkTester.Engine.Runs;
using NetworkTester.Tests.Shared;

namespace NetworkTester.Engine.Tests.Runs;

public sealed class HourlyChunkWriterTests
{
    [Fact]
    public void HourlyChunkWriter_SamplesAcrossHourBoundary_WritesTwoChunks()
    {
        var run = RunId.New();
        var start = TestTimes.Start;
        var writer = new HourlyChunkWriter<EchoSample>(run, SampleChunkKind.Echo, start, items => SampleChunkCodec.EncodeEcho([.. items]));

        var first = writer.Add([Sample(1), Sample(2)], start.AddMinutes(10));
        var second = writer.Add([Sample(3)], start.AddMinutes(59));
        var closed = writer.Add([Sample(4)], start.AddMinutes(61));
        var last = writer.Flush();

        first.Should().BeNull();
        second.Should().BeNull();
        closed.Should().NotBeNull();
        closed!.ChunkIndex.Should().Be(0);
        closed.Count.Should().Be(3);
        closed.StartUtc.Should().Be(start.AddMinutes(10));
        closed.EndUtc.Should().Be(start.AddMinutes(59));
        SampleChunkCodec.DecodeEcho(closed.Payload).Select(s => s.Seq).Should().Equal(1u, 2u, 3u);
        last!.ChunkIndex.Should().Be(1);
        last.Count.Should().Be(1);
        writer.Flush().Should().BeNull("nothing is left after a flush");
    }

    private static EchoSample Sample(uint seq) => new(seq, SizeClass.Small, 72, seq * 20_000_000L, null, null, null, EchoStatus.Lost, false, null);
}
