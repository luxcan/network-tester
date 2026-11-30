using System.Net;
using Microsoft.Extensions.Time.Testing;
using NetworkTester.Domain.Activity;
using NetworkTester.Engine.Control;
using NetworkTester.Engine.Tests.Support.Control;
using NetworkTester.Protocol;
using NetworkTester.Protocol.Messages;
using NetworkTester.Tests.Shared;

namespace NetworkTester.Engine.Tests.Control;

public sealed class ControlListenerTests
{
    private readonly FakeTimeProvider _time = TestTimes.NewFakeTime();

    private static TestDeviceOptions WithHolders => new()
    {
        ExtraHandlers = [new HoldingHandler(ControlPurposes.Test), new HoldingHandler(ControlPurposes.PeerLink)],
    };

    [Fact]
    public async Task ControlListener_UnpairedClient_ReceivesNoApplicationFrameAndIsClosed()
    {
        await using var server = await TestDevice.StartAsync("HQ", _time);
        await using var stranger = await TestIdentity.CreateAsync();

        var frame = await RawTlsClient.FirstFrameAsync(stranger.Identity, server.Port, RawTlsClient.Hello(stranger.Identity.Id.Value, HelloPurpose.Test));

        frame.Should().BeNull("an unpaired certificate gets no application byte (G4)");
    }

    [Fact]
    public async Task ControlListener_RevokedClient_IsDroppedSilently()
    {
        await using var server = await TestDevice.StartAsync("HQ", _time, WithHolders);
        await using var client = await TestDevice.StartAsync("Branch-02", _time);
        await server.PinMutuallyAsync(client);
        server.Pins.Unpin(client.Identity.Fingerprint, deny: true);
        await server.Pairing.OpenWindowAsync(CancellationToken.None);

        var test = await client.DialAsync(server, ControlPurposes.Test);
        var pair = await RawTlsClient.FirstFrameAsync(client.Identity, server.Port, RawTlsClient.Hello(client.Identity.Id.Value, HelloPurpose.Pair));

        test.Failure.Should().Be(DialFailure.NotPaired);
        test.FailureText.Should().Be("HQ does not accept this device: it is not paired there, or it revoked this device. Pair again.");
        pair.Should().BeNull("the deny list wins over an open pairing window");
    }

    [Fact]
    public async Task ControlListener_HelloDeviceIdNotMatchingPin_IsDroppedSilently()
    {
        await using var server = await TestDevice.StartAsync("HQ", _time, WithHolders);
        await using var client = await TestDevice.StartAsync("Branch-02", _time);
        await server.PinMutuallyAsync(client);

        var frame = await RawTlsClient.FirstFrameAsync(client.Identity, server.Port, RawTlsClient.Hello(Guid.NewGuid(), HelloPurpose.Test));
        var honest = await RawTlsClient.FirstFrameAsync(client.Identity, server.Port, RawTlsClient.Hello(client.Identity.Id.Value, HelloPurpose.Test));

        frame.Should().BeNull();
        honest!.Type.Should().Be(MessageTypes.HelloAck, "the same certificate with its own device id is admitted");
    }

    [Fact]
    public async Task ControlListener_SixthFailedHandshakeInOneMinute_ClosedBeforeTls()
    {
        await using var server = await TestDevice.StartAsync("HQ", _time, WithHolders);
        await using var client = await TestDevice.StartAsync("Branch-02", _time);
        await server.PinMutuallyAsync(client);
        await using var stranger = await TestIdentity.CreateAsync();
        var refused = RefusalCounter(server, 5);

        for (var i = 0; i < 5; i++)
        {
            (await RawTlsClient.FirstFrameAsync(stranger.Identity, server.Port)).Should().BeNull();
        }

        await AsyncAssert.CompletesAsync(refused);
        using (var sixth = await RawTlsClient.TcpConnectAsync(server.Port))
        {
            (await RawTlsClient.ClosedByServerAsync(sixth)).Should().BeTrue("a blocked IP is closed before any ServerHello");
        }

        (await client.DialAsync(server, ControlPurposes.Test)).Succeeded.Should().BeFalse("even a paired device is blocked from that IP for the minute");
        _time.Advance(TimeSpan.FromSeconds(61));
        var resumed = await client.DialAsync(server, ControlPurposes.Test);

        resumed.Succeeded.Should().BeTrue(resumed.FailureText);
        await resumed.Connection!.DisposeAsync();
    }

    [Fact]
    public async Task ControlListener_SilentClientAfterTcpConnect_ClosedAfter5Seconds()
    {
        await using var server = await TestDevice.StartAsync("HQ", _time);
        var armed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        server.Listener.HandshakeTimerArmed += (_, _) => armed.TrySetResult();

        using var silent = await RawTlsClient.TcpConnectAsync(server.Port);
        await AsyncAssert.CompletesAsync(armed.Task);
        _time.Advance(TimeSpan.FromSeconds(4));
        silent.Poll(0, System.Net.Sockets.SelectMode.SelectRead).Should().BeFalse("still open before 5 s");
        _time.Advance(TimeSpan.FromSeconds(1));

        (await RawTlsClient.ClosedByServerAsync(silent)).Should().BeTrue();
    }

