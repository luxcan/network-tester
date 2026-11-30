using System.Net;
using System.Security.Cryptography;
using NetworkTester.Domain.Runs;
using NetworkTester.Engine.Runners.UdpEcho;
using NetworkTester.Engine.Runs;
using NetworkTester.Engine.Tests.Support.Echo;
using NetworkTester.Engine.Tests.Support.Timing;
using NetworkTester.Engine.Tests.Timing;
using NetworkTester.Protocol.Framing;
using NetworkTester.Protocol.Messages;
using NetworkTester.Protocol.Probes;
using NetworkTester.Protocol.Serialization;

namespace NetworkTester.Engine.Tests.Runners;

/// <summary>ServeAsync enters the measurement mode (process-wide GC latency mode), hence the collection.</summary>
[Collection(MeasurementModeCollection.Name)]
public sealed class UdpEchoResponderTests
{
    private static readonly TimeSpan s_silence = TimeSpan.FromMilliseconds(500);
    private static readonly TimeSpan s_answer = TimeSpan.FromSeconds(2);

    [Fact]
    public async Task ServeAsync_UnarmedToken_NoBytesReturned()
    {
        await using var echo = await EchoLoopback.StartAsync(proxy: false);
        using var client = ProbeBuilder.Client();
        var probe = ProbeBuilder.Echo(SessionToken.NewRandom(), RandomNumberGenerator.GetBytes(ProbeMac.KeyLength), 7);

        client.SendTo(probe, echo.DataEndPoint);

        ProbeBuilder.Receive(client, s_silence).Should().BeNull("nothing on a data port answers an unarmed source (P-12.1)");
        echo.DataPort.DroppedUnarmed.Should().Be(1);
    }

    [Fact]
    public async Task ServeAsync_WrongSourceAddress_NoReply()
    {
        await using var echo = await EchoLoopback.StartAsync(proxy: false);
        var armed = echo.Arm(EchoLoopback.Spec(TimeSpan.FromSeconds(10)), IPAddress.Parse("127.0.0.2"));
        using var client = ProbeBuilder.Client();

        client.SendTo(ProbeBuilder.Echo(armed.Token, armed.Key, 1), echo.DataEndPoint);

        ProbeBuilder.Receive(client, s_silence).Should().BeNull();
        echo.DataPort.DroppedWrongAddress.Should().Be(1);
    }

    [Fact]
    public async Task ServeAsync_BadProbeMac_NoReplyCounted()
    {
        await using var echo = await EchoLoopback.StartAsync(proxy: false);
        var armed = echo.Arm(EchoLoopback.Spec(TimeSpan.FromSeconds(10)));
        using var client = ProbeBuilder.Client();

        client.SendTo(ProbeBuilder.Echo(armed.Token, RandomNumberGenerator.GetBytes(ProbeMac.KeyLength), 1), echo.DataEndPoint);

        ProbeBuilder.Receive(client, s_silence).Should().BeNull();
        armed.Session.Counters.DroppedBadMac.Should().Be(1);
        armed.Session.LearnedPort.Should().Be(0, "a packet that failed its MAC teaches nothing");
    }

    [Fact]
    public async Task ServeAsync_ShortAndOversizeProbes_DroppedBeforeMac()
    {
        await using var echo = await EchoLoopback.StartAsync(proxy: false);
        var armed = echo.Arm(EchoLoopback.Spec(TimeSpan.FromSeconds(10)));
        using var client = ProbeBuilder.Client();
        var oversize = ProbeBuilder.Echo(armed.Token, armed.Key, 2, ProbeLimits.EchoMaxIPv4 + 1);

        client.SendTo(ProbeBuilder.Echo(armed.Token, armed.Key, 1)[..71], echo.DataEndPoint);
        client.SendTo(oversize, echo.DataEndPoint);

        ProbeBuilder.Receive(client, s_silence).Should().BeNull();
        echo.DataPort.DroppedShort.Should().Be(1, "71 B is below the 72-byte header");
        echo.DataPort.DroppedBadSize.Should().Be(1, "1,473 B is above the IPv4 echo maximum");
        armed.Session.Counters.DroppedBadMac.Should().Be(0, "both were dropped before any MAC was computed (P-12.2 order)");
    }

    [Fact]
    public async Task ServeAsync_WhileServing_HoldsMeasurementModeAndDataThreadOptedOut()
    {
        await using var echo = await EchoLoopback.StartAsync(proxy: false);
        var spec = EchoLoopback.Spec(TimeSpan.FromSeconds(10));
        var armed = echo.Arm(spec);
        using var client = ProbeBuilder.Client();
        using var stop = new CancellationTokenSource();

        var serve = echo.Responder.ServeAsync(spec, new TestResponderSession(armed.Session, echo.Clock), stop.Token);
        client.SendTo(ProbeBuilder.Echo(armed.Token, armed.Key, 1), echo.DataEndPoint);
        ProbeBuilder.Receive(client, s_answer).Should().NotBeNull();

        echo.ResponderMeasurementMode.ActiveCount.Should().Be(1, "the responder PC stays awake and unthrottled for the run (G13)");
        echo.ResponderTiming.ThreadOptOuts.Should().Be(1, "the data port's one receive thread opted out of power throttling (G12)");
        await stop.CancelAsync();
        await serve.WaitAsync(s_answer);
        echo.ResponderMeasurementMode.ActiveCount.Should().Be(0, "the mode is released when serving ends");
    }

