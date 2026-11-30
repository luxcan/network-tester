using NetworkTester.Platform.Windows.Clock;

namespace NetworkTester.Engine.Tests.PlatformWindows.Clock;

public sealed class WindowsTimeSyncStatusSourceTests
{
    [Fact]
    public void WindowsTimeSyncStatusSource_ParseNtpServerValue_StripsFlags()
    {
        WindowsTimeSyncStatusSource.ParseNtpServerValue("time.example.lan,0x9 pool.example.lan").Should().Be("time.example.lan");
        WindowsTimeSyncStatusSource.ParseNtpServerValue("  10.20.0.5  ").Should().Be("10.20.0.5");
        WindowsTimeSyncStatusSource.ParseNtpServerValue(",0x9").Should().BeNull();
        WindowsTimeSyncStatusSource.ParseNtpServerValue("").Should().BeNull();
        WindowsTimeSyncStatusSource.ParseNtpServerValue(null).Should().BeNull();
    }

    [Theory]
    [InlineData("NTP", "time.example.lan,0x9", @"\DC01", "time.example.lan")]
    [InlineData("NT5DS", "time.example.lan,0x9", @"\DC01", "DC01")]
    [InlineData("AllSync", null, @"\DC01", "DC01")]
    [InlineData("NoSync", "time.example.lan,0x9", @"\DC01", null)]
    [InlineData("Something", "time.example.lan", null, null)]
    public void WindowsTimeSyncStatusSource_ServerFor_FollowsTheType(string type, string? ntpServer, string? logonServer, string? expected)
    {
        WindowsTimeSyncStatusSource.ServerFor(type, ntpServer, logonServer).Should().Be(expected);
    }

    [Fact]
    public void WindowsTimeSyncStatusSource_ReadOnThisPc_NeverThrows()
    {
        var source = new WindowsTimeSyncStatusSource();

        var status = source.Read();

        if (status.IsKnown && status.IsSyncing && status.LastSyncUtc is { } last)
        {
            last.Offset.Should().Be(TimeSpan.Zero);
        }
    }
}
