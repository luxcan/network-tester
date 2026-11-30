using System.Net.Sockets;
using NetworkTester.Domain.Runs;
using NetworkTester.Domain.Samples;
using NetworkTester.Engine.Runners.UdpEcho;
using NetworkTester.Engine.Tests.Support.Echo;
using NetworkTester.Engine.Tests.Timing;
using NetworkTester.Platform.Windows.Network;

namespace NetworkTester.Engine.Tests.Runners;

[Collection(MeasurementModeCollection.Name)]
public sealed class UdpEchoRunnerTests
{
    [Fact]
    public async Task RunAsync_ConnectedSocket_HasDontFragment()
    {
        await using var echo = await EchoLoopback.StartAsync(proxy: false);
        SocketDatagramChannel? opened = null;
        var dontFragment = false;

        await echo.RunAsync(EchoLoopback.Spec(TimeSpan.FromMilliseconds(200)), channel: peer =>
        {
            opened = new SocketDatagramChannel(peer, new WindowsUdpSocketOptions());
            dontFragment = opened.Socket.DontFragment;
            return opened;
        });

        opened.Should().NotBeNull();
        dontFragment.Should().BeTrue("every probe leaves with DF set (P-8.3); the reply direction is UdpDataPortTests'");
    }

    [Fact]
    public async Task RunAsync_ChannelReturnsMessageSize_RecordedSendFailedNotLost()
    {
        await using var echo = await EchoLoopback.StartAsync(proxy: false);

        var run = await echo.RunAsync(EchoLoopback.Spec(TimeSpan.FromSeconds(1)), channel: peer =>
            new TooBigChannel(new SocketDatagramChannel(peer, new WindowsUdpSocketOptions()), 1_000));

        var large = run.Output.Samples.Where(s => s.SizeClass == SizeClass.Large).ToList();
        large.Should().HaveCount(5).And.AllSatisfy(s => s.Status.Should().Be(EchoStatus.SendFailedMessageSize));
        run.Output.Samples.Where(s => s.SizeClass == SizeClass.Small).Should().AllSatisfy(s => s.Status.Should().Be(EchoStatus.Received));
        var latency = run.Output.ApplyTo(RunSummary.Empty, run.Report).Latency!;
        latency.LargeSendFailures.Should().Be(5);
        latency.LargeLoss!.Lost.Should().Be(0, "a local WSAEMSGSIZE is never loss (P-8.3)");
    }

    [Fact]
    public async Task RunAsync_DscpOtherThanZero_RefusedBeforeAnyProbe()
    {
        await using var echo = await EchoLoopback.StartAsync(proxy: false);
        var spec = EchoLoopback.Spec(TimeSpan.FromSeconds(1)) with { Dscp = 46 };
        var armed = echo.Arm(spec);
        var session = new TestEchoSession(armed.Token, armed.Key, echo.Target, echo.Clock);
        var opened = false;
        var runner = echo.CreateRunner(peer =>
        {
            opened = true;
            return new SocketDatagramChannel(peer, new WindowsUdpSocketOptions());
        });

        var act = () => runner.RunAsync(spec, session, new RecordingProgress(), CancellationToken.None);

        await act.Should().ThrowAsync<ArgumentOutOfRangeException>("the probes would not carry the DSCP the run records");
        opened.Should().BeFalse("nothing is sent for a refused spec");
    }

    [Fact]
    public void ProbeCount_QuickCheck_Is1500()
    {
        UdpEchoRunner.ProbeCount(Domain.Specs.UdpEchoSpec.Default(TimeSpan.FromSeconds(30))).Should().Be(1_500);
    }

    /// <summary>A real channel whose stack "refuses" datagrams above a size with WSAEMSGSIZE (G7).</summary>
    private sealed class TooBigChannel(IDatagramChannel inner, int limit) : IDatagramChannel
    {
        public AddressFamily Family => inner.Family;

        public int Send(ReadOnlySpan<byte> datagram, out SocketError error)
        {
            if (datagram.Length > limit)
            {
                error = SocketError.MessageSize;
                return 0;
            }

            return inner.Send(datagram, out error);
        }

        public int Receive(Span<byte> buffer, out SocketError error) => inner.Receive(buffer, out error);

        public bool WaitReadable(int microseconds) => inner.WaitReadable(microseconds);

        public void SetDontFragment(bool enabled) => inner.SetDontFragment(enabled);

        public void Dispose() => inner.Dispose();
    }
}