    [Fact]
    public async Task ControlListener_NinthConcurrentTestConnection_Refused()
    {
        await using var server = await TestDevice.StartAsync("HQ", _time, WithHolders);
        await using var client = await TestDevice.StartAsync("Branch-02", _time);
        await server.PinMutuallyAsync(client);
        var open = new List<ControlConnection>();
        try
        {
            for (var i = 0; i < 8; i++)
            {
                var dial = await client.DialAsync(server, ControlPurposes.Test);
                dial.Succeeded.Should().BeTrue(dial.FailureText);
                open.Add(dial.Connection!);
            }

            var peerLink = await client.DialAsync(server, ControlPurposes.PeerLink);
            peerLink.Succeeded.Should().BeTrue("peerLink connections are not counted against the 8");
            open.Add(peerLink.Connection!);

            var ninth = await client.DialAsync(server, ControlPurposes.Test);

            ninth.Succeeded.Should().BeFalse();
            ninth.RemoteErrorCode.Should().Be(ErrorCodes.Internal);
            ninth.Failure.Should().Be(DialFailure.TooManyConnections, "the cap is an answer from a paired device, not a drop");
            ninth.FailureText.Should().EndWith(" has too many connections open right now. Try again in a minute.");
        }
        finally
        {
            foreach (var connection in open)
            {
                await connection.DisposeAsync();
            }
        }
    }

    [Fact]
    public async Task ControlListener_RefusedConnections_OneActivityRowPerSourcePerFiveMinutes()
    {
        await using var server = await TestDevice.StartAsync("HQ", _time);
        await using var stranger = await TestIdentity.CreateAsync();
        var refused = RefusalCounter(server, 14);

        for (var i = 0; i < 14; i++)
        {
            (await RawTlsClient.FirstFrameAsync(stranger.Identity, server.Port)).Should().BeNull();
        }

        await AsyncAssert.CompletesAsync(refused);
        server.Activity.Entries.Should().BeEmpty("the row is written when the 5-minute window ends");
        _time.Advance(TimeSpan.FromMinutes(5));
        var row = await AsyncAssert.CompletesAsync(server.Activity.WaitForAsync(e => e.Kind == ActivityKind.RefusedConnections));

        server.Activity.Entries.Should().ContainSingle();
        row.EventText.Should().Be("Refused connections");
        row.DevicesText.Should().Be("from 127.0.0.1");
        row.StartedByText.Should().Be("not a paired device");
        row.OutcomeText.Should().Be("14 refused in 5 min, dropped silently");
        row.OutcomeTone.Should().Be(OutcomeTone.Error);
    }

    [Fact]
    public async Task ControlListener_CloseConnectionsForFingerprint_ClosesOpenSessionsAtOnce()
    {
        await using var server = await TestDevice.StartAsync("HQ", _time, WithHolders);
        await using var client = await TestDevice.StartAsync("Branch-02", _time);
        await server.PinMutuallyAsync(client);
        var accepted = new TaskCompletionSource<AuthenticatedConnectionEventArgs>(TaskCreationOptions.RunContinuationsAsynchronously);
        server.Listener.AuthenticatedConnectionAccepted += (_, e) => accepted.TrySetResult(e);
        var dial = await client.DialAsync(server, ControlPurposes.Test);
        await using var connection = dial.Connection!;
        var reached = await AsyncAssert.CompletesAsync(accepted.Task);

        await server.Listener.CloseConnectionsAsync(client.Identity.Fingerprint);

        await AsyncAssert.CompletesAsync(connection.Completion);
        reached.Peer.Should().Be(client.Identity.Id);
        reached.Purpose.Should().Be(ControlPurposes.Test);
        reached.LocalPort.Should().Be(server.Port);
    }

    [Fact]
    public async Task ControlListener_ClientWithNoCommonVersion_GetsUnsupportedVersion()
    {
        await using var server = await TestDevice.StartAsync("HQ", _time, WithHolders);
        await using var client = await TestDevice.StartAsync("Branch-02", _time);
        await server.PinMutuallyAsync(client);

        var frame = await RawTlsClient.FirstFrameAsync(client.Identity, server.Port, RawTlsClient.Hello(client.Identity.Id.Value, HelloPurpose.Test, 2, 3));

        frame!.Type.Should().Be(MessageTypes.Error);
        Protocol.Serialization.MessageSerializer.Unwrap<ErrorBody>(frame).Should().Be(new ErrorBody(ErrorCodes.UnsupportedVersion, "1..1"));
    }

    private static Task RefusalCounter(TestDevice server, int expected)
    {
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var count = 0;
        server.Listener.ConnectionRefused += (_, source) =>
        {
            source.Should().Be(IPAddress.Loopback);
            if (Interlocked.Increment(ref count) == expected)
            {
                done.TrySetResult();
            }
        };
        return done.Task;
    }
}
