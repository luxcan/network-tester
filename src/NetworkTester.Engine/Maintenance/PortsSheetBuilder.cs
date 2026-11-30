using System.Globalization;
using System.Text;
using NetworkTester.Domain;
using NetworkTester.Domain.Devices;

namespace NetworkTester.Engine.Maintenance;

/// <summary>
/// "Ports to open (for IT)" (PRP 20 § 5): built only from the configured ports, this exe's real path
/// (<c>IAppPaths.ExecutablePath</c>) and the paired devices — never a literal port or path.
/// </summary>
internal static class PortsSheetBuilder
{
    private const int LabelWidth = 15;
    private const string NewLine = "\r\n";

    public static PortsSheet Build(string localName, string? localAddress, string exePath, int controlPort, int dataPort, IReadOnlyList<PeerDevice> peers)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(localName);
        ArgumentException.ThrowIfNullOrWhiteSpace(exePath);
        ArgumentNullException.ThrowIfNull(peers);
        var heading = "Network Tester on " + localName + (string.IsNullOrWhiteSpace(localAddress) ? string.Empty : " (" + localAddress.Trim() + ")");
        var others = peers.Where(peer => !peer.IsRevoked).Select(peer => peer.Name + " (" + AddressOf(peer) + ")").ToList();
        var from = others.Count == 0
            ? "the other Network Tester devices (none paired yet)"
            : "the other Network Tester devices: " + string.Join(", ", others);
        PortsSheetLine[] lines =
        [
            new("Program", exePath, string.Empty),
            new("Inbound TCP", Port(controlPort), "control channel (TLS)"),
            new("Inbound TCP", Port(dataPort), "data (connect time, throughput)"),
            new("Inbound UDP", Port(dataPort), "data (latency probes, Find MTU)"),
            new("From", from, string.Empty),
            new("Outbound", "nothing to open: a device that only starts tests needs no inbound rule.", string.Empty),
        ];
        var text = new StringBuilder(heading).Append(NewLine);
        foreach (var line in lines)
        {
            text.Append(line.Label.PadRight(LabelWidth)).Append(line.Value);
            if (line.Detail.Length > 0)
            {
                text.Append("    ").Append(line.Detail);
            }

            text.Append(NewLine);
        }

        return new PortsSheet(heading, lines, text.ToString());
    }

    private static string AddressOf(PeerDevice peer)
    {
        if (!string.IsNullOrWhiteSpace(peer.LastResolvedAddress))
        {
            return peer.LastResolvedAddress;
        }

        return PeerAddress.TryParse(peer.AdvertisedAddress, NetworkTesterDefaults.ControlPort, out var parsed) && parsed is not null
            ? parsed.Host
            : peer.AdvertisedAddress;
    }

    private static string Port(int port) => port.ToString(CultureInfo.InvariantCulture);
}
