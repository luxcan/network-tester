using NetworkTester.Protocol.Framing;
using NetworkTester.Protocol.Messages;
using NetworkTester.Protocol.Tests.Support;
using NetworkTester.Tests.Shared;

namespace NetworkTester.Protocol.Tests.Goldens;

/// <summary>Every message is frozen byte for byte (protocol.md P-14); a red test here is a protocol change.</summary>
public sealed class GoldenFrameTests
{
    public static TheoryData<string> FrameNames => GoldenFrames.Names;

    [Fact]
    public async Task FrameCodec_GoldenHello_RoundTripsByteForByte()
    {
        var golden = Golden.ReadBytes(GoldenFrames.Named("Hello").BinPath);

        var envelope = await FrameCodec.ReadAsync(new MemoryStream(golden), CancellationToken.None);
        using var written = new MemoryStream();
        await FrameCodec.WriteAsync(written, envelope!, CancellationToken.None);

        Golden.AssertMatches(GoldenFrames.Named("Hello").BinPath, written.ToArray());
    }

    [Theory]
    [MemberData(nameof(FrameNames))]
    public void MessageSerializer_EveryType_MatchesGolden(string name)
    {
        var frame = GoldenFrames.Named(name);

        Golden.AssertMatches(frame.BinPath, FrameBytes.Of(frame.Wrap()));

        var read = FrameBytes.Read(Golden.ReadBytes(frame.BinPath));
        read.Type.Should().Be(frame.Type);
        read.RunId.Should().Be(frame.RunId);
        read.Seq.Should().Be(frame.Seq);
        var body = frame.Unwrap(read);
        if (frame.Body is StartBody)
        {
            body.Should().Be(frame.Body);
        }
        else
        {
            body.Should().BeEquivalentTo(frame.Body, options => options.RespectingRuntimeTypes().ComparingRecordsByMembers());
        }
    }

    [Theory]
    [MemberData(nameof(FrameNames))]
    public void GoldenFrames_JsonTwin_IsTheIndentedBinary(string name)
    {
        var frame = GoldenFrames.Named(name);

        Golden.AssertMatchesText(frame.JsonPath, FrameBytes.Twin(Golden.ReadBytes(frame.BinPath)));
    }

    [Fact]
    public void GoldenFrames_Folder_HoldsExactlyTheListedFiles()
    {
        var expected = GoldenFrames.All.Select(frame => frame.Name).Concat(GoldenProbes.Names)
            .SelectMany(name => new[] { name + ".bin", name + ".json" });

        var actual = Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "GoldenFrames")).Select(Path.GetFileName);

        GoldenFrames.All.Should().HaveCount(26);
        GoldenFrames.All.Select(frame => frame.Type).Distinct().Should().BeEquivalentTo(MessageTypes.All);
        actual.Should().BeEquivalentTo(expected);
    }
}