    [Fact]
    public async Task OnTick_SessionDisarmedBeforeStart_StateDropped()
    {
        await using var echo = await EchoLoopback.StartAsync(proxy: false);
        var armed = echo.Arm(EchoLoopback.Spec(TimeSpan.FromSeconds(10)));
        using var client = ProbeBuilder.Client();
        client.SendTo(ProbeBuilder.Echo(armed.Token, armed.Key, 1), echo.DataEndPoint);
        ProbeBuilder.Receive(client, s_answer).Should().NotBeNull();
        echo.Responder.StateCount.Should().Be(1, "the first admitted probe made the state");

        echo.Sessions.Disarm(armed.Token);
        ((IUdpProbeHandler)echo.Responder).OnTick(echo.Clock.NowNs());

        echo.Responder.StateCount.Should().Be(0, "a state whose Start never came is dropped once its session is disarmed");
    }

    [Fact]
    [Trait("Category", "Timing")]
    public async Task ServeAsync_RateAbove1Point2xGranted_DropsAndCounts()
    {
        await using var echo = await EchoLoopback.StartAsync(proxy: false);
        var armed = echo.Arm(EchoLoopback.Spec(TimeSpan.FromSeconds(10), ratePps: 100));
        using var client = ProbeBuilder.Client();
        client.ReceiveBufferSize = 4 * 1024 * 1024;

        for (uint seq = 0; seq < 400; seq++)
        {
            client.SendTo(ProbeBuilder.Echo(armed.Token, armed.Key, seq), echo.DataEndPoint);
        }

        var echoed = 0;
        while (ProbeBuilder.Receive(client, s_silence) is not null)
        {
            echoed++;
        }

        echoed.Should().BeInRange(120, 150, "the bucket holds 1 s at 1.2 × 100 pps and refills at that rate");
        armed.Session.Counters.DroppedRateLimited.Should().Be(400 - echoed);
    }

    [Fact]
    public async Task ServeAsync_NatRebindWithHigherSeq_AcceptedAndLogged()
    {
        await using var echo = await EchoLoopback.StartAsync(proxy: false);
        var spec = EchoLoopback.Spec(TimeSpan.FromSeconds(10));
        var armed = echo.Arm(spec);
        var session = new TestResponderSession(armed.Session, echo.Clock);
        using var stop = new CancellationTokenSource();
        var serve = echo.Responder.ServeAsync(spec, session, stop.Token);
        using var before = ProbeBuilder.Client();
        using var after = ProbeBuilder.Client();

        before.SendTo(ProbeBuilder.Echo(armed.Token, armed.Key, 10), echo.DataEndPoint);
        ProbeBuilder.Receive(before, s_answer).Should().NotBeNull();
        after.SendTo(ProbeBuilder.Echo(armed.Token, armed.Key, 11), echo.DataEndPoint);
        ProbeBuilder.Receive(after, s_answer).Should().NotBeNull("a higher seq from a new port is a NAT rebind, not an attack (P-12.3)");
        await stop.CancelAsync();
        var report = await serve.WaitAsync(s_answer);

        armed.Session.Counters.NatRebinds.Should().Be(1);
        report.Received.Should().Be(2, "no probe was lost to the rebind");
        echo.Logs.Lines.Count(l => l.Contains(" 9110: ", StringComparison.Ordinal)).Should().Be(1, "one NAT rebind event in the log");
    }

    [Fact]
    public async Task ServeAsync_NewPortWithLowerSeq_Dropped()
    {
        await using var echo = await EchoLoopback.StartAsync(proxy: false);
        var armed = echo.Arm(EchoLoopback.Spec(TimeSpan.FromSeconds(10)));
        using var first = ProbeBuilder.Client();
        using var replay = ProbeBuilder.Client();

        first.SendTo(ProbeBuilder.Echo(armed.Token, armed.Key, 20), echo.DataEndPoint);
        ProbeBuilder.Receive(first, s_answer).Should().NotBeNull();
        replay.SendTo(ProbeBuilder.Echo(armed.Token, armed.Key, 15), echo.DataEndPoint);

        ProbeBuilder.Receive(replay, s_silence).Should().BeNull("a replay from another port is refused (review S8)");
        echo.DataPort.DroppedWrongPort.Should().Be(1);
        armed.Session.Counters.NatRebinds.Should().Be(0);
    }

