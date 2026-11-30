using System.Net.Sockets;

namespace NetworkTester.Engine.Runners.UdpEcho;

/// <summary>
/// The initiator's connected UDP socket as a seam (PRP 09): tests force <see cref="SocketError.MessageSize"/> through
/// it; PRP 11 reuses it for MTU probes and toggles DF on it. Send and receive never throw for a socket error and never allocate.
/// </summary>
internal interface IDatagramChannel : IDisposable
{
    AddressFamily Family { get; }

    int Send(ReadOnlySpan<byte> datagram, out SocketError error);

    int Receive(Span<byte> buffer, out SocketError error);

    /// <summary>True when a datagram is waiting; waits at most <paramref name="microseconds"/>.</summary>
    bool WaitReadable(int microseconds);

    /// <summary>DF on or off on THIS socket only (PRP 11: the single non-DF fragment probe, then back on; G3).</summary>
    void SetDontFragment(bool enabled);
}
