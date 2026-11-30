namespace NetworkTester.Engine.Export;

/// <summary>
/// The documented, stable CSV headers (docs/export-csv.md mirrors them, a test compares the two). Columns are append-only:
/// never reorder or rename one, a new column goes at the end.
/// </summary>
public static class CsvColumns
{
    /// <summary>Run export: one row per record (<c>echo</c>, <c>echo_second</c>, <c>connect</c>, <c>throughput</c>, <c>mtu</c>, <c>host</c>).</summary>
    public static IReadOnlyList<string> Run { get; } =
    [
        "run_id", "record", "timestamp_utc", "device", "from_device", "to_device", "seq", "size_class", "payload_bytes", "status",
        "lost", "late", "warmup", "rtt_ms", "raw_rtt_ms", "turnaround_ms", "under_load", "second", "sent", "received",
        "rtt_min_ms", "rtt_p50_ms", "rtt_max_ms", "attempt", "connect_ms", "connect_outcome", "syn_retransmitted",
        "received_bytes", "goodput_mbps", "omit", "stream", "mtu_size_bytes", "mtu_try", "mtu_acked", "mtu_local_message_size",
        "cpu_total_pct", "busiest_core_pct", "own_cpu_pct", "nic_name", "nic_speed_bps", "full_duplex", "in_mbps", "out_mbps",
        "other_traffic_mbps", "nic_errors", "nic_discards", "udp_receive_drops", "tcp_retransmit_pct", "connection",
        "wifi_signal_pct", "vpn_adapter_in_path", "clock",
    ];

    /// <summary>Range export (Link detail): <c>minute</c>, <c>hour</c>, <c>gap</c> and <c>note</c> records in time order.</summary>
    public static IReadOnlyList<string> Range { get; } =
    [
        "record", "timestamp_utc", "end_utc", "from_device", "to_device", "sent", "received", "lost_forward", "lost_reverse",
        "loss_pct", "rtt_min_ms", "rtt_p5_ms", "rtt_p50_ms", "rtt_p95_ms", "rtt_p99_ms", "jitter_ms", "longest_gap_ms",
        "under_load", "label", "gap_kind", "note", "created_by",
    ];

    /// <summary>Activity export: one row per event, newest first, as the Activity tab lists them.</summary>
    public static IReadOnlyList<string> Activity { get; } =
    [
        "timestamp_utc", "kind", "event", "devices", "started_by", "granted", "volume_bytes", "outcome", "run_id", "peer_id",
    ];
}
