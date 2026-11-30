using System.Net.Sockets;

namespace NetworkTester.Engine.Runners.PathMtu;

/// <summary>
/// Where an MTU search sends its probes and how it hears the acks: the initiator's own connected socket (forward), or
/// the shared data port towards the learned initiator endpoint (reverse, G6). Used by one search thread only.
/// </summary>
internal interface IMtuTransport
{
    /// <summary>Sends one probe; <see cref="SocketError.MessageSize"/> is the local PMTU cache refusing the size (G1).</summary>
    SocketError Send(ReadOnlySpan<byte> probe);

    /// <summary>
    /// Waits until the ack of (<paramref name="seq"/>, <paramref name="probeMac"/>) arrives or the monotonic clock
    /// reaches <paramref name="deadlineNs"/>; other acks are skipped. Returns early (false) once <paramref name="ct"/>
    /// is cancelled, noticed within 50 ms.
    /// </summary>
    bool WaitAck(uint seq, ulong probeMac, long deadlineNs, out int receivedPayloadBytes, CancellationToken ct);
}
