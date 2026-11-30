using System.Net.Sockets;
using NetworkTester.Domain.Samples;
using NetworkTester.Engine.Platform;

namespace NetworkTester.Engine.Runners.TcpThroughput;

/// <summary>
/// One connected throughput stream: its socket (non-blocking, owned by ONE pacing or receive thread), its index, the
/// write buffer still being sent, this second's bytes and the last sender-side statistics. Ends with RST, never a
/// graceful close (G7).
/// </summary>
internal sealed class ThroughputStream
{
    private int _aborted;

    public ThroughputStream(Socket socket, int index)
    {
        ArgumentNullException.ThrowIfNull(socket);
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        Socket = socket;
        Index = index;
    }

    public Socket Socket { get; }

    public int Index { get; }

    /// <summary>The peer reset or closed it, or a send/receive failed: the thread skips it from then on.</summary>
    public bool Closed { get; set; }

    /// <summary>Bytes moved since the start of the current second (owner thread only).</summary>
    public long SecondBytes { get; set; }

    /// <summary>The sender's write buffer: one per stream, refilled only once its last byte was accepted by the socket (G4).</summary>
    public byte[] Buffer { get; set; } = [];

    public int PendingOffset { get; set; }

    public int PendingLength { get; set; }

    public PayloadGenerator? Payload { get; set; }

    /// <summary>The last SIO_TCP_INFO read (sender side only).</summary>
    public StreamTcpStats? LastStats { get; set; }

    /// <summary>One read of the sender-side statistics; when the OS cannot give them (G10) the last good read stays.</summary>
    public void ReadStats(ITcpInfoReader reader, string congestionControl)
    {
        ArgumentNullException.ThrowIfNull(reader);
        if (Volatile.Read(ref _aborted) == 0 && reader.TryRead(Socket, out var stats))
        {
            LastStats = stats with { Stream = Index, CongestionControl = congestionControl };
        }
    }

    /// <summary>Linger 0 then dispose: the peer sees RST and the socket buffers are dropped, not drained (G7). Idempotent.</summary>
    public void Abort()
    {
        if (Interlocked.Exchange(ref _aborted, 1) != 0)
        {
            return;
        }

        try
        {
            Socket.LingerState = new LingerOption(true, 0);
        }
        catch (Exception ex) when (ex is SocketException or ObjectDisposedException)
        {
            // Already reset by the peer: disposing is all that is left.
        }

        Socket.Dispose();
        Closed = true;
    }
}
