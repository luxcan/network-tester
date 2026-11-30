# Measurement rules — normative statistics

Source: FEATURES 2.3.0–2.3.12, 2.4 (Findings, Host metrics), 2.7.2, and the latency review must-fixes M1–M4
(`docs/reviews/latency-test-review.md`). Everything here is pure Domain code (PRPs 02, 03, 04, 12) and is
unit-tested with hand-built sample arrays — no sockets. Rule ids `M-n` are cited by PRPs and tests.

Conventions: **ms** shown with 1 decimal ("12.4 ms"), µs internally where noted; **Mbit/s = 10⁶ bit/s**;
**MB/GB = 10⁶/10⁹ bytes**; percentages with 2 decimals for loss ("0.42 %"), 0 decimals elsewhere ("50 %").
Thousands separators in counts ("2,900"). All via `DisplayText` (ui-conventions U-12).

## M-1 RTT

- t1 = initiator send time (monotonic ns, stamped just before `Send`), t4 = initiator receive time (stamped just
  after `Receive`), turnaround = responder's (t3 − t2) in ns, converted by the responder before it writes it.
- **Network RTT = (t4 − t1) − turnaround.** Raw RTT = t4 − t1 is stored too (a slow responder shows up as
  raw − network).
- Negative network RTT (clock bug, corrupted echo that passed the MAC) → the sample is discarded and counted;
  any discard turns on the "impossible numbers" guard: the result shows a red badge rather than a number
  (FEATURES 2.3.7 pitfalls).
- Warm-up: the first **5** probes (by seq order) are excluded from every statistic and reported separately
  ("warm-up: 5 probes, 1 lost").

## M-2 Percentiles

### M-2.1 Exact, nearest-rank (on-demand runs)

For sorted values x₁ ≤ … ≤ x_N and percentile p ∈ (0, 100]: **rank = ⌈p/100 × N⌉, value = x_rank**.
No interpolation. p50 of an even N is the lower middle.

Worked example — N = 1,000 RTTs, sorted: p95 → rank ⌈950⌉ = 950 → x₉₅₀. p99 → x₉₉₀. p50 → x₅₀₀.

### M-2.2 Mergeable log-bucket histogram (rollups, `LogHistogram`)

- Unit: integer microseconds, values clamped to [1 µs, 3.6 × 10⁹ µs].
- Buckets: values < 2,048 µs are exact (one bucket each). Above, with m = ⌊log₂ v⌋ − 10, the bucket is
  (m, ⌊v / 2^m⌋) — sub-buckets 1,024…2,047 per power of two. Relative bucket width ≤ 1/1,024 ≈ 0.1 %
  ("accurate to 0.1 %, not exact"; 3 significant digits).
- Reported value of a bucket = its lower bound + half its width.
- `Merge` adds counts bucket-wise. Percentile on a histogram = nearest-rank over cumulative counts.
- Serialised: count of non-empty buckets, then (bucket index, count) pairs as unsigned LEB128 varints.
- **Percentiles are never averaged.** An hourly p95 is computed from the merged minute histograms, never from
  the minute p95s.

## M-3 Minimum samples

| Percentile | Needs at least | Otherwise |
| --- | --- | --- |
| p95 | 100 samples | "too few samples" |
| p99 | 1,000 samples | "too few samples" |
| p99.9 | 10,000 samples | "too few samples" |

PDV (p99-based) inherits p99's minimum. Min, max, average and p50 have no minimum beyond 1 sample.
Quick check (30 s at 50 pps, every 10th large) gives ≈ 1,345 small samples after warm-up, so p99 and PDV are
valid there (review S1).

## M-4 Sequence arithmetic, loss, late, duplicates, reordering

- **Serial comparison (RFC 1982, 32-bit):** `a < b` ⇔ `(int)(b − a) > 0` with `uint` subtraction. Seq starts
  at a random value; wrap is normal. Index of a probe = `seq − firstSeq` (uint subtraction).
- **Lost:** a sent seq with no valid echo within the **late threshold (3 s)** after its send time.
- **Late:** an echo arriving after the threshold. Counts as lost for SLA purposes, shown separately, excluded
  from RTT statistics.
