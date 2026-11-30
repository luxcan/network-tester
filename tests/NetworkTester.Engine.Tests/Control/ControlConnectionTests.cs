using Microsoft.Extensions.Time.Testing;
using NetworkTester.Engine.Tests.Support.Control;
using NetworkTester.Protocol;
using NetworkTester.Protocol.Messages;
using NetworkTester.Protocol.Serialization;
using NetworkTester.Tests.Shared;

namespace NetworkTester.Engine.Tests.Control;

public sealed class ControlConnectionTests : IAsyncLifetime
{
    private readonly FakeTimeProvider _time = TestTimes.NewFakeTime();
    private TestIdentity? _server;
    private TestIdentity? _client;
    private TlsLoopback? _tls;

    private TlsLoopback Tls => _tls!;

    public async Task InitializeAsync()
    {
        _server = await TestIdentity.CreateAsync();
        _client = await TestIdentity.CreateAsync();
        _tls = await TlsLoopback.ConnectAsync(_server.Identity, _client.Identity);
    }

    public async Task DisposeAsync()
    {
        await _tls!.DisposeAsync();
        await _client!.DisposeAsync();
        await _server!.DisposeAsync();
    }

    [Fact]
    public async Task ControlConnection_FramesBothWays_SeqStartsAtOneAndIncreases()
    {
        await using var server = Tls.ServerConnection(_time);
        await using var client = Tls.ClientConnection(_time);

        await client.SendAsync(MessageTypes.Bye, new ByeBody(ByeReason.Done), null, CancellationToken.None);
        await client.SendAsync(MessageTypes.Bye, new ByeBody(ByeReason.Idle), null, CancellationToken.None);
        await server.SendAsync(MessageTypes.Bye, new ByeBody(ByeReason.AppClosing), null, CancellationToken.None);

        var first = await AsyncAssert.CompletesAsync(server.ReceiveAsync(CancellationToken.None).AsTask());
        var second = await AsyncAssert.CompletesAsync(server.ReceiveAsync(CancellationToken.None).AsTask());
        var back = await AsyncAssert.CompletesAsync(client.ReceiveAsync(CancellationToken.None).AsTask());
        first!.Seq.Should().Be(1);
        second!.Seq.Should().Be(2);
        MessageSerializer.Unwrap<ByeBody>(second).Reason.Should().Be(ByeReason.Idle);
        back!.Seq.Should().Be(1);
        back.Type.Should().Be(MessageTypes.Bye);
    }

    [Fact]
    public async Task ControlConnection_NonIncreasingSeq_ClosesConnection()
    {
        await using var server = Tls.ServerConnection(_time);

        await RawFrames.WriteAsync(Tls.Client, RawFrames.Envelope(MessageTypes.Bye, new ByeBody(ByeReason.Done), seq: 1));
        await RawFrames.WriteAsync(Tls.Client, RawFrames.Envelope(MessageTypes.Bye, new ByeBody(ByeReason.Done), seq: 1));

        await AsyncAssert.CompletesAsync(server.Completion);
        (await server.ReceiveAsync(CancellationToken.None))!.Seq.Should().Be(1, "the first frame was valid");
        (await server.ReceiveAsync(CancellationToken.None)).Should().BeNull();
    }

    [Fact]
    public async Task ControlConnection_NoFrameFor30Seconds_Closes()
    {
        await using var server = Tls.ServerConnection(_time);

        _time.Advance(TimeSpan.FromSeconds(29));
        server.Completion.IsCompleted.Should().BeFalse();
        _time.Advance(TimeSpan.FromSeconds(2));

        await AsyncAssert.CompletesAsync(server.Completion);
        (await server.ReceiveAsync(CancellationToken.None)).Should().BeNull();
    }

