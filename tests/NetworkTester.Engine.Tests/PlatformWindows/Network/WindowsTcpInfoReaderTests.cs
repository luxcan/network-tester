using System.Net;
using System.Net.Sockets;
using NetworkTester.Platform.Windows.Network;

namespace NetworkTester.Engine.Tests.PlatformWindows.Network;

/// <summary>The real SIO_TCP_INFO v1 reader (Spike § 5 proved it on this build, the accepted sending socket included).</summary>
public sealed class WindowsTcpInfoReaderTests
{
    private const int Megabyte = 1024 * 1024;

    [Fact]
    public async Task TryRead_ConnectedLoopbackSocket_ReturnsPositiveBytesOut()
    {
        using var listener = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        listener.Bind(new IPEndPoint(IPAddress.Loopback, 0));
        listener.Listen(1);
        using var client = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        await client.ConnectAsync(listener.LocalEndPoint!);
        using var accepted = await listener.AcceptAsync();
        var draining = Task.Run(() => Drain(client, Megabyte));

        // Reverse-mode shape: the ACCEPTED socket sends.
        await accepted.SendAsync(new byte[Megabyte]);
        await draining.WaitAsync(TimeSpan.FromSeconds(10));
        var reader = new WindowsTcpInfoReader();

        reader.TryRead(accepted, out var stats).Should().BeTrue();
        stats.BytesSent.Should().BeGreaterThanOrEqualTo(Megabyte);
        stats.CwndBytes.Should().BePositive();
        stats.Stream.Should().Be(0, "the caller fills the stream index");
        reader.IdealSendBacklog(accepted).Should().BePositive();
    }

    [Fact]
    public void TryRead_DisposedSocket_FalseNotThrow()
    {
        var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        socket.Dispose();
        var reader = new WindowsTcpInfoReader();

        reader.TryRead(socket, out _).Should().BeFalse("G10: never fail the test");
        reader.IdealSendBacklog(socket).Should().BeNull();
    }

    private static void Drain(Socket socket, int bytes)
    {
        var buffer = new byte[64 * 1024];
        var read = 0;
        while (read < bytes)
        {
            var n = socket.Receive(buffer);
            if (n == 0)
            {
                return;
            }

            read += n;
        }
    }
}
