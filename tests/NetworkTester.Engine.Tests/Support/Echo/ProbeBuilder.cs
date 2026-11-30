using System.Net;
using System.Net.Sockets;
using NetworkTester.Engine.Runners.UdpEcho;
using NetworkTester.Engine.Timing;
using NetworkTester.Protocol.Probes;

namespace NetworkTester.Engine.Tests.Support.Echo;

/// <summary>Well-formed probes for raw-socket tests, written by the production <see cref="EchoProbeWriter"/>.</summary>
internal static class ProbeBuilder
{
    public static byte[] Echo(SessionToken token, byte[] key, uint seq, int size = ProbeLimits.HeaderBytes, long sendNs = 1_000)
    {
        var probe = new byte[size];
        using var writer = new EchoProbeWriter(token, key, Xoshiro256.CreateRandom());
        writer.Write(probe, seq, size >= ProbeLimits.LargeProbeBytes ? ProbeFlags.Large : ProbeFlags.None, sendNs);
        return probe;
    }

    /// <summary>A UDP socket on 127.0.0.1 (or <paramref name="address"/>) with an ephemeral port.</summary>
    public static Socket Client(IPAddress? address = null)
    {
        var socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
        socket.Bind(new IPEndPoint(address ?? IPAddress.Loopback, 0));
        return socket;
    }

    /// <summary>The next datagram within <paramref name="timeout"/>, or null when nothing came.</summary>
    public static byte[]? Receive(Socket socket, TimeSpan timeout)
    {
        if (!socket.Poll((int)timeout.TotalMicroseconds, SelectMode.SelectRead))
        {
            return null;
        }

        var buffer = new byte[UdpDataPort.ReceiveBufferBytes];
        var length = socket.Receive(buffer);
        return buffer[..length];
    }
}
