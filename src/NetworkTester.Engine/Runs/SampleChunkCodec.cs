using System.IO.Compression;
using NetworkTester.Domain.Badges;
using NetworkTester.Domain.HostMetrics;
using NetworkTester.Domain.Latency;
using NetworkTester.Domain.Mtu;
using NetworkTester.Domain.Runs;
using NetworkTester.Domain.Samples;
using NetworkTester.Domain.Specs;

namespace NetworkTester.Engine.Runs;

/// <summary>
/// The payload of every <see cref="SampleChunk"/>: <see cref="FormatVersion"/> (1 B) ‖ kind (1 B) ‖ Brotli(binary body:
/// varint counts, zig-zag varint deltas for nanoseconds and sequence numbers, fixed-width doubles). An unknown format
/// version or a payload of another kind is an <see cref="InvalidDataException"/> naming the kind, never an empty list.
/// </summary>
public static class SampleChunkCodec
{
    public const byte FormatVersion = 1;

    private const int HeaderBytes = 2;
    private const int BrotliQuality = 5;
    private const int BrotliWindow = 22;

    public static byte[] EncodeEcho(ReadOnlySpan<EchoSample> samples)
    {
        var w = new VarintWriter();
        w.WriteCount(samples.Length);
        uint previousSeq = 0;
        long previousSend = 0;
        long previousResponder = 0;
        foreach (var s in samples)
        {
            w.WriteSigned(unchecked((int)(s.Seq - previousSeq)));
            previousSeq = s.Seq;
            w.WriteSigned(s.SendNs - previousSend);
            previousSend = s.SendNs;
            w.WriteByte((byte)s.SizeClass);
            w.WriteByte((byte)s.Status);
            w.WriteCount(s.PayloadBytes);
            w.WriteBool(s.IsWarmup);
            w.WriteByte(s.LoadDirection is { } load ? (byte)((byte)load + 1) : (byte)0);
            w.WriteNullableSigned(s.ReceiveNs is { } receive ? receive - s.SendNs : null);
            w.WriteNullableSigned(s.TurnaroundNs);
            w.WriteNullableSigned(s.ResponderReceiveNs is { } responder ? responder - previousResponder : null);
            previousResponder = s.ResponderReceiveNs ?? previousResponder;
        }

        return Pack(SampleChunkKind.Echo, w);
    }

    public static EchoSample[] DecodeEcho(ReadOnlySpan<byte> payload)
    {
        var body = Unpack(payload, SampleChunkKind.Echo);
        var r = new VarintReader(body);
        var samples = new EchoSample[r.ReadCount()];
        uint seq = 0;
        long send = 0;
        long responder = 0;
        for (var i = 0; i < samples.Length; i++)
        {
            seq = unchecked(seq + (uint)(int)r.ReadSigned());
            send += r.ReadSigned();
            var sizeClass = ToEnum<SizeClass>(r.ReadByte(), SampleChunkKind.Echo);
            var status = ToEnum<EchoStatus>(r.ReadByte(), SampleChunkKind.Echo);
            var payloadBytes = checked((int)r.ReadUnsigned());
            var warmup = r.ReadBool();
            var load = r.ReadByte();
            var receive = r.ReadNullableSigned() is { } receiveDelta ? send + receiveDelta : (long?)null;
            var turnaround = r.ReadNullableSigned();
            long? responderReceive = null;
            if (r.ReadNullableSigned() is { } responderDelta)
            {
                responder += responderDelta;
                responderReceive = responder;
            }

            samples[i] = Guard(SampleChunkKind.Echo, () => new EchoSample(
                seq, sizeClass, payloadBytes, send, receive, turnaround, responderReceive, status, warmup, Direction(load)));
        }

        End(ref r, SampleChunkKind.Echo);
        return samples;
    }

