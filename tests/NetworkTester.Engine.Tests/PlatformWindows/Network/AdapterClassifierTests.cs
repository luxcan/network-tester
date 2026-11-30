using NetworkTester.Domain.HostMetrics;
using NetworkTester.Platform.Windows.Network;

namespace NetworkTester.Engine.Tests.PlatformWindows.Network;

public sealed class AdapterClassifierTests
{
    private const uint Ethernet = AdapterClassifier.IfTypeEthernet;
    private const uint Virtual = AdapterClassifier.IfTypePropVirtual;
    private const int Wireless = AdapterClassifier.PhysicalMediumNative80211;

    public static TheoryData<uint, int, string, ConnectionKind, bool> Adapters => new()
    {
        { Ethernet, 14, "Intel(R) Ethernet Connection (17) I219-LM", ConnectionKind.Wired, false },
        { AdapterClassifier.IfTypeIeee80211, Wireless, "Intel(R) Wi-Fi 6E AX211 160MHz", ConnectionKind.WiFi, false },
        { Ethernet, Wireless, "Some USB wireless adapter", ConnectionKind.WiFi, false },
        { Ethernet, 0, "TAP-Windows Adapter V9", ConnectionKind.Vpn, true },
        { Virtual, 0, "WireGuard Tunnel", ConnectionKind.Vpn, true },
        { Ethernet, 0, "Cisco AnyConnect Secure Mobility Client Virtual Miniport Adapter for Windows x64", ConnectionKind.Vpn, true },
        { Ethernet, 0, "Cisco Secure Client Virtual Miniport Adapter", ConnectionKind.Vpn, true },
        { Virtual, 0, "PANGP Virtual Ethernet Adapter Secure", ConnectionKind.Vpn, true },
        { Virtual, 0, "Fortinet SSL VPN Virtual Ethernet Adapter", ConnectionKind.Vpn, true },
        { AdapterClassifier.IfTypeTunnel, 0, "Microsoft IP-HTTPS Platform Adapter", ConnectionKind.Vpn, true },
        { AdapterClassifier.IfTypePpp, 0, "WAN Miniport (IKEv2)", ConnectionKind.Vpn, true },
        { Ethernet, 0, "Hyper-V Virtual Ethernet Adapter", ConnectionKind.Wired, false },
        { AdapterClassifier.IfTypeSoftwareLoopback, 0, "Software Loopback Interface 1", ConnectionKind.Unknown, false },
        { Virtual, 0, "Some other virtual adapter", ConnectionKind.Unknown, false },
    };

    [Theory]
    [MemberData(nameof(Adapters))]
    public void Classify_KnownAdapters_ReturnExpectedKind(uint type, int medium, string description, ConnectionKind connection, bool vpn)
    {
        AdapterClassifier.Classify(type, medium, description).Should().Be((connection, vpn));
    }

    [Fact]
    public void Classify_DescriptionCase_Ignored()
    {
        AdapterClassifier.Classify(Virtual, 0, "wireguard tunnel").Connection.Should().Be(ConnectionKind.Vpn);
    }
}
