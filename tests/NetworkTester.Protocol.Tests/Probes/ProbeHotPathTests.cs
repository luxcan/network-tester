using NetworkTester.Protocol.Probes;
using NetworkTester.Protocol.Tests.Support;

namespace NetworkTester.Protocol.Tests.Probes;

/// <summary>CLAUDE.md § Measurement: zero allocations per packet on the probe path (calibrated for -c Release).</summary>
public sealed class ProbeHotPathTests
{
    private const int WarmUp = 1_000;
    private const int Measured = 10_000;

    [Fact]
    [Trait("Category", "Timing")]
    public void ProbeHotPath_WriteMacReadVerify_AllocatesZeroBytes()
    {
        var packet = new byte[ProbeLimits.LargeProbeBytes];
        using var mac = new ProbeMac(GoldenValues.MacKey);
        var header = new ProbeHeader(ProbeFlags.Large, ProbeType.Echo, GoldenProbes.Token, 1, 0, 0, 1_000, 0, 0, 0, 0);

        var ok = 0;
        for (var i = 0; i < WarmUp; i++)
        {
            ok += OnePacket(packet, mac, header, (uint)i);
        }

        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < Measured; i++)
        {
            ok += OnePacket(packet, mac, header, (uint)i);
        }

        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        ok.Should().Be((WarmUp + Measured) * 4, "every step succeeded");
        allocated.Should().Be(0);
    }

    private static int OnePacket(byte[] packet, ProbeMac mac, ProbeHeader header, uint seq)
    {
        var probe = header with { Seq = seq };
        ProbeCodec.Write(packet, in probe);
        mac.WriteProbeMac(packet);
        var ok = ProbeCodec.TryRead(packet, out var read) && read.Seq == seq ? 1 : 0;
        ok += mac.VerifyProbeMac(packet) ? 1 : 0;
        ProbeCodec.WriteReply(packet, 60, 0, 45_000, 987_654);
        mac.WriteEchoMac(packet);
        ok += mac.VerifyEchoMac(packet) ? 1 : 0;
        ok += ProbeCodec.TryPeek(packet, out _, out _) ? 1 : 0;
        return ok;
    }
}
