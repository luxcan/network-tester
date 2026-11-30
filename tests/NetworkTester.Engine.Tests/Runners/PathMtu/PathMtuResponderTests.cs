using System.Buffers.Binary;
using NetworkTester.Domain.Specs;
using NetworkTester.Engine.Tests.Support.Echo;
using NetworkTester.Engine.Tests.Support.PathMtu;
using NetworkTester.Protocol.Probes;

namespace NetworkTester.Engine.Tests.Runners.PathMtu;

public sealed class PathMtuResponderTests
{
    [Fact]
    public async Task Ack_CarriesReceivedPayloadSizeAndValidEchoMac()
    {
        await using var loop = MtuLoopback.Start(proxy: false);
        var armed = loop.Arm(MtuLoopback.Spec(TestDirection.InitiatorToResponder));
        using var client = ProbeBuilder.Client();
        var probe = MtuProbes.Probe(armed.Token, armed.Key, 7, 1_000);

        client.SendTo(probe, loop.DataEndPoint);

        var ack = ProbeBuilder.Receive(client, TimeSpan.FromSeconds(2));
        ack.Should().NotBeNull().And.HaveCount(ProbeLimits.MtuAckBytes, "the ack is 72 bytes whatever the probe's size (P-8.5)");
        ProbeCodec.TryRead(ack, out var header).Should().BeTrue();
        header.Type.Should().Be(ProbeType.MtuAck);
        header.Flags.Should().HaveFlag(ProbeFlags.IsReply);
        header.Seq.Should().Be(7u);
        header.Token.Should().Be(armed.Token);
        BinaryPrimitives.ReadUInt32BigEndian(ack.AsSpan(ProbeCodec.OffsetSendNs, 4)).Should().Be(1_000u, "bytes 32..36 = the received payload size");
        header.MtuAckReceivedBytes.Should().Be(1_000u);
        header.ProbeMac.Should().Be(BinaryPrimitives.ReadUInt64BigEndian(probe.AsSpan(ProbeCodec.OffsetProbeMac)), "bound to that exact probe");
        header.Ttl.Should().Be(ProbeCodec.NotAvailable);
        using var mac = new ProbeMac(armed.Key);
        mac.VerifyEchoMac(ack).Should().BeTrue();
    }

    [Fact]
    public async Task Probe_WithBadMac_NotAnswered()
    {
        await using var loop = MtuLoopback.Start(proxy: false);
        var armed = loop.Arm(MtuLoopback.Spec(TestDirection.InitiatorToResponder));
        using var client = ProbeBuilder.Client();
        var probe = MtuProbes.Probe(armed.Token, armed.Key, 7, 1_000);
        probe[ProbeCodec.OffsetProbeMac] ^= 0xFF;

        client.SendTo(probe, loop.DataEndPoint);

        ProbeBuilder.Receive(client, TimeSpan.FromMilliseconds(300)).Should().BeNull("a bad probe MAC is dropped silently (P-12.2)");
        armed.Session.Counters.DroppedBadMac.Should().Be(1);
    }
}
