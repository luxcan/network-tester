---
id: 14-continuous-monitoring-reachability
title: Continuous monitoring and reachability state
status: done
depends_on: [04-domain-verdicts-badges-findings, 09-timing-udp-echo-connect, 12-clock-check, 13-host-metrics-self-test]
milestone: mvp
confidence: 6/10
---

# PRP 14 — Continuous monitoring and reachability state

## 1. Goal

Make every pair of devices watch its link without anyone pressing anything, and make the Devices table's
"Reachable" column trustworthy. At the end of this PRP the designated initiator of each pair runs a never-ending,
low-rate UDP echo (10 pps, 72 B; 1 pps on a metered link; off when unticked) with a random phase offset; it writes
one `MinuteRollup` per minute (count, min, mergeable histogram, loss split by direction, jitter mean, longest gap,
under-load flag) and hourly raw chunks (subject to the disk gate); it records outages (≥ 3 s of total loss),
"app closed at <device>", "measuring host down", "Latency run in progress" and "under load" spans as `Gap`s; it
pauses for a Latency run on the pair and resumes after it. `PeerStatus` is complete: Up / Degraded after 60 s /
Unreachable after 2 min / Not running, from heartbeat and echo, with `LiveLinkSummary` (RTT p50, loss, jitter
over the last 5 minutes, last throughput, staleness) and `RunTestDisabledReason`. `IMonitoringService.GetHistoryAsync`
returns the `LinkHistory` that link detail (PRP 19) draws. `IPowerEventsSource` and `INetworkCostInfo` exist with
Windows implementations, and "Metered link" is pre-ticked when Windows says the route to the peer is metered.

**Definition of done**
- [x] `IMonitoringService` (contracts § 5.3 seam) + `MonitoringService` + `LinkHistory` exist; monitoring starts on
      its own for every pair this device is the designated initiator of, once the peer link is up.
- [x] One `MinuteRollup` per pair per wall-clock minute in `Rollups`, including `LostForward`/`LostReverse` from the
      responder's per-minute received bitmap (review S9); merged minute histograms give the hourly p95
      (`MinuteRollups_MergedHistograms_GiveHourlyP95`, never an average of p95s).
- [x] Raw monitoring samples are stored as hourly chunks per pair through `IRunStore.AppendChunkAsync` and stop when
      `IRawSampleGate.KeepRawSamples` is false while rollups continue.
- [x] Gaps: `Outage` (≥ 3 s of 100 % loss, start and end), `AppClosed` ("app closed at <device>", from `Bye`),
      `HostDown` (own suspend/resume/shutdown/boot), `LatencyRun`, `UnderLoad` — each proved by a named test.
- [x] Monitoring pauses within 1 s when a Latency run starts on the pair (from either side) and
      `IsPausedFor` returns "Latency run in progress"; it resumes at the next minute boundary after the run ends.
- [x] Metered: rate drops to 1 pps when either side marks the pair metered; monitoring stops when either side
      unticks Continuous monitoring; `INetworkCostInfo` pre-ticks Metered on a false → true transition only.
- [x] `ReachabilityRules` give Up / Degraded (heartbeat or echo silent ≥ 60 s) / Unreachable (no frame ≥ 2 min) /
      NotRunning (Bye{appClosing} or refused dial) / Revoked, and `PeerDirectory.Changed` fires on every
      transition within 1 s.
- [x] `LiveLinkSummary` covers the last 5 minutes from merged rollups, is marked stale after 2 minutes without a
      new rollup, and carries the last throughput run's directions and time.
