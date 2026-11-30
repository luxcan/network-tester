using System.Net;
using System.Net.Sockets;
using NetworkTester.Engine.Clock;
using NetworkTester.Engine.Tests.Support.Clock;
using NetworkTester.Engine.Timing;
using NetworkTester.Tests.Shared;

namespace NetworkTester.Engine.Tests.Clock;

public sealed class SntpClientTests
{
    [Fact]
    [Trait("Category", "Timing")]
    public async Task SntpClient_LoopbackServerWithKnownOffset_MeasuresOffsetAndBound()
    {
        await using var server = new FakeSntpServer { OffsetMs = 25 };
        var client = Client(TimeProvider.System, server.Port);

        var result = await AsyncAssert.CompletesAsync(client.QueryAsync("127.0.0.1", CancellationToken.None));

        result.FailureText.Should().BeNull();
        result.Measurement!.OffsetMs.Should().BeApproximately(25, 2);
        result.Measurement.BoundMs.Should().BePositive();
        result.Measurement.Server.Should().Be("127.0.0.1");
        server.Requests.Should().HaveCount(3, "three queries, the fastest kept");
        server.Requests.Should().AllSatisfy(r => r[0].Should().Be(0x23, "LI 0, version 4, client mode"));
    }

    [Fact]
    public async Task SntpClient_OriginateMismatch_RejectedAsNoAnswer()
    {
        await using var server = new FakeSntpServer();
        server.Reply = request =>
        {
            var reply = server.Good(request);
            reply[24] ^= 0xFF;
            return reply;
        };
        var client = Client(TimeProvider.System, server.Port);

        var result = await AsyncAssert.CompletesAsync(client.QueryAsync("127.0.0.1", CancellationToken.None));

        result.Measurement.Should().BeNull();
        result.FailureText.Should().Be("Could not reach 127.0.0.1 (UDP 123).");
    }

    [Fact]
    public async Task SntpClient_KissOfDeath_ReturnsRefusedWithoutRetry()
    {
        await using var server = new FakeSntpServer();
        server.Reply = request =>
        {
            var reply = server.Good(request);
            reply[1] = 0;
            "RATE"u8.CopyTo(reply.AsSpan(12));
            return reply;
        };
        var client = Client(TimeProvider.System, server.Port);

        var result = await AsyncAssert.CompletesAsync(client.QueryAsync("127.0.0.1", CancellationToken.None));

        result.FailureText.Should().Be("The time server 127.0.0.1 refused the query.");
        server.Requests.Should().ContainSingle("a kiss-of-death is never retried at once");
    }

    [Fact]
    public async Task SntpClient_KissOfDeathWithWrongOriginate_IsIgnored()
    {
        await using var server = new FakeSntpServer();
        server.Reply = request =>
        {
            var reply = server.Good(request);
            if (server.Requests.Count == 1)
            {
                reply[1] = 0;
                reply[24] ^= 0xFF;
            }

            return reply;
        };
        var client = Client(TimeProvider.System, server.Port);

        var result = await AsyncAssert.CompletesAsync(client.QueryAsync("127.0.0.1", CancellationToken.None));

        result.FailureText.Should().BeNull("a stratum-0 datagram that does not echo the request is not a kiss-of-death");
        result.Measurement.Should().NotBeNull();
        server.Requests.Should().HaveCount(3);
    }

    [Fact]
    public async Task SntpClient_NoServer_TimesOutWithFailureText()
    {
        int port;
        using (var probe = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp))
        {
            probe.Bind(new IPEndPoint(IPAddress.Loopback, 0));
            port = ((IPEndPoint)probe.LocalEndPoint!).Port;
        }

        var client = Client(TimeProvider.System, port);

        var result = await AsyncAssert.CompletesAsync(client.QueryAsync("127.0.0.1", CancellationToken.None));

        result.FailureText.Should().Be("Could not reach 127.0.0.1 (UDP 123).", "the port is shown as 123 even when a test port is used");
    }

    [Fact]
    public async Task SntpClient_UnknownHost_SaysCouldNotFind()
    {
        var client = Client(TimeProvider.System, 123);

        var result = await AsyncAssert.CompletesAsync(client.QueryAsync("nosuchhost.invalid", CancellationToken.None));

        result.FailureText.Should().Be("Could not find nosuchhost.invalid.");
    }

    [Fact]
    [Trait("Category", "Timing")]
    public async Task SntpClient_StepDuringQuery_UsesMonotonicForT4()
    {
        // The client's wall clock jumps 5 s while the one answered request is in flight; its monotonic clock and its
        // timers are real. Read twice, the wall clock would put T4 5 s late: offset -2.5 s, delay 5 s.
        var wall = new SteppedWallTime();
        await using var server = new FakeSntpServer
        {
            Now = () => TimeProvider.System.GetUtcNow(),
            BeforeReply = () => wall.Offset = TimeSpan.FromSeconds(5),
        };
        server.Reply = request => server.Requests.Count == 1 ? server.Good(request) : null;
        var client = new SntpClient(wall, new TimeProviderMonotonicClock(TimeProvider.System)) { ServerPort = server.Port };

        var result = await AsyncAssert.CompletesAsync(client.QueryAsync("127.0.0.1", CancellationToken.None));

        result.Measurement.Should().NotBeNull();
        result.Measurement!.BoundMs.Should().BeLessThan(50);
        result.Measurement.OffsetMs.Should().BeApproximately(0, 50, "T4 = T1 + monotonic elapsed, so a step mid-query does not enter the offset");
    }

    [Fact]
    public void NtpTimestamp_Era1Value_ConvertsAfter2036()
    {
        Span<byte> bytes = stackalloc byte[8];

        // 2036-02-07 06:28:16 UTC is NTP second 2^32, which wraps to 0 in era 1.
        NtpTimestamp.WriteUnixNs(bytes, NtpTimestamp.ToUnixNs(new DateTimeOffset(2036, 2, 7, 6, 28, 16, TimeSpan.Zero)) + 1_000_000_000);
        bytes[..4].ToArray().Should().Equal(0, 0, 0, 1);
        NtpTimestamp.FromUnixNs(NtpTimestamp.ToUnixNs(bytes)).Should().Be(new DateTimeOffset(2036, 2, 7, 6, 28, 17, TimeSpan.Zero));
    }

    [Fact]
    public void NtpTimestamp_RoundTrip_KeepsSubMicrosecondPrecision()
    {
        Span<byte> bytes = stackalloc byte[8];
        var at = new DateTimeOffset(2026, 3, 2, 9, 30, 0, TimeSpan.Zero).AddTicks(1_234_567);
        var ns = NtpTimestamp.ToUnixNs(at);

        NtpTimestamp.WriteUnixNs(bytes, ns);

        Math.Abs(NtpTimestamp.ToUnixNs(bytes) - ns).Should().BeLessThan(2);
    }

    /// <summary>The system clock, timers and Stopwatch, with a wall clock the test can step.</summary>
    private sealed class SteppedWallTime : TimeProvider
    {
        public TimeSpan Offset { get; set; }

        public override DateTimeOffset GetUtcNow() => System.GetUtcNow() + Offset;
    }

    private static SntpClient Client(TimeProvider time, int port) => new(time, new TimeProviderMonotonicClock(time)) { ServerPort = port };
}
