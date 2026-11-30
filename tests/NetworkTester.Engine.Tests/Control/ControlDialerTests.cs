using System.Net;
using System.Net.Sockets;
using Microsoft.Extensions.Time.Testing;
using NetworkTester.Domain.Devices;
using NetworkTester.Engine.Control;
using NetworkTester.Engine.Tests.Support.Control;
using NetworkTester.Engine.Tests.Support.Net;
using NetworkTester.Protocol;
using NetworkTester.Protocol.Messages;
using NetworkTester.Tests.Shared;

namespace NetworkTester.Engine.Tests.Control;

public sealed class ControlDialerTests
{
    private readonly FakeTimeProvider _time = TestTimes.NewFakeTime();

    [Fact]
    public async Task ControlDialer_UnknownHost_ReturnsDnsFailedText()
    {
        await using var client = await TestDevice.StartAsync("HQ", _time);

        var outcome = await AsyncAssert.CompletesAsync(
            client.Dialer.DialAsync(new DialRequest("nosuchhost.invalid", 47300, ControlPurposes.Pair, null, "nosuchhost.invalid"), CancellationToken.None),
            TimeSpan.FromSeconds(30));

        outcome.Failure.Should().Be(DialFailure.DnsFailed);
        outcome.FailureText.Should().Be("Could not find nosuchhost.invalid: check the address.");
    }

    [Fact]
    public async Task ControlDialer_ClosedPort_ReturnsRefusedNotRunningText()
    {
        await using var client = await TestDevice.StartAsync("HQ", _time);
        int closedPort;
        using (var reservation = PortReservation.ReserveTcp())
        {
            closedPort = reservation.Port;
        }

        var outcome = await AsyncAssert.CompletesAsync(
            client.Dialer.DialAsync(new DialRequest("127.0.0.1", closedPort, ControlPurposes.Pair, null, "127.0.0.1"), CancellationToken.None));

        outcome.Failure.Should().Be(DialFailure.Refused);
        outcome.FailureText.Should().Be("Network Tester is not running there.");
    }

    [Fact]
    public async Task ControlDialer_ConnectTimesOut_ReturnsFirewallText()
    {
        var connector = new HangingConnector();
        await using var client = await TestDevice.StartAsync("HQ", _time, new TestDeviceOptions { Connector = connector });

        var dial = client.Dialer.DialAsync(new DialRequest("10.20.0.5", 47300, ControlPurposes.Pair, null, "10.20.0.5:47300"), CancellationToken.None);
        await AsyncAssert.CompletesAsync(connector.Entered);
        _time.Advance(TimeSpan.FromSeconds(5));
        var outcome = await AsyncAssert.CompletesAsync(dial);

        outcome.Failure.Should().Be(DialFailure.TimedOut, "no SYN-ACK within the 5 s connect timeout");
        outcome.FailureText.Should().Be(
            "No answer on port 47300 after 5 s. This is usually a firewall drop, not a wrong code. Ask the other person to check the line under their code.");
    }

    [Fact]
    public async Task ControlDialer_ConnectReportsTimedOut_ReturnsFirewallText()
    {
        await using var client = await TestDevice.StartAsync("HQ", _time, new TestDeviceOptions { Connector = new TimingOutConnector() });

        var outcome = await AsyncAssert.CompletesAsync(
            client.Dialer.DialAsync(new DialRequest("10.20.0.5", 47300, ControlPurposes.Pair, null, "10.20.0.5:47300"), CancellationToken.None));

        outcome.Failure.Should().Be(DialFailure.TimedOut);
        outcome.FailureText.Should().Be(
            "No answer on port 47300 after 5 s. This is usually a firewall drop, not a wrong code. Ask the other person to check the line under their code.");
    }

    [Fact]
    public async Task ControlDialer_ServerPresentsDifferentCertificate_ReturnsIdentityChanged()
    {
        await using var server = await TestDevice.StartAsync("Branch-02", _time);
        await using var client = await TestDevice.StartAsync("HQ", _time);
        await server.PinMutuallyAsync(client);
        await using var impostor = await TestDevice.StartAsync("Branch-02", _time);

        var outcome = await AsyncAssert.CompletesAsync(client.Dialer.DialAsync(
            new DialRequest("127.0.0.1", impostor.Port, ControlPurposes.Test, server.Identity.Id, "Branch-02"), CancellationToken.None));

        outcome.Failure.Should().Be(DialFailure.IdentityChanged);
        outcome.FailureText.Should().Be("Branch-02's identity changed - re-pair.");
    }

    [Fact]
    public async Task ControlDialer_ServerOffersNoCommonVersion_ReturnsVersionMismatchText()
    {
        await using var client = await TestDevice.StartAsync("HQ", _time);
        await using var fake = await TestIdentity.CreateAsync();
        using var listener = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        listener.Bind(new IPEndPoint(IPAddress.Loopback, 0));
        listener.Listen(1);
        var serve = ServeVersionErrorAsync(listener, fake);

        var outcome = await AsyncAssert.CompletesAsync(client.Dialer.DialAsync(
            new DialRequest("127.0.0.1", ((IPEndPoint)listener.LocalEndPoint!).Port, ControlPurposes.Pair, null, "Branch-02"), CancellationToken.None));
        await AsyncAssert.CompletesAsync(serve);

        outcome.Failure.Should().Be(DialFailure.VersionMismatch);
        outcome.FailureText.Should().Be("Branch-02 runs 2..3; this needs protocol 1..1. Update Branch-02.");
    }

