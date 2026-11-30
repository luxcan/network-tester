using Microsoft.Extensions.Logging.Abstractions;
using NetworkTester.Engine.Platform;
using NetworkTester.Platform.Windows.Firewall;

namespace NetworkTester.Engine.Tests.PlatformWindows.Firewall;

public sealed class WindowsFirewallInfoTests
{
    [Fact]
    public async Task WindowsFirewallInfo_OnThisPc_ReturnsManagedByWithoutThrowing()
    {
        // Read-only: Security Center and the firewall policy are only read, never changed.
        var info = new WindowsFirewallInfo(TimeProvider.System, NullLogger<WindowsFirewallInfo>.Instance);

        var status = await info.GetStatusAsync(CancellationToken.None);

        status.ManagedBy.Should().NotBeNullOrWhiteSpace();
        status.Source.Should().BeOneOf(FirewallStatus.SecurityCenterSource, FirewallStatus.FirewallServiceSource);
        status.PublicProfileActive.Should().Be(status.ActiveProfiles.Contains("Public"));
        (await info.GetStatusAsync(CancellationToken.None)).Should().BeSameAs(status, "the answer is kept for a minute");
    }

    [Fact]
    public void WindowsFirewallInfo_Decide_ThirdPartyOnWinsOverWindows()
    {
        var status = WindowsFirewallInfo.Decide([("Windows Defender", 0x061000u), ("Symantec Endpoint Protection", 0x041000u)], ["Domain"], ["Domain"]);

        status.Should().BeEquivalentTo(new FirewallStatus("Symantec Endpoint Protection", false, FirewallStatus.SecurityCenterSource, ["Domain"], false));
    }

    [Fact]
    public void WindowsFirewallInfo_Decide_NoProductAndProfileEnabled_IsWindowsDefenderFirewall()
    {
        var status = WindowsFirewallInfo.Decide([], ["Private", "Public"], ["Private", "Public"]);

        status.ManagedBy.Should().Be("Windows Defender Firewall");
        status.IsWindowsFirewall.Should().BeTrue();
        status.PublicProfileActive.Should().BeTrue();
    }

    [Fact]
    public void WindowsFirewallInfo_Decide_ProductOffAndServerFallback()
    {
        WindowsFirewallInfo.Decide([("Symantec Endpoint Protection", 0x040000u)], ["Domain"], ["Domain"]).ManagedBy
            .Should().Be("Windows Defender Firewall", "a product that is off is not named");
        var server = WindowsFirewallInfo.Decide(null, ["Domain"], []);
        server.Source.Should().Be(FirewallStatus.FirewallServiceSource, "Windows Server has no Security Center");
        server.ManagedBy.Should().Be("No firewall is on");
    }
}