    public static byte[] EncodeConnect(ReadOnlySpan<ConnectAttempt> attempts)
    {
        var w = new VarintWriter();
        w.WriteCount(attempts.Length);
        foreach (var a in attempts)
        {
            w.WriteSigned(a.Index);
            w.WriteNullableSigned(a.DurationNs);
            w.WriteByte((byte)a.Outcome);
            w.WriteBool(a.SynRetransmitted);
        }

        return Pack(SampleChunkKind.Connect, w);
    }

    public static ConnectAttempt[] DecodeConnect(ReadOnlySpan<byte> payload)
    {
        var r = new VarintReader(Unpack(payload, SampleChunkKind.Connect));
        var attempts = new ConnectAttempt[r.ReadCount()];
        for (var i = 0; i < attempts.Length; i++)
        {
            attempts[i] = new ConnectAttempt(
                checked((int)r.ReadSigned()), r.ReadNullableSigned(), ToEnum<ConnectOutcome>(r.ReadByte(), SampleChunkKind.Connect), r.ReadBool());
        }

        End(ref r, SampleChunkKind.Connect);
        return attempts;
    }

    public static byte[] EncodeThroughput(IReadOnlyList<ThroughputInterval> intervals)
    {
        ArgumentNullException.ThrowIfNull(intervals);
        var w = new VarintWriter();
        w.WriteCount(intervals.Count);
        foreach (var t in intervals)
        {
            w.WriteByte((byte)t.Direction);
            w.WriteSigned(t.Second);
            w.WriteSigned(t.ReceivedBytes);
            w.WriteBool(t.IsOmit);
            w.WriteCount(t.StreamBytes.Count);
            foreach (var bytes in t.StreamBytes)
            {
                w.WriteSigned(bytes);
            }
        }

        return Pack(SampleChunkKind.ThroughputIntervals, w);
    }

    public static ThroughputInterval[] DecodeThroughput(ReadOnlySpan<byte> payload)
    {
        const SampleChunkKind kind = SampleChunkKind.ThroughputIntervals;
        var r = new VarintReader(Unpack(payload, kind));
        var intervals = new ThroughputInterval[r.ReadCount()];
        for (var i = 0; i < intervals.Length; i++)
        {
            var direction = ToEnum<TestDirection>(r.ReadByte(), kind);
            var second = checked((int)r.ReadSigned());
            var received = r.ReadSigned();
            var omit = r.ReadBool();
            var streams = new long[r.ReadCount()];
            for (var s = 0; s < streams.Length; s++)
            {
                streams[s] = r.ReadSigned();
            }

            intervals[i] = new ThroughputInterval(direction, second, received, omit, streams);
        }

        End(ref r, kind);
        return intervals;
    }

    public static byte[] EncodeStreams(IReadOnlyList<StreamTcpStats> streams)
    {
        ArgumentNullException.ThrowIfNull(streams);
        var w = new VarintWriter();
        WriteStreams(w, streams);
        return Pack(SampleChunkKind.ThroughputStreams, w);
    }

    public static StreamTcpStats[] DecodeStreams(ReadOnlySpan<byte> payload)
    {
        var r = new VarintReader(Unpack(payload, SampleChunkKind.ThroughputStreams));
        var streams = ReadStreams(ref r);
        End(ref r, SampleChunkKind.ThroughputStreams);
        return streams;
    }

    public static byte[] EncodeMtu(ReadOnlySpan<MtuProbeResult> steps)
    {
        var w = new VarintWriter();
        w.WriteCount(steps.Length);
        foreach (var m in steps)
        {
            w.WriteByte((byte)m.Direction);
            w.WriteSigned(m.SizeBytes);
            w.WriteSigned(m.Try);
            w.WriteBool(m.Acked);
            w.WriteBool(m.LocalMessageSize);
            w.WriteBool(m.IcmpSeen);
            w.WriteBool(m.NoDf);
        }

        return Pack(SampleChunkKind.Mtu, w);
    }

