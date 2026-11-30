using System.Numerics;
using NetworkTester.Domain.Badges;
using NetworkTester.Domain.HostMetrics;
using NetworkTester.Domain.Mtu;
using NetworkTester.Domain.Samples;
using NetworkTester.Domain.Specs;
using NetworkTester.Protocol.Messages;

namespace NetworkTester.Engine.Runs;

/// <summary>
/// <see cref="ResponderReport"/> ↔ <c>Result</c> bodies (P-4.1). A report of more than
/// <see cref="ResultBody.MaxProbesPerChunk"/> probes becomes several bodies (<c>chunk</c> from 0, the final one
/// <c>last</c>), each with its own first seq and its slice of the bitmap and receive times; the badges, TCP streams,
/// MTU and host summary ride on the final body only. Each chunk's <c>received</c> counts its own slice; the final one
/// also carries what the bitmap cannot show, so the merged count is the report's. Bitmaps and receive times go through
/// PRP 06's <see cref="ResultEncoding"/> only.
/// </summary>
internal static class ResultMapper
{
    private const int BitsPerByte = 8;
    private const int ChunkBitmapBytes = ResultBody.MaxProbesPerChunk / BitsPerByte;

    public static IReadOnlyList<ResultBody> ToBodies(ResponderReport report)
    {
        ArgumentNullException.ThrowIfNull(report);
        var chunkCount = Math.Max(1, (report.ReceivedBitmap.Length + ChunkBitmapBytes - 1) / ChunkBitmapBytes);
        var bodies = new List<ResultBody>(chunkCount);
        var timeIndex = 0;
        long receivedSoFar = 0;
        for (var chunk = 0; chunk < chunkCount; chunk++)
        {
            var last = chunk == chunkCount - 1;
            var bitmap = report.ReceivedBitmap.AsSpan(
                Math.Min(chunk * ChunkBitmapBytes, report.ReceivedBitmap.Length),
                Math.Min(ChunkBitmapBytes, Math.Max(0, report.ReceivedBitmap.Length - (chunk * ChunkBitmapBytes))));
            var set = PopCount(bitmap);
            var times = report.ReceiveTimesNs.AsSpan(Math.Min(timeIndex, report.ReceiveTimesNs.Length));
            times = last ? times : times[..Math.Min(set, times.Length)];
            timeIndex += times.Length;
            var received = last ? report.Received - receivedSoFar : set;
            receivedSoFar += received;
            var responder = new ResultResponderDto(
                received,
                bitmap.ToArray(),
                ResultEncoding.EncodeReceiveTimes(times),
                unchecked(report.FirstSeq + (uint)(chunk * ResultBody.MaxProbesPerChunk)),
                last ? report.TtlSeen : null,
                last ? report.TosSeen : null);
            bodies.Add(last
                ? new ResultBody(
                    report.Test,
                    responder,
                    [.. report.Badges.Select(ToDto)],
                    report.TcpStreams.Count == 0 ? null : [.. report.TcpStreams.Select(ToDto)],
                    report.Mtu is { } mtu ? ToDto(mtu) : null,
                    report.HostSummary is { } host ? ToDto(host) : null,
                    chunkCount > 1 ? chunk : null,
                    chunkCount > 1 ? true : null)
                : new ResultBody(report.Test, responder, [], Chunk: chunk, Last: false));
        }

        return bodies;
    }

    /// <summary>Merges the bodies of one test in chunk order; <see cref="InvalidDataException"/> when they do not fit together.</summary>
    public static ResponderReport Merge(IReadOnlyList<ResultBody> bodies)
    {
        ArgumentNullException.ThrowIfNull(bodies);
        if (bodies.Count == 0)
        {
            throw new InvalidDataException("No Result to merge.");
        }

        var ordered = bodies.OrderBy(b => b.Chunk ?? 0).ToList();
        var final = ordered[^1];
        var bitmap = new List<byte>();
        var times = new List<long>();
        long received = 0;
        for (var i = 0; i < ordered.Count; i++)
        {
            var body = ordered[i];
            if ((body.Chunk ?? 0) != i || body.Test != final.Test)
            {
                throw new InvalidDataException("The Result chunks of a test are not numbered 0, 1, 2 … for one test.");
            }

            if (i < ordered.Count - 1 && body.Responder.ReceivedBitmap.Length != ChunkBitmapBytes)
            {
                throw new InvalidDataException("A Result chunk other than the last does not cover a whole chunk of probes.");
            }

            var set = i < ordered.Count - 1 ? PopCount(body.Responder.ReceivedBitmap) : CountTimes(body);
            bitmap.AddRange(body.Responder.ReceivedBitmap);
            times.AddRange(ResultEncoding.DecodeReceiveTimes(body.Responder.ReceiveTimesNs, set));
            received += body.Responder.Received;
        }

        return new ResponderReport(
            final.Test,
            received,
            [.. bitmap],
            [.. times],
            ordered[0].Responder.FirstSeq,
            final.Responder.TtlSeen,
            final.Responder.TosSeen,
            final.TcpStreams is { } streams ? [.. streams.Select(FromDto)] : [],
            final.Mtu is { } mtu ? FromDto(mtu) : null,
            [.. final.Badges.Select(FromDto).OfType<TrustBadge>()],
            final.HostSummary is { } host ? FromDto(host) : null);
    }

