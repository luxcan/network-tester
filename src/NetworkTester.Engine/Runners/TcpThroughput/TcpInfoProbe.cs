using System.Net;
using System.Net.Sockets;
using NetworkTester.Engine.Platform;

namespace NetworkTester.Engine.Runners.TcpThroughput;

/// <summary>
/// Whether this OS gives sender-side TCP statistics (<c>tcp-info-v1</c>, protocol.md P-6): one read on a connected
/// loopback pair, made once when the engine's OS features are first built.
/// </summary>
internal static class TcpInfoProbe
{
    public static bool Works(ITcpInfoReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);
        try
        {
            using var listener = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
            listener.Bind(new IPEndPoint(IPAddress.Loopback, 0));
            listener.Listen(1);
            using var client = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
            client.Connect(listener.LocalEndPoint!);
            using var accepted = listener.Accept();
            return reader.TryRead(client, out _);
        }
        catch (SocketException)
        {
            return false;
        }
    }
}
