using NetworkTester.Engine.Runners.PathMtu;
using NetworkTester.Engine.Timing;
using NetworkTester.Protocol.Probes;

namespace NetworkTester.Engine.Tests.Support.PathMtu;

/// <summary>Well-formed <c>Mtu</c> probes for raw-socket tests, written by the production <see cref="MtuProbeWriter"/>.</summary>
internal static class MtuProbes
{
    public static byte[] Probe(SessionToken token, byte[] key, uint seq, int size, ProbeFlags flags = ProbeFlags.None)
    {
        var probe = new byte[size];
        using var mac = new ProbeMac(key);
        new MtuProbeWriter(token, mac, Xoshiro256.CreateRandom()).Write(probe, seq, flags, 1_000);
        return probe;
    }
}