- [x] `RunTestDisabledReason` texts match `Main.dc.html` ("DR-Site's app is closed", "Branch-04 has not answered for
      2 min") and FEATURES 2.1 ("Tests run from Branch-02 only").
- [x] Monitoring writes **no** `Runs` row shown in any table and **no** Activity row.
- [x] `dotnet build NetworkTester.sln -warnaserror`, `dotnet format NetworkTester.sln --verify-no-changes`,
      `dotnet test NetworkTester.sln -c Release` pass.

## 2. Why

- FEATURES 2.4 *Continuous latency monitoring*: "The Devices table and link detail fill with history without anyone
  pressing anything." It is half of the MVP's "done means" (FEATURES § 3: "watched continuously").
- FEATURES 2.2: "up" must mean the remote Responder answered, every value shows its age, stale data is never green,
  and "Not running (app closed)" is distinct from red "unreachable" so a closed app never reads as a broken link.
- Unblocks PRP 17 (Devices table rows: Reachable, RTT p50, Loss, Jitter, Last throughput, Run test greyed with a
  reason), PRP 19 (link detail KPIs, RTT history chart, gap labels) and PRP 20 (Settings "Reachable" needs a live
  peer to dial back).
- Design references: `Main.dc.html` ("4 devices · measured from HQ · live values cover the last 5 minutes",
  "Up · 4 s ago", hollow "Not running · app closed since 08:40", "Unreachable · 2 min", tooltips "DR-Site's app is
  closed", "Branch-04 has not answered for 2 min"); `LinkDetail.dc.html` ("Measured from HQ · 10 pps · 72 B",
  "p50 per minute", "p5–p95", "under load (excluded from baseline)", the five KPI cards).

## 3. Scope

**In scope**
- `Engine.Monitoring`: `IMonitoringService`, `MonitoringService`, `LinkHistory` (with nested `Point` and `Totals`),
  internal `PairMonitor`, `MonitoringSegmentPlanner`, `MonitoringTestSession`, `MinuteRollupBuilder`,
  `OutageDetector`, `GapRecorder`, `LiveSummaryCalculator`, `MonitoringPseudoRun`, `MonitoringPeerLinkHandler`.
- Platform ports `IPowerEventsSource`, `PowerEventArgs`, `PowerEventKind`, `INetworkCostInfo` + Windows
  implementations (`PowerEventsSource`, `NetworkCostInfo`).
- Completing `PeerStatus` (PRP 08's record): `ReachabilityRules` timing and echo input, `LiveLinkSummary` values,
  `RunTestDisabledReason`, a 1 s re-evaluation so threshold crossings raise `Changed`.
- Responder side of monitoring: grant rule (responder's own Monitoring/Metered ticks), per-minute `Result` chunks,
  monitoring sessions counted outside the 8 light sessions (gap list).
- Sharing minute rollups with the non-initiating side (`MonitoringMinute` on the peer link, §8 Q1).
- Metered pre-tick from Windows (`LinkSettings.MeteredReportedByWindows`).

**Explicitly out of scope** (owner in brackets)
- Alerts, toasts, the "unreachable" alert — **Phase 2** (FEATURES 2.6). Nothing here raises a notification.
- Periodic loss pattern detection, latency matrix, baselines — **Phase 2**.
- The Devices table and Edit device modal (including the "about 5 GB a month" volume line) — **PRP 17**; link detail
  chart and KPI cards — **PRP 19**. This PRP provides data, no XAML.
- Statistics maths (`LogHistogram`, `IntervalAggregator`, `MinuteRollup`, `RttJitterEstimator`,
  `DirectionalDelayAnalyzer`, `Percentiles`) — **PRP 03** (called, not re-implemented).
- The echo send/receive core, data ports, admission — **PRP 09** / **PRP 08** (reused).
- Clock status and the time-step signal — **PRP 12** (this PRP subscribes to the time step and realigns).
- Retention (raw 30 days, minute rollups 30 days then hourly for 2 years) and the disk gate — **PRP 05**
  (`RetentionService`, `DiskSpaceGuard`; the `LowDisk` gap is written there).
- Host-metric "under load" badge inputs for on-demand runs — **PRP 13**.

## 4. Context

### Design references
| What | Where |
| --- | --- |
| Monitoring rules | `PRPs/ai_docs/measurement.md` M-22, M-11 (minute record), M-2.2 (histogram, never average percentiles), M-3 (1 pps → "too few samples"), M-4/M-5 (loss, direction, gaps in ms), M-6 (jitter) |
| Heartbeat states, close | `PRPs/ai_docs/protocol.md` P-5; P-13 (amber 60 s / red 2 min) |
| Seams | `PRPs/ai_docs/contracts.md` § 5.1 (`IPowerEventsSource`, `INetworkCostInfo`), § 5.2 (`IRollupStore`, `IGapStore`, `Gap`, `IRawSampleGate`, `IRunStore`), § 5.3 (`IMonitoringService`, `IPeerDirectory`, `PeerStatus`, `Reachability`) |
| Product | `docs/FEATURES.md` 2.2 (Devices table, While the app is closed), 2.1 (Link speed and monitoring, Peer address changes), 2.4 (Continuous latency monitoring, Long Latency runs), 2.5 (retention, disk guard) |
| Screens fed | `design/mockups/Main.dc.html`, `LinkDetail.dc.html`, `DeviceModal.dc.html` |

### Files to read first
| File | Why |
| --- | --- |
| `src/NetworkTester.Engine/Peers/*` (PRP 08) | `PeerLinkManager` (facts, `IPeerLinkMessageHandler`, `RequestAsync`), `PeerDirectory`, `ReachabilityRules`, `PeerStatus`, `LiveLinkSummary` shape |
| `src/NetworkTester.Engine/Sessions/ResponderSessionHost.cs`, `SessionTable.cs` (PRP 08) | `HandleRequestAsync`, `SessionStarted/Ended`, light-session count |
| `src/NetworkTester.Engine/Runs/RunCoordinator.cs`, `HourlyChunkWriter.cs`, `SampleChunkCodec.cs` (PRP 08) | `RunStarted/RunEnded`, chunk writing, `RunSample.EchoBatch` |
| `src/NetworkTester.Engine/Runners/UdpEcho/*` (PRP 09) | `UdpEchoRunner` (the core is end-agnostic), `UdpEchoResponder` (Progress, Result chunks) |
| `src/NetworkTester.Domain/Latency/IntervalAggregator.cs`, `MinuteRollup.cs`, `LossAnalyzer.cs`, `RttJitterEstimator.cs`, `DirectionalDelayAnalyzer.cs`, `Statistics/LogHistogram.cs` (PRP 03) | Maths to call |
| `src/NetworkTester.Engine/Clock/*` (PRP 12) | Time-step event; clock status already flowing through `PeerStatus` |
| `src/NetworkTester.Engine/Persistence/Gap.cs`, `IGapStore.cs`, `IRollupStore.cs`, `IRawSampleGate.cs` (PRP 05) | Gap kinds `Outage, AppClosed, HostDown, LowDisk, LatencyRun, UnderLoad` |
| `tests/NetworkTester.Engine.Tests/Support/` (PRP 22 spec; proxy built by 22, loopback harness by 08, clock fakes by 09) | Impairment proxy (drop/delay/duplicate, seeded), loopback harness, `FakeTimeProvider` helpers |

### Library / API notes
- Power: `PowerRegisterSuspendResumeNotification(DEVICE_NOTIFY_CALLBACK, &DEVICE_NOTIFY_SUBSCRIBE_PARAMETERS, …)`
  (powrprof.dll) — a callback, no window handle, delivered on Modern Standby too (verify in Spike: G2).
  `PBT_APMSUSPEND` (4), `PBT_APMRESUMEAUTOMATIC` (0x12), `PBT_APMRESUMESUSPEND` (7). Lock/unlock: `WTSRegisterSessionNotification`
  needs an HWND; use `Microsoft.Win32.SystemEvents.SessionSwitch` (package `Microsoft.Win32.SystemEvents` 10.0.x,
  Windows-only, Platform.Windows only) — SystemEvents creates its own hidden window thread when the caller has no
  message loop. Shutdown arrives as the app's own close path (PRP 15 `SessionEnding` → `IEngineHost.StopAsync`).
- Network cost: COM `INetworkCostManager::GetCost(DWORD* pCost, NLM_SOCKADDR* pDestIPAddr)` from
  `NetworkListManager` (CLSID `DCB00C01-570F-4A9B-8D69-199FDBA5723B`, IID `DCB00008-570F-4A9B-8D69-199FDBA5723B`).
  Metered = any of `NLM_CONNECTION_COST_FIXED (0x2)`, `VARIABLE (0x4)`, `OVERDATALIMIT (0x10000)`,
  `ROAMING (0x40000)`; `UNRESTRICTED (0x1)` alone = not metered. The WinRT `NetworkInformation` API needs a
  versioned TFM (`net10.0-windows10.0.19041.0`) that Platform.Windows does not use — do not switch the TFM for it.
- `IntervalAggregator` (PRP 03) builds 60 s records for monitoring; `LogHistogram.Merge` + `ValueAtPercentile`
  for 5-minute live values and hourly/multi-day history.
- `TimeProvider` for minute boundaries, the 1 s reachability tick and the 15-minute metered re-check; the echo
  pacing itself is PRP 09's waiter (banned-API rule applies to `Runners.*`, and to this PRP's sender code only if it
  lives there — keep the monitoring sender in `UdpEchoRunner`, not here).

### Known gotchas
| # | What bites | Fix |
| --- | --- | --- |
| G1 | A monitoring "run that never ends" does not fit P-12.1 (session expiry = granted duration + 10 s) or a `test` connection per run (8-connection cap; 7 peers would eat it). | Monitoring = consecutive **1 h segments** of a light `udpEcho` session carried on the **peer link** (P-5 extension, gap list). Segment *n + 1* is requested 15 s before segment *n* ends; the sender switches token at the boundary without a missing probe. Monitoring sessions are capped at the number of paired peers, outside P-9.4's 8 (gap list). |
| G2 | On Modern Standby laptops `WM_POWERBROADCAST`/`SystemEvents.PowerModeChanged` may not arrive (verify in Spike). A suspended process sends nothing; probes not sent are not lost. | Two signals: `IPowerEventsSource` **and** a stall detector in `PairMonitor` — if the wall clock advanced > 3 s more than expected between two consecutive 1 s ticks, the interval is `HostDown`, never `Outage`. Outage detection only ever counts probes that were actually sent. |
| G3 | Per-minute loss by direction needs the responder's received bitmap per minute; the normal `Result` comes only at the end (1 h). | For `profile: "monitoring"` the responder sends `Result{chunk: n, last: false}` for each minute (P-4.1 already defines `chunk`/`last`; gap list), covering seq offsets `[rate·60·n, rate·60·(n+1))`, with `receiveTimesNs` empty. Segments start on a wall-clock minute boundary + the random phase offset, so chunk *n* = wall minute *n*. |
| G4 | Writing a minute's rollup before its late threshold has passed counts in-flight probes as lost. | Rollup for minute *m* is finalised at *m* + 60 s + 3 s (late threshold) + up to 10 s waiting for the responder's chunk; if the chunk does not come, write it with the direction split unknown (§8 Q3). |
| G5 | `Rollups` key is `(PeerId, MinuteUtcTicks)`; a realigned segment after a time step or restart could produce a second record for the same minute. | `MinuteRollupBuilder` owns the minute key; a minute that already has a rollup (lookup in an in-memory last-written set, seeded from `IRollupStore.ListAsync` of the last 2 minutes at start) is merged, never appended twice. |
| G6 | Percentiles are never averaged (M-2.2). | Live 5-minute p50, hourly/daily p95 and LinkHistory totals all come from `LogHistogram.Merge` over minute histograms. Jitter mean across minutes = count-weighted mean of `JitterMeanUs` (a mean of means weighted by count is the exact mean). |
| G7 | At 1 pps a minute has 60 samples: p95 needs 100 (M-3). | `PercentileValue.TooFewSamples` flows through unchanged; LinkHistory points carry `P95Ms = null` and `TooFewSamples = true`; never interpolate. |
| G8 | Raw samples need a `RunId` (`IRunStore.AppendChunkAsync`) but monitoring is not a run in any table. | `MonitoringPseudoRun.IdFor(peerId)` = a deterministic `RunId` (UUID v5-style SHA-1 of `"NetworkTester-monitoring" ‖ peerId`); one `Runs` row per pair with `Profile = Monitoring`, `State = Completed`, created on first use. `ChunkIndex` = whole hours since the Unix epoch. PRP 05's `ListForPeerAsync`/Activity never list `Profile = Monitoring` (PRP 05 G15, `RunStore_ListForPeer_ExcludesMonitoringRuns`); `OrphanRunRecovery` never sees it (not `Running`). |
| G9 | The designated initiator is the only side with RTT samples; the other device's Devices table would show "—" for half of its peers (FEATURES 2.2 shows values for every peer). | The initiator sends each finished minute rollup to the peer as `MonitoringMinute` on the peer link (§8 Q1, gap list); the receiver stores it in its own `Rollups` and labels history "Measured from <initiator>". |
| G10 | `SystemEvents` throws `InvalidOperationException` / does nothing when created on a thread pool thread in some hosts. | Subscribe once from `PowerEventsSource`'s constructor on a dedicated STA thread started for it (it needs no message loop of ours; SystemEvents makes its own), and unsubscribe on dispose — static events leak otherwise. |
| G11 | `INetworkCostManager::GetCost` with a destination is undocumented for addresses behind VPN adapters (verify in Spike). | If `GetCost(dest)` fails, fall back to `GetCost(null)` (machine-wide); on any COM failure return `false` and log once — never block monitoring on it. |
| G12 | Two signals change reachability on different timers (heartbeat 10 s Ping; echo 10 pps); without a tick, "Degraded" would only appear when the next frame arrives — i.e. never during an outage. | A 1 s `TimeProvider` timer re-evaluates every peer and raises `PeerDirectory.Changed` only when `Reachability`, `RunTestDisabledReason` or `Live.IsStale` changed (ages are formatted by the view from `LastHeardUtc`). |

## 5. Implementation blueprint

### Data model / contracts

```csharp
// ---------- Engine/Platform (contracts § 5.1) ----------
namespace NetworkTester.Engine.Platform;

public interface IPowerEventsSource { event EventHandler<PowerEventArgs> PowerEvent; }      // (contracts)
public enum PowerEventKind { Suspend, Resume, Shutdown, Locked, Unlocked }                  // PowerEventKind.cs
public sealed record PowerEventArgs(PowerEventKind Kind, DateTimeOffset AtUtc);             // PowerEventArgs.cs (contracts: "beside its interface")

public interface INetworkCostInfo { bool IsMetered(IPAddress peer); }                        // (contracts)

// ---------- Engine/Monitoring (contracts § 5.3) ----------
namespace NetworkTester.Engine.Monitoring;

public interface IMonitoringService                                                          // (contracts)
{
    Task<LinkHistory> GetHistoryAsync(DeviceId peerId, DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken ct);
    bool IsPausedFor(DeviceId peerId, out string? reason);   // "Latency run in progress"
}

public sealed record LinkHistory(
    DeviceId PeerId, DateTimeOffset FromUtc, DateTimeOffset ToUtc,
    TimeSpan Resolution,                                  // 1 min for ranges ≤ 24 h, else 1 h
    IReadOnlyList<LinkHistory.Point> Points,
    IReadOnlyList<Gap> Gaps,                              // Outage, AppClosed, HostDown, LowDisk, LatencyRun, UnderLoad in range
    LinkHistory.Totals Summary,
    string MeasuredText,                                  // "Measured from HQ · 10 pps · 72 B" (or "· 1 pps · 72 B", or "Measured from Branch-02 · …")
    bool IsMeasuredHere)
{
    public sealed record Point(DateTimeOffset AtUtc, double? P5Ms, double? P50Ms, double? P95Ms, bool TooFewSamples,
        long Sent, long Lost, bool UnderLoad, string? Label);
    public sealed record Totals(double? MinMs, PercentileValue P50, PercentileValue P95, PercentileValue P99,
        PercentileValue DelaySpreadMs,                    // PDV = p99 − min (M-7), "Delay spread"
        long Sent, long Lost, long? LostForward, long? LostReverse, double? JitterMeanMs,
        DirectionalDelaySummary? ByDirection,             // ranges ≤ 24 h, computed from raw chunks; null otherwise or when raw paused
        DateTimeOffset? LastThroughputUtc, double? LastForwardMbps, double? LastReverseMbps);
}

public sealed class MonitoringService : IMonitoringService
{
    public MonitoringService(PeerLinkManager links, IPeerDirectory directory, IDeviceStore devices,
        IRunCoordinator runs, ResponderSessionHost responder, IRollupStore rollups, IGapStore gaps, IRunStore runStore,
        IPowerEventsSource power, INetworkCostInfo cost, IServiceProvider services /* keyed ITestRunner */,
        IdentityProvider identity, TimeProvider time, ILogger<MonitoringService> logger);
}
// Internal (one file each, Engine/Monitoring/): PairMonitor, MonitoringSegmentPlanner, MonitoringTestSession (: ITestSession),
// MinuteRollupBuilder, OutageDetector, GapRecorder, LiveSummaryCalculator, MonitoringPseudoRun, MonitoringPeerLinkHandler
// (: IPeerLinkMessageHandler), MonitoringComponent (: IEngineComponent, Order 500), MonitoringGrantRule, RunTestDisabledText.
```

`MonitoringMinuteBody` (Protocol, `Messages/MonitoringMinuteBody.cs`, new message type `"MonitoringMinute"`, peer link,
initiator → responder): `minuteUtc:string, sent, received, lostForward?:int64, lostReverse?:int64, minUs:int64,
histogram:base64, jitterMeanUs:int64, longestGapMs:int64, underLoad:bool, label?:string, ratePps:int`. Created only
after contracts.md and protocol.md P-4 carry it (§8 Q1); golden frame added per P-14.

### Task list — in order

1. **CHECK** contracts.md/protocol.md for the monitoring items in this PRP's gap list (peer-link monitoring
   sessions, per-minute `Result` chunks, cap outside P-9.4, `MonitoringMinute`, the pseudo-run convention, nullable
   direction split). For each one still missing, add it to `contracts.md`/`protocol.md` first (CLAUDE.md § Working
   with PRPs) and record a *Deviation*.
2. **CREATE** `Engine/Platform/IPowerEventsSource.cs`, `PowerEventKind.cs`, `PowerEventArgs.cs`, `INetworkCostInfo.cs`.
3. **CREATE** `Platform.Windows/Power/PowerEventsSource.cs` (`PowerRegisterSuspendResumeNotification` via
   `[LibraryImport]` in `Interop/PowrProf.cs`; keep the callback delegate rooted in a field; `SystemEvents.SessionSwitch`
   as the lock/unlock trigger — G10 — with the state itself read from PRP 13's `Power/SessionLockState.IsLocked()`, the one
   lock source shared with `IHostMetricsSource.IsSessionLocked()`; hence `depends_on` 13) and `Platform.Windows/Network/NetworkCostInfo.cs` (`[ComImport]` interfaces in
   `Interop/NetworkListManager.cs`; `NLM_SOCKADDR` = 128-byte buffer holding a `SOCKADDR_IN`; G11).
   **MODIFY** `Directory.Packages.props` (`Microsoft.Win32.SystemEvents` 10.0.x) and the Platform.Windows csproj.
   **MODIFY** `AddNetworkTesterWindowsPlatform()` to register both as singletons.
4. **MODIFY** `src/NetworkTester.Protocol/` (PRP 06's catalogue, C-1 extension): `MessageTypes.MonitoringMinute`,
   `Messages/MonitoringMinuteBody.cs`, the `ProtocolJsonContext` entry, a golden frame + `.json` twin; and
   `ProfileKind.Monitoring` already exists (PRP 02) — use its camelCase name `"monitoring"` in `TestRequest.profile`.
5. **MODIFY** `src/NetworkTester.Engine/Sessions/ResponderSessionHost.cs` (PRP 08's): for `profile == Monitoring`
   apply `MonitoringGrantRule` before `LimitPolicy.Grant` — reject `disabled` "Branch-02 has turned monitoring off for
   this pair" when the responder's own `LinkSettings.MonitoringEnabled` is false; clamp `RatePps` to 1 when its own
   `Metered` is true (reason "Branch-02 marks this link metered, so monitoring runs at 1 pps"); count monitoring
   sessions in their own counter (≤ number of paired peers), not in the 8 light sessions; write **no** run row and **no**
   Activity row for them. Raise `SessionStarted/Ended` as usual.
6. **MODIFY** `src/NetworkTester.Engine/Runners/UdpEcho/UdpEchoResponder.cs` (PRP 09's): when
   `session.Armed.Profile == Monitoring`, send `Result{test: udpEcho, chunk: n, last: false}` once seq offset
   `rate·60·(n+1) + 3·rate` has been seen or 63 s after the chunk's first expected probe (whichever first), with the
   chunk's bitmap and an empty `receiveTimesNs`; the final `Result{last: true}` at the segment's end as today.
   (Uses the data-port thread's existing once-per-second boundary signal — no timer in `Runners.*`.)
7. **CREATE** `Engine/Monitoring/IMonitoringService.cs`, `LinkHistory.cs`, `MonitoringService.cs` and the internal
   types listed above. Key rules in the pseudocode below.
8. **MODIFY** `src/NetworkTester.Engine/Peers/ReachabilityRules.cs` (PRP 08's) — add the Degraded/Unreachable timing
   and echo input; **MODIFY** `PeerDirectory.cs` — compose `PeerStatus.Live` from `LiveSummaryCalculator` and
   `RunTestDisabledReason` from `RunTestDisabledText`, and run the 1 s re-evaluation tick (G12); **MODIFY**
   `PeerLinkManager.cs` — `PeerStatusBody.monitoring` = our `LinkSettings.MonitoringEnabled` for that pair; expose the
   peer's value in `PeerLinkFacts.LastPeerStatus` (already there).
9. **MODIFY** `Engine/Hosting/EngineServiceCollectionExtensions.cs`: `MonitoringService` (as `IMonitoringService` and
   as itself), `MonitoringComponent` (`IEngineComponent`), `MonitoringPeerLinkHandler` (`IPeerLinkMessageHandler`
   for `MonitoringMinute` and the monitoring session frames on the link).
10. **CREATE** tests (§6) in `tests/NetworkTester.Engine.Tests/Monitoring/`, `Peers/`, `Platform/Windows/`.
11. Run §6; tick §1; `status: done`.

### Pseudocode for the non-obvious parts

**Who monitors, and when (`MonitoringService`, per peer).**
```
designated = PeerLinkManager's designated dialler rule (DialDirections; both → lower DeviceId)     // M-22 = P-5
want = designated && !peer.Revoked && link.MonitoringEnabled && peerStatus.monitoring != false
       && linkConnected && !paused(LatencyRun) && reachability != NotRunning
rate = (link.Metered || responderClampedTo1) ? 1 : 10        // pps; 72 B; LargeEvery = 0; Schedule = Fixed
on want: PairMonitor.StartAsync(rate) ; on !want: PairMonitor.StopAsync(reason → gap)
re-evaluate on: PeerDirectory.Changed, link facts change, LinkSettings saved, RunStarted/RunEnded, SessionStarted/Ended
```

**Segments (`PairMonitor`).**
```
phase = Random.Shared.Next(0, 1e9 / rate) ns                  // random phase offset, fixed for this PairMonitor's life
t0    = next wall-clock minute boundary + phase               // first segment waits ≤ 60 s
loop:
   spec   = UdpEchoSpec(rate, 72, LargeEvery: 0, Duration: segmentEnd − t0 (≤ 1 h, ends on a minute boundary),
                        Warmup: firstSegmentAfterStart ? 5 : 0, LateThreshold: 3 s, Schedule: Fixed, Dscp: 0)
   accept = await links.RequestAsync(peer, TestRequest{profile: monitoring, phase: latency, spec, preflight: false,
                        runStartedUtc: t0}, TestAccept|TestReject, 5 s)     // reject ⇒ stop, log, retry in 5 min
   at t0 − 1 s: send Start ; runTask = udpEchoRunner.RunAsync(granted, MonitoringTestSession, progress → OnBatch, ct)
   at segmentEnd − 15 s: prepare segment n+1 (request + accept) ; at segmentEnd: next runner starts on the boundary
   the old runner finishes its late window (3 s) and returns; PeerResultAsync gives the last chunk
stall detector (1 s tick): if (wallNow − lastTick) > 4 s → GapRecorder.HostDown(lastTick, wallNow) (G2)
TimeStepDetector (PRP 12) event → finish the current minute, restart the segment at the next boundary (G5)
```

**Each `RunSample.EchoBatch` (finalised probes).**
```
foreach sample: minuteKey = floor(sendUtc to minute) ; builder[minuteKey].Add(sample)   // sendUtc = t0 + (sendNs − t0Ns)
                outage.Feed(sample)            // OutageDetector: run of consecutive Lost by send time ≥ 3 s → GapRecorder.Open(Outage, firstLostSendUtc)
                                               // first Received after it → GapRecorder.Close(firstReceivedSendUtc)
                rawWriter.Add(sample)          // HourlyChunkWriter over MonitoringPseudoRun.IdFor(peer), ChunkIndex = hours since epoch
on responder minute chunk n: builder[t0Minute + n].SetResponderBitmap(bitmap)
finalise minute m at m + 63 s (+ ≤ 10 s for the chunk):
   rollup = IntervalAggregator (PRP 03) 60 s record → MinuteRollup{PeerId, MinuteUtc, Sent, Received, LostForward, LostReverse,
            MinUs, HistogramBytes, JitterMeanUs, LongestGapMs, UnderLoad = underLoadSpans overlap m, Label}
   rollups.AppendAsync(rollup) (G5 merge rule) ; links.TrySendAsync(peer, MonitoringMinute, body)   // §8 Q1
   live.Push(rollup)                                                                                  // last 5 minutes in memory
```

**Gaps (`GapRecorder`, one open gap per (peer, kind)).**
| Trigger | Gap | DeviceName | Closed when |
| --- | --- | --- | --- |
| ≥ 3 s consecutive loss (sent probes only) | `Outage` | null | first received echo |
| Peer's `Bye{appClosing}` | `AppClosed` | peer name ("app closed at Branch-02") | peer link back |
| Own `StopAsync(AppClosing)` | `AppClosed` for every monitored pair | own name | next start (orphan open gaps are closed at start time) |
| `PowerEvent.Suspend` / `Shutdown`, stall detector | `HostDown` | own name | `Resume` / next start |
| At start: boot time (uptime) later than the last rollup of a pair | `HostDown` from last rollup end to boot, then `AppClosed` (own) from boot to now | own | immediately (closed gaps) |
| Latency run on the pair starts (`RunStarted` local, or `SessionStarted` responder with `Profile == Latency`) | `LatencyRun` | null | that run/session ends |
| Throughput session on the pair (`Kind == TcpThroughput`, either role) | `UnderLoad` | null | session ends |

Stopping monitoring for a pause or a `want` change finishes the current minute's rollup (partial, labelled) and
sends `Stop{reason: "user", by: "monitoring"}` on the link for the current segment.

**Reachability (`ReachabilityRules.Evaluate`, after PRP 08's base rules).**
```
if peer.RevokedUtc != null                                   → Revoked
if facts.LastByeReason == appClosing && no frame since Bye   → NotRunning
if facts.LastDialFailure == Refused && no frame since dial   → NotRunning
heartbeatSilent = now − (facts.LastFrameUtc ?? engineStartUtc)
echoSilent      = monitoringActive ? now − lastEchoOrProbeReceivedUtc : 0     // as initiator: last echo; as responder: last probe received
if heartbeatSilent ≥ 120 s                                   → Unreachable     // "Unreachable · 2 min"
if heartbeatSilent ≥ 60 s || echoSilent ≥ 60 s               → Degraded
if facts.Connected                                           → Up
never heard and cannot dial (PeerToThis only)                → Unknown  (§8 Q4)
else                                                         → Unknown until 120 s after engine start, then Unreachable
LastHeardUtc = max(LastFrameUtc, last echo/probe)
```

**`RunTestDisabledReason` (`RunTestDisabledText`).**
| Condition | Text |
| --- | --- |
| Revoked | "Branch-06 was revoked on 26 Nov." |
| NotRunning | "DR-Site's app is closed" |
| Unreachable | "Branch-04 has not answered for 2 min" (age via `DisplayText`) |
| `DialDirections == PeerToThis` (this side cannot dial) | "Tests run from Branch-02 only" |
| Last dial `IdentityChanged` | "Branch-02's identity changed - re-pair." |
| otherwise (Up, Degraded, Unknown) | null — Run test enabled (busy only disables heavy profiles inside the modal, FEATURES 2.4) |

**`LiveLinkSummary` (`LiveSummaryCalculator`).** Over the last 5 minute rollups of the pair (own or shared, excluding
`UnderLoad` minutes from RTT and jitter but not from loss): `RttP50Ms` = merged histogram p50; `LossPercent` =
lost / sent × 100 with `Lost`/`Sent`; `JitterMs` = count-weighted mean of `JitterMeanUs`; last throughput from the most
recent `Throughput`/`CommissionLink` run of the pair (`IRunStore.ListForPeerAsync(peer, MinValue, now)` then
`GetAsync` for its `Summary.Throughput`, cached and refreshed on `RunEnded`); `AsOfUtc` = newest rollup minute end;
`IsStale` = now − AsOfUtc > 2 min; `MeasuredByDevice` = initiator's name. Null when no rollup in the last 30 minutes
and no throughput run.

**History (`GetHistoryAsync`).** Range ≤ 24 h → minute points straight from rollups; otherwise hour points (merge 60
minute histograms, or the stored hourly rollups past 30 days). Totals merge every histogram in range. `ByDirection`:
ranges ≤ 24 h only, from the raw `Echo` chunks of the pseudo-run via `DirectionalDelayAnalyzer` (split at time steps);
null if any raw hour is missing (disk gate) — the view shows "—". Gaps from `IGapStore.ListAsync`.

### Integration points
| Concern | Change |
| --- | --- |
| DI | `AddNetworkTesterEngine()` (task 9); `AddNetworkTesterWindowsPlatform()` (task 3) |
| Packages | `Microsoft.Win32.SystemEvents` 10.0.x pin (Platform.Windows only) |
| Protocol | `MonitoringMinute` message + body + golden (task 4), only after the contract change |
| Storage | No new table. `Rollups`, `Gaps`, `RunSamples`, one `Runs` row per pair (`Profile = Monitoring`). If PRP 03's `MinuteRollup` lost counts are not nullable and the user accepts nullable (§8 Q3), the column change is a migration made with `dotnet ef migrations add MonitoringDirectionUnknown -p src/NetworkTester.Storage -s src/NetworkTester.App` — never by hand |
| Files written | none beyond `data\networktester.db*` |
| Capabilities | none new (`udp-echo-v1` + `peer-link-v1` cover it) |
| Consumers | PRP 17 (`PeerView.Status`), PRP 19 (`GetHistoryAsync`), PRP 18 (`IsPausedFor` for the Latency header, optional) |

## 6. Validation loop

### Level 1 — build & style
```bash
dotnet build NetworkTester.sln -warnaserror
dotnet format NetworkTester.sln --verify-no-changes
```

### Level 2 — tests
Pure parts with hand-built sample arrays and `FakeTimeProvider`; one loopback + impairment-proxy integration per
behaviour, `[Trait("Category","Timing")]` where wall time passes, generous bounds (PRP 22).

| Test | Asserts |
| --- | --- |
| `OutageDetector_FiveSecondsTotalLoss_OpensAndClosesOutageGap` | 50 lost at 10 pps → one Outage, start = first lost send time, end = first received send time |
| `OutageDetector_TwoSecondsTotalLoss_NoOutage` | < 3 s → none |
| `OutageDetector_ThreeLostAtOnePps_IsOutage` | 1 pps → 3 consecutive lost = 3 s |
| `OutageDetector_ProbesNotSent_AreNotLoss` | A send gap (host suspended) produces no Outage |
| `PairMonitor_WallClockStall_RecordsHostDownNotOutage` | Fake time jumps 30 s between ticks → HostDown (G2) |
| `MinuteRollupBuilder_ResponderBitmap_SplitsLossByDirection` | 600 sent; 3 missing at the responder, 2 more without echo → LostForward 3, LostReverse 2 |
| `MinuteRollupBuilder_ChunkMissing_WritesDirectionUnknown` | After 10 s wait (§8 Q3) |
| `MinuteRollupBuilder_SameMinuteTwice_MergesNotDuplicates` | G5 |
| `MinuteRollupBuilder_InFlightProbes_NotCountedBeforeLateThreshold` | Finalised at m + 63 s only (G4) |
| `MinuteRollups_MergedHistograms_GiveHourlyP95` | 60 minute histograms with known values → hourly p95 equals nearest-rank p95 of all raw values within 0.1 %; differs from the mean of minute p95s |
| `MinuteRollups_OnePps_P95TooFewSamples` | M-3 |
| `LiveSummaryCalculator_LastFiveMinutes_MergesHistogramsAndExcludesUnderLoadRtt` | — |
| `LiveSummaryCalculator_NoRollupForThreeMinutes_IsStale` | — |
| `MonitoringService_DesignatedInitiator_StartsMonitoringOnLinkUp` · `_NotDesignated_DoesNotSend` | Two engines on loopback, fake runner core or real `UdpEchoRunner` |
| `MonitoringService_LatencyRunStartsOnPair_PausesWithinOneSecondAndRecordsLatencyRunGap` | `IsPausedFor` true with "Latency run in progress"; gap opened |
| `MonitoringService_LatencyRunStartedByPeer_AlsoPauses` | Responder-side `SessionStarted` |
| `MonitoringService_LatencyRunEnds_ResumesAtNextMinuteBoundary` | `FakeTimeProvider` |
| `MonitoringService_LatencyRunOnOtherPair_DoesNotPause` | — |
| `MonitoringService_ThroughputOnPair_TagsMinutesUnderLoad` | `UnderLoad` true on overlapped minutes + UnderLoad gap |
| `MonitoringService_LocalMetered_RateOnePps` · `_PeerMarksMetered_ResponderClampsToOnePps` | Granted `RatePps` 1, reason text |
| `MonitoringService_MonitoringUnticked_StopsAndPeerRefuses` | Either side unticked → no segment; responder rejects `disabled` |
| `MonitoringService_PeerByeAppClosing_AppClosedGapNamedForPeer` · `_OwnClose_AppClosedGapNamedForSelf` | DeviceName = "Branch-02" / "HQ" |
| `MonitoringService_PeerUnreachableWithoutBye_OutageNotAppClosed` | Impairment proxy drops everything; peer link times out |
| `MonitoringService_SuspendResume_HostDownGap` | Fake `IPowerEventsSource` |
| `MonitoringService_StartAfterReboot_HostDownThenAppClosedGaps` | Fake uptime |
| `MonitoringService_SegmentBoundary_NoMissingProbe` | Two segments back to back: sent count over the boundary minute = 600 (Timing) |
| `MonitoringService_RawGateClosed_RollupsContinueChunksStop` | Fake `IRawSampleGate` |
| `MonitoringService_WritesNoActivityAndNoListedRun` | Activity empty; `ListForPeerAsync` empty |
| `MonitoringService_MinuteShared_PeerStoresRollupMeasuredFromInitiator` | §8 Q1; peer's `GetHistoryAsync` `IsMeasuredHere == false`, `MeasuredText` "Measured from HQ · 10 pps · 72 B" |
| `MonitoringPseudoRun_IdFor_IsStablePerPeer` | Same id across runs, different per peer |
| `ImpairmentProxy_OutageFiveSeconds_DetectedEndToEnd` | Real runner + proxy (seeded), Timing trait, outage 5 s ± 0.5 s |
| `ReachabilityRules_PingsArriving_Up` · `_HeartbeatSilent60s_Degraded` · `_EchoSilent60sPingsFine_Degraded` · `_HeartbeatSilent2Min_Unreachable` · `_ByeAppClosing_NotRunning` · `_DialRefused_NotRunning` · `_FrameAfterBye_UpAgain` · `_Revoked_Revoked` | Table-driven with `FakeTimeProvider` |
| `PeerDirectory_ThresholdCrossed_RaisesChangedWithoutNewFrame` | G12 |
| `RunTestDisabledText_EveryCondition_MatchesMockupWording` | Theory over the table above |
| `NetworkCostInfo_Loopback_IsNotMetered` | Windows impl smoke (127.0.0.1 → false; no exception) |
| `MeteredPreTick_WindowsTurnsMetered_TicksOnceAndRespectsOperatorUntick` | false→true ticks; operator unticks; Windows still true → stays unticked |
| `PowerEventsSource_ConstructDispose_DoesNotThrowOrLeak` | Windows impl smoke |

```bash
dotnet test tests/NetworkTester.Engine.Tests/NetworkTester.Engine.Tests.csproj -c Release --filter "FullyQualifiedName~Monitoring|FullyQualifiedName~Peers"
dotnet test NetworkTester.sln -c Release
```

### Level 3 — run it
Two paired devices (PCs or VMs), apps left open 15 minutes:
- [ ] `Rollups` gains one row per minute per pair on the initiator, and the same minutes on the other device (shared).
- [ ] Unplug the peer's cable for 10 s → one Outage gap of about 10 s; the row reads Degraded only if the outage
      passes 60 s.
- [ ] Close the peer's app → "Not running" immediately on this side; an AppClosed gap named for the peer.
- [ ] Sleep this PC for 2 minutes → a HostDown gap, no Outage.
- [ ] Start a 2-minute Latency run → monitoring stops (no 10 pps probes in a capture), resumes the minute after.
- [ ] `powercfg /requests` does not list Network Tester for monitoring alone (keep-awake is for runs only).
- [ ] Nothing outside `data\` changed.

## 7. Anti-patterns

- ❌ Don't average percentiles across minutes or hours — merge histograms (M-2.2).
- ❌ Don't count unsent probes as lost, and don't call a host-down or app-closed gap an outage (FEATURES 2.4).
- ❌ Don't label a closed peer "unreachable" or red — `NotRunning`, hollow grey (FEATURES 2.2).
- ❌ Don't pace monitoring with `Task.Delay`/timers — the probes go through PRP 09's `UdpEchoRunner` and waiter.
- ❌ Don't create a second echo implementation, histogram or session table for monitoring.
- ❌ Don't write Activity rows or listed `Runs` rows for monitoring segments (they would flood both).
- ❌ Don't keep monitoring on a pair during a Latency run on it (the pair would be probed twice).
- ❌ Don't re-tick "Metered link" after the operator unticked it while Windows' flag stays the same.
- ❌ Don't raise any alert or toast — Phase 2.

## 8. Open questions

| # | Question | Blocking? | Default if unanswered |
| --- | --- | --- | --- |
| 1 | The non-initiating device has no RTT samples for the pair; FEATURES 2.2 shows values for every peer "measured from HQ". Share rollups? | no | Yes: `MonitoringMinute` on the peer link (G9); the receiver's history and Devices row say "measured from <initiator>". Needs the protocol.md/contracts.md additions (task 1). If rejected, the non-initiating row shows "—" with the tooltip "Measured by <peer>; open link detail there". |
| 2 | Monitoring transport and lifetime (G1). | no | Peer-link-carried 1 h segments, minute-aligned, counted outside the 8 light sessions. |
| 3 | Minute whose responder chunk never arrives (link down mid-minute). | no | Write `Sent`, `Received`, `Lost` exactly and the direction split as unknown: `LostForward`/`LostReverse` = null if PRP 03 made them nullable (propose it), else 0 with `Label` "loss direction unknown". |
| 4 | A peer this device cannot dial (`PeerToThis` only) that has not contacted it since start. | no | `Unknown` (the row shows "Not heard since this app started"), never Unreachable — this side cannot tell closed from cut. |
| 5 | Does "under load" also apply to throughput this device runs with a *different* peer? | no | No — FEATURES 2.4 says "on the same pair". |
| 6 | Degraded from echo loss while heartbeats are fine (data path blocked, control fine). | no | Degraded, never Unreachable (Unreachable is the heartbeat's 2 min, P-5). |
| 7 | Where does the "about 5 GB a month" estimate come from? | no | PRP 17 (or `DisplayText`) computes 10 pps × 100 B × 2 directions × 30 days; 1 pps → "about 0.5 GB a month". Not here. |
| 8 | Monitoring when this device's Responder failed to bind. | no | Monitoring as initiator still runs (outbound only); as responder it cannot — the peer sees Unreachable/NotRunning. |

## Deviations

Built 29 Nov 2026, closed 30 Nov 2026. `contracts.md` (§ 5.3 `IMonitoringService` row, `ResponderSessionHost` row,
`LinkSettings.MeteredReportedByWindows`) and `protocol.md` (P-4 `PeerStatus.monitoring` and `MonitoringMinute`, P-5
"Monitoring on the peer link", P-9.4) carry every gap-list item of task 1; the `MonitoringMinute` golden frame + `.json`
twin are in `Protocol.Tests/GoldenFrames`.

1. **No `MonitoringComponent`.** `MonitoringService` is itself engine component 500, with an internal constructor (it takes
   internal engine types: `PeerLinkManager`, `PeerDirectory`, `RunRegistry`, `ResponderSessionHost`, `LiveLinkBoard`,
   `MonitoringPeerLinkHandler`) and is registered by factory. It reads the local device from `IDeviceStore`, not
   `IdentityProvider`.
2. **Stall detector lives in `MonitoringService`**, not `PairMonitor`: one 1 s tick serves every pair, so one stall gives one
   `HostDown` gap (named for this device), not one per pair. A tick right after a PRP 12 time step is not a stall. The test is
   `MonitoringService_WallClockStall_RecordsHostDownNotOutage` (the PRP named it `PairMonitor_…`).
3. **Extra internal types** beside the PRP's list: `PairMonitorContext`, `IMonitoringLink` / `PeerLinkMonitoringLink` (the
   peer-link seam, scripted in tests), `LinkHistoryBuilder`, `LiveLinkBoard` (monitoring writes, `PeerDirectory` reads, so
   neither depends on the other), `MeteredPreTick`, `MinuteReceivedEventArgs`, `Peers/EchoActivity`. Engine-wide additions are
   listed in the contracts row (`RunRegistry.Changed`, `PeerLinkManager.IsDesignatedDialler` / `RemoteAddressOf` /
   `SendStatusAsync`, `SessionTable.MonitoringSessionCount`, `UdpEchoRunner.RunMonitoringAsync`,
   `IResponderSession.SendResultAsync`).
4. **`MonitoringPseudoRun.IdFor`** is a UUID v8 from SHA-256 of `"NetworkTester-monitoring" ‖ peerId`, not a SHA-1 v5:
   SHA-1 fails CA5350 (warnings are errors).
5. **Responder minute chunks** go out on a fixed schedule, 60 s × (n + 1) + late threshold + 1.5 s after `Start`
   (`MonitoringChunkEmitSlack`), instead of "seq offset seen or 63 s, whichever first": a schedule tied to `Start` does
   not depend on what the network delivers, and the 1.5 s covers the link's one-way trip. Recorded in protocol.md P-5.
6. **Monitoring sessions are capped at 2 per peer** (the running segment and the next, `MaxMonitoringSessionsPerPeer`)
   rather than "≤ the number of paired peers" overall: the same bound per pair, and one misbehaving peer cannot take
   another's place.
7. **`LinkHistory.Totals.ByDirection` is always null in this version.** It cannot be computed under G3: the per-minute
   monitoring `Result` chunks carry an empty `receiveTimesNs`, so there are no one-way delays to split, and `IRunStore` has
   no chunk read. Link detail (PRP 19) shows "—" for the directional delay of monitoring history. Filling it needs the
   responder's receive times in the minute chunks (a protocol change) plus a chunk read on `IRunStore`. That is a Later item,
   not an MVP one.
8. **§ 8 Q3 needed no migration:** PRP 03's `MinuteRollup.LostForward` / `LostReverse` were already `int?`, so "direction
   unknown" is null, and `MonitoringMinute` leaves the fields out.
9. **Level 3 not run**: it needs two paired PCs, a cable pull and a PC put to sleep. Everything it checks is covered by the
   Level 2 tests against the loopback harness, the impairment proxy and fake time/power sources. Run it on the site PCs
   with PRP 17's Devices table.
10. **Changed by PRP 19:** the last throughput (`LinkHistory.Totals.LastForwardMbps` / `LastReverseMbps`, `LiveLinkSummary`) is this device → peer and peer → this device whichever side started the run (a responder copy is swapped), so Link detail and the Devices table label the directions right.
