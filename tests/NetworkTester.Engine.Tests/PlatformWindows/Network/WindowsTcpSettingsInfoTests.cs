using Microsoft.Extensions.Logging.Abstractions;
using NetworkTester.Platform.Windows.Network;

namespace NetworkTester.Engine.Tests.PlatformWindows.Network;

public sealed class WindowsTcpSettingsInfoTests
{
    [Fact]
    public void InitialRto_ThisPc_IsReadAndPositive()
    {
        var info = new WindowsTcpSettingsInfo(NullLogger<WindowsTcpSettingsInfo>.Instance);

        info.InitialRto.Should().BePositive().And.BeLessThanOrEqualTo(TimeSpan.FromSeconds(3));
        info.AutoTuningLevel.Should().BeOneOf("normal", "disabled", "restricted", "highlyrestricted", "experimental", "unknown");
    }

    [Theory]
    [InlineData(0u, "disabled")]
    [InlineData(3u, "normal")]
    [InlineData(4u, "experimental")]
    [InlineData(9u, "unknown")]
    public void AutoTuningName_CimValue_MapsToTheGetNetTcpSettingWord(uint value, string expected)
    {
        WindowsTcpSettingsInfo.AutoTuningName(value).Should().Be(expected);
        WindowsTcpSettingsInfo.AutoTuningName(null).Should().Be("unknown");
    }
}
