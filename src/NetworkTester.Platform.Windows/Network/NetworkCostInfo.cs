using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using Microsoft.Extensions.Logging;
using NetworkTester.Engine.Platform;
using NetworkTester.Platform.Windows.Interop;

namespace NetworkTester.Platform.Windows.Network;

/// <summary>
/// Whether Windows calls the route to a peer metered: <c>INetworkCostManager::GetCost</c> for the peer's address, and the
/// machine-wide cost when that fails (an address behind a VPN adapter, PRP 14 G11). Any COM failure answers false and is
/// logged once: monitoring is never blocked on it. The WinRT API would need a versioned TFM this project does not use.
/// </summary>
internal sealed partial class NetworkCostInfo(ILogger<NetworkCostInfo> logger) : INetworkCostInfo
{
    private int _failureLogged;

    public bool IsMetered(IPAddress peer)
    {
        ArgumentNullException.ThrowIfNull(peer);
        object? instance = null;
        try
        {
            var type = Type.GetTypeFromCLSID(NetworkListManager.ClassId, throwOnError: true)!;
            instance = Activator.CreateInstance(type);
            if (instance is not NetworkListManager.INetworkCostManager manager)
            {
                LogOnce(nameof(InvalidCastException));
                return false;
            }

            return IsMeteredCost(CostFor(manager, peer));
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException or TypeLoadException or UnauthorizedAccessException)
        {
            LogOnce(ex.GetType().Name);
            return false;
        }
        finally
        {
            if (instance is not null && Marshal.IsComObject(instance))
            {
                Marshal.ReleaseComObject(instance);
            }
        }
    }

    /// <summary>Metered = fixed, variable, over the data limit or roaming; unrestricted alone is not.</summary>
    internal static bool IsMeteredCost(uint cost) => (cost & NetworkListManager.MeteredMask) != 0;

    /// <summary>The NLM_SOCKADDR of <paramref name="address"/>: a SOCKADDR_IN (family 2) or SOCKADDR_IN6 (family 23), port 0.</summary>
    internal static byte[] SockAddr(IPAddress address)
    {
        var buffer = new byte[NetworkListManager.SockAddrBytes];
        var normalised = address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address;
        if (normalised.AddressFamily == AddressFamily.InterNetwork)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(buffer, 2);
            normalised.TryWriteBytes(buffer.AsSpan(4, 4), out _);
        }
        else
        {
            BinaryPrimitives.WriteUInt16LittleEndian(buffer, 23);
            normalised.TryWriteBytes(buffer.AsSpan(8, 16), out _);
            BinaryPrimitives.WriteUInt32LittleEndian(buffer.AsSpan(24, 4), (uint)normalised.ScopeId);
        }

        return buffer;
    }

    private static unsafe uint CostFor(NetworkListManager.INetworkCostManager manager, IPAddress peer)
    {
        var sockAddr = SockAddr(peer);
        try
        {
            fixed (byte* destination = sockAddr)
            {
                manager.GetCost(out var cost, (nint)destination);
                return cost;
            }
        }
        catch (COMException)
        {
            // G11: no per-destination answer (e.g. behind a VPN adapter): the machine-wide cost instead.
            manager.GetCost(out var cost, 0);
            return cost;
        }
    }

    private void LogOnce(string error)
    {
        if (Interlocked.Exchange(ref _failureLogged, 1) == 0)
        {
            LogCostUnavailable(logger, error);
        }
    }

    [LoggerMessage(EventId = 14003, Level = LogLevel.Information, Message = "Windows' network cost could not be read ({Error}); links are not pre-ticked as metered")]
    private static partial void LogCostUnavailable(ILogger logger, string error);
}