    public static MtuProbeResult[] DecodeMtu(ReadOnlySpan<byte> payload)
    {
        var r = new VarintReader(Unpack(payload, SampleChunkKind.Mtu));
        var steps = new MtuProbeResult[r.ReadCount()];
        for (var i = 0; i < steps.Length; i++)
        {
            steps[i] = new MtuProbeResult(
                ToEnum<TestDirection>(r.ReadByte(), SampleChunkKind.Mtu), checked((int)r.ReadSigned()), checked((int)r.ReadSigned()),
                r.ReadBool(), r.ReadBool(), r.ReadBool(), r.ReadBool());
        }

        End(ref r, SampleChunkKind.Mtu);
        return steps;
    }

    /// <summary>Local host metrics; <see cref="EncodeHostMetrics(IReadOnlyList{HostMetricsSample}, SampleChunkKind)"/> picks the peer kind.</summary>
    public static byte[] EncodeHostMetrics(IReadOnlyList<HostMetricsSample> samples) => EncodeHostMetrics(samples, SampleChunkKind.HostMetricsLocal);

    /// <summary>Either <see cref="SampleChunkKind.HostMetricsLocal"/> or <see cref="SampleChunkKind.HostMetricsPeer"/>.</summary>
    public static byte[] EncodeHostMetrics(IReadOnlyList<HostMetricsSample> samples, SampleChunkKind kind)
    {
        ArgumentNullException.ThrowIfNull(samples);
        if (kind is not (SampleChunkKind.HostMetricsLocal or SampleChunkKind.HostMetricsPeer))
        {
            throw new ArgumentOutOfRangeException(nameof(kind), kind, "Host metrics are stored as the local or the peer kind.");
        }

        var w = new VarintWriter();
        w.WriteCount(samples.Count);
        foreach (var sample in samples)
        {
            WriteHost(w, sample);
        }

        // PRP 13: the pacing threads' CPU follows the samples as its own section, so a chunk written before it existed
        // still reads (every pacing value null) and the format version stays 1.
        foreach (var sample in samples)
        {
            w.WriteNullableDouble(sample.PacingCpuPct);
        }

        return Pack(kind, w);
    }

    /// <summary>Reads either host-metrics kind.</summary>
    public static HostMetricsSample[] DecodeHostMetrics(ReadOnlySpan<byte> payload)
    {
        var kind = PeekKind(payload);
        if (kind is not (SampleChunkKind.HostMetricsLocal or SampleChunkKind.HostMetricsPeer))
        {
            kind = SampleChunkKind.HostMetricsLocal;
        }

        var r = new VarintReader(Unpack(payload, kind));
        var samples = new HostMetricsSample[r.ReadCount()];
        for (var i = 0; i < samples.Length; i++)
        {
            samples[i] = ReadHost(ref r, kind);
        }

        if (!r.AtEnd)
        {
            for (var i = 0; i < samples.Length; i++)
            {
                samples[i] = samples[i] with { PacingCpuPct = r.ReadNullableDouble() };
            }
        }

        End(ref r, kind);
        return samples;
    }

    public static byte[] EncodeResponderReport(ResponderReport report)
    {
        ArgumentNullException.ThrowIfNull(report);
        var w = new VarintWriter();
        w.WriteByte((byte)report.Test);
        w.WriteSigned(report.Received);
        w.WriteBlob(report.ReceivedBitmap);
        w.WriteCount(report.ReceiveTimesNs.Length);
        var previous = 0L;
        foreach (var t in report.ReceiveTimesNs)
        {
            w.WriteSigned(unchecked(t - previous));
            previous = t;
        }

        w.WriteUnsigned(report.FirstSeq);
        w.WriteNullableSigned(report.TtlSeen);
        w.WriteNullableSigned(report.TosSeen);
        WriteStreams(w, report.TcpStreams);
        w.WriteBool(report.Mtu is not null);
        if (report.Mtu is { } mtu)
        {
            WriteMtuSummary(w, mtu);
        }

        w.WriteCount(report.Badges.Count);
        foreach (var badge in report.Badges)
        {
            w.WriteSigned((int)badge.Kind);
            w.WriteByte((byte)badge.Level);
            w.WriteString(badge.Text);
            w.WriteByte((byte)badge.Side);
        }

        w.WriteBool(report.HostSummary is not null);
        if (report.HostSummary is { } host)
        {
            WriteHost(w, host);
        }

        return Pack(SampleChunkKind.ResponderReport, w);
    }

