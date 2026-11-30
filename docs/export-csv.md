# CSV export — file formats

Network Tester writes three kinds of CSV file (FEATURES 2.9, PRP 19): a **run**, a link's **range** of continuous
monitoring, and the **Activity** list. The columns below are the stable contract: they are **append-only** — a column is
never renamed, reordered or removed; a new column is added at the end. `CsvColumns` in
`src/NetworkTester.Engine/Export/CsvColumns.cs` holds the same lists and a test compares the two.

## Common rules

- UTF-8 **without** BOM, CRLF line ends, RFC 4180 quoting (a field with a comma, quote or line break is quoted, quotes doubled).
- One header row. Invariant culture: `.` decimal point, no thousands separators.
- Empty field = no value (null). Booleans are `1` / `0`.
- Times: `timestamp_utc` / `end_utc` are ISO 8601 UTC, `yyyy-MM-ddTHH:mm:ss.ffffffZ`.
- Milliseconds, Mbit/s and percentages have 3 decimals.
- Directions are device names in `from_device` / `to_device`; files never contain arrows (text such as
  "HQ ↔ Branch-02" is written "HQ and Branch-02", "4 → 6" is written "4 to 6") and never "upload" / "download".
- A file is created new in the folder the user chose; an existing name gets ` (2)`, ` (3)` … — never overwritten.
  Characters Windows refuses in a file name (`\ / : * ? " < > |`) are written `-`.
- File names: `NetworkTester_{local}-{peer}_{profile}_{yyyyMMdd-HHmmss}Z.csv` (run, its start),
  `NetworkTester_{local}-{peer}_range_{from}Z_{to}Z.csv` (range), `NetworkTester_{local}_activity_{yyyyMMdd-HHmmss}Z.csv`
  (Activity, the time of export).

## Run file

