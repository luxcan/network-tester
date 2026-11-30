using System.Buffers.Binary;
using System.Diagnostics;
using System.Net.Sockets;
using NetworkTester.Domain;
using NetworkTester.Domain.Specs;
using NetworkTester.Engine.Runners.TcpConnect;
using NetworkTester.Engine.Tests.Support.Echo;
using NetworkTester.Protocol.Probes;
using NetworkTester.Tests.Shared;

namespace NetworkTester.Engine.Tests.Runners;

public sealed class TcpDataPortTests
{
    private static readonly TcpThroughputSpec s_throughput = new(TestDirection.InitiatorToResponder, 50, TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(2), 1, 128 * 1024, null);

    [Fact]
    public async Task Accept_UnarmedSource_ClosedWithReset()
    {
        await using var tcp = TcpLoopback.Start();
        using var client = tcp.Connect();

        TcpLoopback.ClosedByResponder(client, TimeSpan.FromSeconds(1)).Should().BeTrue("an unarmed source is reset at once (G14)");
        await AsyncAssert.CompletesAsync(WaitUntilAsync(() => tcp.DataPort.Refused == 1));
    }

    [Fact]
    [Trait("Category", "Timing")]
    public async Task Accept_ArmedSourceNoHelloNoRst_ClosedAfterTwoSeconds()
    {
        await using var tcp = TcpLoopback.Start();
        tcp.Arm(TcpConnectSpec.Default(NetworkTesterDefaults.DefaultInitialRto));
        using var client = tcp.Connect();
        var watch = Stopwatch.StartNew();

        TcpLoopback.ClosedByResponder(client, TimeSpan.FromSeconds(6)).Should().BeTrue();

        watch.Elapsed.Should().BeGreaterThan(TimeSpan.FromSeconds(1.9)).And.BeLessThan(TimeSpan.FromSeconds(4), "the backstop close (P-12.4)");
        tcp.DataPort.Backstops.Should().Be(1);
    }

    [Fact]
    public async Task Accept_HelloWithBadMac_Closed()
    {
        await using var tcp = TcpLoopback.Start();
        var (_, token, _) = tcp.Arm(s_throughput);
        var sink = new RecordingStreamSink();
        tcp.DataPort.RegisterStreamTarget(token, sink);
        using var client = tcp.Connect();

        client.Send(Hello(token, new byte[ProbeMac.KeyLength], purpose: StreamHello.PurposeThroughputForward));

        TcpLoopback.ClosedByResponder(client, TimeSpan.FromSeconds(1)).Should().BeTrue();
        sink.Streams.Should().BeEmpty("a hello with a bad MAC is never handed to a sink");
        await AsyncAssert.CompletesAsync(WaitUntilAsync(() => tcp.DataPort.BadHellos == 1));
    }

    [Fact]
    public async Task Accept_ValidHello_HandedToStreamSink()
    {
        await using var tcp = TcpLoopback.Start();
        var (_, token, key) = tcp.Arm(s_throughput);
        var sink = new RecordingStreamSink();
        tcp.DataPort.RegisterStreamTarget(token, sink);
        using var client = tcp.Connect();

        client.Send(Hello(token, key, purpose: StreamHello.PurposeThroughputReverse, index: 3));

        var stream = await AsyncAssert.CompletesAsync(sink.First.Task);
        stream.Index.Should().Be(3);
        stream.Purpose.Should().Be(StreamHello.PurposeThroughputReverse);
        stream.Socket.Dispose();
    }

    internal static byte[] Hello(SessionToken token, byte[] key, uint purpose, uint index = 0)
    {
        var hello = new byte[StreamHello.Length];
        token.WriteTo(hello);
        BinaryPrimitives.WriteUInt32BigEndian(hello.AsSpan(16), index);
        BinaryPrimitives.WriteUInt32BigEndian(hello.AsSpan(20), purpose);
        using var mac = new ProbeMac(key);
        BinaryPrimitives.WriteUInt64BigEndian(hello.AsSpan(24), mac.ComputeStreamHelloMac(hello));
        return hello;
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        while (!condition())
        {
            await Task.Delay(10);
        }
    }

    private sealed class RecordingStreamSink : ITcpStreamSink
    {
        public List<(Socket Socket, uint Index, uint Purpose)> Streams { get; } = [];

        public TaskCompletionSource<(Socket Socket, uint Index, uint Purpose)> First { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public void OnStream(Socket socket, uint streamIndex, uint purpose)
        {
            Streams.Add((socket, streamIndex, purpose));
            First.TrySetResult((socket, streamIndex, purpose));
        }
    }
}
