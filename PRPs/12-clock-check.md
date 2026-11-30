---
id: 12-clock-check
title: Clock check and peer clock cross-check
status: done
depends_on: [03-domain-statistics, 08-engine-host-responder, 09-timing-udp-echo-connect]
milestone: mvp
confidence: 7/10
---

# PRP 12 — Clock check and peer clock cross-check

> `depends_on` adds `09-timing-udp-echo-connect` to the spine's index row: the cross-check is computed from
> UDP echo samples (PRP 09) and needs `IMonotonicClock` (PRP 09 owns it). The index already executes 09 before
> 12, so nothing moves; the README row is the bug (front matter wins).

## 1. Goal

Every device knows how good its own wall clock is and how good each peer's is, and says so in one status:
**Green "Synced ±x ms"**, **Amber "Unverified"** or **Red "Out of sync"** (FEATURES 2.3.11, measurement.md M-19).
At the end of this PRP: pure Domain code combines Windows' view, the app's own SNTP check and the peer
cross-check into a `ClockStatus`; `PeerOffsetEstimator` estimates the offset to a peer from the fastest echo
probes with a drift fit; `TimeStepDetector` catches wall-clock steps > 200 ms within 60 s; the Engine's
`ClockCheckService` checks every 15 minutes and on **Check now**, exchanges the status in `HelloAck`/`PeerStatus`,
stores each SNTP check, stores the status of both ends with each run, and tells a running run about a time step
(red badge, split directional fit). The Clock column and the Settings Clock section (PRPs 17, 20) bind to it.

**Definition of done**
- [x] Domain `Clock/` holds `WindowsTimeStatus`, `SntpMeasurement`, `PeerOffsetEstimate`, `PeerOffsetEstimator`, `ClockStatusEvaluator`, `TimeStepDetector` and the supporting records of § 5; `ClockStatus` is extended (own check, short/strip texts).
- [x] Engine `Clock/` holds `IClockCheckService`, `ClockCheckService`, `SntpClient`, `ClockCheckDetails` and supporting records; `Engine/Persistence/IClockCheckStore.cs` exists; `Storage/Stores/ClockCheckStore.cs` implements it.
- [x] `ITimeSyncStatusSource` (`contracts.md` § 5.1) and its Windows implementation follow the method proven in `docs/spike-report.md`; if the Spike did not prove one, `Read()` returns `WindowsTimeStatus.Unknown` and the status is never better than Amber.
- [x] Every table row of § 6 Level 2 passes, including CMOS → Red, stale sync → Red, SNTP unreachable → Amber, cross-check disagreement → Red naming the device, and no false time step from 50 ppm drift over 72 h.
- [x] `HelloAck.clock` and `PeerStatus.clock` carry the local status and own SNTP check; every responder `Progress` carries a `clockAnchor`.
- [x] A run stores `LocalClock`, `PeerClock` and its time steps (`Runs.ClockJson`, migration `AddRunClock` made with `dotnet ef migrations add`, Designer present).
- [x] A time step during a run raises the "Clock stepped during the run" badge input and splits the M-8 fit.
- [x] The three CLAUDE.md validation commands pass.

## 2. Why

- RTT, loss, jitter and throughput never depend on the clocks, but lining up two devices' timelines (graphs, loss
  bursts, logs), the per-direction rise finding's wall-clock times and — in Phase 2 — one-way delay do. The app
  "never trusts" NTP (FEATURES 2.3.11) and says how far the clock can be trusted, exactly as trust badges do for
  numbers.
