using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using Microsoft.Extensions.Logging.Abstractions;
using NetworkTester.Domain.Specs;
using NetworkTester.Engine.Hosting;
using NetworkTester.Engine.Runners.PathMtu;
using NetworkTester.Engine.Runners.UdpEcho;
using NetworkTester.Engine.Sessions;
using NetworkTester.Engine.Tests.Support.Echo;
using NetworkTester.Engine.Tests.Support.Fakes;
using NetworkTester.Engine.Tests.Support.PathMtu;
using NetworkTester.Engine.Timing;
using NetworkTester.Platform.Windows.Network;
using NetworkTester.Protocol.Probes;

namespace NetworkTester.Engine.Tests.Runners;

public sealed class UdpDataPortTests
{
    [Fact]
    public async Task Start_BothSockets_HaveDontFragmentAndConnResetOff()
    {
        await using var v4 = Port("127.0.0.1");
        await using var v6 = Port("::1");
        v4.Start();
        v6.Start();

        v4.SocketV4!.DontFragment.Should().BeTrue("every echo reply leaves with DF set (P-8.3)");
        v6.SocketV6!.GetSocketOption(SocketOptionLevel.IPv6, (SocketOptionName)14).Should().Be(1);

        // An ICMP port unreachable for a reply must not break the receive thread (G6): the port still echoes afterwards.
        await using var echo = await EchoLoopback.StartAsync(proxy: false);
        var armed = echo.Arm(EchoLoopback.Spec(TimeSpan.FromSeconds(10)));
        using var gone = ProbeBuilder.Client();
        var deadEnd = ((IPEndPoint)gone.LocalEndPoint!).Serialize();
        gone.Dispose();
        echo.DataPort.SendReply(new byte[72], deadEnd);
        using var client = ProbeBuilder.Client();
        client.SendTo(ProbeBuilder.Echo(armed.Token, armed.Key, 1), echo.DataEndPoint);
        ProbeBuilder.Receive(client, TimeSpan.FromSeconds(2)).Should().NotBeNull();
    }

    [Fact]
    public async Task Admit_SessionDisposedUnderTheProbe_DroppedAndPortStillEchoes()
    {
        await using var echo = await EchoLoopback.StartAsync(proxy: false);
        var ended = echo.Arm(EchoLoopback.Spec(TimeSpan.FromSeconds(10)));
        var live = echo.Arm(EchoLoopback.Spec(TimeSpan.FromSeconds(10)));
        using var client = ProbeBuilder.Client();

        // The window ResponderSessionHost.Finish leaves: the MACs are disposed while the table still holds the session.
        ended.Session.Dispose();
        client.SendTo(ProbeBuilder.Echo(ended.Token, ended.Key, 1), echo.DataEndPoint);
        client.SendTo(ProbeBuilder.Echo(live.Token, live.Key, 1), echo.DataEndPoint);

        ProbeBuilder.Receive(client, TimeSpan.FromSeconds(2)).Should().NotBeNull("the receive thread survived and served the other session");
        echo.DataPort.DroppedSessionEnded.Should().Be(1, "one receive thread handles both in order");
        ProbeBuilder.Receive(client, TimeSpan.FromMilliseconds(300)).Should().BeNull("the ended session's probe got no echo");
    }

    [Fact]
    [Trait("Category", "Timing")]
    public async Task StopAsync_ReceiveThreadEndsAndPortIsFree()
    {
        var port = Port("127.0.0.1");
        port.Start();
        var bound = port.LocalEndPointV4!;

        var watch = Stopwatch.StartNew();
        await port.StopAsync();

        watch.Elapsed.Should().BeLessThan(TimeSpan.FromMilliseconds(500), "the socket closes and the thread leaves its 50 ms poll");
        using var again = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
        again.Invoking(s => s.Bind(bound)).Should().NotThrow();
    }

    [Fact]
    public async Task Start_PortTaken_ThrowsSocketException()
    {
        using var thief = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp) { ExclusiveAddressUse = true };
        thief.Bind(new IPEndPoint(IPAddress.Loopback, 0));
        await using var port = Port("127.0.0.1", ((IPEndPoint)thief.LocalEndPoint!).Port);

