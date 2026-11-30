using System.Net;
using System.Net.Sockets;

namespace NetworkTester.Engine.Control;

/// <summary>Resolves a host on every call (FQDN re-resolution, FEATURES 2.1); an IP literal needs no DNS. IPv4 for the MVP.</summary>
internal static class HostResolver
{
    /// <summary>
    /// Empty when the name does not resolve: every <see cref="SocketException"/> from name resolution (HostNotFound,
    /// NoData, TryAgain, NoRecovery, …) is the P-11 "DNS failed" layer, never an exception out of the dialer.
    /// </summary>
    public static async Task<IReadOnlyList<IPAddress>> ResolveAsync(string host, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(host);
        if (IPAddress.TryParse(host, out var literal))
        {
            return [AddressNormalizer.Normalize(literal)];
        }

        try
        {
            var addresses = await Dns.GetHostAddressesAsync(host, AddressFamily.InterNetwork, ct).ConfigureAwait(false);
            return [.. addresses.Select(AddressNormalizer.Normalize)];
        }
        catch (SocketException)
        {
            return [];
        }
        catch (ArgumentException)
        {
            return [];
        }
    }
}