    [Fact]
    public async Task ControlConnection_PingEvery10Seconds_AnsweredAndNotSurfaced()
    {
        await using var server = Tls.ServerConnection(_time);

        _time.Advance(TimeSpan.FromSeconds(10));
        var ping = await AsyncAssert.CompletesAsync(RawFrames.ReadAsync(Tls.Client));
        ping!.Type.Should().Be(MessageTypes.Ping);
        MessageSerializer.Unwrap<PingBody>(ping).Reply.Should().BeFalse();

        await RawFrames.WriteAsync(Tls.Client, RawFrames.Envelope(MessageTypes.Ping, new PingBody(Reply: false), seq: 1));
        var reply = await AsyncAssert.CompletesAsync(RawFrames.ReadAsync(Tls.Client));
        reply!.Type.Should().Be(MessageTypes.Ping);
        MessageSerializer.Unwrap<PingBody>(reply).Reply.Should().BeTrue();
        reply.Seq.Should().Be(2);

        await RawFrames.WriteAsync(Tls.Client, RawFrames.Envelope(MessageTypes.Bye, new ByeBody(ByeReason.Done), seq: 2));
        var surfaced = await AsyncAssert.CompletesAsync(server.ReceiveAsync(CancellationToken.None).AsTask());
        surfaced!.Type.Should().Be(MessageTypes.Bye, "a Ping is never surfaced");
    }

    [Fact]
    public async Task ControlConnection_UnknownType_RepliesUnsupportedTypeAndStaysOpen()
    {
        await using var server = Tls.ServerConnection(_time);

        await RawFrames.WriteAsync(Tls.Client, RawFrames.Json("Teleport", "{}", seq: 1));
        var error = await AsyncAssert.CompletesAsync(RawFrames.ReadAsync(Tls.Client));
        await RawFrames.WriteAsync(Tls.Client, RawFrames.Envelope(MessageTypes.Bye, new ByeBody(ByeReason.Done), seq: 2));
        var next = await AsyncAssert.CompletesAsync(server.ReceiveAsync(CancellationToken.None).AsTask());

        error!.Type.Should().Be(MessageTypes.Error);
        MessageSerializer.Unwrap<ErrorBody>(error).Should().Be(new ErrorBody(ErrorCodes.UnsupportedType, "Teleport"));
        next!.Type.Should().Be(MessageTypes.Bye);
        server.Completion.IsCompleted.Should().BeFalse();
    }

    [Fact]
    public async Task ControlConnection_ConcurrentSends_DoNotInterleave()
    {
        await using var server = Tls.ServerConnection(_time);

        await AsyncAssert.CompletesAsync(Task.WhenAll(Enumerable.Range(0, 100)
            .Select(i => server.SendAsync(MessageTypes.Error, new ErrorBody(ErrorCodes.Internal, "frame " + i), null, CancellationToken.None).AsTask())));
        var seqs = new List<long>();
        for (var i = 0; i < 100; i++)
        {
            var frame = await AsyncAssert.CompletesAsync(RawFrames.ReadAsync(Tls.Client));
            MessageSerializer.Unwrap<ErrorBody>(frame!).Detail.Should().StartWith("frame ");
            seqs.Add(frame!.Seq);
        }

        seqs.Should().Equal(Enumerable.Range(1, 100).Select(i => (long)i));
    }

    [Fact]
    public async Task ControlConnection_OversizedFrame_Closes()
    {
        await using var server = Tls.ServerConnection(_time);

        await RawFrames.WriteLengthOnlyAsync(Tls.Client, 65_537);

        await AsyncAssert.CompletesAsync(server.Completion);
        (await AsyncAssert.CompletesAsync(RawFrames.ReadAsync(Tls.Client))).Should().BeNull("no Error is sent after a bad length (P-3)");
    }

    [Fact]
    public async Task ControlConnection_Close_IsIdempotentAndSendThenFails()
    {
        var server = Tls.ServerConnection(_time);

        await server.CloseAsync(CancellationToken.None);
        await server.CloseAsync(CancellationToken.None);
        var send = async () => await server.SendAsync(MessageTypes.Bye, new ByeBody(ByeReason.Done), null, CancellationToken.None);

        await send.Should().ThrowAsync<IOException>();
        server.IsClosed.Should().BeTrue();
    }
}