        port.Invoking(p => p.Start()).Should().Throw<SocketException>("the host words the failure as for the control port");
    }

    [Fact]
    public async Task MtuProbeBelow548_Dropped()
    {
        await using var loop = MtuLoopback.Start(proxy: false);
        var armed = loop.Arm(MtuLoopback.Spec(TestDirection.InitiatorToResponder));
        using var client = ProbeBuilder.Client();

        client.SendTo(MtuProbes.Probe(armed.Token, armed.Key, 1, 547), loop.DataEndPoint);

        ProbeBuilder.Receive(client, TimeSpan.FromMilliseconds(300)).Should().BeNull("no ack for a probe below the MTU floor (P-12.2)");
        loop.DataPort.DroppedBadSize.Should().Be(1);
    }

    [Fact]
    public async Task MtuProbeAbove8972_Dropped()
    {
        await using var loop = MtuLoopback.Start(proxy: false);
        var armed = loop.Arm(MtuLoopback.Spec(TestDirection.InitiatorToResponder));
        using var client = ProbeBuilder.Client();

        client.SendTo(MtuProbes.Probe(armed.Token, armed.Key, 1, ProbeLimits.MtuMaxIPv4 + 1), loop.DataEndPoint);
        client.SendTo(MtuProbes.Probe(armed.Token, armed.Key, 2, ProbeLimits.MtuMaxIPv4), loop.DataEndPoint);

        var ack = ProbeBuilder.Receive(client, TimeSpan.FromSeconds(2));
        ack.Should().NotBeNull("the largest allowed size is answered");
        ProbeCodec.TryRead(ack, out var header).Should().BeTrue();
        header.Seq.Should().Be(2u, "the oversized probe got no ack");
        loop.DataPort.DroppedBadSize.Should().Be(1);
    }

    [Fact]
    public async Task EchoTypeOnMtuSession_Dropped()
    {
        await using var loop = MtuLoopback.Start(proxy: false);
        var armed = loop.Arm(MtuLoopback.Spec(TestDirection.InitiatorToResponder));
        using var client = ProbeBuilder.Client();

        client.SendTo(ProbeBuilder.Echo(armed.Token, armed.Key, 1), loop.DataEndPoint);

        ProbeBuilder.Receive(client, TimeSpan.FromMilliseconds(300)).Should().BeNull();
        loop.DataPort.DroppedWrongType.Should().Be(1, "an Echo probe never reaches an MTU session");
    }

    [Fact]
    public async Task MtuTypeOnEchoSession_Dropped()
    {
        await using var echo = await EchoLoopback.StartAsync(proxy: false);
        var armed = echo.Arm(EchoLoopback.Spec(TimeSpan.FromSeconds(10)));
        using var client = ProbeBuilder.Client();

        client.SendTo(MtuProbes.Probe(armed.Token, armed.Key, 1, 1000), echo.DataEndPoint);

        ProbeBuilder.Receive(client, TimeSpan.FromMilliseconds(300)).Should().BeNull();
        echo.DataPort.DroppedWrongType.Should().Be(1, "an Mtu probe never reaches an echo session");
    }

    [Fact]
    public async Task MtuAck_NotExactly72Bytes_Dropped()
    {
        await using var loop = MtuLoopback.Start(proxy: false);
        var armed = loop.Arm(MtuLoopback.Spec(TestDirection.ResponderToInitiator));
        using var client = ProbeBuilder.Client();
        var probe = MtuProbes.Probe(armed.Token, armed.Key, 1, 600);
        ProbeCodec.TryRead(probe, out var header).Should().BeTrue();
        var longAck = new byte[ProbeLimits.MtuAckBytes + 8];
        using (var mac = new ProbeMac(armed.Key))
        {
            MtuAckWriter.Write(longAck, header, 600, mac);
        }

        client.SendTo(longAck, loop.DataEndPoint);
        client.SendTo(probe, loop.DataEndPoint);

        // One receive thread, in order: once the probe's ack is back, the long ack has been decided.
        ProbeBuilder.Receive(client, TimeSpan.FromSeconds(2)).Should().NotBeNull();
        loop.DataPort.DroppedBadSize.Should().Be(1, "an MtuAck is exactly 72 bytes (P-8.5)");
    }

    [Fact]
    public async Task MtuAck_BadMacFromAnotherPortWithHigherSeq_DoesNotRebindTheSession()
    {
        await using var loop = MtuLoopback.Start(proxy: false);
        var armed = loop.Arm(MtuLoopback.Spec(TestDirection.ResponderToInitiator));
        using var initiator = ProbeBuilder.Client();
        using var forger = ProbeBuilder.Client();
        initiator.SendTo(MtuProbes.Probe(armed.Token, armed.Key, 1, 600), loop.DataEndPoint);
        ProbeBuilder.Receive(initiator, TimeSpan.FromSeconds(2)).Should().NotBeNull("the announce teaches the port");
        var learned = armed.Session.LearnedPort;

        forger.SendTo(Ack(armed.Token, new byte[armed.Key.Length], seq: 1_000), loop.DataEndPoint);
        initiator.SendTo(MtuProbes.Probe(armed.Token, armed.Key, 2, 600), loop.DataEndPoint);

        // One receive thread, in order: once the second probe's ack is back, the forged ack has been decided.
        ProbeBuilder.Receive(initiator, TimeSpan.FromSeconds(2)).Should().NotBeNull("the real initiator is still admitted");
        armed.Session.Counters.DroppedBadMac.Should().Be(1, "the ack's echo MAC is checked before the port is learned (P-12.2, P-12.3)");
        armed.Session.LearnedPort.Should().Be(learned);
        armed.Session.HighestSeq.Should().Be(2u);
    }

    [Fact]
    public async Task MtuAck_ValidMacFromAnotherPort_DroppedWithoutRebinding()
    {
        await using var loop = MtuLoopback.Start(proxy: false);
        var armed = loop.Arm(MtuLoopback.Spec(TestDirection.ResponderToInitiator));
        using var initiator = ProbeBuilder.Client();
        using var other = ProbeBuilder.Client();
        initiator.SendTo(MtuProbes.Probe(armed.Token, armed.Key, 1, 600), loop.DataEndPoint);
        ProbeBuilder.Receive(initiator, TimeSpan.FromSeconds(2)).Should().NotBeNull();
        var learned = armed.Session.LearnedPort;

        other.SendTo(Ack(armed.Token, armed.Key, seq: 1_000), loop.DataEndPoint);
        initiator.SendTo(MtuProbes.Probe(armed.Token, armed.Key, 2, 600), loop.DataEndPoint);

        ProbeBuilder.Receive(initiator, TimeSpan.FromSeconds(2)).Should().NotBeNull();
        loop.DataPort.DroppedWrongPort.Should().Be(1, "an ack carries the responder's own seq, so it never rebinds the learned port");
        armed.Session.LearnedPort.Should().Be(learned);
        armed.Session.HighestSeq.Should().Be(2u, "ack seqs are not the initiator's seq space");
    }

    /// <summary>A 72-byte MtuAck for a 600 B probe with <paramref name="seq"/>, its echo MAC made with <paramref name="key"/>.</summary>
    private static byte[] Ack(SessionToken token, byte[] key, uint seq)
    {
        ProbeCodec.TryRead(MtuProbes.Probe(token, key, seq, 600), out var header).Should().BeTrue();
        var ack = new byte[ProbeLimits.MtuAckBytes];
        using var mac = new ProbeMac(key);
        MtuAckWriter.Write(ack, header, 600, mac);
        return ack;
    }

    private static UdpDataPort Port(string address, int dataPort = 0)
    {
        var options = new FixedOptionsMonitor<EngineOptions>(new EngineOptions { DataPort = dataPort, InterfaceAddress = address });
        return new UdpDataPort(
            new SessionTable(TimeProvider.System, options),
            new WindowsUdpSocketOptions(),
            new FakeProcessTimingPolicy(),
            new TimeProviderMonotonicClock(TimeProvider.System),
            options,
            NullLogger<UdpDataPort>.Instance);
    }
}
