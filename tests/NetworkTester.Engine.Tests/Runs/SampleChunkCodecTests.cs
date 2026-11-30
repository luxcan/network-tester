using System.IO.Compression;
using NetworkTester.Domain.Badges;
using NetworkTester.Domain.HostMetrics;
using NetworkTester.Domain.Latency;
using NetworkTester.Domain.Mtu;
using NetworkTester.Domain.Runs;
using NetworkTester.Domain.Samples;
using NetworkTester.Domain.Specs;
using NetworkTester.Engine.Runs;
using NetworkTester.Tests.Shared;

namespace NetworkTester.Engine.Tests.Runs;

public sealed class SampleChunkCodecTests
{
    public static TheoryData<SampleChunkKind> EveryKind => [.. Enum.GetValues<SampleChunkKind>()];

    [Theory]
    [MemberData(nameof(EveryKind))]
    public void SampleChunkCodec_EveryKind_RoundTrips(SampleChunkKind kind)
    {
        switch (kind)
        {
            case SampleChunkKind.Echo:
                var echo = EchoSamples();
                SampleChunkCodec.DecodeEcho(SampleChunkCodec.EncodeEcho(echo)).Should().Equal(echo);
                break;
            case SampleChunkKind.Connect:
                ConnectAttempt[] connect = [new(0, 1_500_000, ConnectOutcome.Connected, false), new(1, null, ConnectOutcome.TimedOut, true), new(-1, 0, ConnectOutcome.Reset, false)];
                SampleChunkCodec.DecodeConnect(SampleChunkCodec.EncodeConnect(connect)).Should().Equal(connect);
                break;
            case SampleChunkKind.ThroughputIntervals:
                ThroughputInterval[] throughput = [new(TestDirection.InitiatorToResponder, 0, 1_000_000, true, [500_000, 500_000]), new(TestDirection.ResponderToInitiator, 7, 0, false, [])];
                SampleChunkCodec.DecodeThroughput(SampleChunkCodec.EncodeThroughput(throughput)).Should().BeEquivalentTo(throughput, o => o.WithStrictOrdering());
                break;
            case SampleChunkKind.ThroughputStreams:
                StreamTcpStats[] streams = [new(0, 12_400, 0, 1_000_000_000, 65_536, "cubic"), new(3, 0, 1_448, 5, 0, string.Empty)];
                SampleChunkCodec.DecodeStreams(SampleChunkCodec.EncodeStreams(streams)).Should().Equal(streams);
                break;
            case SampleChunkKind.Mtu:
                MtuProbeResult[] mtu = [new(TestDirection.InitiatorToResponder, 1472, 1, true, false, false, false), new(TestDirection.ResponderToInitiator, 8972, 3, false, true, true, true)];
                SampleChunkCodec.DecodeMtu(SampleChunkCodec.EncodeMtu(mtu)).Should().Equal(mtu);
                break;
            case SampleChunkKind.HostMetricsLocal or SampleChunkKind.HostMetricsPeer:
                HostMetricsSample[] host = [Host(1), Host(2) with { FullDuplex = null, WifiSignalPct = null, NicName = "Wi-Fi ✓", PacingCpuPct = 97.5 }];
                var encoded = SampleChunkCodec.EncodeHostMetrics(host, kind);
                SampleChunkCodec.PeekKind(encoded).Should().Be(kind);
                SampleChunkCodec.DecodeHostMetrics(encoded).Should().Equal(host);
                break;
            case SampleChunkKind.ResponderReport:
                var report = new ResponderReport(
                    TestKind.UdpEcho, 3, [0b0000_1011], [5_000, 4_000, 9_000], uint.MaxValue - 1, 64, null,
                    [new StreamTcpStats(0, 1, 2, 3, 4, "bbr")],
                    new MtuSummary(IpVersion.IPv4, 1500, null, 1472, null, 1500, true, null, false),
                    [new TrustBadge(BadgeKind.CpuBound, Level.Amber, "Responder CPU 92 %", BadgeSide.Peer)],
                    Host(3));
                SampleChunkCodec.DecodeResponderReport(SampleChunkCodec.EncodeResponderReport(report)).Should().BeEquivalentTo(report);
                break;
            case SampleChunkKind.Intervals1s:
                SecondInterval[] seconds =
                [
                    new(0, TestTimes.Start, 50, 49, 1, 10.1, 12.4, 15.0, 0.5, 0.9, null),
                    new(1, TestTimes.Start.AddSeconds(1), 50, 0, 50, null, null, null, null, null, TestDirection.ResponderToInitiator),
                ];
                LoadedSpan[] spans = [new(2_000_000_000, 12_000_000_000, TestDirection.InitiatorToResponder), new(-5, -5, TestDirection.ResponderToInitiator)];
                var decoded = SampleChunkCodec.DecodeIntervals(SampleChunkCodec.EncodeIntervals(seconds, spans));
                decoded.Seconds.Should().Equal(seconds);
                decoded.LoadedSpans.Should().Equal(spans);
                break;
            default:
                throw new InvalidOperationException("A new SampleChunkKind needs a round-trip case: " + kind);
        }
    }