- A time step mid-run is a red trust badge (M-16 "Time step") and splits the directional fit (M-8, FEATURES 2.3.12).
- Unblocks **14** (monitoring feeds peer evidence and uses `PeerStatus.Clock`), **17** (Clock column "±1.1 ms",
  "Unverified"), **18** (run header/host table clock text), **20** (Settings > Clock: Windows source, Last sync,
  App's own check, Cross-check with peers, Time server, **Check now**), **15** (status strip "Clock: synced ±0.8 ms").

## 3. Scope

**In scope**
- Domain clock types and maths (M-19), `ClockStatus` extension, the clock constants in `NetworkTesterDefaults`.
- `IClockCheckService`/`ClockCheckService`, `SntpClient` (RFC 4330 client, UDP 123), `ClockCheckDetails`.
- `ITimeSyncStatusSource` Windows implementation (`Platform.Windows/Clock/`).
- `IClockCheckStore` + `ClockCheckStore` (moved here from PRP 05, see PRP 05 Contract gap 1).
- Wiring: `HelloAck`/`PeerStatus` clock fields, responder `Progress.clockAnchor`, peer evidence from latency
  phases, per-peer clock verdict, run clock fields + migration, time-step signal to running runs.

**Explicitly out of scope** (owner)
- One-way delay and its "±" display — **Phase 2** (FEATURES 2.3.13). No SNTP check "before a run that uses one-way delay" is built.
- PTP/GPS — **Later**.
- Clock column UI — **PRP 17**; Settings Clock section, the Time server field and its save — **PRP 20**; status-strip text — **PRP 15**.
- Monitoring-driven peer evidence — **PRP 14** calls `ReportPeerEvidence` from its rollup loop (this PRP provides the hook and the run-side caller).
- The "Time step" badge evaluation itself — **PRP 04** (`TrustBadgeEvaluator`); this PRP supplies its input.
- `ClockStatusDto` / `ClockAnchorDto` shapes — **PRP 06** (already include the fields used here).
- Persisting the time-server override — **PRP 20** writes `Clock.TimeServerOverride`; this PRP reads it.

## 4. Context

### Design references
| What | Where |
| --- | --- |
| Product rules, statuses, defaults, pitfalls | `docs/FEATURES.md` 2.3.11, 2.3.12 |
| Normative maths and thresholds | `PRPs/ai_docs/measurement.md` M-19 (and M-8 for the split, M-16 for the badge) |
| Clock types and owners | `PRPs/ai_docs/contracts.md` § 3.4, § 5.1 (`ITimeSyncStatusSource`), § 5.3 (`IClockCheckService`…), § 8 row "Language-independent Windows time status + SNTP" |
| Wire fields | `PRPs/ai_docs/protocol.md` P-4.1 (`HelloAck.clock`, `PeerStatus.clock`, `Progress`), PRP 06 `ClockStatusDto`, `ClockAnchorDto` |
| Settings Clock section wording | `design/mockups/Settings.dc.html` lines 61–72: "Synced ±0.8 ms", "Windows source", "Last sync 09:31 (6 min ago)", "App's own check +0.3 ms ±0.5 ms at 09:30", "Cross-check with peers — Consistent with 2 of 2 reachable devices", "Time server to check against — time.example.lan (from Windows)", "Check now" |
| Devices table Clock cell | `design/mockups/Main.dc.html` lines 62, 72, 92: "±1.1 ms" (green), "Unverified" (amber) |
| Status strip | every full-window mockup: "Clock: synced ±0.8 ms" |
| Run detail host table | `design/mockups/RunDetail.dc.html` line 164: "Wired · no VPN client · clock ±0.8 ms" |

### Existing code to read first
| File | Why |
| --- | --- |
| `docs/spike-report.md` (PRP 01) | **Read first.** Which language-independent way of reading Windows' time status was proven, per OS build; SNTP result |
| `src/NetworkTester.Domain/Clock/ClockStatus.cs`, `ClockStatusKind.cs` (PRP 02) | Extended here |
| `src/NetworkTester.Domain/NetworkTesterDefaults.cs` (PRP 02) | Add the clock constants here, nowhere else |
| `src/NetworkTester.Domain/Latency/LatencyRaw.cs`, `DirectionalDelayAnalyzer.cs` (PRP 03) | Time-step split |
| `src/NetworkTester.Domain/Badges/BadgeInputs.cs` (PRP 04) | Time-step input |
| `src/NetworkTester.Engine/Timing/IMonotonicClock.cs` (PRP 09) | Monotonic ns |
| `src/NetworkTester.Engine/Runs/RunCoordinator.cs`, the `ITestSession`/`IResponderSession` implementations, `Peers/PeerLinkManager.cs`, `Peers/PeerDirectory.cs`, `Hosting/EngineHost.cs` (PRP 08) | Integration points |
| `src/NetworkTester.Engine/Control/ControlListener.cs` (PRP 07) | Where `HelloAck` is built |
| `src/NetworkTester.Protocol/Messages/ClockStatusDto.cs`, `ClockAnchorDto.cs`, `ProgressBody.cs` (PRP 06) | Wire shapes |
| `src/NetworkTester.Storage/Entities/ClockCheckEntity.cs`, `Stores/RunStore.cs` (PRP 05) | Store + run mapping |

### Library / API notes
- BCL `System.Net.Sockets.Socket` (UDP, connected), `Dns.GetHostAddressesAsync`, `BinaryPrimitives`.
- `TimeProvider` (wall clock + `Task.Delay(TimeSpan, TimeProvider, CancellationToken)`), `FakeTimeProvider` in tests.
  `Engine.Clock` is **not** on the measurement path, so the Task.Delay ban (Engine.Timing / Engine.Runners.*) does
  not apply; pass the `TimeProvider` anyway so tests are deterministic.
- RFC 4330 (SNTPv4): 48-byte packet; timestamps = seconds since 1900-01-01 (32 bits) + fraction (32 bits).
- `Microsoft.Win32.Registry` read-only, `System.Diagnostics.Process` (`w32tm.exe` under `Environment.SystemDirectory`)
  — only if the Spike chose them; both live in Platform.Windows only.

### Known gotchas
| # | What bites | Fix |
| --- | --- | --- |
| G1 | `w32tm /query /status` labels are **translated** ("Last Successful Sync Time" is "Letzte erfolgreiche Synchronisierungszeit" on German Windows) and "Local CMOS Clock" is a localised string. Parsing them breaks on every non-English PC. | Use only what `docs/spike-report.md` proved language-independent. Candidates: registry `HKLM\SYSTEM\CurrentControlSet\Services\W32Time\Parameters` `Type` (`NTP`/`NT5DS`/`AllSync`/`NoSync`) and `NtpServer` for configuration; `w32tm /query /source` (value only, no label) for the source name; numeric fields only. **Verify in Spike.** Not proven → `WindowsTimeStatus.Unknown` (contracts.md § 8). |
| G2 | `w32time` is a **trigger-start** service on workgroup PCs: it is often stopped and `w32tm /query` fails with 0x80070426. Workgroup Windows syncs **weekly** by default (`SpecialPollInterval` 604,800 s). | A stopped service is not an error: report what is known (`IsSyncing` from the configured `Type`, `LastSyncUtc` null). With the 2-hour rule such a PC reads Red with reason "Windows last synced the clock 3 days ago." — correct per FEATURES, flagged in § 8 Q1. |
| G3 | A wall-clock step between sending an SNTP request and receiving the reply corrupts T4 − T1. | T4 = T1 + monotonic elapsed (`IMonotonicClock`), never a second wall-clock read. |
| G4 | SNTP replies can be spoofed or stale; a kiss-of-death (stratum 0, `RATE`/`DENY`) must not be read as a time. | Accept a reply only if mode = 4, version 3 or 4, stratum 1–15, LI ≠ 3, transmit timestamp ≠ 0, **originate timestamp == the transmit timestamp we sent** (bytes 24..32 vs our 40..48), and delay ≥ 0. Kiss-of-death → failure "time server refused the query", no fast retry. |
| G5 | NTP era rollover (2036-02-07): a 32-bit seconds value with the top bit clear is era 1. | `NtpTimestamp.ToUnixNs`: seconds < 0x8000_0000 → add 2³² s. Test it. |
| G6 | Windows' own `w32time` client sends from UDP 123. | `SntpClient` binds an **ephemeral** local port, never 123. Outbound UDP 123 is normally allowed; no firewall rule is ever added. |
| G7 | A connected UDP socket gets `SocketException(ConnectionReset)` on receive after an ICMP port-unreachable. | Treat as "no answer from <server>"; this client socket is short-lived, `SIO_UDP_CONNRESET` handling is unnecessary. |
| G8 | Stopwatch/QPC is **not** affected by a wall-clock step, so the M-8 directional fit is not actually corrupted by one. M-8 and FEATURES 2.3.12 still require the split. | Implement the split as specified (cheap, conservative); do not argue it away. |
| G9 | Peer offset "from the fastest probes" over a long run: the fastest 10 % overall can cluster in one quiet minute and give no drift fit. | Take the fastest 10 % **per 10 s window** (lower envelope, like M-8), then fit. |
| G10 | Converting the responder's monotonic receive time to wall time with ONE anchor bakes the responder's 50 ppm crystal drift into the offset. | The responder sends a `clockAnchor` in **every** `Progress` (1 s); the initiator records a local anchor every second too; each sample uses the nearest anchor on each side. |
| G11 | Engine events fire on engine threads. | `Changed` / `TimeStepped` are documented as engine-thread events; view models marshal via `IUiDispatcher` (U-11). |
| G12 | `Run` is a positional record owned by PRP 02; adding positional parameters breaks every caller. | Add the new members as `init` properties with defaults. |

```
# NOT problems — do not defend against them:
#   - A slow divergence (50 ppm ≈ 13 s over 72 h, w32time slewing) is not a time step: the 60 s window absorbs it.
#   - SNTP to a domain controller works without admin.
```

## 5. Implementation blueprint

### Data model / contracts

```csharp
namespace NetworkTester.Domain.Clock;   // one file each

public sealed record WindowsTimeStatus(bool IsKnown, string? Source, DateTimeOffset? LastSyncUtc, bool IsSyncing, double? ErrorEstimateMs)
{
    public static WindowsTimeStatus Unknown { get; } = new(false, null, null, false, null);
}
public sealed record SntpMeasurement(string Server, double OffsetMs, double BoundMs, DateTimeOffset AtUtc);  // offset = server − this PC
public sealed record PeerOffsetEstimate(double OffsetMs, double BoundMs, double DriftPpm, int SampleCount);  // offset = peer clock − this clock

public readonly record struct ClockOffsetSample(long T1WallNs, long T2WallNs, long T3WallNs, long T4WallNs);
    // ns since 1970-01-01 UTC; T1/T4 on this device's wall clock, T2/T3 on the peer's

public static class PeerOffsetEstimator
{
    public static PeerOffsetEstimate? Estimate(ReadOnlySpan<ClockOffsetSample> samples);   // null when too few samples
}

public sealed record PeerClockEvidence(string PeerName, PeerOffsetEstimate Estimate, SntpMeasurement? PeerOwnCheck, DateTimeOffset AtUtc);
public sealed record CrossCheckOutcome(int Consistent, int Compared, string? WrongDeviceName, double? WrongByMs, string Text);
public sealed record ClockInputs(WindowsTimeStatus Windows, SntpMeasurement? OwnCheck, string? OwnCheckFailure,
    CrossCheckOutcome? CrossCheck, TimeStep? UnresolvedStep, string LocalName, string TimeServer, DateTimeOffset NowUtc);

public static class ClockStatusEvaluator
{
    public static ClockStatus Evaluate(ClockInputs inputs);
    public static CrossCheckOutcome CrossCheck(string localName, SntpMeasurement? ownCheck,
        IReadOnlyList<PeerClockEvidence> evidence, DateTimeOffset nowUtc);
    public static ClockStatus ForPeer(ClockStatus reportedByPeer, string peerName, CrossCheckOutcome localCrossCheck); // Red when the local evidence blames that peer
}

public sealed record TimeStep(DateTimeOffset AtUtc, long MonotonicNs, double StepMs);
public sealed class TimeStepDetector
{
    public TimeStepDetector(TimeSpan window, double thresholdMs);          // defaults from NetworkTesterDefaults: 60 s, 200 ms
    public TimeStep? Observe(DateTimeOffset wallUtc, long monotonicNs);   // call ~1 Hz; returns a step once
}
```

`ClockStatus` (PRP 02) — **extended** here (init properties, G12):
```csharp
public SntpMeasurement? OwnCheck { get; init; }                 // travels in ClockStatusDto.own*
public string ShortText => Kind switch { Synced => $"±{DisplayText.Ms(BoundMs!.Value)}", Unverified => "Unverified", OutOfSync => "Out of sync", _ => "—" };  // Devices table "±1.1 ms"
public string StripText => Kind switch { Synced => $"Clock: synced ±{…}", Unverified => "Clock: unverified", OutOfSync => "Clock: out of sync", _ => "Clock: not checked yet" }; // status strip
// DisplayText stays "Synced ±1.2 ms" / "Unverified" / "Out of sync"; Reason carries the explanation.
```
(`DisplayText.Ms` gives "1.1 ms"; `DisplayText.SignedMs` — "+0.3 ms" — is **added** to `DisplayText` by this PRP.)

`NetworkTesterDefaults` — add (one location): `ClockCheckInterval` 15 min, `ClockMaxSyncAge` 2 h,
`ClockMaxOffsetMs` 10, `TimeStepWindow` 60 s, `TimeStepThresholdMs` 200, `SntpTimeout` 1 s, `SntpAttempts` 3,
`SntpStaleAfter` 30 min, `PeerEvidenceMaxAge` 1 h, `PeerOffsetWindow` 10 s, `PeerOffsetFastestFraction` 0.10,
`PeerOffsetMinSamples` 20, `PeerOffsetMinKept` 5, `PeerOffsetMinSpanForDrift` 60 s.

Status rules (`ClockStatusEvaluator.Evaluate`, first match wins; texts exact):

| # | Condition | Kind | Reason |
| --- | --- | --- | --- |
| 1 | `UnresolvedStep` not null | OutOfSync | "The clock stepped by {StepMs as s/ms} at {hh:mm}." |
| 2 | `Windows.IsKnown && !Windows.IsSyncing` | OutOfSync | "Windows has no time source for this clock." |
| 3 | `Windows.IsKnown && (LastSyncUtc is null or now − LastSyncUtc > 2 h)` | OutOfSync | "Windows last synced the clock {age}." / "Windows has not synced the clock since it started." |
| 4 | `OwnCheck` fresh (≤ 30 min) and abs(`OffsetMs`) > 10 | OutOfSync | "This clock is off by {abs offset} against {server}." |
| 5 | `CrossCheck.WrongDeviceName` == local name (or "both") | OutOfSync | `CrossCheck.Text` ("Clock at HQ is wrong by about 40 ms" / "Clocks at HQ and Branch-02 disagree by about 40 ms") |
| 6 | `OwnCheck` missing or stale (unreachable) and Windows known + syncing + fresh | Unverified | "Windows says the clock is synced, but the app could not reach {server} to check." |
| 7 | `!Windows.IsKnown` and `OwnCheck` fresh, within ±10 ms | Unverified | "Windows' own sync status could not be read." |
| 8 | `!Windows.IsKnown` and no fresh `OwnCheck` | Unknown | "Not checked yet." |
| 9 | otherwise (Windows syncing, last sync ≤ 2 h, own |offset| ≤ 10 ms, cross-check consistent or unavailable) | Synced, `BoundMs = OwnCheck.BoundMs` | null |

Boundaries: exactly 2 h and exactly 10.0 ms are still Green (M-19 "≤").

Cross-check (`ClockStatusEvaluator.CrossCheck`) per peer with evidence ≤ 1 h old **and** both own checks fresh:
expected (peer − local) = `ownCheck.OffsetMs − peerOwnCheck.OffsetMs`; disagreement d = |estimate.OffsetMs −
expected|; tolerance = `estimate.BoundMs + ownCheck.BoundMs + peerOwnCheck.BoundMs`; consistent ⇔ d ≤ tolerance.
Blame (FEATURES: "Clock at Device B is wrong by about 40 ms"; § 8 Q2):
- ≥ 2 compared and inconsistent with **all** → the local clock: "Clock at {local} is wrong by about {median d, 0 dp} ms".
- otherwise each inconsistent peer is blamed (`ForPeer` turns that peer's displayed status Red with "Clock at {peer} is wrong by about {d} ms") — except with exactly one compared peer where **both** own checks are Green-grade: "Clocks at {local} and {peer} disagree by about {d} ms" → Red on both.
- Text when all consistent: "Consistent with {n} of {m} reachable devices"; no evidence: "No reachable devices to compare with yet".

```csharp
namespace NetworkTester.Engine.Clock;

public interface IClockCheckService
{
    ClockStatus Current { get; }
    ClockCheckDetails Details { get; }
    event EventHandler? Changed;                               // engine thread (G11)
    event EventHandler<TimeStepEventArgs>? TimeStepped;        // engine thread
    Task<ClockCheckDetails> CheckNowAsync(CancellationToken ct);   // Settings "Check now"
    void ReportPeerEvidence(DeviceId peerId, PeerClockEvidence evidence);   // RunCoordinator (here), MonitoringService (PRP 14)
    void ReportPeerOwnCheck(DeviceId peerId, string peerName, SntpMeasurement? check); // from HelloAck / PeerStatus
    ClockStatus StatusForPeer(DeviceId peerId, ClockStatus reportedByPeer);          // PeerDirectory builds PeerStatus.Clock with it
}
public sealed record ClockCheckDetails(ClockStatus Status, WindowsTimeStatus Windows, SntpMeasurement? OwnCheck,
    string? OwnCheckFailureText, string TimeServer, bool TimeServerFromWindows, CrossCheckOutcome CrossCheck, DateTimeOffset? CheckedUtc);
public sealed class TimeStepEventArgs(TimeStep step) : EventArgs { public TimeStep Step { get; } = step; }
public sealed record SntpQueryResult(SntpMeasurement? Measurement, string? FailureText);   // exactly one is set

public sealed class SntpClient(TimeProvider time, IMonotonicClock clock) : ISntpQuery
{
    internal int ServerPort { get; init; } = 123;              // tests point it at a loopback fake
    public Task<SntpQueryResult> QueryAsync(string server, CancellationToken ct);
}
internal interface ISntpQuery { Task<SntpQueryResult> QueryAsync(string server, CancellationToken ct); }   // test seam only

public sealed class ClockCheckService : IClockCheckService
{
    // ctor: TimeProvider, IMonotonicClock, ITimeSyncStatusSource, ISntpQuery, IClockCheckStore, ISettingsStore,
    //       ILocalDeviceName source (the local device name from IDeviceStore), ILogger<ClockCheckService>
    public Task RunAsync(CancellationToken ct);                // started by EngineHost; loops until ct
}
```

```csharp
namespace NetworkTester.Engine.Persistence;
public interface IClockCheckStore      // contracts.md § 5.2 signature, created here (PRP 05 Contract gap 1)
{
    Task AppendAsync(SntpMeasurement measurement, CancellationToken ct);
    Task<SntpMeasurement?> LatestAsync(CancellationToken ct);
}
```

`Run` (PRP 02) — **extended** (init properties): `ClockStatus? LocalClock`, `ClockStatus? PeerClock`,
`IReadOnlyList<TimeStep> TimeSteps` (default empty). `LatencyRaw` (PRP 03) is **not** extended: its existing
`IReadOnlyList<long> TimeStepsNs` (initiator monotonic ns) is what this PRP fills.

### Task list — in order

1. **READ** `docs/spike-report.md` § time status/SNTP. Write down which reading method is proven for which OS builds; if none, task 9 implements `Unknown` only.
2. **MODIFY** `src/NetworkTester.Domain/NetworkTesterDefaults.cs` — add the clock constants (§ 5).
3. **CREATE** `src/NetworkTester.Domain/Clock/WindowsTimeStatus.cs`, `SntpMeasurement.cs`, `PeerOffsetEstimate.cs`, `ClockOffsetSample.cs`, `PeerOffsetEstimator.cs`, `PeerClockEvidence.cs`, `CrossCheckOutcome.cs`, `ClockInputs.cs`, `ClockStatusEvaluator.cs`, `TimeStep.cs`, `TimeStepDetector.cs`.
4. **MODIFY** `src/NetworkTester.Domain/Clock/ClockStatus.cs` (OwnCheck, ShortText, StripText) and `Formatting/DisplayText.cs` (`SignedMs`).
5. **VERIFY** (no new field) that PRP 03's `DirectionalDelayAnalyzer` fits each segment between the entries of the existing `LatencyRaw.TimeStepsNs` separately (M-8); add the test, and **MODIFY** the analyser only if it does not split.
6. **MODIFY** `src/NetworkTester.Domain/Runs/Run.cs` (`LocalClock`, `PeerClock`, `TimeSteps`).
7. **CREATE** `src/NetworkTester.Engine/Persistence/IClockCheckStore.cs`; **CREATE** `src/NetworkTester.Storage/Stores/ClockCheckStore.cs` (µs ↔ ms: `OffsetUs = (long)Math.Round(OffsetMs * 1000)`); **MODIFY** `StorageServiceCollectionExtensions` to register it.
8. **MODIFY** `src/NetworkTester.Storage/Entities/RunEntity.cs` (+ `ClockJson` TEXT null) and `Stores/RunStore.cs` (map the three run members into `ClockJson`); **RUN** `dotnet tool run dotnet-ef migrations add AddRunClock -p src/NetworkTester.Storage -s src/NetworkTester.App -o Migrations`, then `dotnet format NetworkTester.sln`. Never edit the generated files.
9. **CREATE** `src/NetworkTester.Engine/Platform/ITimeSyncStatusSource.cs` (contract signature) and `src/NetworkTester.Platform.Windows/Clock/WindowsTimeSyncStatusSource.cs` (G1, G2). `ConfiguredTimeServer()`: `NtpServer` value → first space-separated entry with `,0x…` flags stripped; `NT5DS` → the source host name; `NoSync`/unknown → null. Register in the Windows platform registration extension.
10. **CREATE** `src/NetworkTester.Engine/Clock/ISntpQuery.cs` (internal), `SntpQueryResult.cs`, `NtpTimestamp.cs` (internal static), `SntpClient.cs`.
11. **CREATE** `src/NetworkTester.Engine/Clock/IClockCheckService.cs`, `ClockCheckDetails.cs`, `TimeStepEventArgs.cs`, `ClockStatusMapper.cs` (internal: `ClockStatus` ↔ `ClockStatusDto`), `ClockOffsetSampleBuilder.cs` (internal: echo samples + anchors → `ClockOffsetSample`s), `ClockCheckService.cs`.
12. **MODIFY** `src/NetworkTester.Engine/Hosting/EngineServiceCollectionExtensions.cs` — `SntpClient` as `ISntpQuery`, `ClockCheckService` Singleton as itself and `IClockCheckService`.
13. **MODIFY** `src/NetworkTester.Engine/Hosting/EngineHost.cs` — `StartAsync` starts `ClockCheckService.RunAsync(_stopping.Token)`; `StopAsync` cancels it within the 1 s close budget.
14. **MODIFY** `src/NetworkTester.Engine/Control/ControlListener.cs` (PRP 07) — `HelloAck.Clock = ClockStatusMapper.ToDto(clock.Current)`; on the dialling side, after `HelloAck`, `clock.ReportPeerOwnCheck(peerId, name, dto.Own…)`.
15. **MODIFY** `src/NetworkTester.Engine/Peers/PeerLinkManager.cs` (PRP 08) — send `PeerStatus` (debounced to ≤ 1 per 10 s) when `IClockCheckService.Changed` fires; on receiving `PeerStatus` call `ReportPeerOwnCheck`. **MODIFY** `PeerDirectory` so `PeerStatus.Clock = clock.StatusForPeer(peerId, reported)`.
16. **MODIFY** the PRP 08 `IResponderSession` implementation — `SendProgressAsync` fills `ClockAnchor` when null (one place, every responder `Progress`). **MODIFY** the PRP 08 `ITestSession` implementation — record a local anchor every second while the session lives and keep the peer anchors seen in `NextPeerProgressAsync` (internal lists).
17. **MODIFY** `src/NetworkTester.Engine/Runs/RunCoordinator.cs` (PRP 08) — (a) at run start subscribe to `TimeStepped`, record steps into the run and into the latency phase's existing `LatencyRaw.TimeStepsNs` (PRP 03; filled when the runner output's `ApplyTo` builds the raw), set the badge input `BadgeInputs` time-step flag (PRP 04 field); (b) after each `UdpEcho` phase build `ClockOffsetSample`s with `ClockOffsetSampleBuilder`, `PeerOffsetEstimator.Estimate`, and `ReportPeerEvidence`; (c) on save set `LocalClock = clock.Current`, `PeerClock = clock.StatusForPeer(...)`.
18. **CREATE** tests (§ 6); run the validation loop.

### Pseudocode for the non-obvious parts

```csharp
// PeerOffsetEstimator.Estimate
if (samples.Length < MinSamples) return null;
var kept = new List<(double t, double offset, double rtt)>();
foreach (window in samples grouped by floor((T1 − T1[0]) / 10 s))
{
    var valid = window.Select(s => (s, rtt: (s.T4 − s.T1) − (s.T3 − s.T2))).Where(x => x.rtt >= 0);
    int take = Math.Max(1, (int)Math.Ceiling(valid.Count() * 0.10));
    foreach (x in valid.OrderBy(x => x.rtt).Take(take))
        kept.Add((x.s.T1, ((x.s.T2 − x.s.T1) + (x.s.T3 − x.s.T4)) / 2.0, x.rtt));
}
if (kept.Count < MinKept) return null;
double bound = kept.Min(k => k.rtt) / 2;
if (span(kept.t) >= 60 s && windows >= 3) { (a, b) = LeastSquares(kept, x: t − tLast); offset = a; drift = b * 1e6; }
else { offset = Median(kept.offset); drift = 0; }
return new(offset / 1e6, bound / 1e6, drift, kept.Count);           // ns → ms

// ClockOffsetSampleBuilder (Engine, internal): per received small echo sample i
//   T1 = localWall(SendNs);  T4 = localWall(ReceiveNs)
//   R  = ResponderReceiveNs; T2 = peerWall(R); T3 = peerWall(R + TurnaroundNs)
//   localWall(m) = a.WallUtcNs + (m − a.MonotonicNs) with a = nearest local anchor (G10); peerWall likewise with peer anchors
//   no peer anchor in the run (older peer) → no samples, no evidence.

// TimeStepDetector.Observe
long delta = wallUtcNs − monotonicNs;                       // ns
drop history entries older than window (by monotonic)
foreach (h in history) if (abs(delta − h.delta) > threshold) { history.Clear(); history.Add((mono, delta)); return new TimeStep(wall, mono, (delta − h.delta) / 1e6); }
history.Add((mono, delta)); return null;
// 50 ppm drift → 3 ms per 60 s: never reaches 200 ms. A slew of 300 ms over 5 minutes → ≤ 60 ms per window: no step.

// SntpClient.QueryAsync(server)
addresses = IP literal ? [ip] : await Dns.GetHostAddressesAsync(server, ct)   (IPv4 first)  — DNS failure → "Could not find {server}."
best = null
repeat 3 times (stop early on kiss-of-death):
    using var s = new Socket(addr.AddressFamily, Dgram, Udp); s.Connect(new IPEndPoint(addr, ServerPort));
    Span<byte> req = stackalloc byte[48]; req[0] = 0x23;      // LI 0, VN 4, mode 3
    t1Wall = time.GetUtcNow(); t1Mono = clock.NowNs; write NtpTimestamp(t1Wall) at 40..48
    send; receive with a 1 s timeout (CancellationTokenSource(TimeSpan, time))
    t4Wall = t1Wall + (clock.NowNs − t1Mono)               // G3
    validate (G4); T2 = bytes 32..40, T3 = bytes 40..48 → Unix ns (G5)
    offset = ((T2 − T1) + (T3 − T4)) / 2;  delay = (T4 − T1) − (T3 − T2);  keep the attempt with the smallest delay ≥ 0
return best is null ? new(null, $"Could not reach {server} (UDP 123).") : new(new SntpMeasurement(server, offset ms, delay/2 ms, t1Wall), null)

// ClockCheckService.RunAsync
await CheckAsync(ct);                                       // first check at start
loop every 1 s (Task.Delay(1 s, time, ct)):
    step = _detector.Observe(time.GetUtcNow(), clock.NowNs);
    if (step is not null) { _unresolvedStep = step; Recompute(); TimeStepped?.Invoke(this, new(step)); schedule CheckAsync in 5 s }
    if (now ≥ _nextCheck) await CheckAsync(ct);             // every 15 min
CheckAsync: windows = source.Read(); server = settings[Clock.TimeServerOverride] ?? source.ConfiguredTimeServer() ?? windows.Source;
            server null → OwnCheckFailure "No time server is configured on this PC."
            result = await sntp.QueryAsync(server); if ok → store.AppendAsync; if ok and checked after _unresolvedStep → _unresolvedStep = null
            Recompute(): crossCheck = CrossCheck(local, own, evidence ≤ 1 h); Current = Evaluate(inputs) with { OwnCheck = own }
            raise Changed when Kind, Reason or rounded bound (0.1 ms) changed.
Exceptions inside a check are logged (Warning) and become the failure text — never thrown out of the loop.
```

### Integration points
| Concern | Change |
| --- | --- |
| DI | `AddNetworkTesterEngine`: `ISntpQuery` → `SntpClient`, `ClockCheckService` + `IClockCheckService`; Storage: `IClockCheckStore` → `ClockCheckStore`; Windows platform: `ITimeSyncStatusSource` → `WindowsTimeSyncStatusSource` |
| Migration | `dotnet tool run dotnet-ef migrations add AddRunClock -p src/NetworkTester.Storage -s src/NetworkTester.App -o Migrations` |
| Wire | `HelloAck.clock`, `PeerStatus.clock` (with `own*`), responder `Progress.clockAnchor` — all fields already in PRP 06 |
| UI (later) | PRP 15 status strip binds `Current.StripText`; PRP 17 binds `PeerStatus.Clock.ShortText` + `Kind`; PRP 20 binds `Details` + `CheckNowAsync`; PRP 18 host table "clock ±0.8 ms" from `HostMetricsSample.ClockText` (PRP 13 fills it from `Current`) |

## 6. Validation loop

### Level 1 — build & style
```bash
dotnet build NetworkTester.sln -warnaserror
dotnet format NetworkTester.sln --verify-no-changes
```

### Level 2 — unit tests

`tests/NetworkTester.Domain.Tests/Clock/` (pure, hand-built inputs):

| Test | Asserts |
| --- | --- |
| `Evaluate_WindowsNotSyncing_LocalCmos_IsRedOutOfSync` | Kind OutOfSync, reason "Windows has no time source for this clock." |
| `Evaluate_LastSyncOlderThanTwoHours_IsRed` | 2 h 1 min → OutOfSync with age text |
| `Evaluate_LastSyncExactlyTwoHours_IsGreen` | boundary |
| `Evaluate_SntpUnreachable_WindowsSynced_IsAmberUnverified` | Kind Unverified, reason names the server |
| `Evaluate_SntpStaleOver30Minutes_TreatedAsUnreachable` | — |
| `Evaluate_OwnOffsetAbove10ms_IsRed` / `Evaluate_OwnOffsetExactly10ms_IsGreen` | — |
| `Evaluate_AllGood_IsGreenWithOwnBound` | `DisplayText` "Synced ±0.5 ms", `ShortText` "±0.5 ms", `StripText` "Clock: synced ±0.5 ms" |
| `Evaluate_WindowsUnknown_SntpGood_IsAmberNeverGreen` | contracts.md § 8 |
| `Evaluate_UnresolvedTimeStep_IsRedEvenWhenAllElseGood` | — |
| `CrossCheck_OffsetsAgreeWithinBounds_ConsistentText` | "Consistent with 2 of 2 reachable devices" |
| `CrossCheck_PeerDisagreesBeyondBounds_RedNamingThePeer` | two peers, one 40 ms off → `ForPeer` Red "Clock at Branch-02 is wrong by about 40 ms"; local stays Green |
| `CrossCheck_LocalDisagreesWithAllPeers_RedNamingThisDevice` | "Clock at HQ is wrong by about 40 ms"; local `Evaluate` Red |
| `CrossCheck_OnePeerBothGreen_Disagree_RedOnBoth` | "Clocks at HQ and Branch-02 disagree by about 40 ms" |
| `CrossCheck_EvidenceOlderThanOneHour_Ignored` | "No reachable devices to compare with yet" |
| `PeerOffsetEstimator_SymmetricPathKnownOffset_RecoversOffsetWithinBound` | true offset 40 ms, 10 ms each way + random queueing ≥ 0 → |est − 40| ≤ 0.5 ms; bound ≈ 10 ms |
| `PeerOffsetEstimator_AsymmetricPath_BiasedByHalfTheAsymmetry` | 30 ms / 15 ms → offset = true + 7.5 ms (documents FEATURES pitfall); bound ≥ the bias |
| `PeerOffsetEstimator_FiftyPpmDriftOverOneHour_FitsDrift` | `DriftPpm` 50 ± 1 |
| `PeerOffsetEstimator_QueuedProbesInOneWindow_UsesFastestPerWindow` | (G9) |
| `PeerOffsetEstimator_TooFewSamples_ReturnsNull` | 19 samples → null |
| `PeerOffsetEstimator_NegativeRttSamples_Discarded` | — |
| `TimeStepDetector_FiftyPpmDriftFor72Hours_NoStep` | 259,200 one-second observations, none returned |
| `TimeStepDetector_ForwardJump250ms_ReportsOneStep` / `…_BackwardJump250ms_ReportsOneStep` | exactly one, `StepMs` ≈ ±250 |
| `TimeStepDetector_Jump150ms_NoStep` | — |
| `TimeStepDetector_SlewOf300msOverFiveMinutes_NoStep` | — |
| `DirectionalDelayAnalyzer_TimeStepMidRun_FitsEachSegment` | a synthetic offset jump at the step: variation p95 stays small (no false rise) |
| `ClockStatus_ShortAndStripTexts_PerKind` | Unverified/OutOfSync/Unknown texts |
| `DisplayText_SignedMs_FormatsSign` | "+0.3 ms", "−1.2 ms" (U+2212 per U-12 if PRP 02 uses it; else "-") |

`tests/NetworkTester.Engine.Tests/Clock/` (fakes + a loopback fake SNTP server from PRP 22's helpers):

| Test | Asserts |
| --- | --- |
| `SntpClient_LoopbackServerWithKnownOffset_MeasuresOffsetAndBound` | server clock = now + 25 ms → offset 25 ± 2 ms, bound > 0 |
| `SntpClient_OriginateMismatch_RejectedAsNoAnswer` | (G4) |
| `SntpClient_KissOfDeath_ReturnsRefusedWithoutRetry` | one request seen |
| `SntpClient_NoServer_TimesOutWithFailureText` | "Could not reach 127.0.0.1 (UDP 123)." (port shown as 123 even when the test port differs) |
| `SntpClient_StepDuringQuery_UsesMonotonicForT4` | fake `TimeProvider` jumps 5 s between send and receive → offset unaffected (G3) |
| `NtpTimestamp_Era1Value_ConvertsAfter2036` | (G5) |
| `ClockCheckService_FirstStart_ChecksOnceAndStores` | `IClockCheckStore.AppendAsync` called once |
| `ClockCheckService_Every15Minutes_ChecksAgain` | `FakeTimeProvider.Advance` 15 min → second query |
| `ClockCheckService_CheckNow_ReturnsFreshDetails` | — |
| `ClockCheckService_OverrideServer_IsUsed_AndTextSaysNotFromWindows` | `TimeServerFromWindows` false |
| `ClockCheckService_TimeStep_RaisesEventAndGoesRedUntilNextGoodCheck` | — |
| `ClockCheckService_PeerEvidenceBlamesPeer_StatusForPeerIsRed` | — |
| `ClockCheckService_CheckThrows_LoopSurvivesAndReportsFailure` | — |
| `ClockStatusMapper_RoundTripsThroughDto` | incl. own check |
| `ClockOffsetSampleBuilder_NearestAnchorsPerSide_ConvertsToWall` | (G10) |
| `RunCoordinator_TimeStepDuringRun_StoresStepAndSetsBadgeInput` (PRP 22 loopback harness, fake runners) | run's `TimeSteps` has one entry; badge input set |
| `ResponderSession_EveryProgress_CarriesClockAnchor` | — |
| `WindowsTimeSyncStatusSource_ParseNtpServerValue_StripsFlags` (Engine.Tests references Platform.Windows) | "time.example.lan,0x9 pool.example.lan" → "time.example.lan" |

`tests/NetworkTester.Storage.Tests`:

| Test | Asserts |
| --- | --- |
| `ClockCheckStore_AppendThenLatest_RoundTripsMicroseconds` | 0.3 ms → 300 µs → 0.3 ms |
| `RunStore_SaveRunWithClocks_RoundTripsClockJson` | — |
| `DbContext_Model_HasNoPendingModelChanges` (existing, must stay green after `AddRunClock`) | — |

```bash
dotnet test tests/NetworkTester.Domain.Tests -c Release
dotnet test tests/NetworkTester.Engine.Tests -c Release --filter "FullyQualifiedName~Clock"
dotnet test NetworkTester.sln -c Release
```

### Level 3 — run it
Two copies on two PCs (or one PC + a VM), paired:
- [ ] Status strip (PRP 15, or a log line until then) shows "Clock: synced ±x ms" within a minute of start on a domain-joined PC.
- [ ] Disconnect the network: after the next check the status is "Unverified" with the server named.
- [ ] Change the clock by 2 s by hand (admin `Set-Date`): within 2 s the status turns Red "The clock stepped by 2.0 s at hh:mm"; a run in progress shows the red badge.
- [ ] Run a Quick check: the other device's log shows its cross-check evidence for this device; `Runs.ClockJson` holds both statuses.
- [ ] On a non-English Windows (or with the display language switched), `WindowsTimeSyncStatusSource.Read()` still returns the same source and sync state.

## 7. Anti-patterns

- ❌ Don't parse translated `w32tm` labels (G1).
- ❌ Don't call `DateTime.Now`/`DateTimeOffset.UtcNow` — `TimeProvider` only; intervals from `IMonotonicClock`.
- ❌ Don't claim one-way delay or "the path is symmetric" anywhere — the cross-check can prove a clock wrong, never right (FEATURES pitfall).
- ❌ Don't let a peer's reported status override local evidence silently — `StatusForPeer` combines them.
- ❌ Don't recompute stored run clock statuses later (values are stored with the run, CLAUDE.md § Measurement).
- ❌ Don't bind local UDP 123; don't add a firewall rule; don't change Windows' time settings.
- ❌ Don't hand-write the `AddRunClock` migration.

## 8. Open questions

| # | Question | Blocking? | Default if unanswered |
| --- | --- | --- | --- |
| 1 | Workgroup Windows syncs weekly (G2), so the 2-hour rule makes most non-domain PCs Red although the own SNTP check may show a few ms offset. Should a fresh own check within ±10 ms override a stale Windows sync (→ Green or Amber)? | no — product decision | Follow FEATURES/M-19 as written (Red, reason "Windows last synced the clock 3 days ago."); revisit after the first field deployment |
| 2 | Who is blamed when exactly two devices disagree and both look healthy? | no | Red on both: "Clocks at HQ and Branch-02 disagree by about 40 ms" |
| 3 | How fresh must evidence be to count as "reachable devices"? | no | Peer evidence ≤ 1 h, own checks ≤ 30 min |
| 4 | Recheck after a time step. | no | One check 5 s after the step; the status stays Red until a good check later than the step |

## Contract gaps raised by this PRP

1. `contracts.md` § 5.3 lists `IMonotonicClock` as PRP 09's, but PRP 08's `ITestSession`/`IResponderSession` signatures already use it → move `IMonotonicClock` (interface) to PRP 08 (PRP 09 keeps `TimeProviderMonotonicClock`), and add `09` to this PRP's `depends_on` (done here).
2. New Domain types not in § 3.4: `ClockOffsetSample`, `PeerClockEvidence`, `CrossCheckOutcome`, `ClockInputs`, `TimeStep`; Engine: `TimeStepEventArgs`, `SntpQueryResult`; members: `WindowsTimeStatus.IsKnown` + `Unknown`, `ClockStatus.OwnCheck/ShortText/StripText`, `DisplayText.SignedMs`, `IClockCheckService` members (§ 5 — the contract names the interface without members).
3. `Run` has no clock fields although FEATURES says the status is "stored with each run" → `LocalClock`, `PeerClock`, `TimeSteps` (*Extended by 12*), column `Runs.ClockJson` via migration `AddRunClock`.
4. Closed: `LatencyRaw.TimeStepsNs` (PRP 03) already carries the time steps; this PRP fills it, no new field.
5. `IClockCheckStore` moves from PRP 05 to PRP 12 (see PRP 05 Contract gap 1).
6. `PeerStatus.Clock` is "the peer's status", but the cross-check can prove the peer wrong from this side → `IClockCheckService.StatusForPeer` decides what the Devices table shows.

## Deviations

Built 29 Nov 2026. `contracts.md` § 3.4, § 5.1 (`ITimeSyncStatusSource` "Built" note), § 5.3 (`IClockCheckService` row),
§ 6 (`Runs.ClockJson`) and § 8 were updated in the same piece of work.

1. **Spike method (task 1).** `docs/spike-report.md` § 6 proved, on en-GB Windows only: registry
   `W32Time\Parameters` `Type` / `NtpServer` and `W32TimeQueryNTPProviderStatus("NtpClient")` (struct sizes 24 / 56 B),
   with Time-Service event ids 35 / 37 as a fallback; SNTP 4/4. Non-English and CMOS-only PCs: Not run. Built: registry +
   the API, sizes checked before any field is read. **Not built: the event-log fallback** (it needs `EventLogReader` in
   Platform.Windows and `T:System.Diagnostics.EventLog` is banned there; not worth a ban exception for a fallback). So a
   stopped trigger-start w32time (0x80070426, G2) reads "known, no last sync" → Red "Windows has not synced the clock
   since it started." rather than "… 3 days ago." (both Red, § 8 Q1). An unknown `Type`, a missing export, any other
   API error or a struct-size mismatch → `WindowsTimeStatus.Unknown` (never better than Amber).
2. **Defaults.** `ClockCheckInterval`, `ClockMaxSyncAge`, `ClockMaxOffsetMs`, `TimeStepWindow` and `TimeStepThreshold`
   already existed (PRP 02); the PRP's `TimeStepThresholdMs` (double) was NOT added: `TimeStepDetector` takes
   `(TimeSpan window, TimeSpan threshold)` and has a parameterless constructor for the defaults. Added besides the PRP's
   list: `SntpPort` (123), `PeerOffsetMinWindowsForDrift` (3), `ClockRecheckAfterStep` (5 s, § 8 Q4),
   `ClockObserveInterval` (1 s), `PeerStatusMinInterval` (10 s, the PeerStatus debounce).
3. **`CrossCheckOutcome`** gained an init `BlamedPeers` (peer `DeviceId` → red reason, see 19e) and `static None`: the positional record
   could not say which peers are blamed. In the "two devices both look healthy" case (§ 8 Q2) `WrongDeviceName` is the
   local name and the peer is in `BlamedPeers`, both with "Clocks at HQ and Branch-02 disagree by about 40 ms".
4. **`ClockInputs`** gained an init `TimeZone` (default UTC): rule 1's "at hh:mm" needs a zone; the engine passes
   `TimeProvider.LocalTimeZone`.
5. **`DisplayText`** gained `MsWhole` ("about 40 ms") and `StepSize` ("250 ms", "2.0 s") besides `SignedMs`. `SignedMs`
   uses the ASCII "-" (PRP 02 uses no U+2212 anywhere) and reads "0.0 ms" for a value that rounds to zero.
6. **Texts the PRP did not give:** rule 6 with no server at all: "Windows says the clock is synced, but the app has no
   time server to check against."; no server: "No time server is configured on this PC." (as the PRP); DNS failure
   "Could not find {server}."; kiss-of-death "The time server {server} refused the query."; a throwing check "The clock
   check failed ({ExceptionType})." A reply whose |offset| exceeds one day is ignored (the Spike's rule).
7. **A failed check clears the own check** (instead of keeping the last good one until it is 30 min stale), so the
   status turns Unverified at the next check as Level 3 expects; only good checks are stored. At start the latest stored
   check seeds the status if still fresh, shown at once while the first query is out (19d; the only reader of
   `IClockCheckStore.LatestAsync` for now).
8. **No `EngineHost` change (task 13):** `ClockCheckService` is engine component 400 (the order `IEngineComponent`
   already reserved for the clock), so `EngineHost` starts it with the others and stops it in reverse within the 1 s
   budget. `RunAsync` stays public as the PRP specifies; `StartAsync` runs it.
9. **HelloAck (task 14)** is built in `LocalHelloFactory` (the listener only calls it), which now takes
   `IClockCheckService`. The dialling side's report of the peer's own check is in `ControlDialer` after a valid HelloAck
   for a pinned peer: one place for every purpose instead of each caller.
10. **Anchors (task 16):** `TestSession` records the peer's anchors in `DeliverProgress`, not `NextPeerProgressAsync`
    (the echo runner never reads Progress, so the PRP's place would have kept nothing), and takes a local anchor at
    construction and on every delivered Progress (≈ 1 s) instead of running its own timer. The shared helper is
    internal `Clock/ClockAnchors.Now`. `ResponderSession` takes `TimeProvider`.
11. **A peer's own check** off the wire is labelled with the peer's name as `Server` (the DTO does not carry the server)
    and is dropped when incomplete, negative-bounded, non-finite or beyond a day (`ClockStatusMapper.OwnCheckOf`).
12. **Run evidence:** every UdpEcho phase reports evidence (under load included: the fastest 10 % per window still sit
    on the envelope). A run in which this clock stepped reports none (its wall stamps are not one timeline). `PeerClock`
    saved with the run = `StatusForPeer(peer, the status in the run connection's HelloAck)`.
13. **`PeerDirectory`** builds `PeerStatus.Clock` with `StatusForPeer` from the last PeerStatus and also refreshes on
    `IClockCheckService.Changed` (the cross-check can turn a peer Red with no frame from it).
14. **Refactor:** the least-squares line moved from `DirectionalDelayAnalyzer` (private) to internal
    `Domain/Statistics/LinearFit` because `PeerOffsetEstimator` is its second user; behaviour unchanged (all PRP 03
    tests pass). Task 5: the analyser already splits at `LatencyRaw.TimeStepsNs`, nothing changed; the test
    `DirectionalDelayAnalyzer_TimeStepMidRun_FitsEachSegment` is in `Domain.Tests/Clock/ClockTimeStepSplitTests.cs`.
15. **Migration `AddRunClock`** made with `dotnet tool run dotnet-ef migrations add …` (Designer present). EF wrote a
    UTF-8 BOM into the migration, its Designer and the regenerated snapshot; `dotnet format` skips them
    (`generated_code`), so only the three BOM bytes were stripped, as PRP 05 Deviation 9 did. `ClockJson` holds
    `{ local, peer, steps }` (null when all are empty); the serialised `ClockStatus` also carries its computed text
    properties, which are ignored on read.
16. **Existing tests changed:** `DatabaseInitializer_SecondRun_IsIdempotent` hard-coded one migration; it now expects
    the number of migrations the assembly declares. `PeerLinkManagerTests` passes a `FakeClockCheckService`. The
    loopback harness and `TestDevice` register `FakeSntpQuery`, `FakeTimeSyncStatusSource` and
    `InMemoryClockCheckStore` before the real registrations (`TryAdd`), so no test sends a real SNTP query or reads this
    PC's time status; `SntpClient` tests use a loopback `FakeSntpServer`. The App composition test also resolves
    `IClockCheckStore`, `ITimeSyncStatusSource` and `IClockCheckService`.
17. **Level 3 on this PC (no second PC, no admin, no network change):** a throwaway console (scratchpad, not in the
    repo) ran the real `WindowsTimeSyncStatusSource` and `SntpClient`: Windows known, syncing, last sync within the last 2 h;
    SNTP to the configured server offset -28.9 ms ± 3.2 ms; status "Clock: out of sync", reason "This clock is off by
    28.9 ms against <server>." — correct by rule 4 (the Spike measured -51 to -145 ms on this PC too), so the
    "Clock: synced" line cannot be shown here. **Not done, needs a human or a second machine:** disconnecting the
    network, an admin `Set-Date` step (changing the system clock), a paired Quick check between two PCs (the loopback
    tests cover the wiring: `RunClockTests`), and a non-English display language.
18. **Test failure captured (not PRP 12 code), PRP 22:** in the first full Release run,
    `NetworkTester.Storage.Tests.Logging.DbLoggerTests.DbLogger_100kEntriesFrom8Threads_NeverBlocksOver1ms` failed:
    "Expected worst to be less than 50.0 because only a GC pause, never SQLite's busy wait (up to 30 s), may stretch one
    call, but found 50.1731 (difference of 0.17309999999999803)." (`[Trait Category Timing]`, Storage.Tests ran beside
    the Engine tests). PRP 12 adds no logging path; the worst single call exceeded the 50 ms bound by 0.17 ms under
    full-suite load. The next full Release run (build, format, test) passed with 0 failures (Engine 481 passed, 3
    skipped). Left for the PRP 05 / 22 owner: it is open, not dismissed. No Engine failure was seen in either full run,
    so PRP 07 Deviation 33 has nothing new.

19. **Review fixes (29 Nov 2026).**
    a. **`Changed` also fires** when a new own check replaces the old one (its `AtUtc` differs) and when the
       cross-check outcome changes (`CrossCheckOutcome.SameAs`: counts, wrong device, text, `BlamedPeers`). Before,
       a steadily Synced device never re-sent its own check after link-up, so after 30 min (`SntpStaleAfter`) a peer's
       cross-check silently left it out; and a blamed peer's Clock cell waited for the 10 s Devices refresh because
       the local status had not changed. The status log line is still written only when the status itself changes.
    b. **PeerStatus debounce on monotonic time** (`TimeProvider.GetTimestamp` / `GetElapsedTime`): on the wall clock a
       backward step of 1 h, the very change being sent, delayed the PeerStatus by ~1 h and swallowed every later
       change. Test `PeerLinkManager_WallClockSteppedBack_ClockStatusStillSentWithin10s`.
    c. **`SntpMeasurement.IsFreshAt` is bounded on both sides** (±30 min): a check stamped in the future (a peer's
       clock ahead, a hostile peer, or this clock stepped back) no longer counts as fresh indefinitely.
    d. **The stored check now seeds the status**: `SeedFromStoreAsync` reads Windows' view and recomputes, so a fresh
       stored check shows while the first SNTP query is out (before, the seed was overwritten before any recompute).
       Test `ClockCheckService_FreshStoredCheck_ShowsWhileFirstQueryIsOut`.
    e. **Blame keyed by `DeviceId`**: `PeerClockEvidence` gained a first positional `PeerId`, `BlamedPeers` is
       `DeviceId → reason` and `ForPeer` takes the peer's id, because device names are not unique. `ControlDialer`
       reports the HelloAck own check under the stored name (`DialRequest.DisplayName`), not the wire's `DeviceName`.
    f. **Kiss-of-death must echo the request**: the originate check now runs before the stratum-0 test, so a stale or
       forged stratum-0 datagram is Invalid (the client keeps listening) instead of ending the query.
    g. `[Trait("Category", "Timing")]` added to `SntpClient_LoopbackServerWithKnownOffset_MeasuresOffsetAndBound`,
       `SntpClient_StepDuringQuery_UsesMonotonicForT4` and `ClockCheckService_Stop_EndsTheLoopWithinOneSecond`
       (real sockets and wall-clock bounds).
