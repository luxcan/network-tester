using NetworkTester.Domain.HostMetrics;

namespace NetworkTester.Platform.Windows.Network;

/// <summary>
/// The connection type of the card the route uses (PRP 13 G9), from <c>GetIfEntry2</c>'s type, physical medium and
/// description. <c>IF_TYPE_PROP_VIRTUAL</c> covers Hyper-V switches AND VPN clients, so a VPN client is recognised by its
/// driver's description or a tunnel / PPP type; a Hyper-V vEthernet card is Ethernet, so Wired. Pure.
/// </summary>
internal static class AdapterClassifier
{
    public const uint IfTypeEthernet = 6;
    public const uint IfTypePpp = 23;
    public const uint IfTypeSoftwareLoopback = 24;
    public const uint IfTypePropVirtual = 53;
    public const uint IfTypeIeee80211 = 71;
    public const uint IfTypeTunnel = 131;
    public const int PhysicalMediumNative80211 = 9;

    private static readonly string[] s_vpnDescriptions =
    [
        "TAP-Windows", "WireGuard", "AnyConnect", "Secure Client", "OpenVPN", "Fortinet", "GlobalProtect", "PANGP",
    ];

    /// <summary>VPN first (a VPN adapter is never 802.11), then Wi-Fi, then Wired for Ethernet, Unknown otherwise.</summary>
    public static (ConnectionKind Connection, bool VpnAdapter) Classify(uint ifType, int physicalMedium, string description)
    {
        ArgumentNullException.ThrowIfNull(description);
        if (ifType is IfTypeTunnel or IfTypePpp || s_vpnDescriptions.Any(name => description.Contains(name, StringComparison.OrdinalIgnoreCase)))
        {
            return (ConnectionKind.Vpn, true);
        }

        if (physicalMedium == PhysicalMediumNative80211 || ifType == IfTypeIeee80211)
        {
            return (ConnectionKind.WiFi, false);
        }

        return ifType == IfTypeEthernet ? (ConnectionKind.Wired, false) : (ConnectionKind.Unknown, false);
    }
}