    /// <summary>The final chunk carries every receive time left: one per varint (a byte without the continuation bit ends one).</summary>
    private static int CountTimes(ResultBody body)
    {
        var count = 0;
        foreach (var b in body.Responder.ReceiveTimesNs)
        {
            if ((b & 0x80) == 0)
            {
                count++;
            }
        }

        return count;
    }

    private static int PopCount(ReadOnlySpan<byte> bitmap)
    {
        var count = 0;
        foreach (var b in bitmap)
        {
            count += BitOperations.PopCount(b);
        }

        return count;
    }

    private static BadgeDto ToDto(TrustBadge badge) => new(badge.Kind.ToString(), badge.Level, badge.Text);

    /// <summary>The peer's badges are about the peer's host; a kind this build does not know is left out.</summary>
    private static TrustBadge? FromDto(BadgeDto dto) =>
        Enum.TryParse<BadgeKind>(dto.Kind, ignoreCase: false, out var kind) && Enum.IsDefined(kind) && !int.TryParse(dto.Kind, out _)
            ? new TrustBadge(kind, dto.Level, dto.Text, BadgeSide.Peer)
            : null;

    private static StreamStatsDto ToDto(StreamTcpStats s) => new(s.Stream, s.RttUs, s.RetransmittedBytes, s.BytesSent, s.CwndBytes, s.CongestionControl);

    private static StreamTcpStats FromDto(StreamStatsDto s) => new(s.Stream, s.RttUs, s.RetransmittedBytes, s.BytesSent, s.CwndBytes, s.CongestionControl);

    /// <summary>The responder measures the responder → initiator direction (P-8.5): that is the reverse path.</summary>
    private static ResultMtuDto ToDto(MtuSummary m) => new(m.ReversePathMtu ?? 0, m.LocalPmtuCacheBytes, m.FragmentsPass, m.IcmpReturnedReverse);

    /// <summary>Wire input: a size of 0 or below means "none"; the range against the granted search is checked where the spec is known (<c>PathMtuRunnerOutput</c>).</summary>
    private static MtuSummary FromDto(ResultMtuDto m) => new(
        IpVersion.IPv4, null, m.PathMtuBytes > 0 ? m.PathMtuBytes : null, null, null, m.LocalPmtuCacheBytes > 0 ? m.LocalPmtuCacheBytes : null, m.FragmentsPass, null, m.IcmpSeen);

    internal static HostMetricsDto ToDto(HostMetricsSample h) => new(
        h.UtcTicks, h.CpuTotalPct, h.BusiestCorePct, h.OwnCpuPct, h.NicName, h.NicSpeedBps, h.FullDuplex, h.InBps, h.OutBps, h.OtherTrafficBps,
        h.NicErrors, h.NicDiscards, h.UdpReceiveDrops, h.TcpRetransmitPct, h.Connection, h.WifiSignalPct, h.VpnAdapterInPath, h.ClockText, h.PacingCpuPct);

    internal static HostMetricsSample FromDto(HostMetricsDto h) => new(
        h.UtcTicks, h.CpuTotalPct, h.BusiestCorePct, h.OwnCpuPct, h.NicName, h.NicSpeedBps, h.FullDuplex, h.InBps, h.OutBps, h.OtherTrafficBps,
        h.NicErrors, h.NicDiscards, h.UdpReceiveDrops, h.TcpRetransmitPct, h.Connection, h.WifiSignalPct, h.VpnAdapterInPath, h.ClockText, h.PacingCpuPct);
}