    [Fact]
    public void SampleChunkCodec_UnknownFormatVersion_ThrowsNamingKind()
    {
        var payload = SampleChunkCodec.EncodeEcho(EchoSamples());
        payload[0] = SampleChunkCodec.FormatVersion + 1;

        var decode = () => SampleChunkCodec.DecodeEcho(payload);

        decode.Should().Throw<InvalidDataException>().WithMessage("*Echo*format version 2*");
    }

    [Fact]
    public void SampleChunkCodec_PayloadOfAnotherKind_IsRefused()
    {
        var payload = SampleChunkCodec.EncodeConnect([new ConnectAttempt(0, 1, ConnectOutcome.Connected, false)]);

        var decode = () => SampleChunkCodec.DecodeEcho(payload);

        decode.Should().Throw<InvalidDataException>().WithMessage("*Connect*Echo*");
    }

    /// <summary>Seq wrap (RFC 1982), a reordered (negative) delta, null optional values, warm-up and load direction.</summary>
    private static EchoSample[] EchoSamples() =>
    [
        new(uint.MaxValue - 1, SizeClass.Small, 72, 1_000_000, 13_000_000, 40_000, 500_000, EchoStatus.Received, true, null),
        new(uint.MaxValue, SizeClass.Large, 1300, 21_000_000, null, null, null, EchoStatus.Lost, false, TestDirection.InitiatorToResponder),
        new(0, SizeClass.Small, 72, 41_000_000, 50_000_000, 30_000, 400_000, EchoStatus.Received, false, TestDirection.ResponderToInitiator),
        new(uint.MaxValue - 5, SizeClass.Small, 72, 5_000, 3_000_000_000, 10, 0, EchoStatus.Late, false, null),
        new(7, SizeClass.Small, 172, 61_000_000, null, null, null, EchoStatus.SendFailedMessageSize, false, null),
    ];

    /// <summary>PRP 13: a host chunk written before the pacing section existed still reads, every pacing value null.</summary>
    [Fact]
    public void DecodeHostMetrics_ChunkWithoutPacingSection_PacingNull()
    {
        HostMetricsSample[] host = [Host(1), Host(2)];
        var current = SampleChunkCodec.EncodeHostMetrics(host, SampleChunkKind.HostMetricsPeer);
        var body = new byte[1 << 16];
        BrotliDecoder.TryDecompress(current.AsSpan(2), body, out var length).Should().BeTrue();

        // Each null pacing value is one byte at the end of the body: drop them, as a build before PRP 13 wrote it.
        var older = new byte[2 + BrotliEncoder.GetMaxCompressedLength(length - host.Length)];
        current.AsSpan(0, 2).CopyTo(older);
        BrotliEncoder.TryCompress(body.AsSpan(0, length - host.Length), older.AsSpan(2), out var written).Should().BeTrue();

        SampleChunkCodec.DecodeHostMetrics(older.AsSpan(0, 2 + written)).Should().Equal(host);
    }

    private static HostMetricsSample Host(int second) => new(
        TestTimes.Start.AddSeconds(second).UtcTicks, 12.5, 45.0, 1.2, "Ethernet", 1_000_000_000, true, 125_000_000, 1_000, 0, 0, 0, 0, 0.01,
        ConnectionKind.Wired, 80, false, "Synced ±1.2 ms");
}