One row per record. `record` is `echo` (one sent probe), `echo_second` (one second of echo, written only when the raw
probes were removed by the 30-day retention), `connect` (one TCP connect attempt), `throughput` (one second of one direction;
a row with `stream` empty is the direction's total, then one row per stream), `mtu` (one Find MTU try) or `host` (one
second of one device's host metrics — both devices, by name).

| Column | Unit | Meaning | Records |
| --- | --- | --- | --- |
| `run_id` | GUID | The run, the same id on both devices | all |
| `record` | text | The record kind (above) | all |
| `timestamp_utc` | UTC | `echo`: the chunk's start plus the monotonic time since its first probe (the initiator's wall clock at send, ± 1 ms); `echo_second`: the second's start; `connect` / `mtu`: the start of the stored chunk; `throughput`: run start + `second`; `host`: the sample's time | all |
| `device` | name | `host`: the device the metrics belong to; other records: the measuring (initiator) device | all |
| `from_device` | name | Where the traffic starts (echo probes, connects: the initiator) | echo, echo_second, connect, throughput, mtu |
| `to_device` | name | Where the traffic goes | echo, echo_second, connect, throughput, mtu |
| `seq` | integer | Probe sequence number | echo |
| `size_class` | text | `small` / `large` | echo |
| `payload_bytes` | bytes | UDP payload size | echo |
| `status` | text | `received`, `lost`, `late`, `in_flight_at_stop`, `send_failed_message_size` | echo |
| `lost` | 1/0, count | `echo`: lost; `echo_second`: probes lost in the second | echo, echo_second |
| `late` | 1/0 | Arrived after the late threshold | echo |
| `warmup` | 1/0 | A warm-up probe (not in statistics) | echo |
| `rtt_ms` | ms | Network round-trip time (raw minus the responder's turnaround, M-1) | echo |
| `raw_rtt_ms` | ms | Send to reply on the initiator | echo |
| `turnaround_ms` | ms | Responder hold time | echo |
| `under_load` | 1/0 | Sent while a throughput direction loaded the link | echo, echo_second |
| `second` | integer | Second from the start of the test | echo_second, throughput |
| `sent` | count | Probes sent in the second | echo_second |
| `received` | count | Probes received in the second | echo_second |
| `rtt_min_ms` | ms | Lowest RTT of the second | echo_second |
| `rtt_p50_ms` | ms | Median RTT of the second | echo_second |
| `rtt_max_ms` | ms | Highest RTT of the second | echo_second |
| `attempt` | integer | Connect attempt number | connect |
| `connect_ms` | ms | Connect time; empty when the attempt failed | connect |
| `connect_outcome` | text | `connected`, `refused`, `timed_out`, `reset` | connect |
| `syn_retransmitted` | 1/0 | The SYN was sent again | connect |
| `received_bytes` | bytes | Bytes the receiver got in the second (total or one stream) | throughput |
| `goodput_mbps` | Mbit/s | `received_bytes` × 8 / 10^6 | throughput |
| `omit` | 1/0 | An omitted (slow-start) second, not in the result | throughput |
| `stream` | integer | Stream number from 1; empty = all streams | throughput |
| `mtu_size_bytes` | bytes | Probe size tried | mtu |
| `mtu_try` | integer | Try number at this size | mtu |
| `mtu_acked` | 1/0 | The far end acknowledged the probe | mtu |
| `mtu_local_message_size` | 1/0 | This PC refused the size (message too long) | mtu |
| `cpu_total_pct` | % | Total CPU | host |
| `busiest_core_pct` | % | The busiest core | host |
| `own_cpu_pct` | % | Network Tester's own CPU | host |
| `nic_name` | text | The network card on the path | host |
| `nic_speed_bps` | bit/s | The card's link speed | host |
| `full_duplex` | 1/0 | Full duplex; empty = unknown | host |
| `in_mbps` | Mbit/s | All traffic in on the card | host |
| `out_mbps` | Mbit/s | All traffic out on the card | host |
| `other_traffic_mbps` | Mbit/s | Traffic on the card that is not the test | host |
| `nic_errors` | count | Card errors in the second | host |
| `nic_discards` | count | Card discards in the second | host |
| `udp_receive_drops` | count | UDP datagrams the PC dropped in the second | host |
| `tcp_retransmit_pct` | % | TCP segments retransmitted | host |
| `connection` | text | `wired`, `wi_fi`, `vpn`, `unknown` | host |
| `wifi_signal_pct` | % | Wi-Fi signal; empty when not Wi-Fi | host |
| `vpn_adapter_in_path` | 1/0 | A VPN adapter carries the path | host |
| `clock` | text | The device's clock status that second ("Synced ±0.8 ms") | host |

## Range file

Link detail's range: the stored monitoring rows of the pair, then its gaps and timeline notes, all in time order. `record`
is `minute` (one minute), `hour` (one hour, kept beyond 30 days), `gap` (a span without, or with labelled, monitoring) or
`note` (a timeline note).

| Column | Unit | Meaning | Records |
| --- | --- | --- | --- |
| `record` | text | The record kind (above) | all |
| `timestamp_utc` | UTC | Start of the minute, hour, gap or note | all |
| `end_utc` | UTC | End of the minute, hour, gap or note; empty for an open gap or a note without an end | all |
| `from_device` | name | The measuring device (the pair's designated initiator) | minute, hour |
| `to_device` | name | The other device | minute, hour |
| `sent` | count | Probes sent | minute, hour |
| `received` | count | Probes received | minute, hour |
| `lost_forward` | count | Lost on the way `from_device` → `to_device`; empty = not known | minute, hour |
| `lost_reverse` | count | Lost on the way back; empty = not known | minute, hour |
| `loss_pct` | % | (sent − received) / sent × 100 | minute, hour |
| `rtt_min_ms` | ms | Lowest RTT | minute, hour |
| `rtt_p5_ms` | ms | 5th percentile; empty when too few probes (fewer than 100, M-3) | minute, hour |
| `rtt_p50_ms` | ms | Median RTT | minute, hour |
| `rtt_p95_ms` | ms | 95th percentile; empty when too few probes (fewer than 100) | minute, hour |
| `rtt_p99_ms` | ms | 99th percentile; empty when too few probes (fewer than 1,000) | minute, hour |
| `jitter_ms` | ms | Mean RTT jitter (RFC 3550) | minute, hour |
| `longest_gap_ms` | ms | Longest run without a reply | minute, hour |
| `under_load` | 1/0 | A test loaded the link (excluded from the baseline) | minute, hour |
| `label` | text | `minute` / `hour`: the stored label; `gap`: "app closed at DR-Site", "measuring host down", "Latency run in progress", "Outage 3 min" … | minute, hour, gap |
| `gap_kind` | text | `outage`, `app_closed`, `host_down`, `low_disk`, `latency_run`, `under_load` | gap |
| `note` | text | The note's text | note |
| `created_by` | text | Who wrote the note | note |

## Activity file

The Activity list with the filters it was exported with, newest first.

| Column | Unit | Meaning | Records |
| --- | --- | --- | --- |
| `timestamp_utc` | UTC | When it happened | all |
| `kind` | text | `test`, `app_closed`, `refused_connections`, `limits_changed`, `paired`, `revoked`, `identity_changed`, `address_changed`, `settings_changed`, `find_mtu`, `self_test`, `remove_from_pc` | all |
| `event` | text | The Event column ("Commission link", "Refused connections") | all |
| `devices` | text | The Devices column ("HQ and Branch-02", "from 203.0.113.7") | all |
| `started_by` | text | The Started by column ("a.lee on HQ") | all |
| `granted` | text | The Granted column ("400 Mbit/s · 10 s each way · 4 streams") | all |
| `volume_bytes` | bytes | Bytes the test moved; empty when none | all |
| `outcome` | text | The Outcome column ("Completed", "14 refused in 5 min, dropped silently") | all |
| `run_id` | GUID | The run, for test rows | all |
| `peer_id` | GUID | The paired device the row is about | all |
