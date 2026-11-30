using System.ComponentModel;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using NetworkTester.Engine.Control;
using NetworkTester.Engine.Security;
using NetworkTester.Protocol;
using NetworkTester.Protocol.Framing;
using NetworkTester.Protocol.Messages;
using NetworkTester.Tests.Shared;

namespace NetworkTester.Engine.Tests.Support.Control;

/// <summary>A TLS client that bypasses the dialler: it accepts any server certificate and speaks raw frames.</summary>
internal static class RawTlsClient
{
    /// <summary>The TLS stream, or null when the handshake failed on this side.</summary>
    public static async Task<SslStream?> ConnectAsync(DeviceIdentity identity, int port)
    {
        var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        await socket.ConnectAsync(new IPEndPoint(IPAddress.Loopback, port));
        var stream = new SslStream(new NetworkStream(socket, ownsSocket: true));
        try
        {
            await AsyncAssert.CompletesAsync(stream.AuthenticateAsClientAsync(TlsOptions.Client(identity, "networktester-peer", _ => true), CancellationToken.None));
            return stream;
        }
        catch (Exception ex) when (ex is AuthenticationException or IOException or Win32Exception)
        {
            await stream.DisposeAsync();
            return null;
        }
    }

    /// <summary>
    /// Everything an unadmitted client can get: null when TLS failed or the server closed without sending a frame
    /// (G4); otherwise the frame it was (wrongly) sent. Optionally sends <paramref name="hello"/> first.
    /// </summary>
    public static async Task<Envelope?> FirstFrameAsync(DeviceIdentity identity, int port, HelloBody? hello = null)
    {
        await using var stream = await ConnectAsync(identity, port);
        if (stream is null)
        {
            return null;
        }

        if (hello is not null)
        {
            try
            {
                await RawFrames.WriteAsync(stream, RawFrames.Envelope(MessageTypes.Hello, hello, seq: 1));
            }
            catch (Exception ex) when (ex is IOException or AuthenticationException)
            {
                return null;
            }
        }

        return await AsyncAssert.CompletesAsync(RawFrames.ReadAsync(stream), TimeSpan.FromSeconds(6));
    }

    /// <summary>A plain TCP connection; true when the server closed it (a read of 0 bytes or a reset).</summary>
    public static async Task<bool> ClosedByServerAsync(Socket socket)
    {
        var buffer = new byte[16];
        try
        {
            return await AsyncAssert.CompletesAsync(socket.ReceiveAsync(buffer, SocketFlags.None)) == 0;
        }
        catch (SocketException)
        {
            return true;
        }
    }

    public static async Task<Socket> TcpConnectAsync(int port)
    {
        var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        await socket.ConnectAsync(new IPEndPoint(IPAddress.Loopback, port));
        return socket;
    }

    public static HelloBody Hello(Guid deviceId, HelloPurpose purpose, int minVersion = ProtocolVersions.Min, int maxVersion = ProtocolVersions.Max) => new(
        minVersion, maxVersion, "1.0.0", deviceId, "Branch-02", "branch02.example.lan", purpose, new byte[16], 10_000_000, "10.0.26300.0",
        [], [], "r.singh", "10.20.0.5", 47300, 47301);
}