    public static ResponderReport DecodeResponderReport(ReadOnlySpan<byte> payload)
    {
        const SampleChunkKind kind = SampleChunkKind.ResponderReport;
        var r = new VarintReader(Unpack(payload, kind));
        var test = ToEnum<TestKind>(r.ReadByte(), kind);
        var received = r.ReadSigned();
        var bitmap = r.ReadBlob();
        var times = new long[r.ReadCount()];
        var previous = 0L;
        for (var i = 0; i < times.Length; i++)
        {
            previous = unchecked(previous + r.ReadSigned());
            times[i] = previous;
        }

        var firstSeq = checked((uint)r.ReadUnsigned());
        var ttl = ToInt(r.ReadNullableSigned());
        var tos = ToInt(r.ReadNullableSigned());
        var streams = ReadStreams(ref r);
        var mtu = r.ReadBool() ? ReadMtuSummary(ref r) : null;
        var badges = new TrustBadge[r.ReadCount()];
        for (var i = 0; i < badges.Length; i++)
        {
            var badgeKind = ToEnum<BadgeKind>(checked((int)r.ReadSigned()), kind);
            var level = ToEnum<Level>(r.ReadByte(), kind);
            var text = r.ReadString();
            badges[i] = new TrustBadge(badgeKind, level, text, ToEnum<BadgeSide>(r.ReadByte(), kind));
        }

        var host = r.ReadBool() ? ReadHost(ref r, kind) : null;
        End(ref r, kind);
        return new ResponderReport(test, received, bitmap, times, firstSeq, ttl, tos, streams, mtu, badges, host);
    }

    public static byte[] EncodeIntervals(IReadOnlyList<SecondInterval> seconds, IReadOnlyList<LoadedSpan> loadedSpans)
    {
        ArgumentNullException.ThrowIfNull(seconds);
        ArgumentNullException.ThrowIfNull(loadedSpans);
        var w = new VarintWriter();
        w.WriteCount(seconds.Count);
        var previousTicks = 0L;
        foreach (var s in seconds)
        {
            w.WriteSigned(s.Second);
            w.WriteSigned(s.StartUtc.UtcTicks - previousTicks);
            previousTicks = s.StartUtc.UtcTicks;
            w.WriteSigned(s.Sent);
            w.WriteSigned(s.Received);
            w.WriteSigned(s.Lost);
            w.WriteNullableDouble(s.MinMs);
            w.WriteNullableDouble(s.P50Ms);
            w.WriteNullableDouble(s.MaxMs);
            w.WriteNullableDouble(s.JitterEndMs);
            w.WriteNullableDouble(s.JitterWorstMs);
            w.WriteByte(s.UnderLoad is { } load ? (byte)((byte)load + 1) : (byte)0);
        }

        w.WriteCount(loadedSpans.Count);
        foreach (var span in loadedSpans)
        {
            w.WriteSigned(span.FromNs);
            w.WriteSigned(span.ToNs - span.FromNs);
            w.WriteByte((byte)span.Direction);
        }

        return Pack(SampleChunkKind.Intervals1s, w);
    }

