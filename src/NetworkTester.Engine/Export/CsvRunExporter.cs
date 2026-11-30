using Microsoft.Extensions.Logging;
using NetworkTester.Domain.Activity;
using NetworkTester.Domain.Devices;
using NetworkTester.Domain.HostMetrics;
using NetworkTester.Domain.Latency;
using NetworkTester.Domain.Runs;
using NetworkTester.Domain.Samples;
using NetworkTester.Domain.Specs;
using NetworkTester.Domain.Statistics;
using NetworkTester.Engine.Monitoring;
using NetworkTester.Engine.Peers;
using NetworkTester.Engine.Persistence;
using NetworkTester.Engine.Runs;

namespace NetworkTester.Engine.Export;

/// <summary>
/// Writes the three CSV kinds of docs/export-csv.md from what is stored: a run's raw chunks (per probe, per attempt, per
/// second, per MTU try, per host second for both devices), a pair's rollups with its gaps and notes, and the Activity rows.
/// Values are printed as stored, never recomputed (PRP 19 anti-patterns); directions are device names, never arrows (G3).
/// </summary>
public sealed partial class CsvRunExporter(
    IRunStore runs,
    IRollupStore rollups,
    IGapStore gaps,
    ITimelineNoteStore notes,
    IActivityLog activity,
    IDeviceStore devices,
    TimeProvider time,
    ILogger<CsvRunExporter> logger) : IRunExporter
{
    /// <summary>The G7 notice sentence: the raw chunks were removed by retention, the per-second records stand in.</summary>
    public const string RawSamplesRemovedNote = "Raw samples older than 30 days were removed; exported per-second records instead.";

    private const double BitsPerMegabit = 1e6;
    private const double BitsPerByte = 8;
    private const double MicrosecondsPerMs = 1e3;

    public async Task<ExportResult> ExportRunAsync(RunId runId, string folder, CancellationToken ct)
    {
        var run = await runs.GetAsync(runId, ct).ConfigureAwait(false) ?? throw new KeyNotFoundException($"No run {runId}.");
        var (local, peer) = await NamesAsync(run.PeerId, ct).ConfigureAwait(false);
        var initiator = run.IsInitiator ? local : peer;
        var responder = run.IsInitiator ? peer : local;
        var csv = CsvWriter.CreateNew(folder, CsvFileNames.ForRun(local, peer, run.Profile, run.StartedUtc), CsvColumns.Run);
        await using (csv.ConfigureAwait(false))
        {
            var id = run.Id.Value.ToString("D");
            var rawSeen = false;
            await foreach (var chunk in runs.ReadChunksAsync(runId, SampleChunkKind.Echo, ct).ConfigureAwait(false))
            {
                rawSeen = true;
                WriteEchoes(csv, id, chunk, initiator, responder);
            }

            string? note = null;
            if (!rawSeen && HasLatency(run))
            {
                await foreach (var chunk in runs.ReadChunksAsync(runId, SampleChunkKind.Intervals1s, ct).ConfigureAwait(false))
                {
                    note = RawSamplesRemovedNote;
                    foreach (var second in SampleChunkCodec.DecodeIntervals(chunk.Payload).Seconds)
                    {
                        WriteEchoSecond(csv, id, second, initiator, responder);
                    }
                }
            }

            await foreach (var chunk in runs.ReadChunksAsync(runId, SampleChunkKind.Connect, ct).ConfigureAwait(false))
            {
                foreach (var attempt in SampleChunkCodec.DecodeConnect(chunk.Payload))
                {
                    WriteConnect(csv, id, chunk.StartUtc, attempt, initiator, responder);
                }
            }

            await foreach (var chunk in runs.ReadChunksAsync(runId, SampleChunkKind.ThroughputIntervals, ct).ConfigureAwait(false))
            {
                foreach (var interval in SampleChunkCodec.DecodeThroughput(chunk.Payload))
                {
                    WriteThroughput(csv, id, run.StartedUtc, interval, initiator, responder);
                }
            }

            await foreach (var chunk in runs.ReadChunksAsync(runId, SampleChunkKind.Mtu, ct).ConfigureAwait(false))
            {
                foreach (var step in SampleChunkCodec.DecodeMtu(chunk.Payload))
                {
                    WriteMtu(csv, id, chunk.StartUtc, step, initiator, responder);
                }
            }

            foreach (var (kind, device) in new[] { (SampleChunkKind.HostMetricsLocal, local), (SampleChunkKind.HostMetricsPeer, peer) })
            {
                await foreach (var chunk in runs.ReadChunksAsync(runId, kind, ct).ConfigureAwait(false))
                {
                    foreach (var sample in SampleChunkCodec.DecodeHostMetrics(chunk.Payload))
                    {
                        WriteHost(csv, id, sample, device);
                    }
                }
            }

            csv.Complete();
            LogExported(logger, "run", csv.Rows);
            return new ExportResult(csv.FilePath, csv.Rows, note);
        }
    }

    public async Task<ExportResult> ExportRangeAsync(DeviceId peerId, DateTimeOffset fromUtc, DateTimeOffset toUtc, string folder, CancellationToken ct)
    {
        if (toUtc <= fromUtc)
        {
            throw new ArgumentOutOfRangeException(nameof(toUtc), "A range ends after it starts.");
        }

        var localDevice = await devices.GetLocalAsync(ct).ConfigureAwait(false) ?? throw new InvalidOperationException("This device has no identity yet.");
        var peerDevice = await devices.FindPeerAsync(peerId, ct).ConfigureAwait(false) ?? throw new KeyNotFoundException($"No paired device {peerId}.");
        var here = PeerLinkManager.IsDesignatedDialler(localDevice, peerDevice);
        var from = here ? localDevice.Name : peerDevice.Name;
        var to = here ? peerDevice.Name : localDevice.Name;
        var rows = await rollups.ListAsync(peerId, fromUtc, toUtc, ct).ConfigureAwait(false);
        var gapRows = await gaps.ListAsync(peerId, fromUtc, toUtc, ct).ConfigureAwait(false);
        var noteRows = await notes.ListAsync(peerId, fromUtc, toUtc, ct).ConfigureAwait(false);
        var now = time.GetUtcNow();

        var records = new List<(DateTimeOffset At, int Order, Action<CsvWriter> Write)>();
        records.AddRange(rows.Select(r => (r.MinuteUtc, 0, (Action<CsvWriter>)(w => WriteRollup(w, r, from, to)))));
        records.AddRange(gapRows.Select(g => (g.StartUtc, 1, (Action<CsvWriter>)(w => WriteGap(w, g, now)))));
        records.AddRange(noteRows.Select(n => (n.AtUtc, 2, (Action<CsvWriter>)(w => WriteNote(w, n)))));

        var csv = CsvWriter.CreateNew(folder, CsvFileNames.ForRange(localDevice.Name, peerDevice.Name, fromUtc, toUtc), CsvColumns.Range);
        await using (csv.ConfigureAwait(false))
        {
            foreach (var record in records.OrderBy(r => r.At).ThenBy(r => r.Order))
            {
                ct.ThrowIfCancellationRequested();
                record.Write(csv);
            }

            csv.Complete();
            LogExported(logger, "range", csv.Rows);
            return new ExportResult(csv.FilePath, csv.Rows, null);
        }
    }

    public async Task<ExportResult> ExportActivityAsync(ActivityQuery query, string folder, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var local = await devices.GetLocalAsync(ct).ConfigureAwait(false);
        var entries = await activity.QueryAsync(query, ct).ConfigureAwait(false);
        var csv = CsvWriter.CreateNew(folder, CsvFileNames.ForActivity(local?.Name ?? string.Empty, time.GetUtcNow()), CsvColumns.Activity);
        await using (csv.ConfigureAwait(false))
        {
            foreach (var entry in entries)
            {
                csv.Set("timestamp_utc", CsvWriter.Time(entry.Utc))
                    .Set("kind", Snake(entry.Kind.ToString()))
                    .Set("event", CsvWriter.Text(entry.EventText))
                    .Set("devices", CsvWriter.Text(entry.DevicesText))
                    .Set("started_by", CsvWriter.Text(entry.StartedByText))
                    .Set("granted", CsvWriter.Text(entry.GrantedText))
                    .Set("volume_bytes", CsvWriter.Integer(entry.VolumeBytes))
                    .Set("outcome", CsvWriter.Text(entry.OutcomeText))
                    .Set("run_id", entry.RunId?.Value.ToString("D"))
                    .Set("peer_id", entry.PeerId?.Value.ToString("D"))
                    .EndRow();
            }

            csv.Complete();
            LogExported(logger, "activity", csv.Rows);
            return new ExportResult(csv.FilePath, csv.Rows, null);
        }
    }

    private static bool HasLatency(Run run) => run.Summary.Latency is not null || run.Granted.OfType<UdpEchoSpec>().Any();

    private static void WriteEchoes(CsvWriter csv, string id, SampleChunk chunk, string initiator, string responder)
    {
        var samples = SampleChunkCodec.DecodeEcho(chunk.Payload);
        if (samples.Length == 0)
        {
            return;
        }

        // Initiator wall clock at send, ± 1 ms: the chunk's start plus the monotonic time since its first probe.
        var firstSendNs = samples[0].SendNs;
        foreach (var s in samples)
        {
            Start(csv, id, "echo", chunk.StartUtc + TimeSpan.FromTicks((s.SendNs - firstSendNs) / 100), initiator, initiator, responder)
                .Set("seq", CsvWriter.Integer(s.Seq))
                .Set("size_class", s.SizeClass == SizeClass.Small ? "small" : "large")
                .Set("payload_bytes", CsvWriter.Integer(s.PayloadBytes))
                .Set("status", StatusText(s.Status))
                .Set("lost", CsvWriter.Bool(s.Status == EchoStatus.Lost))
                .Set("late", CsvWriter.Bool(s.Status == EchoStatus.Late))
                .Set("warmup", CsvWriter.Bool(s.IsWarmup))
                .Set("rtt_ms", CsvWriter.MsFromNs(s.NetworkRttNs))
                .Set("raw_rtt_ms", CsvWriter.MsFromNs(s.RawRttNs))
                .Set("turnaround_ms", CsvWriter.MsFromNs(s.TurnaroundNs))
                .Set("under_load", CsvWriter.Bool(s.LoadDirection is not null))
                .EndRow();
        }
    }

    private static void WriteEchoSecond(CsvWriter csv, string id, SecondInterval second, string initiator, string responder) =>
        Start(csv, id, "echo_second", second.StartUtc, initiator, initiator, responder)
            .Set("second", CsvWriter.Integer(second.Second))
            .Set("sent", CsvWriter.Integer(second.Sent))
            .Set("received", CsvWriter.Integer(second.Received))
            .Set("lost", CsvWriter.Integer(second.Lost))
            .Set("rtt_min_ms", CsvWriter.Number(second.MinMs))
            .Set("rtt_p50_ms", CsvWriter.Number(second.P50Ms))
            .Set("rtt_max_ms", CsvWriter.Number(second.MaxMs))
            .Set("under_load", CsvWriter.Bool(second.UnderLoad is not null))
            .EndRow();

    private static void WriteConnect(CsvWriter csv, string id, DateTimeOffset chunkStartUtc, ConnectAttempt attempt, string initiator, string responder) =>
        Start(csv, id, "connect", chunkStartUtc, initiator, initiator, responder)
            .Set("attempt", CsvWriter.Integer(attempt.Index))
            .Set("connect_ms", CsvWriter.MsFromNs(attempt.DurationNs))
            .Set("connect_outcome", Snake(attempt.Outcome.ToString()))
            .Set("syn_retransmitted", CsvWriter.Bool(attempt.SynRetransmitted))
            .EndRow();

    private static void WriteThroughput(CsvWriter csv, string id, DateTimeOffset runStartUtc, ThroughputInterval interval, string initiator, string responder)
    {
        var (from, to) = interval.Direction == TestDirection.InitiatorToResponder ? (initiator, responder) : (responder, initiator);
        var at = runStartUtc + TimeSpan.FromSeconds(interval.Second);
        ThroughputRow(csv, id, at, initiator, from, to, interval, interval.ReceivedBytes, stream: null);
        for (var i = 0; i < interval.StreamBytes.Count; i++)
        {
            ThroughputRow(csv, id, at, initiator, from, to, interval, interval.StreamBytes[i], stream: i + 1);
        }
    }

    private static void ThroughputRow(CsvWriter csv, string id, DateTimeOffset at, string device, string from, string to,
        ThroughputInterval interval, long bytes, int? stream) =>
        Start(csv, id, "throughput", at, device, from, to)
            .Set("second", CsvWriter.Integer(interval.Second))
            .Set("received_bytes", CsvWriter.Integer(bytes))
            .Set("goodput_mbps", CsvWriter.Number(bytes * BitsPerByte / BitsPerMegabit))
            .Set("omit", CsvWriter.Bool(interval.IsOmit))
            .Set("stream", CsvWriter.Integer(stream))
            .EndRow();

    private static void WriteMtu(CsvWriter csv, string id, DateTimeOffset chunkStartUtc, MtuProbeResult step, string initiator, string responder)
    {
        var (from, to) = step.Direction == TestDirection.InitiatorToResponder ? (initiator, responder) : (responder, initiator);
        Start(csv, id, "mtu", chunkStartUtc, initiator, from, to)
            .Set("mtu_size_bytes", CsvWriter.Integer(step.SizeBytes))
            .Set("mtu_try", CsvWriter.Integer(step.Try))
            .Set("mtu_acked", CsvWriter.Bool(step.Acked))
            .Set("mtu_local_message_size", CsvWriter.Bool(step.LocalMessageSize))
            .EndRow();
    }

    private static void WriteHost(CsvWriter csv, string id, HostMetricsSample h, string device) =>
        Start(csv, id, "host", new DateTimeOffset(h.UtcTicks, TimeSpan.Zero), device, null, null)
            .Set("cpu_total_pct", CsvWriter.Number(h.CpuTotalPct))
            .Set("busiest_core_pct", CsvWriter.Number(h.BusiestCorePct))
            .Set("own_cpu_pct", CsvWriter.Number(h.OwnCpuPct))
            .Set("nic_name", CsvWriter.Text(h.NicName))
            .Set("nic_speed_bps", CsvWriter.Integer(h.NicSpeedBps))
            .Set("full_duplex", CsvWriter.Bool(h.FullDuplex))
            .Set("in_mbps", CsvWriter.Number(h.InBps / BitsPerMegabit))
            .Set("out_mbps", CsvWriter.Number(h.OutBps / BitsPerMegabit))
            .Set("other_traffic_mbps", CsvWriter.Number(h.OtherTrafficBps / BitsPerMegabit))
            .Set("nic_errors", CsvWriter.Integer(h.NicErrors))
            .Set("nic_discards", CsvWriter.Integer(h.NicDiscards))
            .Set("udp_receive_drops", CsvWriter.Integer(h.UdpReceiveDrops))
            .Set("tcp_retransmit_pct", CsvWriter.Number(h.TcpRetransmitPct))
            .Set("connection", Snake(h.Connection.ToString()))
            .Set("wifi_signal_pct", CsvWriter.Integer(h.WifiSignalPct))
            .Set("vpn_adapter_in_path", CsvWriter.Bool(h.VpnAdapterInPath))
            .Set("clock", CsvWriter.Text(h.ClockText))
            .EndRow();

    private static void WriteRollup(CsvWriter csv, MinuteRollup row, string from, string to)
    {
        var histogram = LogHistogram.FromBytes(row.HistogramBytes);
        csv.Set("record", row.IsHourly ? "hour" : "minute")
            .Set("timestamp_utc", CsvWriter.Time(row.MinuteUtc))
            .Set("end_utc", CsvWriter.Time(row.MinuteUtc + (row.IsHourly ? TimeSpan.FromHours(1) : TimeSpan.FromMinutes(1))))
            .Set("from_device", CsvWriter.Text(from))
            .Set("to_device", CsvWriter.Text(to))
            .Set("sent", CsvWriter.Integer(row.Sent))
            .Set("received", CsvWriter.Integer(row.Received))
            .Set("lost_forward", CsvWriter.Integer(row.LostForward))
            .Set("lost_reverse", CsvWriter.Integer(row.LostReverse))
            .Set("loss_pct", row.Sent == 0 ? null : CsvWriter.Number((row.Sent - row.Received) * 100.0 / row.Sent))
            .Set("rtt_min_ms", CsvWriter.Number(row.MinUs / MicrosecondsPerMs))
            .Set("rtt_p5_ms", Percentile(histogram, 5))
            .Set("rtt_p50_ms", CsvWriter.Number(histogram.ValueAtPercentile(50) / MicrosecondsPerMs))
            .Set("rtt_p95_ms", Percentile(histogram, 95))
            .Set("rtt_p99_ms", Percentile(histogram, 99))
            .Set("jitter_ms", CsvWriter.Number(row.JitterMeanUs / MicrosecondsPerMs))
            .Set("longest_gap_ms", CsvWriter.Integer(row.LongestGapMs))
            .Set("under_load", CsvWriter.Bool(row.UnderLoad))
            .Set("label", CsvWriter.Text(row.Label))
            .EndRow();
    }

    private static void WriteGap(CsvWriter csv, Gap gap, DateTimeOffset nowUtc) =>
        csv.Set("record", "gap")
            .Set("timestamp_utc", CsvWriter.Time(gap.StartUtc))
            .Set("end_utc", CsvWriter.Time(gap.EndUtc))
            .Set("label", CsvWriter.Text(GapLabels.Text(gap, nowUtc)))
            .Set("gap_kind", Snake(gap.Kind.ToString()))
            .EndRow();

    private static void WriteNote(CsvWriter csv, TimelineNote note) =>
        csv.Set("record", "note")
            .Set("timestamp_utc", CsvWriter.Time(note.AtUtc))
            .Set("end_utc", CsvWriter.Time(note.EndUtc))
            .Set("note", CsvWriter.Text(note.Text))
            .Set("created_by", CsvWriter.Text(note.CreatedBy))
            .EndRow();

    private static CsvWriter Start(CsvWriter csv, string id, string record, DateTimeOffset atUtc, string device, string? from, string? to) =>
        csv.Set("run_id", id)
            .Set("record", record)
            .Set("timestamp_utc", CsvWriter.Time(atUtc))
            .Set("device", CsvWriter.Text(device))
            .Set("from_device", CsvWriter.Text(from))
            .Set("to_device", CsvWriter.Text(to));

    /// <summary>A gated percentile (M-3) in ms; empty when too few samples.</summary>
    private static string? Percentile(LogHistogram histogram, double p) =>
        CsvWriter.Number(histogram.GatedValueAtPercentile(p).Value / MicrosecondsPerMs);

    private static string StatusText(EchoStatus status) => Snake(status.ToString());

    /// <summary>"InFlightAtStop" → "in_flight_at_stop", "WiFi" → "wi_fi".</summary>
    private static string Snake(string pascal)
    {
        var chars = new List<char>(pascal.Length + 8);
        for (var i = 0; i < pascal.Length; i++)
        {
            var c = pascal[i];
            if (char.IsUpper(c) && i > 0 && !char.IsUpper(pascal[i - 1]))
            {
                chars.Add('_');
            }

            chars.Add(char.ToLowerInvariant(c));
        }

        return new string([.. chars]);
    }

    private async Task<(string Local, string Peer)> NamesAsync(DeviceId peerId, CancellationToken ct)
    {
        var local = await devices.GetLocalAsync(ct).ConfigureAwait(false);
        var peer = await devices.FindPeerAsync(peerId, ct).ConfigureAwait(false);
        return (local?.Name ?? "This device", peer?.Name ?? peerId.Value.ToString("D"));
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "CSV export ({Kind}) wrote {Rows} rows")]
    private static partial void LogExported(ILogger logger, string kind, long rows);
}
