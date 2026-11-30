using System.Diagnostics;
using System.Net.Sockets;
using NetworkTester.Domain.Specs;
using NetworkTester.Engine.Runners.TcpConnect;
using NetworkTester.Engine.Runners.TcpThroughput;
using NetworkTester.Engine.Tests.Support.Echo;
using NetworkTester.Engine.Tests.Support.Throughput;
using NetworkTester.Engine.Tests.Timing;
using NetworkTester.Protocol.Messages;
using NetworkTester.Tests.Shared;
using Xunit.Abstractions;

namespace NetworkTester.Engine.Tests.Runners.TcpThroughput;

/// <summary>The responder decides and enforces (FEATURES 2.7.2): raw clients against the real responder on loopback.</summary>
[Collection(MeasurementModeCollection.Name)]
public sealed class TcpThroughputResponderTests(ITestOutputHelper output)
{
    private const double Tolerance = 1.02;

    [Fact]
    public async Task Streams_IndexAboveGrant_ClosedWithReset()
    {
        await using var loopback = ThroughputLoopback.Start();
        var spec = ThroughputLoopback.Spec(TestDirection.InitiatorToResponder, rateMbps: 5, seconds: 2, omitSeconds: 0, streams: 2);
        var (armed, token, key) = loopback.Tcp.Arm(spec);
        var relay = new RelayTestSession(token, key, loopback.Tcp.EndPoint, loopback.Clock);
        var serve = loopback.Responder.ServeAsync(spec, relay.ResponderSide(armed), CancellationToken.None);

        using var third = Connect(loopback, TcpDataPortTests.Hello(token, key, StreamHello.PurposeThroughputForward, index: 2));
        using var first = Connect(loopback, TcpDataPortTests.Hello(token, key, StreamHello.PurposeThroughputForward, index: 0));
        using var second = Connect(loopback, TcpDataPortTests.Hello(token, key, StreamHello.PurposeThroughputForward, index: 1));
        TcpLoopback.ObservedReset(third, TimeSpan.FromSeconds(2)).Should().BeTrue("index 2 is at or above the 2 granted streams");
        var sending = Task.Run(() => SendFor([first, second], TimeSpan.FromSeconds(2.5)));
        var report = await AsyncAssert.CompletesAsync(serve, TimeSpan.FromSeconds(10));
        await sending;

        loopback.Responder.RefusedStreams.Should().Be(1, "the refused stream is counted");
        report.Received.Should().BePositive("the test went on with the 2 granted streams");
        Throughput(relay).Should().NotBeEmpty().And.OnlyContain(t => t.StreamBytes.Count == 2);
    }

    [Fact]
    [Trait("Category", "Timing")]
    public async Task ForwardInitiatorSendsUnpaced_ResponderReadsAtGrantOnly()
    {
        await using var loopback = ThroughputLoopback.Start();
        var spec = ThroughputLoopback.Spec(TestDirection.InitiatorToResponder, rateMbps: 5, seconds: 4, omitSeconds: 0, streams: 1);
        var (armed, token, key) = loopback.Tcp.Arm(spec);
        var relay = new RelayTestSession(token, key, loopback.Tcp.EndPoint, loopback.Clock);
        var serve = loopback.Responder.ServeAsync(spec, relay.ResponderSide(armed), CancellationToken.None);

        using var client = Connect(loopback, TcpDataPortTests.Hello(token, key, StreamHello.PurposeThroughputForward, index: 0));
        var sending = Task.Run(() => SendFor([client], TimeSpan.FromSeconds(4.5)));
        await AsyncAssert.CompletesAsync(serve, TimeSpan.FromSeconds(15));
        await sending;

        var seconds = Throughput(relay).Where(t => t.ReceivedBytes > 0).ToList();
        var full = seconds.Take(seconds.Count - 1).ToList();
        var mbps = full.Average(t => t.ReceivedBytes * 8.0 / 1e6);
        output.WriteLine($"responder read {string.Join(", ", seconds.Select(t => (t.ReceivedBytes * 8.0 / 1e6).ToString("0.000", System.Globalization.CultureInfo.InvariantCulture)))} Mbit/s");
        full.Should().NotBeEmpty();
        mbps.Should().BeLessThanOrEqualTo(spec.RateMbps * Tolerance, "the responder reads at its grant only, whatever the initiator writes (G6)");
        mbps.Should().BeGreaterThan(spec.RateMbps * 0.9);
    }