    internal static IntervalsChunk DecodeIntervals(ReadOnlySpan<byte> payload)
    {
        const SampleChunkKind kind = SampleChunkKind.Intervals1s;
        var r = new VarintReader(Unpack(payload, kind));
        var seconds = new SecondInterval[r.ReadCount()];
        var ticks = 0L;
        for (var i = 0; i < seconds.Length; i++)
        {
            var second = checked((int)r.ReadSigned());
            ticks += r.ReadSigned();
            seconds[i] = new SecondInterval(
                second,
                Guard(kind, () => new DateTimeOffset(ticks, TimeSpan.Zero)),
                checked((int)r.ReadSigned()),
                checked((int)r.ReadSigned()),
                checked((int)r.ReadSigned()),
                r.ReadNullableDouble(),
                r.ReadNullableDouble(),
                r.ReadNullableDouble(),
                r.ReadNullableDouble(),
                r.ReadNullableDouble(),
                Direction(r.ReadByte()));
        }

        var spans = new LoadedSpan[r.ReadCount()];
        for (var i = 0; i < spans.Length; i++)
        {
            var from = r.ReadSigned();
            var to = from + r.ReadSigned();
            spans[i] = new LoadedSpan(from, to, ToEnum<TestDirection>(r.ReadByte(), kind));
        }

        End(ref r, kind);
        return new IntervalsChunk(seconds, spans);
    }

    /// <summary>The kind byte of a payload, without decoding it; <see cref="InvalidDataException"/> when it is too short.</summary>
    internal static SampleChunkKind PeekKind(ReadOnlySpan<byte> payload) => payload.Length >= HeaderBytes
        ? (SampleChunkKind)payload[1]
        : throw new InvalidDataException("A sample chunk payload is shorter than its header.");

    private static void WriteStreams(VarintWriter w, IReadOnlyList<StreamTcpStats> streams)
    {
        w.WriteCount(streams.Count);
        foreach (var s in streams)
        {
            w.WriteSigned(s.Stream);
            w.WriteSigned(s.RttUs);
            w.WriteSigned(s.RetransmittedBytes);
            w.WriteSigned(s.BytesSent);
            w.WriteSigned(s.CwndBytes);
            w.WriteString(s.CongestionControl);
        }
    }

    private static StreamTcpStats[] ReadStreams(ref VarintReader r)
    {
        var streams = new StreamTcpStats[r.ReadCount()];
        for (var i = 0; i < streams.Length; i++)
        {
            streams[i] = new StreamTcpStats(checked((int)r.ReadSigned()), r.ReadSigned(), r.ReadSigned(), r.ReadSigned(), r.ReadSigned(), r.ReadString());
        }

        return streams;
    }

    private static void WriteMtuSummary(VarintWriter w, MtuSummary m)
    {
        w.WriteByte((byte)m.Family);
        w.WriteNullableSigned(m.ForwardPathMtu);
        w.WriteNullableSigned(m.ReversePathMtu);
        w.WriteNullableSigned(m.ForwardLargestPayload);
        w.WriteNullableSigned(m.ReverseLargestPayload);
        w.WriteNullableSigned(m.LocalPmtuCacheBytes);
        w.WriteNullableBool(m.FragmentsPass);
        w.WriteNullableBool(m.IcmpReturnedForward);
        w.WriteNullableBool(m.IcmpReturnedReverse);
    }

    private static MtuSummary ReadMtuSummary(ref VarintReader r) => new(
        ToEnum<IpVersion>(r.ReadByte(), SampleChunkKind.ResponderReport),
        ToInt(r.ReadNullableSigned()),
        ToInt(r.ReadNullableSigned()),
        ToInt(r.ReadNullableSigned()),
        ToInt(r.ReadNullableSigned()),
        ToInt(r.ReadNullableSigned()),
        r.ReadNullableBool(),
        r.ReadNullableBool(),
        r.ReadNullableBool());

    private static void WriteHost(VarintWriter w, HostMetricsSample h)
    {
        w.WriteSigned(h.UtcTicks);
        w.WriteDouble(h.CpuTotalPct);
        w.WriteDouble(h.BusiestCorePct);
        w.WriteDouble(h.OwnCpuPct);
        w.WriteString(h.NicName);
        w.WriteSigned(h.NicSpeedBps);
        w.WriteNullableBool(h.FullDuplex);
        w.WriteSigned(h.InBps);
        w.WriteSigned(h.OutBps);
        w.WriteSigned(h.OtherTrafficBps);
        w.WriteSigned(h.NicErrors);
        w.WriteSigned(h.NicDiscards);
        w.WriteSigned(h.UdpReceiveDrops);
        w.WriteDouble(h.TcpRetransmitPct);
        w.WriteByte((byte)h.Connection);
        w.WriteNullableSigned(h.WifiSignalPct);
        w.WriteBool(h.VpnAdapterInPath);
        w.WriteString(h.ClockText);
    }

