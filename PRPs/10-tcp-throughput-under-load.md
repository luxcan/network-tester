---
id: 10-tcp-throughput-under-load
title: TCP throughput and latency under load
status: done
depends_on: [04-domain-verdicts-badges-findings, 09-timing-udp-echo-connect]
milestone: mvp
confidence: 7/10
---

# PRP 10 — TCP throughput and latency under load

## 1. Goal

Add the heavy test. At the end of this PRP the engine has `TcpThroughputRunner` / `TcpThroughputResponder`
registered keyed by `TestKind.TcpThroughput`, running one direction per phase over PRP 09's shared
`TcpDataPort`: every connection opened by the initiator with a 32-byte stream hello, the responder sending
on those same connections in reverse mode, payload never repeated, one shared token bucket per direction on
both ends (the responder enforces the grant at the socket), receiver-side goodput reported every second,
sender-side `SIO_TCP_INFO` statistics, RST on Stop. Latency under load is wired: during each throughput
direction a 20 pps 72 B echo runs concurrently and its samples are tagged with the loading direction through
`ILoadContext`; the Commission link's idle latency, the loaded spans and "Latency after load 5 s" come out as
PRP 03's `LoadedLatencySummary`, and the throughput result as `ThroughputSummary`, with every throughput badge
input PRP 04 needs. The **Throughput** and **Commission link** profiles run end to end (Find MTU is
PRP 11 — Commission link shows "not run"-free only once PRP 11 is done).

**Definition of done**
- [x] `TcpThroughputRunner`, `TcpThroughputResponder`, `PayloadGenerator` exist in
      `NetworkTester.Engine.Runners.TcpThroughput`; `TokenBucket` (PRP 09, `Engine.Timing`) is reused, not copied.
- [x] `ITcpInfoReader` exists in `NetworkTester.Engine.Platform` with a Windows implementation
      (`SIO_TCP_INFO` v1, `SIO_IDEAL_SEND_BACKLOG_QUERY`) in `NetworkTester.Platform.Windows`.
- [x] Both registered keyed by `TestKind.TcpThroughput` inside `AddNetworkTesterEngine`; `tcp-tput-v1`
      advertised; `tcp-info-v1` OS feature only when the reader works.
- [x] Reverse mode needs **no inbound connection on the initiator** (test: initiator has no listening socket).
- [x] The responder never receives or sends above the granted rate (+ 2 ms depth) and refuses streams with an
      index ≥ granted streams.
