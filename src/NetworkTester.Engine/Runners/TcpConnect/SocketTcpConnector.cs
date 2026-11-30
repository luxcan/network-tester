using System.Net;
using System.Net.Sockets;
using NetworkTester.Domain.Samples;
using NetworkTester.Engine.Timing;

namespace NetworkTester.Engine.Runners.TcpConnect;

/// <summary>
/// A non-blocking connect waited for with <c>Socket.Select</c> on the write and error sets (§8 Q3: precise, no
/// timer on the measurement path; Windows signals a refused connect in the error set, not the write set). The socket is
/// closed with linger 0, so the initiator resets and never sits in TIME_WAIT (PRP 09 G15).
/// </summary>
internal sealed class SocketTcpConnector : ITcpConnector
{
    public TcpConnectResult Connect(IPEndPoint peer, TimeSpan timeout, IMonotonicClock clock)
    {
        ArgumentNullException.ThrowIfNull(peer);
        ArgumentNullException.ThrowIfNull(clock);
        using var socket = new Socket(peer.AddressFamily, SocketType.Stream, ProtocolType.Tcp)
        {
            NoDelay = true,
            LingerState = new LingerOption(true, 0),
            Blocking = false,
        };
        var startNs = clock.NowNs();
        try
        {
            socket.Connect(peer);
            return new TcpConnectResult(ConnectOutcome.Connected, clock.NowNs() - startNs);
        }
        catch (SocketException ex) when (ex.SocketErrorCode is SocketError.WouldBlock or SocketError.InProgress)
        {
            // The handshake is under way: wait for it below.
        }
        catch (SocketException ex)
        {
            return new TcpConnectResult(Classify(ex.SocketErrorCode), clock.NowNs() - startNs);
        }

        var writable = new List<Socket> { socket };
        var failed = new List<Socket> { socket };
        Socket.Select(null, writable, failed, (int)Math.Clamp(timeout.TotalMicroseconds, 1, int.MaxValue));
        var durationNs = clock.NowNs() - startNs;
        if (failed.Count > 0)
        {
            var error = (SocketError)(int)socket.GetSocketOption(SocketOptionLevel.Socket, SocketOptionName.Error)!;
            return new TcpConnectResult(Classify(error), durationNs);
        }

        return writable.Count > 0
            ? new TcpConnectResult(ConnectOutcome.Connected, durationNs)
            : new TcpConnectResult(ConnectOutcome.TimedOut, durationNs);
    }

    internal static ConnectOutcome Classify(SocketError error) => error switch
    {
        SocketError.ConnectionRefused => ConnectOutcome.Refused,
        SocketError.ConnectionReset or SocketError.ConnectionAborted => ConnectOutcome.Reset,
        _ => ConnectOutcome.TimedOut,
    };
}
