using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using NetworkTester.Engine.Clock;

namespace NetworkTester.Engine.Tests.Support.Clock;

/// <summary>
/// A loopback SNTP server for <see cref="SntpClient"/> tests: answers each request with <see cref="Reply"/> (null = stay
/// silent), counts the requests. Its clock is <see cref="Now"/> plus <see cref="OffsetMs"/>.
/// </summary>
internal sealed class FakeSntpServer : IAsyncDisposable
{
    private readonly Socket _socket = new(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
    private readonly CancellationTokenSource _stop = new();
    private readonly Task _loop;

    public FakeSntpServer()
    {
        _socket.Bind(new IPEndPoint(IPAddress.Loopback, 0));
        Port = ((IPEndPoint)_socket.LocalEndPoint!).Port;
        Reply = Good;
        _loop = Task.Run(ServeAsync);
    }

    public int Port { get; }

    public double OffsetMs { get; init; }

    public Func<DateTimeOffset> Now { get; init; } = () => TimeProvider.System.GetUtcNow();

    /// <summary>The answer to a request (48 bytes); null sends nothing.</summary>
    public Func<byte[], byte[]?> Reply { get; set; }

    /// <summary>Runs between receiving a request and answering it (a wall-clock step on the client, for one test).</summary>
    public Action? BeforeReply { get; init; }

    public ConcurrentQueue<byte[]> Requests { get; } = new();

    /// <summary>A valid server reply: mode 4, version 4, stratum 2, the originate echoed, T2 = T3 = this server's clock.</summary>
    public byte[] Good(byte[] request)
    {
        ArgumentNullException.ThrowIfNull(request);
        var reply = new byte[48];
        reply[0] = 0x24;
        reply[1] = 2;
        request.AsSpan(40, 8).CopyTo(reply.AsSpan(24));
        var serverNs = NtpTimestamp.ToUnixNs(Now()) + (long)(OffsetMs * 1e6);
        NtpTimestamp.WriteUnixNs(reply.AsSpan(32), serverNs);
        NtpTimestamp.WriteUnixNs(reply.AsSpan(40), serverNs);
        return reply;
    }

    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync();
        _socket.Dispose();
        try
        {
            await _loop;
        }
        catch (Exception ex) when (ex is OperationCanceledException or SocketException or ObjectDisposedException)
        {
            // The socket closed under the receive: the server is gone, which is the point.
        }

        _stop.Dispose();
    }

    private async Task ServeAsync()
    {
        var buffer = new byte[512];
        EndPoint any = new IPEndPoint(IPAddress.Any, 0);
        while (!_stop.IsCancellationRequested)
        {
            var received = await _socket.ReceiveFromAsync(buffer, SocketFlags.None, any, _stop.Token);
            var request = buffer.AsSpan(0, received.ReceivedBytes).ToArray();
            Requests.Enqueue(request);
            BeforeReply?.Invoke();
            if (Reply(request) is { } reply)
            {
                await _socket.SendToAsync(reply, SocketFlags.None, received.RemoteEndPoint, _stop.Token);
            }
        }
    }
}