- **In flight at stop:** a seq still inside the late threshold when the user pressed Stop. Excluded from loss
  and from the denominator; shown as a count. At a normal end the runner waits the late threshold before
  finalising, so no probe is in flight.
- **Duplicate:** a seq whose echo is seen more than once; counted, never fed into RTT statistics (first copy
  wins).
- **Reordered (RFC 4737):** an echo whose seq is lower (serially) than the highest seq already received. Shown
  as % of received and maximum extent (highest seen − this seq).
- **Loss % = (lost + late) / (sent − warm-up − in flight at stop).** Shown as "0.42 %" and as "3 of 600".

## M-5 Loss direction, bursts and gaps

- The responder returns its received-seq bitmap (protocol P-4.1 `Result`). For each non-warm-up, not-in-flight
  seq: not in the bitmap → **lost A → B**; in the bitmap but no echo (and not late) → **lost B → A**.
- Each loss episode gets a direction when all its probes are on one side ("Lost on Branch-02 → HQ only: 12 of
  3,000").
- **Episode** = a maximal run of consecutive (by index) lost probes. Report count and longest burst in probes.
- **Gap (ms)** of an episode = send time of the first received probe after it − send time of its first lost
  probe. With a fixed 20 ms schedule, one lost probe is a 20 ms gap ("1 of 2,900 · 20 ms"). The longest gap is
  the Calls-verdict input. Bursts are listed with wall-clock start/end ("Loss burst 09:14:20-09:14:23, 3 s")
  when the gap is ≥ 1 s.
- If **no echo at all** arrives: the result is "Responder unreachable on UDP <data port> (firewall?)", never
  "100 % loss". If the responder received everything and the initiator nothing, "the return path is blocked"
  is stated instead.

## M-6 RTT jitter (headline)

Applied to **small-probe** network RTTs of received, non-duplicate, non-late probes, in send order, after
warm-up:

```
J₀ = 0
for each successive pair:  D = RTTᵢ − RTTᵢ₋₁ ;  J += (|D| − J) / 16
```

- Label: "RTT jitter (RFC 3550 estimator on RTT)". It sums both legs and does not equal a carrier's one-way
  figure.
- **Headline = mean of J over the whole run** **plus** the **worst second** = the maximum, over 1 s intervals
  (by send time), of the largest J reached inside that interval. Shown "0.9 / 2.4 ms" (mean / worst second).
- The final value of J is **never** the headline (it describes only the last ~0.3 s).
- Also kept: mean |IPDV| = mean |RTTᵢ − RTTᵢ₋₁| and the signed IPDV distribution p1/p99 (RFC 5481).

Worked example — RTTs 10, 12, 11, 15 ms: D = 2 → J = 0.125; D = 1 → J = 0.1797; D = 4 → J = 0.4185.
Mean J = (0.125 + 0.1797 + 0.4185) / 3 = 0.241 ms; all in one second, so worst second = 0.4185 ms.

Required test (review M2): 60 s of steady RTTs with a 30 ms spike pattern in the last second only — the worst
second shows the spike (≥ several ms) while the mean stays near the steady value (it must not read as a
jittery minute).

## M-7 PDV

**PDV = p99 RTT − min RTT** (RFC 5481), small probes only, needs 1,000 samples (M-3). It sizes a de-jitter
buffer and is the co-headline beside RTT jitter. LinkDetail labels it "Delay spread".

## M-8 Per-direction delay variation and jitter (no clock sync)

Per received probe i: forward transit **fᵢ = Rᵢ − t1ᵢ** (responder receive ns − initiator send ns: mixed clocks,
= delay + offset + drift·t); reverse transit **rᵢ = t4ᵢ − (Rᵢ + turnaroundᵢ)**.

- **Lower-envelope fit** per direction: cut the run into 10 s windows, take each window's minimum, least-squares
  fit a line through those minima, then shift the line down until it lies at or below every window minimum.
  Variation vᵢ = transitᵢ − line(tᵢ) ≥ 0 removes both offset and crystal drift.
- A clock **time step** (M-19) splits the run; each segment gets its own fit.
- Per-direction RFC 3550 jitter = the M-6 estimator over successive fᵢ (or rᵢ) — the offset cancels. The pair
  that spans a time step is skipped (J carries over), so a step injects no jump.
- Rows: "HQ → Branch-02 delay variation p50/p95", same for the reverse, and per-direction jitter.
- **Rise finding** (provisional): baseline = the lowest per-minute median of v; rise at a minute = its median v
  − baseline. Report the largest rise with its time when ≥ 20 ms, and call the other direction "steady" when its
  largest rise is < ¼ of that ("Branch-02 → HQ delay rose 40 ms at 09:14, HQ → Branch-02 steady"). Runs shorter
  than 2 minutes use 10 s windows instead of minutes.

## M-9 Size classes

Small (72 B, or the preset) and large (1,300 B, clamped to 1,472 B v4 / 1,452 B v6) are counted separately for
loss and RTT. **Headline RTT, jitter, PDV and the Calls verdict use small probes only.** Large probes are
reported as "Large packets (1,300 B): 0 of 290 lost". The MTU hint fires when large-probe loss ≥ 2 % and
≥ 3 large probes lost while small-probe loss < 0.5 % — or on any `SendFailedMessageSize` ("local PMTU cache says
X").

## M-10 Level shift (route change suspicion)

For runs ≥ 10 minutes: per-minute min RTT (small probes); baseline = median of the first 5 per-minute mins. A
step at minute m when every per-minute min in [m, m + 5) differs from baseline by more than 20 % in the same
direction. Report "RTT stepped from 12 ms to 19 ms at 09:31 and stayed: the path probably changed (failover or
reroute)". No step and no loss burst over a run ≥ 1 h → "Steady for the whole hour: no step in RTT, no loss
burst". (The same trigger is reused by the Phase 2 route check.)

## M-11 Interval records

- On-demand runs: one record per second (by initiator send time): sent, received, lost, min, p50, max of
  network RTT (small probes), J at end of second, worst J in the second. Intervals show **max, not p99** (too
  few samples per second).
- Monitoring: one record per minute = `MinuteRollup` (count, min, histogram, lost forward/reverse — review S9 —,
  jitter mean, longest gap, under-load flag, label).
- The run summary is **always recomputed from raw samples** (or merged histograms), never by averaging intervals.
- A long Latency run keeps its 1 s records; its chart's per-minute bands (p50/p95, loss, gaps) are computed from
  the raw samples.

## M-12 TCP connect time

- 10 attempts, 500 ms apart; each times `ConnectAsync` with the monotonic clock, then closes with linger 0.
- Timeout = InitialRto × 3 + 1 s (read from Windows at start).
- An attempt with duration ≥ InitialRto is labelled **"SYN retransmitted"** and excluded from the connect-time
  statistics (still counted as completed).
- Row: "TCP handshake min / p50 / p95 / max, failures n/N (refused / timed out / reset)". p95 needs 100 samples,
  so with 10 attempts it reads "too few samples" — show min / p50 / max and the failures.

## M-13 TCP throughput

- **Receiver goodput**: bytes received per second, per direction, by the receiving end (responder for
  A → B, initiator for B → A). The first **2 s** (omit) are excluded and drawn greyed.
- **Headline = bytes received after the omit period / time after the omit period** (time on the receiver's
  monotonic clock from the omit boundary to the last byte or to the end of the granted duration, whichever is
  earlier).
- p10/p90 of the per-second Mbit/s after omit (nearest rank).
- **Sender-side** TCP stats (`SIO_TCP_INFO`): per-stream RTT, retransmitted bytes, cwnd, congestion control.
  Retransmits % = retransmitted bytes / bytes sent.
- "% of link speed" = goodput / link speed (only when a link speed is set).
- **Stream ratio** = fastest / slowest stream bytes after omit; > 2 → ECMP/LAG badge.
- **Window-limited** when, for most streams, stream Mbit/s ≥ 0.9 × (cwnd × 8 / RTT) and goodput < 0.9 × the
  chosen rate; also flagged when Windows auto-tuning reads `disabled` or `restricted`.
- **NIC limit**: goodput ≥ 94 % of the egress NIC speed at either end → "Limited by local NIC (1 Gbps)".
- Suggested streams = clamp(⌈(rate_bps / 8) × RTT_s / W⌉, 1, cap), W = 16 MB for "normal" auto-tuning, else 4 MB;
  RTT from the pre-test echo.
- **Data volume** (load box) = rate × 2 × duration per direction / 8, shown "about 1.0 GB" (≥ 1,000 MB → GB with
  1 decimal, ≥ 10,000 MB → 0 decimals; else "about N MB"). 400 Mbit/s for 10 s each way → 1,000 MB → "about 1.0 GB".

### M-13.1 Latency under load (Commission link)

- UDP echo at **20 pps, 72 B** keeps running through each throughput direction (omit seconds excluded); the
  profile's Latency phase is the idle part and "Latency after load" adds 5 s idle.
- Rows: idle p50/p95; loaded p50/p95 per direction; **increase = loaded p50 − idle p50** per direction
  ("+180 ms while loading HQ → Branch-02").
- Grade: < 30 ms **Good**, 30–200 ms **Fair**, > 200 ms **Poor**. Probe loss under load is reported as likely
  tail drop.
- The result states which queue was measured: "best effort (DSCP 0)".

## M-14 Path MTU (Find MTU)

- Payload binary search per direction from the floor (548 B v4 / 1,232 B v6) to 1,472 B (v4) / 1,452 B (v6),
  **3 tries per size**; a size passes when any try is acknowledged within max(300 ms, 3 × idle RTT).
- **Path MTU = largest passing payload + 28 (IPv4) / + 48 (IPv6).** 1,372 B payload → "Path MTU 1400 (IPv4)".
- Overhead guess when path MTU < 1,500: "about <1500 − MTU> B tunnel overhead likely".
- ICMP: if a lost size is followed by a local `WSAEMSGSIZE` at or below it, ICMP Fragmentation Needed came back
  ("local PMTU cache says X"); otherwise oversized probes were blackholed.
- One non-DF probe at 1,472 B checks whether fragments pass ("fragments pass" / "fragments dropped").
- Findings: when both directions pass the 1,300 B large-probe size (path MTU ≥ 1,328 B) → "Large packets pass
  both ways (path MTU <n> B): no tunnel fragmentation problem", n = the smaller direction's path MTU; when path
  MTU < 1,500 also "Path MTU <n> (IPv4), about <1500 − n> B tunnel overhead likely"; when a direction fails
  1,300 B → "TCP may work while large UDP/VPN frames fail" (an MSS clamp hides MTU faults from TCP).

## M-15 Calls verdict (provisional built-in "Calls" set)

| Metric (small probes) | Limit | Failing text |
| --- | --- | --- |
| Loss | < 1 % | "Not good for calls: loss 1.4 %, limit 1 %" |
| Longest gap | ≤ 200 ms | "Not good for calls: gap 340 ms, limit 200" |
| RTT p95 | < 300 ms | "Not good for calls: RTT p95 320 ms, limit 300" |
| PDV | < 50 ms | "Not good for calls: PDV 72 ms, limit 50" |
| Per-direction jitter, each way | < 30 ms | "Not good for calls: Branch-02 → HQ jitter 34 ms, limit 30" |

- Checked in that order; the verdict names the **first** failing metric (all failures are kept for Copy summary).
- Jitter limits are judged on **per-direction** jitter (M-8), never on RTT jitter.
- Pass text: "Good for calls when idle: p95 14.1 ms, 1 of 2,900 lost, no gap over 20 ms" (Quick check / Latency:
  "Good for calls: 4.1 ms median, no loss" when loss is 0).
- A metric with too few samples is "not judged" and named ("PDV not judged: too few samples"); the verdict is
  then amber, never green.
- The set is labelled **provisional**; its `Version` is stored with each run, so a later change never rewrites
  history.

## M-16 Trust badges (MVP)

Computed at test time from both ends' inputs and stored; never recomputed later.

| Badge | Trigger | Level | Text |
| --- | --- | --- | --- |
| CPU-bound | busiest core ≥ 85 % for ≥ 3 s during a measuring phase, on either side (the tool's own pacing thread time subtracted) | amber; red ≥ 95 % | "Sender CPU-bound (one core 98 %)" / "Branch-02 was the limit…" |
| Local NIC limit | goodput ≥ 94 % of egress NIC speed | red | "Limited by local NIC (1 Gbps)" |
| Adapter type | Wi-Fi, TAP, WireGuard, AnyConnect (or other VPN client) adapter in the path | amber | "Wi-Fi in path" / "Client VPN adapter in path" |
| Schedule drift | > 1 % of packets sent later than max(10 % of interval, 1 ms) | amber; red > 10 % | "Schedule drift: 4% sent late" |
| Too few samples | a shown percentile below M-3 | amber | "Too few samples for p99" |
| Responder busy | responder reported `busy` or `cpuShort` | amber | "Responder busy" |
| Host receive drops | system UDP receive drops rose during the run on either side, or responder received > initiator sent | amber | "Host receive drops" |
| Near instrument floor | RTT jitter ≤ 2 × the self-test floor | amber | "Near instrument floor" |
| Above link speed | goodput > link speed | amber; red when > NIC speed | "Above contract: burst allowance or compression" |
| ECMP / LAG | stream ratio > 2 | amber | "Possible ECMP/LAG hashing onto a bad member" |
| Time step | M-19 time step during the run | red | "Clock stepped during the run" |
| Minimised / locked | window minimised or session locked during the run | green (informational) | "Window was minimised / system was locked during the run" |

A red badge marks the result "not a measure of the link".

## M-17 Findings (FEATURES 2.4 table, MVP rows)

`FindingsEngine` uses only tests the profile ran; each finding names the number that triggered it. Levels:
green = check passes; amber = provisional ("so far") or an amber badge; red = a threshold fails or a red badge.

| Code | Trigger | Profiles |
| --- | --- | --- |
| `CallsVerdict` | M-15 | QC, L, CL |
| `LossBurst` | an episode with gap ≥ 1 s (M-5) | QC, L, CL |
| `LossDirection` | all loss on one direction (M-5) | QC, L, CL |
| `DirectionalDelayRise` | M-8 rise finding | QC, L, CL |
| `LevelShift` / `SteadyHour` | M-10 | L, CL (long latency part) |
| `LargePacketsLost` | M-9 MTU hint | QC, L |
| `PathMtu` | M-14 | CL |
| `Bufferbloat` | M-13.1 grade per direction | CL |
| `ThroughputReachedRate` / `WindowLimited` | goodput ≥ 95 % of the chosen rate both ways / M-13 | T, CL |
| `StreamsEven` / `EcmpSuspect` | stream ratio ≤ 2 / > 2 | T, CL |
| `AboveContract` | M-16 Above link speed | T, CL |
| `HostLimit` | both sides' host metrics: "Neither PC was the limit: busiest core under 50 %, network card under 50 %, no drops" / "<device> was the limit: one core at 98 % during <direction>, so this is not a measure of the link" / NIC limit | all |
| `OtherTraffic` | mean other traffic ≥ max(10 % of the test rate, 10 Mbit/s) on either PC during a direction | all |
| `AdapterInPath` | Adapter type badge | all |
| `Unreachable` / `NotRunning` / `StoppedAppClosed` | M-5 no echoes; P-11 refused vs timed out; close notice | all |
| `ConnectFailures` / `SynRetransmitted` | M-12 | QC, L, CL |
| `BadgeEcho` | drift, floor, too few samples badges restated | all |

Live findings update as each phase finishes ("Latency under load is +6 ms so far; final verdict when the load
ends."). The list always ends with the "Not tested" line (M-18).

## M-18 Coverage line and "Not tested"

- Quick check / Latency result line (exact): "Idle link, 72 B and 1,300 B best-effort packets (DSCP 0, UDP
  <data port>), <duration> at <hh:mm>. Not tested: load (run Commission link), QoS classes, other times of day
  (see monitoring)."
- Commission link leaves out "load": "…Not tested: QoS classes, other times of day (see monitoring)."
- Findings end with the "Not tested: …" sentence alone. Throughput and Commission link leave out "load".

## M-19 Clock check (FEATURES 2.3.11)

1. **Windows' view** (`ITimeSyncStatusSource`): source, last successful sync, error estimate. "Local CMOS Clock"
   or no source → OutOfSync. On its own never Green.
2. **Own SNTP** (UDP 123, RFC 4330 client): offset θ = ((T2 − T1) + (T3 − T4)) / 2, bound = ± (round trip / 2).
   Every 15 minutes and before any run that uses one-way delay (none in MVP).
3. **Peer cross-check**: from the 10 % fastest echo probes of a run (by RTT), offset = ((t2 − t1) + (t3 − t4)) / 2
   with wall-clock stamps exchanged in Progress; bound = ± min RTT / 2; linear fit for drift. If the two devices'
   own SNTP offsets disagree with this estimate by more than the combined bounds, at least one clock is wrong.

Status: **Green "Synced ±x ms"** = Windows syncing, last sync ≤ 2 h, own check |offset| ≤ 10 ms, and the peer
cross-check (when available) consistent; x = own bound. **Amber "Unverified"** = Windows says synced but SNTP
unreachable. **Red "Out of sync"** = no source, last sync > 2 h, |offset| > 10 ms, or the cross-check proves a wrong
clock ("Clock at Branch-02 is wrong by about 40 ms").

**Time step:** the wall-clock delta minus the monotonic delta jumps by more than 200 ms within one 60 s interval
→ status Red until the next good check, the badge on any run in progress, and that run's M-8 fit is split.
Slow divergence (crystal drift ~13 s over 72 h at 50 ppm, w32time slewing) is not a step.

## M-20 Host metrics (both devices, every second of every run)

| Row | Definition | Source (Windows, no admin) |
| --- | --- | --- |
| CPU total · busiest core | total %, max over cores % | per-core processor counters |
| Network Tester's own CPU | process CPU % of one machine (all cores = 100 %) | process times |
| Network card · now in / out | name, link speed, duplex; in/out Mbit/s on the interface the route to the peer uses | `GetIfEntry2` counters deltas; duplex from adapter WMI |
| Other traffic on the PC | interface bytes − the test bytes the app counted itself, Mbit/s (≥ 0) | — |
| Card errors · discards | deltas during the run | `GetIfEntry2` |
| UDP receive drops · TCP retransmits | system-wide deltas; retransmits as % of segments sent | `GetUdpStatisticsEx`, `GetTcpStatisticsEx` |
| Connection | Wired / Wi-Fi + signal / VPN client adapter, plus the Clock status text | adapter type, Native Wifi |

The peer's samples arrive in `Progress.host`. Both are stored in the run's raw chunks and exported. A virtual
or teamed card reports a nominal speed: card load is a guide.

## M-21 Self-test and instrument floor

Loopback against this device's own Responder on 127.0.0.1: 10 s UDP echo at 1,000 pps (batched), then 5 s TCP
with 4 streams. Reports: loopback RTT p99, scheduling error p99 (actual − intended send), max loopback TCP
throughput, UDP pps achieved, power plan, auto-tuning level, NIC speeds. **Floor** = max(loopback RTT jitter
mean, scheduling error p99). "This PC measures RTT to ±0.05 ms and can generate 2.3 Gbit/s (upper bound)".
Runs once on first start and again when the app version or OS build changed.

## M-22 Continuous monitoring

- Designated initiator per pair (the side that can dial; both → lower DeviceId) sends echo at **10 pps, 72 B**
  (metered: **1 pps**), small probes only, no large-packet check, fixed schedule with a random phase offset.
- Per-minute rollup (M-11). **Outage** = ≥ 3 s of 100 % loss, recorded with start and end. A gap while either
  app is closed is labelled "app closed at <device>"; own sleep/boot/shutdown/update minutes are "measuring host
  down"; samples during a throughput test on the pair are tagged "under load" and excluded from the baseline.
- Pauses while a Latency run is in progress on the pair ("Latency run in progress").
- Retention: raw 30 days (hourly chunks), minute rollups 30 days then hourly for 2 years.
- At 1 pps a per-minute p95 reads "too few samples".