    private static HostMetricsSample ReadHost(ref VarintReader r, SampleChunkKind kind) => new(
        r.ReadSigned(),
        r.ReadDouble(),
        r.ReadDouble(),
        r.ReadDouble(),
        r.ReadString(),
        r.ReadSigned(),
        r.ReadNullableBool(),
        r.ReadSigned(),
        r.ReadSigned(),
        r.ReadSigned(),
        r.ReadSigned(),
        r.ReadSigned(),
        r.ReadSigned(),
        r.ReadDouble(),
        ToEnum<ConnectionKind>(r.ReadByte(), kind),
        ToInt(r.ReadNullableSigned()),
        r.ReadBool(),
        r.ReadString());

    private static byte[] Pack(SampleChunkKind kind, VarintWriter body)
    {
        var source = body.Written;
        var compressed = new byte[HeaderBytes + BrotliEncoder.GetMaxCompressedLength(source.Length)];
        compressed[0] = FormatVersion;
        compressed[1] = (byte)kind;
        if (!BrotliEncoder.TryCompress(source, compressed.AsSpan(HeaderBytes), out var written, BrotliQuality, BrotliWindow))
        {
            throw new InvalidOperationException("Brotli could not compress a " + kind + " sample chunk.");
        }

        return compressed[..(HeaderBytes + written)];
    }

    private static byte[] Unpack(ReadOnlySpan<byte> payload, SampleChunkKind expected)
    {
        if (payload.Length < HeaderBytes)
        {
            throw new InvalidDataException($"A {expected} sample chunk is shorter than its header.");
        }

        if (payload[0] != FormatVersion)
        {
            throw new InvalidDataException($"A {expected} sample chunk has format version {payload[0]}; this build reads version {FormatVersion}.");
        }

        if (payload[1] != (byte)expected)
        {
            throw new InvalidDataException($"A sample chunk of kind {(SampleChunkKind)payload[1]} was read as {expected}.");
        }

        try
        {
            using var input = new MemoryStream(payload[HeaderBytes..].ToArray());
            using var brotli = new BrotliStream(input, CompressionMode.Decompress);
            using var output = new MemoryStream();
            brotli.CopyTo(output);
            return output.ToArray();
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException)
        {
            throw new InvalidDataException($"A {expected} sample chunk does not decompress.", ex);
        }
    }

    private static void End(ref VarintReader r, SampleChunkKind kind)
    {
        if (!r.AtEnd)
        {
            throw new InvalidDataException($"A {kind} sample chunk has bytes after its last value.");
        }
    }

    private static T ToEnum<T>(int value, SampleChunkKind kind)
        where T : struct, Enum
    {
        var typed = (T)System.Enum.ToObject(typeof(T), value);
        return System.Enum.IsDefined(typed) ? typed : throw new InvalidDataException($"A {kind} sample chunk holds an unknown {typeof(T).Name} {value}.");
    }

    private static TestDirection? Direction(byte plusOne) => plusOne == 0
        ? null
        : System.Enum.IsDefined((TestDirection)(plusOne - 1)) ? (TestDirection)(plusOne - 1) : throw new InvalidDataException("A sample chunk holds an unknown direction.");

    private static int? ToInt(long? value) => value is { } v ? checked((int)v) : null;

    private static T Guard<T>(SampleChunkKind kind, Func<T> build)
    {
        try
        {
            return build();
        }
        catch (ArgumentOutOfRangeException ex)
        {
            throw new InvalidDataException($"A {kind} sample chunk holds an out-of-range value.", ex);
        }
    }
}
