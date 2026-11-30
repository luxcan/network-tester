using System.Globalization;

namespace NetworkTester.Domain.Devices;

/// <summary>
/// A typed device address: <c>host</c>, <c>host:port</c>, <c>[v6]</c> or <c>[v6]:port</c> (contracts.md § 3.1, owner
/// PRP 07). The host is an FQDN, a host name or an IP literal; it is never resolved here. Used by the control dialler
/// (07), Pair device (16) and Edit device (17).
/// </summary>
public sealed record PeerAddress
{
    private const int MinPort = 1;
    private const int MaxPort = 65_535;
    private const int MaxHostLength = 253;

    public PeerAddress(string host, int port)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(host);
        ArgumentOutOfRangeException.ThrowIfLessThan(port, MinPort);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(port, MaxPort);
        Host = host;
        Port = port;
    }

    public string Host { get; }

    public int Port { get; }

    /// <summary>
    /// Parses <paramref name="text"/>; a missing port becomes <paramref name="defaultPort"/> (the configured control
    /// port). False for blank text, an empty host, whitespace inside, or a port outside 1–65535.
    /// </summary>
    public static bool TryParse(string? text, int defaultPort, out PeerAddress? address)
    {
        address = null;
        if (defaultPort is < MinPort or > MaxPort || string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var trimmed = text.Trim();
        string host;
        string? portText;
        if (trimmed.StartsWith('['))
        {
            var close = trimmed.IndexOf(']', StringComparison.Ordinal);
            if (close < 0)
            {
                return false;
            }

            host = trimmed[1..close];
            var rest = trimmed[(close + 1)..];
            if (rest.Length > 0 && !rest.StartsWith(':'))
            {
                return false;
            }

            portText = rest.Length > 0 ? rest[1..] : null;
        }
        else
        {
            var colon = trimmed.IndexOf(':', StringComparison.Ordinal);
            var isBareIPv6 = colon >= 0 && trimmed.IndexOf(':', colon + 1) >= 0;
            host = colon < 0 || isBareIPv6 ? trimmed : trimmed[..colon];
            portText = colon < 0 || isBareIPv6 ? null : trimmed[(colon + 1)..];
        }

        if (host.Length is 0 or > MaxHostLength || host.Any(char.IsWhiteSpace) || host.Contains('/', StringComparison.Ordinal))
        {
            return false;
        }

        var port = defaultPort;
        if (portText is not null
            && (portText.Length == 0
                || !portText.All(char.IsAsciiDigit)
                || !int.TryParse(portText, NumberStyles.None, CultureInfo.InvariantCulture, out port)
                || port is < MinPort or > MaxPort))
        {
            return false;
        }

        address = new PeerAddress(host, port);
        return true;
    }

    /// <summary>Throws <see cref="FormatException"/> when <see cref="TryParse"/> is false.</summary>
    public static PeerAddress Parse(string text, int defaultPort) =>
        TryParse(text, defaultPort, out var address) ? address! : throw new FormatException("Not a device address: " + text);

    /// <summary>"hq.example.lan", or "hq.example.lan:47300" / "[fd00::5]:47300" when the port is not <paramref name="defaultPort"/>.</summary>
    public string ToDisplayText(int defaultPort)
    {
        var host = Host.Contains(':', StringComparison.Ordinal) ? "[" + Host + "]" : Host;
        return Port == defaultPort ? host : string.Create(CultureInfo.InvariantCulture, $"{host}:{Port}");
    }

    public override string ToString() => ToDisplayText(NetworkTesterDefaults.ControlPort);
}
