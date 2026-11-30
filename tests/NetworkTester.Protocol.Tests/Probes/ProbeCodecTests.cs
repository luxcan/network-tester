using System.Buffers.Binary;
using NetworkTester.Protocol.Probes;
using NetworkTester.Protocol.Tests.Support;
using NetworkTester.Tests.Shared;

namespace NetworkTester.Protocol.Tests.Probes;

public sealed class ProbeCodecTests
{
    public static TheoryData<string> Malformed => new() { "short", "magic", "version", "type0", "type4", "reserved7" };

    [Fact]
    public void ProbeCodec_GoldenEcho_DecodesAllOffsets()
    {
        var packet = Golden.ReadBytes($"GoldenFrames/{GoldenProbes.EchoSmall}.bin");

        packet.Should().HaveCount(ProbeCodec.HeaderLength, "a small probe is the header and nothing else");
        packet[..4].Should().Equal(0x4E, 0x54, 0x45, 0x31);
        packet[ProbeCodec.OffsetVersion].Should().Be(1);
        packet[ProbeCodec.OffsetFlags].Should().Be((byte)ProbeFlags.IsReply);
        packet[ProbeCodec.OffsetType].Should().Be((byte)ProbeType.Echo);
        packet[ProbeCodec.OffsetReserved7].Should().Be(0);
        packet.AsSpan(ProbeCodec.OffsetToken, SessionToken.Length).ToArray().Should().Equal(GoldenValues.TokenBytes);
        BinaryPrimitives.ReadUInt32BigEndian(packet.AsSpan(ProbeCodec.OffsetSeq)).Should().Be(GoldenProbes.EchoSeq);
        packet[ProbeCodec.OffsetTtl].Should().Be(GoldenProbes.Ttl);
        packet[ProbeCodec.OffsetTos].Should().Be(GoldenProbes.Tos);
        packet.AsSpan(ProbeCodec.OffsetReserved30, 2).ToArray().Should().Equal(0, 0);
        BinaryPrimitives.ReadInt64BigEndian(packet.AsSpan(ProbeCodec.OffsetSendNs)).Should().Be(GoldenProbes.SendNs);
        BinaryPrimitives.ReadInt64BigEndian(packet.AsSpan(ProbeCodec.OffsetTurnaroundNs)).Should().Be(GoldenProbes.TurnaroundNs);
        BinaryPrimitives.ReadInt64BigEndian(packet.AsSpan(ProbeCodec.OffsetResponderReceiveNs)).Should().Be(GoldenProbes.ResponderReceiveNs);

        ProbeCodec.TryRead(packet, out var header).Should().BeTrue();
        header.Should().Be(new ProbeHeader(
            ProbeFlags.IsReply, ProbeType.Echo, GoldenProbes.Token, GoldenProbes.EchoSeq, GoldenProbes.Ttl, GoldenProbes.Tos,
            GoldenProbes.SendNs, GoldenProbes.TurnaroundNs, GoldenProbes.ResponderReceiveNs,
            BinaryPrimitives.ReadUInt64BigEndian(packet.AsSpan(ProbeCodec.OffsetProbeMac)),
            BinaryPrimitives.ReadUInt64BigEndian(packet.AsSpan(ProbeCodec.OffsetEchoMac))));
        Golden.AssertMatches($"GoldenFrames/{GoldenProbes.EchoSmall}.bin", GoldenProbes.Build(GoldenProbes.EchoSmall));
    }

    [Fact]
    public void ProbeCodec_GoldenLargeMtuAndMtuAck_RoundTrip()
    {
        foreach (var name in new[] { GoldenProbes.EchoLarge, GoldenProbes.Mtu, GoldenProbes.MtuAck })
        {
            var packet = Golden.ReadBytes($"GoldenFrames/{name}.bin");
            Golden.AssertMatches($"GoldenFrames/{name}.bin", GoldenProbes.Build(name));

            ProbeCodec.TryRead(packet, out var header).Should().BeTrue(name);
            var rewritten = (byte[])packet.Clone();
            rewritten.AsSpan(0, ProbeCodec.HeaderLength).Clear();
            ProbeCodec.Write(rewritten, header);
            rewritten.Should().Equal(packet, name);
            if (packet.Length > ProbeCodec.HeaderLength)
            {
                packet.AsSpan(ProbeCodec.HeaderLength).ToArray().Should().OnlyContain(b => b == GoldenValues.Padding, name);
            }
        }

        var large = Golden.ReadBytes($"GoldenFrames/{GoldenProbes.EchoLarge}.bin");
        large.Should().HaveCount(GoldenProbes.LargeBytes);
        ProbeCodec.TryRead(large, out var largeHeader).Should().BeTrue();
        largeHeader.Flags.Should().Be(ProbeFlags.IsReply | ProbeFlags.Large);

        var mtu = Golden.ReadBytes($"GoldenFrames/{GoldenProbes.Mtu}.bin");
        ProbeCodec.TryRead(mtu, out var mtuHeader).Should().BeTrue();
        mtuHeader.Type.Should().Be(ProbeType.Mtu);

        var ack = Golden.ReadBytes($"GoldenFrames/{GoldenProbes.MtuAck}.bin");
        ack.Should().HaveCount(ProbeLimits.MtuAckBytes);
        ProbeCodec.TryRead(ack, out var ackHeader).Should().BeTrue();
        ackHeader.Type.Should().Be(ProbeType.MtuAck);
        ackHeader.Seq.Should().Be(mtuHeader.Seq);
        ackHeader.Token.Should().Be(mtuHeader.Token);
        ackHeader.MtuAckReceivedBytes.Should().Be((uint)mtu.Length);
        ack.AsSpan(36, 20).ToArray().Should().OnlyContain(b => b == 0, "every other time field of an MtuAck is 0");
        ackHeader.ProbeMac.Should().Be(mtuHeader.ProbeMac, "an MtuAck carries the acknowledged probe's MAC (Contract gap 7)");
    }

    [Theory]
    [MemberData(nameof(Malformed))]
    public void ProbeCodec_TryRead_ShortBadMagicBadVersionBadTypeReservedSet_ReturnsFalse(string variant)
    {
        var packet = GoldenProbes.Build(GoldenProbes.EchoSmall);
        switch (variant)
        {
            case "short": packet = packet[..71]; break;
            case "magic": packet[0] = (byte)'X'; break;
            case "version": packet[ProbeCodec.OffsetVersion] = 2; break;
            case "type0": packet[ProbeCodec.OffsetType] = 0; break;
            case "type4": packet[ProbeCodec.OffsetType] = 4; break;
            case "reserved7": packet[ProbeCodec.OffsetReserved7] = 1; break;
            default: throw new ArgumentOutOfRangeException(nameof(variant), variant, null);
        }

        ProbeCodec.TryRead(packet, out var header).Should().BeFalse();
        header.Should().Be(default(ProbeHeader));
        ProbeCodec.TryPeek(packet, out _, out _).Should().BeFalse();
    }

    [Fact]
    public void ProbeCodec_TryPeek_ValidProbe_ReturnsTypeAndToken()
    {
        ProbeCodec.TryPeek(GoldenProbes.Build(GoldenProbes.Mtu), out var type, out var token).Should().BeTrue();

        type.Should().Be(ProbeType.Mtu);
        token.Should().Be(GoldenProbes.Token);
    }

    [Fact]
    public void ProbeCodec_WriteShorterThanHeader_Throws()
    {
        var act = () => ProbeCodec.Write(new byte[71], default);

        act.Should().Throw<ArgumentException>();
    }
}
