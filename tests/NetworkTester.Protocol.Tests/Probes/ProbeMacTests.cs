using System.Buffers.Binary;
using NetworkTester.Protocol.Probes;
using NetworkTester.Protocol.Tests.Support;

namespace NetworkTester.Protocol.Tests.Probes;

public sealed class ProbeMacTests
{
    // Frozen once (PRP 06 task 11): computed independently with .NET's HMACSHA256 over the golden small echo
    // (masked per P-8.1 for the probe MAC) by a script outside this code base, compared, then pasted here.
    private const ulong FrozenProbeMac = 0x33FDB7A551183485;
    private const ulong FrozenEchoMac = 0x0346C476EF5666A4;

    [Fact]
    public void ProbeMac_KnownKeyAndHeader_MatchesVector()
    {
        var packet = GoldenProbes.Build(GoldenProbes.EchoSmall);
        using var mac = new ProbeMac(GoldenValues.MacKey);

        mac.ComputeProbeMac(packet).Should().Be(FrozenProbeMac);
        mac.ComputeEchoMac(packet).Should().Be(FrozenEchoMac);
        BinaryPrimitives.ReadUInt64BigEndian(packet.AsSpan(ProbeCodec.OffsetProbeMac)).Should().Be(FrozenProbeMac);
        BinaryPrimitives.ReadUInt64BigEndian(packet.AsSpan(ProbeCodec.OffsetEchoMac)).Should().Be(FrozenEchoMac);
        mac.VerifyProbeMac(packet).Should().BeTrue();
        mac.VerifyEchoMac(packet).Should().BeTrue();
    }

    [Fact]
    public void ProbeMac_ProbeMac_IgnoresResponderWrittenFields()
    {
        var packet = GoldenProbes.Build(GoldenProbes.EchoSmall);
        using var mac = new ProbeMac(GoldenValues.MacKey);
        var original = mac.ComputeProbeMac(packet);

        packet[ProbeCodec.OffsetFlags] ^= (byte)ProbeFlags.IsReply;
        for (var i = 28; i < 32; i++)
        {
            packet[i] ^= 0xFF;
        }

        for (var i = 40; i < 56; i++)
        {
            packet[i] ^= 0xFF;
        }

        mac.ComputeProbeMac(packet).Should().Be(original);

        packet[ProbeCodec.OffsetSeq + 3] ^= 1;
        mac.ComputeProbeMac(packet).Should().NotBe(original);
    }

    [Fact]
    public void ProbeMac_EchoMac_CoversProbeMacButNotPadding()
    {
        var packet = GoldenProbes.Build(GoldenProbes.EchoLarge);
        using var mac = new ProbeMac(GoldenValues.MacKey);
        mac.VerifyEchoMac(packet).Should().BeTrue();

        packet[80] ^= 0xFF;
        mac.VerifyEchoMac(packet).Should().BeTrue("padding is outside both MACs");

        packet[60] ^= 0xFF;
        mac.VerifyEchoMac(packet).Should().BeFalse("the echo MAC covers the probe MAC");
    }

    [Fact]
    public void ProbeMac_VerifyWrongKey_ReturnsFalse()
    {
        var packet = GoldenProbes.Build(GoldenProbes.EchoSmall);
        var key = GoldenValues.MacKey;
        key[0] ^= 0x01;
        using var mac = new ProbeMac(key);

        mac.VerifyProbeMac(packet).Should().BeFalse();
        mac.VerifyEchoMac(packet).Should().BeFalse();
    }

    [Fact]
    public void ProbeMac_KeyNot32Bytes_Throws()
    {
        var act = () => new ProbeMac(new byte[31]);

        act.Should().Throw<ArgumentException>();
    }
}