    [Fact]
    [Trait("Category", "Timing")]
    public async Task Reverse_SendRateNeverAboveGrant()
    {
        await using var loopback = ThroughputLoopback.Start();
        var spec = ThroughputLoopback.Spec(TestDirection.ResponderToInitiator, rateMbps: 5, seconds: 4, omitSeconds: 0, streams: 1);
        var (armed, token, key) = loopback.Tcp.Arm(spec);
        var relay = new RelayTestSession(token, key, loopback.Tcp.EndPoint, loopback.Clock);
        var serve = loopback.Responder.ServeAsync(spec, relay.ResponderSide(armed), CancellationToken.None);

        using var client = Connect(loopback, TcpDataPortTests.Hello(token, key, StreamHello.PurposeThroughputReverse, index: 0));
        var (bytes, elapsed) = await Task.Run(() => DrainFor(client, TimeSpan.FromSeconds(3)));
        client.LingerState = new LingerOption(true, 0);
        client.Dispose();
        var report = await AsyncAssert.CompletesAsync(serve, TimeSpan.FromSeconds(10));

        var mbps = bytes * 8.0 / 1e6 / elapsed.TotalSeconds;
        output.WriteLine($"received {mbps:0.000} Mbit/s over {elapsed.TotalSeconds:0.00} s from the first byte");
        mbps.Should().BeLessThanOrEqualTo(spec.RateMbps * Tolerance, "the responder's own bucket paces what it sends (FEATURES 2.7.2)");
        mbps.Should().BeGreaterThan(spec.RateMbps * 0.9);
        report.TcpStreams.Should().ContainSingle("the responder is the sender and reports its SIO_TCP_INFO");
    }

    [Fact]
    public async Task Hello_WrongPurpose_Closed()
    {
        await using var loopback = ThroughputLoopback.Start();
        var spec = ThroughputLoopback.Spec(TestDirection.ResponderToInitiator, rateMbps: 5, seconds: 1, omitSeconds: 0, streams: 1);
        var (armed, token, key) = loopback.Tcp.Arm(spec);
        var relay = new RelayTestSession(token, key, loopback.Tcp.EndPoint, loopback.Clock);
        using var stop = new CancellationTokenSource();
        var serve = loopback.Responder.ServeAsync(spec, relay.ResponderSide(armed), stop.Token);

        using var client = Connect(loopback, TcpDataPortTests.Hello(token, key, StreamHello.PurposeThroughputForward, index: 0));

        TcpLoopback.ObservedReset(client, TimeSpan.FromSeconds(2)).Should().BeTrue("purpose 2 on a reverse grant is refused");
        await stop.CancelAsync();
        var report = await AsyncAssert.CompletesAsync(serve, TimeSpan.FromSeconds(10));
        loopback.Responder.RefusedStreams.Should().Be(1);
        report.Received.Should().Be(0);
    }

    private static Socket Connect(ThroughputLoopback loopback, byte[] hello)
    {
        var socket = loopback.Tcp.Connect();
        socket.Send(hello);
        return socket;
    }

    private static List<ProgressThroughputDto> Throughput(RelayTestSession relay)
    {
        lock (relay.Sent)
        {
            return [.. relay.Sent.Select(p => p.Throughput).OfType<ProgressThroughputDto>()];
        }
    }

    /// <summary>An unpaced initiator: blocking writes as fast as the socket takes them, then a reset.</summary>
    private static void SendFor(IReadOnlyList<Socket> sockets, TimeSpan duration)
    {
        var payload = new byte[64 * 1024];
        new PayloadGenerator(7).Fill(payload);
        var watch = Stopwatch.StartNew();
        foreach (var socket in sockets)
        {
            socket.SendTimeout = 200;
        }

        while (watch.Elapsed < duration)
        {
            foreach (var socket in sockets)
            {
                try
                {
                    socket.Send(payload);
                }
                catch (SocketException)
                {
                    // A full window times out the blocking send; a reset ends the stream.
                }
            }
        }

        foreach (var socket in sockets)
        {
            socket.LingerState = new LingerOption(true, 0);
            socket.Close();
        }
    }

    private static (long Bytes, TimeSpan Elapsed) DrainFor(Socket socket, TimeSpan duration)
    {
        var buffer = new byte[64 * 1024];
        socket.ReceiveTimeout = 200;
        long bytes = 0;
        Stopwatch? watch = null;
        var started = Stopwatch.StartNew();
        while ((watch?.Elapsed ?? TimeSpan.Zero) < duration && started.Elapsed < duration + TimeSpan.FromSeconds(5))
        {
            try
            {
                var read = socket.Receive(buffer);
                if (read == 0)
                {
                    break;
                }

                watch ??= Stopwatch.StartNew();
                bytes += read;
            }
            catch (SocketException ex) when (ex.SocketErrorCode == SocketError.TimedOut)
            {
                // Nothing yet: keep reading until the duration has passed.
            }
        }

        return (bytes, watch?.Elapsed ?? TimeSpan.Zero);
    }
}
