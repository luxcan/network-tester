using System.Text;
using NetworkTester.Tests.Shared;
using Xunit.Sdk;

namespace NetworkTester.App.Tests.Support;

/// <summary>Self-tests of the golden helper (T-8) against the harness goldens under <c>Golden/Harness/</c>.</summary>
public sealed class GoldenTests
{
    private const string BinaryGolden = "Golden/Harness/Sample.bin";
    private const string TextGolden = "Golden/Harness/Sample.txt";
    private const string JsonTwin = "Golden/Harness/Sample.json";
    private const string SourceFolder = "tests/NetworkTester.App.Tests/";
    private const string SampleText = "HQ\r\nBranch-02\r\n";

    [Fact]
    public void AssertMatches_IdenticalBytes_Passes()
    {
        var act = () => Golden.AssertMatches(BinaryGolden, SampleBytes());

        act.Should().NotThrow();
    }

    [Fact]
    public void AssertMatches_OneByteDiffers_MessageNamesOffsetAndHex()
    {
        var actual = SampleBytes();
        actual[20] = 0xFF;

        var act = () => Golden.AssertMatches(BinaryGolden, actual);

        act.Should().Throw<XunitException>()
            .WithMessage("*first difference at offset 20 (0x00000014)*")
            .WithMessage("*expected: 00000010: 10 11 12 13 14 15*")
            .WithMessage("*actual:   00000010: 10 11 12 13 FF 15*");
    }

    [Fact]
    public void AssertMatches_ActualShorter_ReportsLengths()
    {
        var act = () => Golden.AssertMatches(BinaryGolden, SampleBytes().AsSpan(0, 31));

        act.Should().Throw<XunitException>().WithMessage("*offset 31*expected length 32, actual length 31*");
    }

    [Fact]
    public void AssertMatchesText_SameCrlfText_Passes()
    {
        var act = () => Golden.AssertMatchesText(TextGolden, SampleText);

        act.Should().NotThrow();
        Golden.ReadText(TextGolden).Should().Be(SampleText);
    }

    [Fact]
    public void AssertMatchesText_LfVersusCrlf_Fails()
    {
        var act = () => Golden.AssertMatchesText(TextGolden, SampleText.Replace("\r\n", "\n", StringComparison.Ordinal));

        act.Should().Throw<XunitException>().WithMessage("*offset 2*");
    }

    [Fact]
    public void ReadBytes_MissingGolden_FailsNamingPath()
    {
        var act = () => Golden.ReadBytes("Golden/Harness/Nope.bin");

        act.Should().Throw<XunitException>().WithMessage("golden missing: *Nope.bin");
    }

    [Fact(Skip = "Opt-in: un-skip locally to rewrite goldens")]
    public void Golden_Regenerate_Harness()
    {
        Golden.Write(SourceFolder + BinaryGolden, SampleBytes());
        Golden.Write(SourceFolder + TextGolden, new UTF8Encoding(false).GetBytes(SampleText));
        Golden.Write(SourceFolder + JsonTwin, new UTF8Encoding(false).GetBytes(SampleJson(SampleBytes())));
    }

    [Fact]
    public void JsonTwin_DescribesTheBinaryGolden()
    {
        var act = () => Golden.AssertMatchesText(JsonTwin, SampleJson(Golden.ReadBytes(BinaryGolden)));

        act.Should().NotThrow("every .bin golden has a pretty-printed .json twin for review (T-8)");
    }

    private static byte[] SampleBytes() => [.. Enumerable.Range(0, 32).Select(i => (byte)i)];

    private static string SampleJson(byte[] bytes) =>
        "{\r\n  \"bytes\": [ " + string.Join(", ", bytes) + " ]\r\n}\r\n";
}
