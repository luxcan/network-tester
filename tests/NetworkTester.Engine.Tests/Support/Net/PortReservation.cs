using System.Net;
using System.Net.Sockets;

namespace NetworkTester.Engine.Tests.Support.Net;

/// <summary>
/// Holds a loopback port until <see cref="Release"/>, so parallel tests cannot take it (G4). Prefer binding port 0
/// and reading the port back; use this only when a number must be known before the engine binds it.
/// </summary>
internal sealed class PortReservation : IDisposable
{
    private const int MaxAttempts = 50;
    private const int DynamicStart = 49_152;
    private const int DynamicCount = 16_384;
    private const int Stride = 397;
    private const int StaticStart = 41_000;
    private const int StaticCount = 6_000;

    private readonly List<Socket> _sockets;

    private PortReservation(int port, List<Socket> sockets)
    {
        Port = port;
        _sockets = sockets;
    }

    public int Port { get; }

    /// <summary>A TCP listener on 127.0.0.1:0.</summary>
    public static PortReservation ReserveTcp()
    {
        var tcp = Bind(SocketType.Stream, ProtocolType.Tcp, 0);
        tcp.Listen();
        return new PortReservation(((IPEndPoint)tcp.LocalEndPoint!).Port, [tcp]);
    }

    /// <summary>
    /// A TCP listener on a port BELOW the dynamic range, for code that walks upward from a port (PRP 08's suggested
    /// port): above an ephemeral port, the next few hundred numbers are handed to (or left in TIME_WAIT by) the suite's
    /// own loopback connections, so a walk from there can find none free (PRP 08 Deviations).
    /// </summary>
    public static PortReservation ReserveStaticTcp()
    {
        for (var attempt = 0; attempt < MaxAttempts; attempt++)
        {
            var candidate = StaticStart + Random.Shared.Next(0, StaticCount);
            try
            {
                var tcp = Bind(SocketType.Stream, ProtocolType.Tcp, candidate);
                tcp.Listen();
                return new PortReservation(candidate, [tcp]);
            }
            catch (SocketException ex) when (ex.SocketErrorCode is SocketError.AddressAlreadyInUse or SocketError.AccessDenied)
            {
                // Taken or excluded on this PC: try another number.
            }
        }

        throw new InvalidOperationException($"No static loopback port free after {MaxAttempts} attempts.");
    }

    /// <summary>
    /// One number free for BOTH TCP and UDP (protocol.md P-1, G5): UDP bind 0, then TCP on the same number. When that
    /// fails the next try jumps a prime stride across the dynamic range: Hyper-V / WSL exclude blocks of 100+ numbers
    /// for one protocol only and ephemeral numbers come in sequence, so 50 neighbouring tries used to land in the same
    /// excluded block under a busy parallel suite (PRP 07 Deviations).
    /// </summary>
    public static PortReservation ReserveTcpAndUdp()
    {
        var candidate = 0;
        for (var attempt = 0; attempt < MaxAttempts; attempt++)
        {
            Socket? udp = null;
            try
            {
                udp = Bind(SocketType.Dgram, ProtocolType.Udp, candidate);
                candidate = ((IPEndPoint)udp.LocalEndPoint!).Port;
                var tcp = Bind(SocketType.Stream, ProtocolType.Tcp, candidate);
                tcp.Listen();
                return new PortReservation(candidate, [udp, tcp]);
            }
            catch (SocketException ex) when (ex.SocketErrorCode is SocketError.AddressAlreadyInUse or SocketError.AccessDenied)
            {
                udp?.Dispose();
                candidate = NextCandidate(candidate);
            }
            catch
            {
                udp?.Dispose();
                throw;
            }
        }

        throw new InvalidOperationException($"No loopback port free for both TCP and UDP after {MaxAttempts} attempts.");
    }
    /// <summary>Closes the sockets just before the engine binds the port.</summary>
    public void Release()
    {
        foreach (var socket in _sockets)
        {
            socket.Dispose();
        }

        _sockets.Clear();
    }

    public void Dispose() => Release();

    private static Socket Bind(SocketType type, ProtocolType protocol, int port)
    {
        var socket = new Socket(AddressFamily.InterNetwork, type, protocol) { ExclusiveAddressUse = true };
        try
        {
            socket.Bind(new IPEndPoint(IPAddress.Loopback, port));
            return socket;
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }

    private static int NextCandidate(int port) =>
        port < DynamicStart ? DynamicStart : DynamicStart + ((port - DynamicStart + Stride) % DynamicCount);
}