    [Theory]
    [InlineData(72)]
    [InlineData(1_300)]
    [InlineData(1_472)]
    public async Task ServeAsync_Echo_SameSizeAsProbe(int size)
    {
        await using var echo = await EchoLoopback.StartAsync(proxy: false);
        var armed = echo.Arm(EchoLoopback.Spec(TimeSpan.FromSeconds(10)));
        using var client = ProbeBuilder.Client();

        client.SendTo(ProbeBuilder.Echo(armed.Token, armed.Key, 1, size), echo.DataEndPoint);
        var reply = ProbeBuilder.Receive(client, s_answer);

        reply.Should().NotBeNull();
        reply!.Length.Should().Be(size, "amplification ≤ 1 (P-8.4)");
        ProbeCodec.TryRead(reply, out var header).Should().BeTrue();
        header.Flags.Should().HaveFlag(ProbeFlags.IsReply);
        using var mac = new ProbeMac(armed.Key);
        mac.VerifyEchoMac(reply).Should().BeTrue();
        header.TurnaroundNs.Should().BeGreaterThanOrEqualTo(0);
        header.Ttl.Should().Be(ProbeCodec.NotAvailable);
    }

    [Fact]
    public async Task ServeAsync_Report_BitmapMatchesReceivedSeqs()
    {
        await using var echo = await EchoLoopback.StartAsync(proxy: false);
        var spec = EchoLoopback.Spec(TimeSpan.FromSeconds(10));
        var armed = echo.Arm(spec);
        using var client = ProbeBuilder.Client();
        var first = uint.MaxValue - 3;

        for (var i = 0u; i < 8; i++)
        {
            if (i != 5)
            {
                client.SendTo(ProbeBuilder.Echo(armed.Token, armed.Key, unchecked(first + i)), echo.DataEndPoint);
                ProbeBuilder.Receive(client, s_answer).Should().NotBeNull();
            }
        }

        var report = await ServeAndStopAsync(echo, spec, armed);

        report.FirstSeq.Should().Be(first);
        report.ReceivedBitmap.Should().Equal([0b1101_1111], "bit i = first seq + i, LSB first, across the wrap at uint.MaxValue");
        report.Received.Should().Be(7);
        report.ReceiveTimesNs.Should().HaveCount(7).And.BeInAscendingOrder();
    }

    [Fact]
    public async Task ServeAsync_Report_ReceiveTimesRoundTripIncludingReorder()
    {
        await using var echo = await EchoLoopback.StartAsync(proxy: false);
        var spec = EchoLoopback.Spec(TimeSpan.FromSeconds(10));
        var armed = echo.Arm(spec);
        using var client = ProbeBuilder.Client();

        foreach (var seq in new uint[] { 100, 102, 101, 103 })
        {
            client.SendTo(ProbeBuilder.Echo(armed.Token, armed.Key, seq), echo.DataEndPoint);
            ProbeBuilder.Receive(client, s_answer).Should().NotBeNull();
        }

        var report = await ServeAndStopAsync(echo, spec, armed);
        var times = report.ReceiveTimesNs;

        times.Should().HaveCount(4);
        times[1].Should().BeGreaterThan(times[2], "seq 101 arrived after 102: bitmap order is seq order (G17)");
        var merged = ResultMapper.Merge(ResultMapper.ToBodies(report));
        merged.ReceiveTimesNs.Should().Equal(times, "the zig-zag deltas carry the negative step");
        merged.ReceivedBitmap.Should().Equal(report.ReceivedBitmap);
    }

    [Fact]
    public async Task ServeAsync_LongSession_ReportChunkedAtMaxProbesPerChunk()
    {
        var clock = new FakeClock();
        await using var echo = await EchoLoopback.StartAsync(proxy: false);
        var spec = EchoLoopback.Spec(TimeSpan.FromHours(1));
        var armed = echo.Arm(spec);
        var state = new EchoResponderState(armed.Session, spec, clock);
        const int probes = 3_600 * 50;
        for (var i = 0u; i < probes; i++)
        {
            clock.AdvanceNs(20_000_000);
            state.TryAdmit(unchecked(0xFFFF_0000u + i), clock.NowNs() + (i % 7 * 1_000_000L)).Should().BeTrue();
        }

        var report = state.BuildReport();
        var bodies = ResultMapper.ToBodies(report);

        bodies.Should().HaveCount((probes + ResultBody.MaxProbesPerChunk - 1) / ResultBody.MaxProbesPerChunk);
        foreach (var body in bodies)
        {
            (body.Responder.ReceivedBitmap.Length * 8).Should().BeLessThanOrEqualTo(ResultBody.MaxProbesPerChunk);
            using var stream = new MemoryStream();
            await FrameCodec.WriteAsync(stream, MessageSerializer.Wrap(MessageTypes.Result, body, new RunId(Guid.NewGuid()), 1), CancellationToken.None);
            stream.Length.Should().BeLessThan(65_536);
        }

        ResultMapper.Merge(bodies).ReceiveTimesNs.Should().Equal(report.ReceiveTimesNs);
    }

    private static async Task<ResponderReport> ServeAndStopAsync(EchoLoopback echo, Domain.Specs.UdpEchoSpec spec, EchoLoopback.ArmedEcho armed)
    {
        using var stop = new CancellationTokenSource();
        var serve = echo.Responder.ServeAsync(spec, new TestResponderSession(armed.Session, echo.Clock), stop.Token);
        await stop.CancelAsync();
        return await serve.WaitAsync(s_answer);
    }
}
