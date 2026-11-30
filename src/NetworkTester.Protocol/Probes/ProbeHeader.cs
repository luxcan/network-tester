namespace NetworkTester.Protocol.Probes;

/// <summary>
/// The decoded 72-byte probe header (protocol.md P-8). For an <see cref="ProbeType.MtuAck"/>, bytes 32..36 hold
/// the received payload size, read through <see cref="MtuAckReceivedBytes"/> (PRP 06 G15).
/// </summary>
public readonly record struct ProbeHeader(
    ProbeFlags Flags,
    ProbeType Type,
    SessionToken Token,
    uint Seq,
    byte Ttl,
    byte Tos,
    long SendNs,
    long TurnaroundNs,
    long ResponderReceiveNs,
    ulong ProbeMac,
    ulong EchoMac)
{
    private const int UpperHalfShift = 32;

    public uint MtuAckReceivedBytes => (uint)((ulong)SendNs >> UpperHalfShift);
}
