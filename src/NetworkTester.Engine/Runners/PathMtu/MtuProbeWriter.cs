using System.Buffers.Binary;
using NetworkTester.Engine.Timing;
using NetworkTester.Protocol.Probes;

namespace NetworkTester.Engine.Runners.PathMtu;

/// <summary>
/// Fills one <c>Mtu</c> probe (protocol.md P-8, type 2) in a pre-allocated buffer: header, fresh random padding per probe
/// and the probe MAC. The MAC is not owned: the initiator passes its thread's own, the responder's reverse search its
/// session's <c>StreamMac</c> (an MTU session has no TCP streams), locked as <c>ArmedSession</c> asks. Allocation-free.
/// </summary>
internal sealed class MtuProbeWriter(SessionToken token, ProbeMac mac, Xoshiro256 padding)
{
    /// <summary><paramref name="packet"/> is exactly the probe; returns the probe MAC it wrote (an ack must carry it).</summary>
    public ulong Write(Span<byte> packet, uint seq, ProbeFlags flags, long sendNs)
    {
        var header = new ProbeHeader(flags, ProbeType.Mtu, token, seq, 0, 0, sendNs, 0, 0, 0, 0);
        ProbeCodec.Write(packet, header);
        padding.Fill(packet[ProbeCodec.OffsetPadding..]);
        lock (mac)
        {
            var probeMac = mac.ComputeProbeMac(packet);
            BinaryPrimitives.WriteUInt64BigEndian(packet[ProbeCodec.OffsetProbeMac..], probeMac);
            return probeMac;
        }
    }
}
