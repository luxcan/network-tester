using NetworkTester.Engine.Platform;
using NetworkTester.Platform.Windows.Network;

namespace NetworkTester.Engine.Tests.PlatformWindows.Network;

public sealed class LocalSystemInfoTests
{
    private const string English = """

        Protocol tcp Port Exclusion Ranges

        Start Port    End Port
        ----------    --------
              5357        5357
             47001       47001
             50000       50059     *

        * - Administered port exclusions.

        """;

    private const string German = """

        TCP-Portausschlussbereiche für Protokoll

        Startport    Endport
        ----------    --------
              5357        5357
             47001       47001
             50000       50059     *

        * - Verwaltete Portausschlüsse.

        """;

    private static readonly PortRange[] s_expected =
    [
        new(5357, 5357, IsUdp: false),
        new(47001, 47001, IsUdp: false),
        new(50000, 50059, IsUdp: false),
    ];

    [Theory]
    [InlineData(English)]
    [InlineData(German)]
    public void LocalSystemInfo_ParseExcludedRanges_KeepsOnlyNumericLines(string output)
    {
        LocalSystemInfo.ParseExcludedRanges(output.ReplaceLineEndings("\r\n"), isUdp: false).Should().Equal(s_expected);
    }

    [Fact]
    public void LocalSystemInfo_ParseExcludedRanges_UdpFlagIsCarried()
    {
        LocalSystemInfo.ParseExcludedRanges("  3544  3544\r\n", isUdp: true).Should().Equal(new PortRange(3544, 3544, IsUdp: true));
    }

    [Theory]
    [InlineData("")]
    [InlineData("  10   9")]
    [InlineData("  5357  5357  x")]
    [InlineData("  -1  5")]
    public void LocalSystemInfo_ParseExcludedRanges_IgnoresMalformedLines(string output)
    {
        LocalSystemInfo.ParseExcludedRanges(output, isUdp: false).Should().BeEmpty();
    }
}
