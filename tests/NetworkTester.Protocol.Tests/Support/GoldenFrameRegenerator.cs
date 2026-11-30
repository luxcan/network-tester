using NetworkTester.Tests.Shared;

namespace NetworkTester.Protocol.Tests.Support;

/// <summary>
/// The ONLY writer of <c>GoldenFrames/</c> (PRP 22 T-8, protocol.md P-14). A regenerated file is a protocol
/// change that needs a version decision: un-skip locally, run once, review every twin, skip again.
/// </summary>
public sealed class GoldenFrameRegenerator
{
    private const string SourceFolder = "tests/NetworkTester.Protocol.Tests/";

    [Fact(Skip = "Opt-in: un-skip locally to rewrite goldens")]
    public void Golden_Regenerate_Frames()
    {
        foreach (var frame in GoldenFrames.All)
        {
            var bytes = FrameBytes.Of(frame.Wrap());
            Golden.Write(SourceFolder + frame.BinPath, bytes);
            Golden.Write(SourceFolder + frame.JsonPath, System.Text.Encoding.UTF8.GetBytes(FrameBytes.Twin(bytes)));
        }

        foreach (var name in GoldenProbes.Names)
        {
            var bytes = GoldenProbes.Build(name);
            Golden.Write(SourceFolder + $"GoldenFrames/{name}.bin", bytes);
            Golden.Write(SourceFolder + $"GoldenFrames/{name}.json", System.Text.Encoding.UTF8.GetBytes(GoldenProbes.Describe(bytes)));
        }
    }
}