- [x] Stop or abort ends sending on both ends within 1 s, sockets closed with RST (linger 0).
- [x] No `SO_SNDBUF`/`SO_RCVBUF` set unless `WindowOverrideBytes` is set.
- [x] Commission link run (with PRP 11's phase stubbed or present) stores `Summary.Throughput`,
      `Summary.UnderLoad`, the loaded spans, and badge inputs for ECMP / window-limited / above link speed /
      NIC limit (NIC speed filled once PRP 13 is done).
- [x] `docs/spike-report.md` read; `SIO_TCP_INFO` on the reverse-mode sender either proven or recorded under
      *Deviations* with the "TCP stats unavailable" degradation.
- [x] The three `CLAUDE.md` validation commands pass.

## 2. Why

- Throughput and bufferbloat are the most diagnostic commissioning results (FEATURES 2.3.3, 2.3.4): "the link
  delivers the contracted rate" and "latency rises only 6 ms under load".
- It is the only test that loads a production link, so every safety rule of FEATURES 2.7.2–2.7.4 meets the
  socket here: the responder decides, enforces, and can be stopped within 1 s.
- It unblocks PRP 13 (host metrics need the test-byte counters and the throughput phases; self-test runs 4
  streams on loopback), PRP 18 (throughput chart, per-stream table, loaded span shading in `RunDetail.dc.html`)
  and PRP 14 ("under load" tagging of monitoring samples during throughput on the pair).
- Design references: `RunDetail.dc.html` — "Throughput, per second", "rate 400 Mbit/s", "now: HQ → Branch-02
  399 Mbit/s", "result: 399 / 398 Mbit/s", per-stream table Stream / Mbit/s / Retransmits / TCP RTT, phases
  "HQ → Branch-02 6 of 10 s"; `TestModal.dc.html` — "Throughput HQ → Branch-02 (with latency)",
  "2 s warm-up + 10 s", "Latency after load 5 s".

## 3. Scope

**In scope**
- `TcpThroughputRunner` / `TcpThroughputResponder`, one `TestDirection` per invocation (the planner already
  makes one phase per direction).
- Stream hello writer (`StreamHello.Write`, extending PRP 09's internal type), purposes 2 (forward) and 3
  (reverse) (P-12.4).
- `PayloadGenerator` (fresh PRNG bytes per write, never repeated).
- Pacing with one `TokenBucket` per direction shared by all streams, depth 2 ms at the granted rate, on the
  sender; the responder ALSO enforces on its side (reads paced in forward mode, sends paced in reverse mode).
- Overlapped sends: at least 2 outstanding sends per stream, or the `SIO_IDEAL_SEND_BACKLOG_QUERY` value.
- Receiver goodput per second per stream (`ThroughputInterval`), omit 2 s flagged, sent in
  `Progress.throughput` by the responder for forward, measured by the initiator for reverse.
- `ITcpInfoReader` port + Windows implementation; sender-side `StreamTcpStats` (forward: initiator sockets;
  reverse: responder sockets returned in `Result.tcpStreams`).
- `WindowOverrideBytes` expert override (sets both buffers before connect).
- Stop/abort: RST within 1 s; responder dead-man (PRP 08) closes with RST.
- Latency under load: populate `ILoadContext` (begin load after omit, end at direction end), make PRP 09's echo
  runner tag samples (`EchoSample.LoadDirection`), and in the coordinator assemble `LoadedLatencySummary`
  input from the idle Latency phase, loaded spans and the "Latency after load" phase.
- Governor check: one light echo session + one heavy throughput session of the SAME run admitted together.
- Throughput badge inputs: stream ratio, window-limited evidence (cwnd, RTT per stream, auto-tuning level),
  goodput vs link speed, goodput for NIC-limit comparison.
- Test-byte counters per run (bytes in/out the app itself moved) for PRP 13's "other traffic".

**Explicitly out of scope** (owner in brackets)
- Goodput maths, p10/p90, stream ratio, window-limited rule, increase/grade — **PRP 03** (`ThroughputAnalyzer`,
  `LoadedLatencySummary` computation, `BufferbloatGrade` is PRP 04).
- Badge and finding wording ("Possible ECMP/LAG hashing onto a bad member", "Window-limited", "Above contract:
  burst allowance or compression", "Limited by local NIC (1 Gbps)", "+180 ms while loading HQ → Branch-02
  (Poor)") — **PRP 04**.
- NIC speed and the other host metrics — **PRP 13** (this PRP leaves `BadgeInputs` NIC fields to it).
- Rate/duration validation, load box, confirmation tick, heavy definition — **PRP 02** (`RunTestValidator`,
  `LoadBoxBuilder`, `LimitPolicy`); the modal — **PRP 18**.
- Heavy lease, heavy-per-hour count, `TestReject{busy}` — **PRP 08**.
- Suggested stream count (BDP formula, M-13) — not shown in the MVP mockups; streams default to
  `NetworkTesterDefaults` (4). The formula stays unimplemented until a screen needs it (Phase 2 with the
  Certify link modal).
- UDP fixed-rate throughput — **Phase 2** (FEATURES 2.3.5), not built.
- Impact watchdog — **Phase 2** (FEATURES 2.7.5), not built.
- "Under load" tagging of monitoring samples — **PRP 14** (it reads the same `ILoadContext`/run events).

## 4. Context

### Design references
| What | Where |
| --- | --- |
| Types and owners | `PRPs/ai_docs/contracts.md` § 3.1 (`TcpThroughputSpec`, `TestDirection`, `ThroughputInterval`, `StreamTcpStats`), § 3.2 (`ThroughputAnalyzer`, `ThroughputSummary`, `DirectionThroughput`, `LoadedLatencySummary`), § 3.3 (`BadgeInputs`), § 5.1 (`ITcpInfoReader`), § 5.3 (`ITestSession.Load`) |
| Stream hello, reverse mode, sender-side stats, dead-man | `PRPs/ai_docs/protocol.md` P-4.1 (`Progress.throughput`, `Result.tcpStreams`, `StreamStatsDto`), P-9.2 (heavy lease), P-12.4, P-12.5, P-13 |
| Throughput and under-load maths | `PRPs/ai_docs/measurement.md` M-13, M-13.1, M-16 (NIC limit, Above link speed, ECMP) |
| Feature text | `docs/FEATURES.md` 2.3.3, 2.3.4, 2.4 *Run a test* (Throughput, Commission link phases), 2.7.2, 2.7.3 |
| Screens fed | `design/mockups/RunDetail.dc.html` (throughput section, phases), `design/mockups/TestModal.dc.html` (phase names) |
| Spike | `docs/spike-report.md` — `SIO_TCP_INFO` on the reverse-mode sender, per OS build |

### Existing code to read first
| File | Why |
| --- | --- |
| `src/NetworkTester.Engine/Runners/TcpConnect/TcpDataPort.cs`, `StreamHello.cs`, `ITcpStreamSink.cs` (PRP 09) | The shared listener; register a stream sink per armed session token. |
| `src/NetworkTester.Engine/Timing/TokenBucket.cs`, `Xoshiro256.cs`, `IMonotonicClock.cs`, `MeasurementModeScope.cs` (PRP 09) | Reuse; do not create a byte bucket of your own. |
| `src/NetworkTester.Engine/Runners/UdpEcho/UdpEchoRunner.cs` (PRP 09) | It reads `session.Load.CurrentLoad` per probe; this PRP makes that value real. |
| `src/NetworkTester.Engine/Runs/RunCoordinator.cs`, `ITestSession.cs`, `TestRunnerOutput.cs` (PRP 08) | How a phase with two specs (throughput + echo) runs concurrently, and where summaries are built. |
| `src/NetworkTester.Engine/Sessions/ResponderSessionHost.cs`, `HeavyLease.cs` (PRP 08) | Admission of the concurrent light echo with the heavy lease held by the same run. |
| `src/NetworkTester.Domain/Profiles/ProfilePlanner.cs` (PRP 02) | The ThroughputForward / ThroughputReverse / LatencyAfterLoad phase specs (rate, duration, omit 2 s, streams 4, writes 128 KB, echo 20 pps 72 B `MeasureUnderLoad`). |
| `src/NetworkTester.Domain/Throughput/*`, `Badges/BadgeInputs.cs` (PRPs 03/04) | The raw shapes to produce. |

### Library / API notes
- `Socket.SendAsync(ReadOnlyMemory<byte>, SocketFlags, CancellationToken)` returns a `ValueTask<int>` backed by
  a reusable `SocketAsyncEventArgs` per socket — keep two or more in flight per stream with **separate
  buffers** (G4). `Socket.ReceiveAsync(Memory<byte>, …)` for receivers.
- `SIO_TCP_INFO = 0xD8000027` (`_WSAIORW(IOC_VENDOR, 39)`); input: `DWORD` version (1); output:
  `TCP_INFO_v1` (Windows 10 1703+ for v0, 1709+ for v1 — verify in Spike). Fields used: `RttUs`, `MinRttUs`,
  `Cwnd`, `BytesOut`, `BytesRetrans`, `SndWnd`, `SndLimTimeRwin/Cwnd/Snd` (v1, for window-limited evidence).
  `Socket.IOControl(int, byte[], byte[])` works (allocates two small arrays — once per second per stream is
  fine) or P/Invoke `WSAIoctl` with stack buffers.
- `SIO_IDEAL_SEND_BACKLOG_QUERY = 0x4004747B` → `ULONG` bytes. Re-query once per second (the value follows the
  BDP); `SIO_IDEAL_SEND_BACKLOG_CHANGE` notification is not needed.
- Congestion control name is not in `TCP_INFO`; read `MSFT_NetTCPSetting.CongestionProvider` once (same WMI
  class as `ITcpSettingsInfo`, PRP 09) — add a `CongestionProvider` member to `ITcpSettingsInfo` (gap C-G7) or
  report "CUBIC" only when that read succeeds; otherwise empty.
- `LingerState = new LingerOption(true, 0)` + `Dispose()` → RST.

### Known gotchas
| # | What bites | Fix |
| --- | --- | --- |
| G1 | Setting `SO_SNDBUF`/`SO_RCVBUF` on Windows disables receive-window auto-tuning and caps throughput at buffer/RTT (FEATURES 2.3.3 conflict resolved). | Never touch them unless `WindowOverrideBytes` is set; then set **both, before `Connect`/before the responder writes** (the window scale is negotiated in the SYN). |
| G2 | A 2 ms bucket depth at 400 Mbit/s is 100,000 B — smaller than a 128 KB write; a write larger than the depth can never get its tokens. | Write size = `min(spec.WriteBytes, depthBytes)`, at least 1,460 B; at 10 Mbit/s depth is 2,500 B → 4,000 writes/s, fine. |
| G3 | One outstanding send per stream under-fills a high-BDP link on Windows (FEATURES 2.3.3). | Keep `max(2, ceil(idealBacklog / writeSize))` sends in flight per stream, capped at 8. |
| G4 | Refilling a buffer whose `SendAsync` has not completed corrupts in-flight data and can repeat bytes. | One buffer per outstanding send slot; fill only after its `ValueTask` completed. |
| G5 | Pacing many async sends from the thread pool jitters badly. | One dedicated pacing thread per direction ("nt-tput-send", Highest): wait tokens with `IPreciseWaiter` until `NanosUntilAvailable(write)` → 0, pick a stream with a free slot (round-robin), fill, issue `SendAsync` (completion runs on the pool; it only frees the slot). |
| G6 | Responder forward-mode enforcement: the responder cannot stop the initiator *sending*, but if it reads only what its bucket allows, TCP flow control closes the window and the sender stalls. | Responder reads paced by its own bucket (granted rate, 2 ms depth); bytes above the grant never get read, so they never cross the link beyond the receive window. |
| G7 | Graceful `Shutdown`/`Close` drains megabytes of socket buffer after Stop at high BDP — the link stays loaded. | Linger 0 + `Dispose` on Stop, abort and dead-man; never `Shutdown(Send)` first (FEATURES 2.3.3 Stop). |
| G8 | Reverse mode: if the responder dials the initiator, the initiator needs an inbound firewall rule (FEATURES 2.7.7). | All connections are initiator → responder; purpose 3 in the hello tells the responder to send on that connection. Test asserts the initiator has no listener. |
| G9 | Goodput measured at the sender counts bytes still in buffers. | Receiver goodput only (M-13): forward = responder's receive counts via `Progress.throughput`; reverse = initiator's receive counts. |
| G10 | `SIO_TCP_INFO` returns `WSAEOPNOTSUPP`/`WSAEINVAL` on older builds and on loopback fast-path sockets on some builds. | `ITcpInfoReader.TryRead` returns `false`; the stream stats are omitted and PRP 04's "TCP stats unavailable" badge input is set. Never fail the test. |
| G11 | `PayloadGenerator` at 1 Gbit/s fills 125 MB/s; a per-byte `Random.NextBytes` is too slow and `Random.Shared` is not deterministic for tests. | `Xoshiro256` filling `Span<ulong>` via `MemoryMarshal.Cast`; ~1 GB/s per core. Seed per stream from `RandomNumberGenerator`; tests may pass a fixed seed. |
| G12 | Omit seconds must be excluded from goodput AND from the loaded latency span, but the receiver's second boundaries and the echo runner's clock are different clocks on two machines. | Loaded spans are on the **initiator's** monotonic clock: `MarkLoaded` at direction start + omit, `MarkIdle` at direction end. Goodput omit is on the receiver's clock (M-13). |
| G13 | Commission link's concurrent echo + throughput are one run; PRP 08's lease logic could refuse the light echo because the heavy lease is held. | Admission rule: a light session whose `RunId` equals the heavy lease holder's run is admitted (FEATURES 2.3.4 "exactly one latency session plus one heavy session inside the same Run"). Add it in `ResponderSessionHost` if PRP 08 did not, with a test. |
| G14 | A stream that connects after the direction started (slow handshake) would skew per-stream ratio. | The direction's clock starts when all granted streams sent their hello and the responder acknowledged readiness (first `Progress` or a short wait ≤ 2 s); streams not connected by then are reported as failed streams, not silently ignored. |
| G15 | Reading `SIO_TCP_INFO` from another thread while `SendAsync` is outstanding is allowed (it is an ioctl on the socket), but `Socket.IOControl` is not thread-safe against `Dispose`. | Read stats on the pacing thread between batches, once per second, and once just before RST. |

## 5. Implementation blueprint

### Data model / contracts

```csharp
namespace NetworkTester.Engine.Platform;
public interface ITcpInfoReader
{
    bool TryRead(Socket socket, out StreamTcpStats stats);   // SIO_TCP_INFO v1; stats.Stream filled by caller
    int? IdealSendBacklog(Socket socket);                    // SIO_IDEAL_SEND_BACKLOG_QUERY
}

namespace NetworkTester.Engine.Runners.TcpThroughput;

public sealed class PayloadGenerator
{
    public PayloadGenerator(ulong seed);
    public void Fill(Span<byte> destination);               // never repeats within 2^128 outputs
}

public sealed class TcpThroughputRunner : ITestRunner        // keyed TestKind.TcpThroughput
{
    public TcpThroughputRunner(ITcpInfoReader tcpInfo, ITcpSettingsInfo tcpSettings,
        IPreciseWaiterFactory waiters, MeasurementModeScope.Factory measurementMode,
        TestTrafficMeter traffic, ILogger<TcpThroughputRunner> logger);
    public TestKind Kind => TestKind.TcpThroughput;
    public Task<TestRunnerOutput> RunAsync(TestSpec granted, ITestSession session,
        IProgress<RunSample> progress, CancellationToken ct);
}

public sealed class TcpThroughputResponder : ITestResponder  // keyed TestKind.TcpThroughput
{
    public TcpThroughputResponder(TcpDataPort dataPort, ITcpInfoReader tcpInfo, IPreciseWaiterFactory waiters,
        TestTrafficMeter traffic, ILogger<TcpThroughputResponder> logger);
    public TestKind Kind => TestKind.TcpThroughput;
    public Task<ResponderReport> ServeAsync(TestSpec granted, IResponderSession session, CancellationToken ct);
}
```

`ILoadContext` and `LoadedSpan` are created in full by PRP 08 (`Engine/Runs/ILoadContext.cs`, `LoadedSpan.cs`;
contracts.md § 5.3). This PRP **uses** them and implements the internal `LoadContext` behind them. The shape, for
reference:
```csharp
namespace NetworkTester.Engine.Runs;
public interface ILoadContext
{
    TestDirection? CurrentLoad { get; }                      // volatile read per probe by UdpEchoRunner
    void MarkLoaded(TestDirection direction, long fromNs);   // initiator monotonic ns, after omit
    void MarkIdle(long atNs);
    IReadOnlyList<LoadedSpan> Spans { get; }                 // for RunSnapshot.LoadedSpans and LatencyRaw
}
public readonly record struct LoadedSpan(long FromNs, long ToNs, TestDirection Direction);
```
`TestTrafficMeter` (gap C-G8; owner proposed: this PRP, `Engine/HostMetrics/TestTrafficMeter.cs`, PRP 13
reads it) — per run, `Interlocked` byte counters the runners/responders add to: `AddIn(long)`, `AddOut(long)`,
`Snapshot()`. PRP 09's echo runner/responder are modified to add their datagram sizes too.

Internal helpers (one per file, `Runners/TcpThroughput/`): `ThroughputStream` (socket, index, send slots,
per-second byte counter, `StreamTcpStats` last read), `ThroughputSender` (pacing thread over N streams + one
bucket), `ThroughputReceiver` (receive loops + per-second interval builder, optional pacing for the responder),
`StreamHelloWriter` usage (via PRP 09's `StreamHello.Write`, added here).

### Task list — in order

1. **READ** `docs/spike-report.md` for `SIO_TCP_INFO` (reverse-mode sender) and record unproven items under
   *Deviations*.
2. **CREATE** `src/NetworkTester.Engine/Platform/ITcpInfoReader.cs`.
3. **CREATE** `src/NetworkTester.Platform.Windows/Network/WindowsTcpInfoReader.cs` and its struct
   `Interop/TcpInfoV1.cs` (internal, `[StructLayout(Sequential)]`, exact `TCP_INFO_v1` layout); register it
   in the Windows platform registration.
4. **MODIFY** `src/NetworkTester.Engine/Platform/ITcpSettingsInfo.cs` + `WindowsTcpSettingsInfo.cs` — add
   `string? CongestionProvider { get; }` (gap C-G7; skip if the contract is not updated and leave
   `StreamTcpStats.CongestionControl` empty).
5. **MODIFY** `src/NetworkTester.Engine/Runners/TcpConnect/StreamHello.cs` — add
   `static void Write(Span<byte> destination, SessionToken token, uint streamIndex, StreamPurpose purpose, ProbeMac mac)`
   (layout P-12.4; HMAC-SHA256 over the first 24 bytes truncated to 8 — reuse `ProbeMac`'s HMAC instance
   if it exposes a span API, else `HMACSHA256.HashData(key, data, dest)` into a stack buffer).
6. **CREATE** `src/NetworkTester.Engine/Runners/TcpThroughput/PayloadGenerator.cs` (wraps PRP 09's
   `Xoshiro256`).
7. **CREATE** `src/NetworkTester.Engine/HostMetrics/TestTrafficMeter.cs`; **MODIFY** PRP 09's
   `UdpEchoRunner`/`UdpEchoResponder`/`TcpConnectRunner` to add their bytes (per second, from counters they
   already keep — not per packet `Interlocked` on the hot path if avoidable: add the second's totals).
8. **CREATE** `ThroughputStream.cs`, `ThroughputSender.cs`, `ThroughputReceiver.cs` (internal).
9. **CREATE** `TcpThroughputResponder.cs`: registers a stream sink with `TcpDataPort` for the armed token;
   accepts streams with index < granted streams (others: linger 0 close, counted); purpose 2 → paced receive,
   per-second `Progress{second, throughput:{direction, receivedBytes, streamBytes[]}}`; purpose 3 → paced send
   with its own bucket at the granted rate, plus `ITcpInfoReader` stats per stream; ends at `Start` +
   omit + granted duration, Stop, or dead-man; RST all; returns `ResponderReport` with `tcpStreams`
   (reverse) or receive totals (forward).
10. **CREATE** `TcpThroughputRunner.cs`: opens `spec.Streams` connections to `session.PeerAddress:PeerDataPort`
    (window override per G1), writes the hello on each, then:
    - forward: `ThroughputSender` paces at the granted rate for omit + duration; reads `ITcpInfoReader` per
      stream per second; goodput intervals come from the responder's `Progress` (`session.NextPeerProgressAsync`)
      mapped to `ThroughputInterval` and reported as `RunSample.ThroughputSecond`;
    - reverse: `ThroughputReceiver` measures per-second receive bytes per stream → `ThroughputSecond`; sender
      stats come from the responder's `Result.tcpStreams`.
    In both: `session.Load.MarkLoaded(direction, startNs + omitNs)` at the omit boundary and
    `session.Load.MarkIdle(endNs)` at the end (G12). Returns raw intervals + stream stats in
    `TestRunnerOutput` (the coordinator runs `ThroughputAnalyzer`).
11. **MODIFY** `src/NetworkTester.Engine/Hosting/EngineServiceCollectionExtensions.cs`:
    `AddKeyedSingleton<ITestRunner, TcpThroughputRunner>(TestKind.TcpThroughput)`,
    `AddKeyedSingleton<ITestResponder, TcpThroughputResponder>(TestKind.TcpThroughput)`,
    `AddSingleton<PayloadGenerator>` is NOT registered (it is per stream). Capability `tcp-tput-v1`;
    OS feature `tcp-info-v1` when a probe read on a loopback socket at start succeeds.
12. **MODIFY** `src/NetworkTester.Engine/Runs/RunCoordinator.cs` (PRP 08) — latency under load:
    - a phase with `[TcpThroughputSpec, UdpEchoSpec{MeasureUnderLoad}]` runs both runners concurrently with
      the SAME `ILoadContext`; the echo starts first and stops after the throughput ends;
    - after the last phase of a Commission link run, build the `LoadedLatencySummary` input from: idle samples
      = Latency phase + Latency after load phase small probes; loaded samples per direction = echo samples with
      `LoadDirection == d` (omit excluded by construction); loss under load per direction; and call PRP 03's
      computation; store in `Run.Summary.UnderLoad`;
    - add the loaded spans to `RunSnapshot.LoadedSpans` (live and stored) and to the stored run's chunks
      (`SampleChunkKind.Intervals1s` or the run JSON — whatever PRP 08's `RunQueries` reads back).
13. **MODIFY** `src/NetworkTester.Engine/Sessions/ResponderSessionHost.cs` (PRP 08) only if needed for G13:
    admit one light echo session with the same `RunId` as the heavy lease holder.
14. **MODIFY** the coordinator's `BadgeInputs`/`FindingsInput` construction (PRP 04 records, PRP 08 code) to
    pass: per-stream bytes after omit (stream ratio is computed by PRP 03 — pass the summary), per-stream cwnd
    + RTT + auto-tuning level (window-limited evidence), goodput per direction, `LinkSettings.LinkSpeedMbps`,
    chosen rate, "TCP stats unavailable" flag. NIC speed: leave for PRP 13 (it fills `NicSpeedBps` both ends).
15. **CREATE** tests (§6); extend PRP 22's harness only if it lacks a TCP pass-through with a byte-rate cap
    (add `TcpRateLimitedRelay` to `tests/NetworkTester.Engine.Tests/Support/` — one class, reused by PRP 13).
16. Run §6 until green; fill *Deviations*.

### Pseudocode for the non-obvious parts

**Sender pacing (one thread per direction).**
```csharp
long rateBps = granted.RateMbps * 1_000_000L / 8;                    // bytes per second
long depth = Math.Max(rateBps * 2 / 1000, 1_460);                     // 2 ms at the cap (FEATURES 2.3.3)
int write = (int)Math.Min(granted.WriteBytes, depth);                 // G2
var bucket = new TokenBucket(clock, rateBps, depth);
long endNs = startNs + omitNs + durationNs;
while (!ct.IsCancellationRequested && clock.NowNs() < endNs)
{
    long wait = bucket.NanosUntilAvailable(write);
    if (wait > 0) { waiter.WaitUntil(clock.NowNs() + wait, ct); continue; }
    var slot = streams.NextFreeSlotRoundRobin();                      // null when every slot is in flight
    if (slot is null) { waiter.WaitUntil(clock.NowNs() + 100_000, ct); continue; }   // 0.1 ms, no Sleep
    bucket.TryTake(write);
    payload.Fill(slot.Buffer.Span[..write]);                          // fresh bytes every write
    slot.Start(slot.Stream.Socket.SendAsync(slot.Buffer[..write], SocketFlags.None, ct));
    EverySecond(() => { ReadTcpInfo(streams); RefreshIdealBacklog(streams); });
}
AbortAll(streams);                                                    // linger 0 + Dispose → RST (G7)
```

**Responder forward receive (paced, G6).**
```csharp
while (!end)
{
    long allowed = Math.Min(rx.Length, bucket.Available());           // tokens = bytes
    if (allowed == 0) { waiter.WaitUntil(clock.NowNs() + bucket.NanosUntilAvailable(1_460), ct); continue; }
    int n = await stream.Socket.ReceiveAsync(rx[..(int)allowed], SocketFlags.None, ct);  // per stream task
    bucket.TryTake(n); second.Add(stream.Index, n);
}
```
(Each stream has its own receive task sharing the one bucket; the bucket is thread-safe via `Interlocked` or a
lock — measure; a lock taken ≤ 10,000 times/s is fine.)

**Stream acceptance on the responder.**
```csharp
void OnStream(Socket s, StreamHello h)                                // called by TcpDataPort after hello verified
{
    if (h.StreamIndex >= granted.Streams || h.Purpose != expectedPurpose || accepted.Contains(h.StreamIndex))
    { AbortWithReset(s); counters.RefusedStreams++; return; }
    accepted.Add(h.StreamIndex, s);
}
```

### Integration points
| Concern | Change |
| --- | --- |
| DI | `AddNetworkTesterEngine` — step 11; Windows `ITcpInfoReader` in the platform registration — step 3 |
| Coordinator | concurrent throughput + echo, `LoadedLatencySummary`, loaded spans, badge inputs — steps 12, 14 |
| Admission | same-run light echo beside the heavy lease — step 13 |
| Capabilities / OS features | `tcp-tput-v1`, `tcp-info-v1` |
| Storage | `SampleChunkKind.ThroughputIntervals`, `.ThroughputStreams` via PRP 08's codec — extend `SampleChunkCodec` for these kinds if PRP 08 left them unimplemented (owner extends) |
| Migrations | none |

## 6. Validation loop

### Level 1 — build & style
```bash
dotnet build NetworkTester.sln -warnaserror
dotnet format NetworkTester.sln --verify-no-changes
```

### Level 2 — unit and loopback tests
`tests/NetworkTester.Engine.Tests/Runners/TcpThroughput/` unless noted. Rates in loopback tests are low
(1–50 Mbit/s) so a loaded CI box cannot fail them; timing-sensitive ones carry `[Trait("Category","Timing")]`.

| Test | Asserts |
| --- | --- |
| `PayloadGeneratorTests.Fill_TwoConsecutiveWrites_NeverEqual` | 1,000 × 128 KB writes, no two equal, no all-zero block. |
| `PayloadGeneratorTests.Fill_SameSeed_Deterministic` | Fixed seed → same bytes (test support). |
| `TokenBucketTests.TakeLoop_At40Mbps_DeliversRateWithinTwoPercentOverTenSeconds` | Fake clock; bytes per simulated second within ±2 %; never more than depth above the line. |
| `TokenBucketTests.Depth_TwoMillisecondsAtRate_CapsBurstAfterIdle` | After 1 s idle, at most depth bytes available. |
| `StreamHelloTests.Write_ThenTryParse_RoundTrips` | Layout and MAC (P-12.4). |
| `TcpThroughputLoopbackTests.Forward_10Mbps5s_GoodputWithinFivePercentOfRate` | `[Timing]`: receiver goodput after omit within ±5 % of 10 Mbit/s. |
| `TcpThroughputLoopbackTests.Reverse_10Mbps5s_GoodputWithinFivePercentOfRate` | `[Timing]`: reverse direction measured at the initiator. |
| `TcpThroughputLoopbackTests.Reverse_InitiatorOpensNoListener` | Snapshot of the initiator's listening sockets (`IPGlobalProperties.GetActiveTcpListeners()` filtered by the test's ports) unchanged; every connection's local endpoint is the initiator's ephemeral port to the responder data port. |
| `TcpThroughputLoopbackTests.Forward_OmitTwoSeconds_FirstTwoIntervalsFlaggedOmit` | `IsOmit` on seconds 0–1; excluded from the summary. |
| `TcpThroughputLoopbackTests.Forward_FourStreams_PerStreamBytesReported` | `StreamBytes.Length == 4` each second. |
| `TcpThroughputResponderTests.Streams_IndexAboveGrant_ClosedWithReset` | Granted 2, client opens 3 → third gets RST, counted; test continues on 2. |
| `TcpThroughputResponderTests.ForwardInitiatorSendsUnpaced_ResponderReadsAtGrantOnly` | A raw client writing as fast as it can: responder-counted goodput ≤ grant + 2 %. |
| `TcpThroughputResponderTests.Reverse_SendRateNeverAboveGrant` | Responder's own bucket: received at initiator ≤ grant + 2 %. |
| `TcpThroughputResponderTests.Hello_WrongPurpose_Closed` | Purpose 2 on a reverse grant → RST. |
| `TcpThroughputLoopbackTests.Stop_DuringForward_BothEndsStopSendingWithinOneSecond` | `[Timing]`: after cancel, no bytes received after +1 s; client sockets observed `ConnectionReset`. |
| `TcpThroughputLoopbackTests.InitiatorFallsSilent_ResponderDeadManResetsAtGrantPlusFive` | `[Timing]`: granted 3 s; kill the initiator's control session; sockets RST at ≈ 8 s. |
| `TcpThroughputRunnerTests.WindowOverrideUnset_NoBufferOptionsTouched` | Spy socket factory: `SendBufferSize`/`ReceiveBufferSize` never set. |
| `TcpThroughputRunnerTests.WindowOverrideSet_BothBuffersSetBeforeConnect` | Ordering asserted via spy. |
| `TcpThroughputRunnerTests.TcpInfoUnavailable_StatsOmittedFlagSet` | Fake `ITcpInfoReader.TryRead → false`; output carries the "TCP stats unavailable" flag. |
| `WindowsTcpInfoReaderTests.TryRead_ConnectedLoopbackSocket_ReturnsPositiveBytesOut` | Real reader on a loopback pair after writing 1 MB (skip with reason if the Spike marks it unproven). |
| `LoadContextTests.MarkLoadedThenIdle_SpanRecordedWithDirection` | `Spans` holds one span with the direction and ns bounds. |
| `UnderLoadLoopbackTests.CommissionPhase_EchoSamplesDuringLoadTaggedWithDirection` | Concurrent echo 20 pps + 10 Mbit/s forward: samples inside the span carry `LoadDirection.InitiatorToResponder`, omit seconds untagged. |
| `UnderLoadLoopbackTests.ImpairmentDelayDuringLoad_IncreaseReflectedInLoadedLatencySummary` | Proxy adds 50 ms only while a flag is on (set by the test when the span starts): `UnderLoad` increase ≈ +50 ms for that direction, other direction ≈ 0. |
| `ResponderSessionHostTests.SameRunLightEchoBesideHeavyLease_Admitted` | G13. |
| `ResponderSessionHostTests.OtherRunLightEchoBesideHeavyLease_StillAdmittedAsLight_OtherHeavyRefusedBusy` | Light from another run still allowed (P-9.4); heavy from another run → `busy`. |
| `ThroughputEndToEndTests.ThroughputProfile_TwoLoopbackEngines_StoresBothDirectionsAndBadgeInputs` | `[Timing]`: 5 s per direction at 5 Mbit/s; `Summary.Throughput.Forward/Reverse` non-null, directions labelled with device names, stream ratio present. |
| `CommissionEndToEndTests.CommissionLink_TwoLoopbackEngines_StoresUnderLoadSummary` | `[Timing]`: shortest legal values (1 min latency part is the validator minimum — use the coordinator test hook PRP 08/22 provide to shorten phases in tests, never a production shortcut); `Summary.UnderLoad` non-null, loaded spans stored and returned by `IRunQueries`. |
| PRP 22 scan tests | Still green (no timers in `Runners.TcpThroughput`). |

```bash
dotnet test tests/NetworkTester.Engine.Tests/NetworkTester.Engine.Tests.csproj -c Release
dotnet test NetworkTester.sln -c Release
```

### Level 3 — run it
Two PCs on a LAN (1 Gbit/s), each with its own folder copy, paired:
- [ ] Throughput 400 Mbit/s, 10 s each way: both directions ≈ 400 Mbit/s receiver goodput; Task Manager on
      both PCs shows ≈ 400 Mbit/s, never above; the run stops within 1 s of Stop (Task Manager drops at once).
- [ ] Reverse direction works with the initiator's Windows Firewall blocking all inbound for the app.
- [ ] With a real bottleneck in the path (e.g. a 100 Mbit/s switch port or a shaped router queue) and a rate at
      the bottleneck speed, Commission link reports a loaded increase on the bottlenecked direction only, and
      "Latency after load" returns to the idle value.
- [ ] On a link speed set to 100 Mbit/s with 200 Mbit/s typed: the modal refuses (PRP 02/18) — the engine is
      never asked; with a hand-crafted request above the responder's limit the grant clamps it (PRP 08 test).

## 7. Anti-patterns

- ❌ Don't let the responder dial the initiator — ever (G8).
- ❌ Don't send zeros or a repeated buffer (VPN compression / dedup inflate results).
- ❌ Don't measure goodput at the sender, and don't average per-second Mbit/s into the headline (M-13).
- ❌ Don't set socket buffer sizes by default (G1).
- ❌ Don't close gracefully on Stop (G7).
- ❌ Don't label anything "upload"/"download" — `TestDirection` + device names only.
- ❌ Don't create a second token bucket or PRNG type; PRP 09 owns them.
- ❌ Don't pace with `Task.Delay`, `Thread.Sleep` or timers in `Runners.*`.
- ❌ Don't trust the initiator's requested rate on the responder — enforce the **granted** spec it armed.

## 8. Open questions

| # | Question | Blocking? | Default if unanswered |
| --- | --- | --- | --- |
| 1 | `ILoadContext` members are not in `contracts.md`. | no | Closed: PRP 08 declares the full interface and `LoadedSpan` (contracts.md § 5.3); this PRP uses them. |
| 2 | Where do "test bytes" for PRP 13's other-traffic figure come from? | no | `TestTrafficMeter` per run (gap C-G8), created here because throughput moves almost all of them. |
| 3 | How long may the direction wait for all streams to connect? | no | 2 s after the first hello; a missing stream is reported ("3 of 4 streams connected") through the output, and the direction runs on the streams that came. |
| 4 | Congestion control name source. | no | `MSFT_NetTCPSetting.CongestionProvider` via `ITcpSettingsInfo` (gap C-G7); empty when unreadable. |
| 5 | Commission link E2E tests need shorter phases than the validator allows. | no | A test-only `RunPlan` passed to the coordinator by PRP 22's harness (`RunCoordinator.StartPlannedAsync` internal + `InternalsVisibleTo`); never a production flag. |

## Deviations

Built 29 Nov 2026 in one pass on DevPC (Windows 11 26300, Release). Loopback measurements are in the tests' output
(`ITestOutputHelper`) and the trx files of the validation runs.

1. **Spike (task 1).** `docs/spike-report.md` § 5 / § 8: `SIO_TCP_INFO` v0 and v1 and `SIO_IDEAL_SEND_BACKLOG_QUERY` are
   **proven on loopback** on the accepted (reverse-mode) sending socket, without admin. Cross-machine is **Not run** (one
   PC): it stays a Level 3 item. The "TCP stats unavailable" degradation is built anyway (G10): `TryRead` returns false,
   the stats are omitted, `BadgeInputs.SenderStatsMissing` is set (test `TcpInfoUnavailable_StatsOmittedFlagSet`), and
   `tcp-info-v1` is advertised only when a probe read on a loopback pair works at engine start (`TcpInfoProbe`).
2. **Sends are non-blocking `Socket.Send` on the one pacing thread, not `SendAsync` with 2–8 outstanding slots (G3, G5).**
   One buffer per stream, refilled only once the socket took its last byte (G4); a partial send is finished on the next
   pass before new tokens are spent. No thread-pool completions and no allocation per write. The kernel's dynamic send
   buffering (no `SO_SNDBUF` is ever set, G1) is what keeps the ideal send backlog queued; `IdealSendBacklog` is read once
   a second on the pacing thread and logged. Whether this fills a high-BDP link is a Level 3 (two-PC) check.
3. **Pacer write sizes (G2).** Each write is min(write size, depth, tokens there), and the pacer waits for
   min(1,460 B, depth / 2), not for a full write: waiting for a full depth-sized write loses the timer's lateness at low
   rates (at 5 Mbit/s the 2 ms depth is one segment). Spin window 0.2 ms. `TokenBucket` is reused unchanged (one owner
   thread per bucket), so contracts.md's "extended by 10" became "used unchanged".
4. **One receive thread per direction** ("nt-tput-recv", non-blocking reads round-robin over the streams into one 64 KiB
   scratch buffer), not a receive task per stream: the responder's forward bucket (G6) then stays single-threaded.
5. **Forward span after omit.** The responder's exact receiver span is not on the wire (`Progress.throughput` carries
   bytes per second only), so for forward the initiator uses min(non-omit seconds received, granted duration); reverse
   uses M-13 exactly (omit boundary to the last byte or the granted end). Forward `AutoTuningLevel` is "unknown" (the
   receiver is the responder and its level is not on the wire); reverse uses this side's `ITcpSettingsInfo`.
6. **Stream timing (G14, §8 Q3).** The initiator connects every stream in parallel (3 s each) and starts the direction
   once all have connected or failed; the responder waits 4 s for the first stream and 2 s more for the rest, then resets
   any later one (counted). Because the initiator connects as soon as it has sent `Start`, a valid throughput hello can
   beat the responder's `ServeAsync`: `TcpDataPort` now lets such a hello wait up to 2 s more for its sink (throughput
   sessions only). The responder ends at warm-up + duration + 1 s after its streams came (grace for the initiator's
   later start), when the initiator's resets reach it, on Stop or at the dead-man, whichever is first.
7. **`LoadedLatencySummary.Compute` changed (PRP 03 code, contracts.md updated).** It dropped the first 2 s of the tagged
   probes again, assuming tags from the direction start; G12 and the §6 test tag only from the omit boundary on, so the
   warm-up would have been excluded twice. `Compute` now analyses every tagged probe; its domain test was renamed
   `Compute_IncreasePerDirection_OnlyTaggedProbes` and tags from index 40 / 50 (same expected values).
8. **Under-load inputs.** Idle = the Latency phase's `LatencySummary` (Compute takes one summary; the Latency-after-load
   phase is reported as `AfterLoadP50Ms`, not merged into idle). `RunSession` keeps every echo raw and recomputes
   `Summary.UnderLoad` whenever an echo test ends (so live findings can say "so far"). Loaded spans were already stored
   in the `Intervals1s` chunk by PRP 08 and read back by `RunQueries` (the Commission link E2E test checks both spans).
9. **Concurrent echo vs throughput timing.** Both start on the phase's one `Start`; the echo lasts warm-up + duration
   (planner) and so ends a few ms before the throughput (which starts after its connects), not "after" it as step 12
   says. The loaded span ends with the direction, so no tagged probe is missing; not worth a planner change.
10. **`TestTrafficMeter` (gap C-G8) is one cumulative meter per engine** (`Snapshot()` + `TestTrafficSnapshot.Since`),
    not one per run: PRP 13 diffs snapshots over a run's seconds. Throughput adds per second (sender out, receiver in);
    the echo runner adds each `EchoBatch` (at most one a second) through the internal `TrafficCountingProgress`. Not
    metered: the echo responder (its per-second counts carry no sizes; at most about 0.5 Mbit/s) and connect-time
    handshakes (no payload); PRP 13 may add them.
11. **Contract signatures (contracts.md updated).** `TcpThroughputRunner` also takes `TimeProvider` (chunk wall-clock
    labels); `TcpThroughputResponder` also takes `ITcpSettingsInfo` (the reverse sender's congestion control);
    `UdpEchoRunner` takes `TestTrafficMeter`; `ITcpSettingsInfo.CongestionProvider` added (gap C-G7; CIM value 5 = CUBIC
    on this PC); `StreamHello.Write` takes the purpose as `uint` (there is no `StreamPurpose` type); the
    `ThroughputStreams` chunk is index 0 forward, 1 reverse (the chunk key is run, kind, index).
12. **Test seams.** "Spy socket factory" = the internal `IStreamSocketSetup` (window override, then connect).
    `TcpRateLimitedRelay` was NOT added: no §6 test needed a TCP byte-rate cap (the responder tests use raw clients, the
    under-load delay uses PRP 22's UDP impairment proxy, toggled by a load context in the test). The Commission link E2E
    uses the internal `RunCoordinator.StartPlannedAsync(request, adjustPlan, ct)` (§8 Q5) to shorten the latency phase
    (5 s), the connect attempts (3) and the late thresholds (0.5 s); Find MTU runs on PRP 08's instant fakes until PRP 11.
13. **Dead-man test.** `InitiatorFallsSilent_ResponderDeadManResetsAtGrantPlusFive` is a responder-level test: a client
    that says hello and then nothing is reset by the responder's own no-data end (about 3 s, granted 3 s) and in any case
    no later than granted + 5 s (asserted at most 8.5 s); the host's dead-man itself stays covered by PRP 08's
    `ResponderSessionHost_InitiatorFallsSilent_DeadManEndsSessionAtGrantedPlusFive`.
14. **A pre-existing test race was found and fixed** (recorded in PRP 07 Deviation 33): that PRP 08 dead-man test failed
    once in a filtered run ("Expected pair.Responder.Sessions.TryGetArmed(token, out _) to be False, but found True.")
    because it waited for the fake responder's own `Ended`, which fires before the host disarms the session; it now waits
    for the host's `SessionEnded`.
15. **Badge inputs.** ECMP (stream ratio), window-limited (per-stream cwnd + RTT, auto-tuning level), above link speed
    and goodput for the NIC limit reach PRP 04 through `Summary.Throughput` (bound to `LinkSettings.LinkSpeedMbps`);
    "TCP stats unavailable" through `SenderStatsMissing`. NIC speeds are PRP 13's. The `SndLim*` times of `TCP_INFO_v1`
    are read but not surfaced (`StreamTcpStats` has no field for them).
16. **Measurement mode.** The runner enters it; the throughput responder does not (its contract constructor has no
    `MeasurementModeScope.Factory`). In Commission link the concurrent echo responder holds it; a Throughput-only run on
    the responder side has no keep-awake for its 2 × (2 s + duration).
17. **Level 3 not run: it needs two PCs on a LAN and a person** (Task Manager on both, a firewall blocking inbound, a real
    bottleneck). Done on this PC instead: every loopback equivalent in §6 (rate within ±5 %, reverse with no initiator
    listener, Stop within 1 s on both ends, the responder never above its grant, the under-load increase from a delay
    applied only while loaded). The modal's refusal is PRP 18's (not built); the grant clamp is PRP 08's
    `ResponderSessionHost_RateAboveLimit_GrantsClampedWithReason`.
18. **Review fixes (29 Nov 2026).** (a) G2's floor is enforced: a write is `ThroughputSender.ChunkBytes` = max(min(write
    size, depth), one segment), so a granted write below 1,460 B can no longer turn the responder's reverse sender into one
    syscall per byte. (b) Sender statistics are "unavailable" only when no read on any stream ever worked; a later failed
    read (a socket the peer just reset) keeps each stream's last good read, and the streams that have one are reported.
    (c) Omit must be whole seconds: `LimitPolicy` refuses any other value (contracts.md admission list updated) and the
    runner and responder reject it, because goodput counts whole receiver seconds while the span and the loaded span start
    at the exact omit. (d) Stop while the streams are still connecting resets the streams that did connect; a pacing-thread
    failure now cancels and awaits the forward peer-progress collector instead of leaving it on a disposed token source.
    (e) With the window override, the responder sets both buffers before it keeps a stream; a socket already reset is
    refused and counted, never kept and then disposed by the data port. (f) §8 Q3's "3 of 4 streams connected" is the
    warning log line (initiator 9161, responder 9152) plus a 0 column in every interval's per-stream bytes (both ends
    always list the granted count); the unread `StreamsConnected` output field and `ThroughputStream.TotalBytes` were
    removed.
19. **Test changes and names.** RST is now asserted, not just a close: `TcpLoopback.ObservedReset` is true only for
    `ConnectionReset`/`ConnectionAborted` (a FIN fails it) and is used by `Streams_IndexAboveGrant_ClosedWithReset`,
    `Hello_WrongPurpose_Closed` and `InitiatorFallsSilent_ResponderDeadManResetsAtGrantPlusFive`. §6's
    `Stop_DuringForward_BothEndsStopSendingWithinOneSecond` row is covered by that test (timing) plus
    `Stop_DuringForward_InitiatorStreamsSeeReset` (a raw far end sees the runner's RST) and
    `Stop_DuringForward_ResponderStreamsSeeReset` (a raw client sees the responder's RST within 1 s).
    `Reverse_InitiatorOpensNoListener` now compares loopback/wildcard listeners before and during the transfer (no new
    one may appear) and checks every established loopback connection touching the initiator's ports. New:
    `ThroughputSenderTests.ChunkBytes_*`, `TcpThroughputRunnerTests.TcpInfoFailsAfterFirstRead_LastGoodStatsKept`.
    §6 names that differ: `CommissionEndToEndTests.CommissionLink_TwoLoopbackEngines_StoresUnderLoadSummary` is
    `ThroughputEndToEndTests.CommissionLink_TwoLoopbackEngines_StoresUnderLoadSummary`;
    `ResponderSessionHostTests.SameRunLightEchoBesideHeavyLease_Admitted` and
    `...OtherRunLightEchoBesideHeavyLease_StillAdmittedAsLight_OtherHeavyRefusedBusy` carry that file's
    `ResponderSessionHost_` prefix.
