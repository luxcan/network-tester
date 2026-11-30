using NetworkTester.Engine.Timing;
using NetworkTester.Protocol.Probes;

namespace NetworkTester.Engine.Runners.UdpEcho;

/// <summary>
/// Fills one probe in a pre-allocated buffer (protocol.md P-8): the header through <see cref="ProbeCodec.Write"/>, fresh
/// random padding per probe (review M1: never reused, never zeros) and the probe MAC. Owned by the send thread (its
/// <see cref="ProbeMac"/> and PRNG are not thread-safe). Allocation-free.
/// </summary>
internal sealed class EchoProbeWriter : IDisposable
{
    private readonly SessionToken _token;
    private readonly ProbeMac _mac;
    private readonly Xoshiro256 _padding;

    public EchoProbeWriter(SessionToken token, ReadOnlySpan<byte> macKey, Xoshiro256 padding)
    {
        ArgumentNullException.ThrowIfNull(padding);
        _token = token;
        _mac = new ProbeMac(macKey);
        _padding = padding;
    }

    /// <summary><paramref name="packet"/> is exactly the probe (72 B or more); <paramref name="sendNs"/> is t1.</summary>
    public void Write(Span<byte> packet, uint seq, ProbeFlags flags, long sendNs)
    {
        var header = new ProbeHeader(flags, ProbeType.Echo, _token, seq, 0, 0, sendNs, 0, 0, 0, 0);
        ProbeCodec.Write(packet, header);
        _padding.Fill(packet[ProbeCodec.OffsetPadding..]);
        _mac.WriteProbeMac(packet);
    }

    public void Dispose() => _mac.Dispose();
}