    [Fact]
    public async Task ControlDialer_ServerDropsUnknownClient_ReturnsNotPaired()
    {
        await using var server = await TestDevice.StartAsync("Branch-02", _time);
        await using var client = await TestDevice.StartAsync("HQ", _time);

        // Only the client pins the server: the server drops it after TLS 1.3 completes on the client (G3).
        await client.Devices.UpsertPeerAsync(server.AsPeer(), CancellationToken.None);
        client.Pins.Pin(server.Identity.Fingerprint, server.Identity.Id);

        var outcome = await client.DialAsync(server, ControlPurposes.Test);

        outcome.Failure.Should().Be(DialFailure.NotPaired);
        outcome.FailureText.Should().Be("Branch-02 does not accept this device: it is not paired there, or it revoked this device. Pair again.");
    }

    [Fact]
    public async Task ControlDialer_PairedPeer_ConnectsWithNegotiatedVersionAndProtocol()
    {
        await using var server = await TestDevice.StartAsync("Branch-02", _time, new TestDeviceOptions { ExtraHandlers = [new HoldingHandler(ControlPurposes.Test)] });
        await using var client = await TestDevice.StartAsync("HQ", _time);
        await server.PinMutuallyAsync(client);

        var outcome = await client.DialAsync(server, ControlPurposes.Test);
        await using var connection = outcome.Connection!;

        outcome.Succeeded.Should().BeTrue(outcome.FailureText);
        connection.ProtocolVersion.Should().Be(1);
        connection.RemoteDeviceId.Should().Be(server.Identity.Id);
        connection.RemoteHelloAck!.DeviceName.Should().Be("Branch-02");
        connection.RemoteHelloAck.ObservedSourceAddress.Should().Be("127.0.0.1");
        connection.NegotiatedProtocol.Should().BeOneOf(System.Security.Authentication.SslProtocols.Tls13, System.Security.Authentication.SslProtocols.Tls12);
        client.Registry.ByFingerprint(server.Identity.Fingerprint).Should().Contain(connection);
    }

    [Theory]
    [InlineData(DialFailure.DnsFailed, "Could not find branch02.example.lan: check the address.")]
    [InlineData(DialFailure.NoRoute, "No route to branch02.example.lan from this PC.")]
    [InlineData(DialFailure.Refused, "Network Tester is not running there.")]
    [InlineData(DialFailure.TimedOut, "No answer on port 47300 after 5 s. This is usually a firewall drop, not a wrong code. Ask the other person to check the line under their code.")]
    [InlineData(DialFailure.IdentityChanged, "Branch-02's identity changed - re-pair.")]
    [InlineData(DialFailure.VersionMismatch, "Branch-02 runs 2..3; this needs protocol 1..1. Update Branch-02.")]
    [InlineData(DialFailure.NotPaired, "Branch-02 does not accept this device: it is not paired there, or it revoked this device. Pair again.")]
    [InlineData(DialFailure.TlsFailed, "Could not set up a secure connection with Branch-02. Check that both devices run Network Tester.")]
    [InlineData(DialFailure.TooManyConnections, "Branch-02 has too many connections open right now. Try again in a minute.")]
    public void DialFailureMessages_EveryLayer_MatchesProtocolTable(DialFailure failure, string expected)
    {
        var request = new DialRequest("branch02.example.lan", 47300, ControlPurposes.Test, DeviceId.New(), "Branch-02");

        DialFailureMessages.For(failure, request, "2..3").Should().Be(expected);
    }

    private static async Task ServeVersionErrorAsync(Socket listener, TestIdentity identity)
    {
        using var socket = await listener.AcceptAsync();
        await using var stream = new System.Net.Security.SslStream(new NetworkStream(socket, ownsSocket: false));
        await stream.AuthenticateAsServerAsync(TlsOptions.Server(identity.Identity, _ => true), CancellationToken.None);
        var hello = await RawFrames.ReadAsync(stream);
        hello!.Type.Should().Be(MessageTypes.Hello);
        await RawFrames.WriteAsync(stream, RawFrames.Envelope(MessageTypes.Error, new ErrorBody(ErrorCodes.UnsupportedVersion, "2..3"), seq: 1));
        await RawFrames.ReadAsync(stream);
    }

    /// <summary>Never connects: only the dialer's 5 s connect timeout ends the attempt.</summary>
    private sealed class HangingConnector : ISocketConnector
    {
        private readonly TaskCompletionSource _entered = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task Entered => _entered.Task;

        public async Task<Socket> ConnectAsync(IPEndPoint remote, IPAddress? bindAddress, CancellationToken ct)
        {
            _entered.TrySetResult();
            await Task.Delay(Timeout.Infinite, ct);
            throw new InvalidOperationException("Unreachable: the delay only ends by cancellation.");
        }
    }

    private sealed class TimingOutConnector : ISocketConnector
    {
        public Task<Socket> ConnectAsync(IPEndPoint remote, IPAddress? bindAddress, CancellationToken ct) =>
            Task.FromException<Socket>(new SocketException((int)SocketError.TimedOut));
    }
}
