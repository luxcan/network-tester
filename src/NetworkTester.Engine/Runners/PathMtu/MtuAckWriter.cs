using NetworkTester.Protocol.Probes;

namespace NetworkTester.Engine.Runners.PathMtu;

/// <summary>
/// The 72-byte <c>MtuAck</c> (protocol.md P-8.5) and its check. The ack carries the RECEIVED payload size (G7: the
/// padding is not authenticated, the size is what is measured) and the acknowledged probe's MAC, so it is bound to that
/// exact probe; its echo MAC covers [0..64). Allocation-free; the <see cref="ProbeMac"/> is the calling thread's.
/// </summary>
internal static class MtuAckWriter
{
    /// <summary>Writes the ack for <paramref name="probe"/> into the first 72 bytes of <paramref name="destination"/>.</summary>
    public static void Write(Span<byte> destination, in ProbeHeader probe, int receivedPayloadBytes, ProbeMac mac)
    {
        ArgumentNullException.ThrowIfNull(mac);
        ArgumentOutOfRangeException.ThrowIfNegative(receivedPayloadBytes);
        ProbeCodec.WriteMtuAck(destination, probe.Token, probe.Seq, (uint)receivedPayloadBytes, probe.ProbeMac);
        mac.WriteEchoMac(destination[..ProbeLimits.MtuAckBytes]);
    }

    /// <summary>
    /// True for a well-formed ack of this session: exactly 72 bytes, type <c>MtuAck</c>, <see cref="ProbeFlags.IsReply"/>,
    /// the token, and an echo MAC that verifies. The caller matches seq, probe MAC and size against what it sent.
    /// </summary>
    public static bool TryRead(ReadOnlySpan<byte> datagram, SessionToken token, ProbeMac mac, out ProbeHeader ack)
    {
        ArgumentNullException.ThrowIfNull(mac);
        if (datagram.Length != ProbeLimits.MtuAckBytes
            || !ProbeCodec.TryRead(datagram, out ack)
            || ack.Type != ProbeType.MtuAck
            || (ack.Flags & ProbeFlags.IsReply) == 0
            || !ack.Token.Equals(token))
        {
            ack = default;
            return false;
        }

        return mac.VerifyEchoMac(datagram);
    }
}
