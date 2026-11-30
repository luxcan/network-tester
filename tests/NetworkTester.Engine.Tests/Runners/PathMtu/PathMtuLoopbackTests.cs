using System.Net;
using NetworkTester.Domain.Runs;
using NetworkTester.Domain.Specs;
using NetworkTester.Engine.Runners.UdpEcho;
using NetworkTester.Engine.Runs;
using NetworkTester.Engine.Tests.Support.PathMtu;
using NetworkTester.Platform.Windows.Network;

namespace NetworkTester.Engine.Tests.Runners.PathMtu;

/// <summary>Runner and responder on loopback through the PRP 22 impairment proxy, whose size caps stand in for a tunnel (G8).</summary>
public sealed class PathMtuLoopbackTests
{
    [Fact]
    public async Task Forward_ProxyCap1372_LargestPassing1372()
    {
        await using var loop = MtuLoopback.Start(forward: MtuLoopback.Cap(1372));

        var run = await loop.RunAsync(MtuLoopback.Spec(TestDirection.InitiatorToResponder));

        var summary = run.Summary;
        summary.ForwardLargestPayload.Should().Be(1372);
        summary.ForwardPathMtu.Should().Be(1400, "the analyser adds the 28 B of IPv4 + UDP headers (M-14)");
        summary.IcmpReturnedForward.Should().BeFalse("the proxy blackholes oversized probes silently");
        run.Output.Steps.Should().NotContain(s => s.LocalMessageSize, "loopback never refuses a size locally");
        run.Output.Steps.Where(s => !s.NoDf).Should().OnlyContain(s => s.Direction == TestDirection.InitiatorToResponder);
        run.Progress.Samples.OfType<RunSample.MtuStep>().Should().HaveCount(run.Output.Steps.Length, "every try is reported");
        run.Report.Mtu!.ForwardLargestPayload.Should().Be(1372, "the responder's own record of what arrived");
        run.ResponderSession.Progress.Should().NotBeEmpty().And.OnlyContain(p => p.Mtu != null && p.Mtu.Direction == TestDirection.InitiatorToResponder);
    }

    [Fact]
    public async Task Reverse_ProxyCap1372OnReturnOnly_ReverseFindsCapForwardFull()
    {
        await using var loop = MtuLoopback.Start(reverse: MtuLoopback.Cap(1372));

        var forward = await loop.RunAsync(MtuLoopback.Spec(TestDirection.InitiatorToResponder));
        var reverse = await loop.RunAsync(MtuLoopback.Spec(TestDirection.ResponderToInitiator));

        reverse.Report.Mtu!.ReversePathMtu.Should().Be(1400, "the responder's own search found the return cap");
        reverse.Report.Mtu.IcmpReturnedReverse.Should().BeFalse();
        var both = reverse.Output.ApplyTo(forward.Output.ApplyTo(RunSummary.Empty, forward.Report), reverse.Report).Mtu!;
        both.ForwardPathMtu.Should().Be(1500, "the forward path carries the 1,472 B ceiling");
        both.ReversePathMtu.Should().Be(1400);
        both.ReverseLargestPayload.Should().Be(1372);
        both.SmallerPathMtu.Should().Be(1400);
        reverse.Output.Steps.Should().OnlyContain(s => s.Direction == TestDirection.ResponderToInitiator && s.Acked && s.SizeBytes <= 1372,
            "the initiator answers only what reached it");
        reverse.Report.MtuSteps.Should().Contain(s => !s.Acked && s.SizeBytes > 1372, "the responder's report keeps its raw tries, lost sizes included");
        forward.Report.MtuSteps.Should().BeEmpty("the forward search is the initiator's");
    }

    [Fact]
    public async Task Reverse_InitiatorNeedsNoListener()
    {
        await using var loop = MtuLoopback.Start(proxy: false);
        var opened = 0;
        var connected = false;
        IPEndPoint? remote = null;

        var run = await loop.RunAsync(MtuLoopback.Spec(TestDirection.ResponderToInitiator), peer =>
        {
            opened++;
            var channel = new SocketDatagramChannel(peer, new WindowsUdpSocketOptions());
            connected = channel.Socket.Connected;
            remote = (IPEndPoint?)channel.Socket.RemoteEndPoint;
            return channel;
        });

        opened.Should().Be(1, "the runner opens exactly one socket");
        connected.Should().BeTrue("the only initiator socket is the connected, ephemeral one");
        remote.Should().Be(loop.DataEndPoint);
        run.Output.Steps.Should().NotBeEmpty("the responder's probes arrived on it");
        run.Report.Mtu!.ReversePathMtu.Should().Be(1500);
    }

    [Fact]
    public async Task FragmentCheck_ProxyPassesNoDf_FragmentsPassTrue()
    {
        await using var loop = MtuLoopback.Start(forward: MtuLoopback.Cap(1372, passNoDf: true));

        var run = await loop.RunAsync(MtuLoopback.Spec(TestDirection.InitiatorToResponder));

        run.Output.Steps.Where(s => s.NoDf).Should().NotBeEmpty().And.OnlyContain(s => s.SizeBytes == 1472);
        run.Summary.FragmentsPass.Should().BeTrue();
        run.Summary.ForwardPathMtu.Should().Be(1400, "the non-DF probe is not part of the search");
    }

    [Fact]
    public async Task FragmentCheck_ProxyDropsNoDf_FragmentsPassFalse()
    {
        await using var loop = MtuLoopback.Start(forward: MtuLoopback.Cap(1372));

        var run = await loop.RunAsync(MtuLoopback.Spec(TestDirection.InitiatorToResponder));

        run.Output.Steps.Count(s => s.NoDf).Should().Be(3, "3 tries, none acknowledged");
        run.Summary.FragmentsPass.Should().BeFalse();
    }

    [Fact]
    public async Task FragmentCheck_PathAt1500_ReportsNull()
    {
        await using var loop = MtuLoopback.Start();

        var run = await loop.RunAsync(MtuLoopback.Spec(TestDirection.InitiatorToResponder));

        run.Output.Steps.Should().NotContain(s => s.NoDf, "at 1,500 the question does not arise");
        run.Summary.FragmentsPass.Should().BeNull();
        run.Summary.ForwardPathMtu.Should().Be(1500);
        run.Output.Steps.Select(s => s.SizeBytes).Should().Equal([1472, 548], "the ceiling, then the floor check");
    }
}
