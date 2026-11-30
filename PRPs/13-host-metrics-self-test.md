---
id: 13-host-metrics-self-test
title: Host metrics on both devices, trust-badge inputs, self-test
status: done
depends_on: [04-domain-verdicts-badges-findings, 09-timing-udp-echo-connect, 10-tcp-throughput-under-load, 12-clock-check]
milestone: mvp
confidence: 6/10
---

# PRP 13 — Host metrics on both devices, trust-badge inputs, self-test

## 1. Goal

Make every result say whether the PCs, not the link, were the limit. At the end of this PRP both devices
sample their own host once per second for the whole of every run — CPU total and busiest core, the app's own
CPU, the network card the route to the peer uses (name, speed, duplex, in/out Mbit/s, errors, discards),
other traffic, system UDP receive drops and TCP retransmits, connection type (wired / Wi-Fi + signal / VPN
client adapter) and the clock text — through `IHostMetricsSource` and its Windows implementation. The
responder's samples travel in `Progress.host`; both series are stored in the run's `HostMetricsLocal` /
`HostMetricsPeer` chunks, shown live (`RunSample.HostSecond`, `RunSnapshot.LocalHost/PeerHost`) and summarised
in `RunSummary.Host`. At test time the coordinator fills every host-related `BadgeInputs` / `FindingsInput`
field (CPU-bound with the pacing thread exempt, NIC limit, host receive drops, adapter type, minimised /
locked, near instrument floor). `ISelfTestService` runs the real runners against this device's own
Responder on loopback (10 s echo at 1,000 pps batched, then 5 s TCP with 4 streams), computes the instrument
floor and "This PC can send", runs on first start and after an app or OS update, and keeps the result in
Settings.

**Definition of done**
- [x] `IHostMetricsSource` + `NicFacts` in `NetworkTester.Engine.Platform`, `WindowsHostMetricsSource` in
      `NetworkTester.Platform.Windows.Counters`, no admin needed, no performance-counter category names.
- [x] `HostMetricsSampler` samples once per second during every run on the initiator AND the responder; the
      responder's samples arrive at the initiator as `HostMetricsSample` (mapped from `HostMetricsDto`).
- [x] Both series stored (`SampleChunkKind.HostMetricsLocal`/`HostMetricsPeer`) and returned identically by
      `IRunQueries` (stored) and `IRunSession` (live).
- [x] `RunSummary.Host` (`HostMetricsSummary`) is filled for every run.
- [x] For each MVP host badge trigger of M-16 there is a test with fake counters that produces the
      `BadgeInputs` value PRP 04 turns into that badge: CPU-bound amber/red, pacing-thread exemption, Local NIC
      limit, Adapter type (Wi-Fi, TAP, WireGuard, AnyConnect), Host receive drops (both triggers), Near
      instrument floor, Minimised / locked.
- [x] `ISelfTestService.RunAsync` completes on a real PC in about 16 s and stores `SelfTest.LastJson`,
      `SelfTest.LastAppVersion`, `SelfTest.LastOsBuild` and one `ActivityKind.SelfTest` row; Stop (cancel) ends it
      within 1 s without storing a result.
- [x] The self-test runs by itself on first start and when the app version or OS build changed, never while a
      run is active.
- [x] The three `CLAUDE.md` validation commands pass.

## 2. Why

- "So you can tell a busy PC from a busy link" (`RunDetail.dc.html`, FEATURES 2.4 *Host metrics on both
  devices*). Without it a CPU-bound sender reads as a slow carrier, and "throughput above the NIC speed"
  destroys trust (FEATURES 2.3.7 pitfalls).
- The self-test gives the instrument floor every jitter figure is compared with (FEATURES 2.8 *Self-test and
  instrument floor*, M-21); Settings shows "Instrument floor RTT ±0.05 ms · scheduling p99 0.08 ms" and "This PC
  can send 2.3 Gbit/s (upper bound)" (`Settings.dc.html`).
- Unblocks PRP 18 ("Both devices, per second" table with sparklines), PRP 20 (Self-test and storage section,
  Run self-test), PRP 18 (Run self-test on the Devices toolbar) and the `HostLimit` / `OtherTraffic` /
  `AdapterInPath` findings of PRP 04.

## 3. Scope

**In scope**
- `IHostMetricsSource`, `NicFacts` (contract § 5.1) and the Windows implementation: per-core CPU from
  `NtQuerySystemInformation`, process CPU, `GetBestInterfaceEx` route lookup, `GetIfEntry2` counters and speed,
  duplex from `MSFT_NetAdapter` (WMI), `GetUdpStatisticsEx` / `GetTcpStatisticsEx`, Native Wifi signal,
  adapter classification (Wi-Fi / TAP / WireGuard / AnyConnect / other VPN).
- `HostMetricsSampler` (1 s, every run, both ends), other traffic = interface bytes − `TestTrafficMeter`
  (PRP 10) bytes, pacing-thread CPU (exempt from the CPU badge, counted as tool load).
- Responder: start sampling per run, send `Progress{host}`; initiator: map `HostMetricsDto` →
  `HostMetricsSample` (C-5), pair per second into `RunSample.HostSecond`, store both chunk kinds.
- `HostMetricsSummary` + its pure summariser in Domain.
- Filling host-related `BadgeInputs` / `FindingsInput` at test time.
- Minimised / locked tracking (engine side) for the informational badge.
- `ISelfTestService` / `SelfTestService` / `SelfTestResult`: loopback self-test, floor, "can send", due check,
  Settings persistence, Activity row.

**Explicitly out of scope** (owner in brackets)
- Badge levels, texts and the findings sentences ("Sender CPU-bound (one core 98 %)", "Neither PC was the
  limit: …", "HQ also carried 120 Mbit/s of other traffic during HQ → Branch-02") — **PRP 04**.
- The "Both devices, per second" table, sparklines — **PRP 18**; Settings Self-test and storage section and
  its Run self-test button — **PRP 20**; Devices toolbar Run self-test — **PRP 18** (contracts § 7).
- The clock text in the Connection row ("clock ±0.8 ms") — produced by **PRP 12**'s `ClockStatus.DisplayText`;
  this PRP only copies it into `HostMetricsSample.ClockText` each second.
- VM and power-plan badges — **Phase 2** (FEATURES 2.3.7). The self-test *reports* the power plan, nothing
  judges it.
- Router/switch counters for other PCs' traffic — **Later**.
- Monitoring (no host sampling outside runs) — **PRP 14**.

## 4. Context

### Design references
| What | Where |
| --- | --- |
| Types and owners | `PRPs/ai_docs/contracts.md` § 3.1 (`HostMetricsSample`, `ConnectionKind`, `RunSummary.Host`, `SampleChunkKind`), § 3.3 (`BadgeInputs`, `FindingsInput`), § 5.1 (`IHostMetricsSource`, `NicFacts`, `ILocalSystemInfo`), § 5.2 (`ISettingsStore`, `SettingKeys` `SelfTest.*`, `IActivityLog`), § 5.3 (`HostMetricsSampler`, `ISelfTestService`, `RunSample.HostSecond`, `RunSnapshot`) |
| Wire | `PRPs/ai_docs/protocol.md` P-4.1 `Progress.host` (`HostMetricsDto` mirrors `HostMetricsSample`), `Result.hostSummary`, P-6 `host-metrics-v1` |
| Rules | `PRPs/ai_docs/measurement.md` M-16 (badges), M-17 (`HostLimit`, `OtherTraffic`, `AdapterInPath`), M-20 (host rows and sources), M-21 (self-test, floor) |
| Feature text | `docs/FEATURES.md` 2.3.0 (pacing thread exempt), 2.3.7, 2.4 *Host metrics on both devices*, 2.8 *Self-test and instrument floor* |
| Screens fed | `design/mockups/RunDetail.dc.html` (host table rows: "CPU total · busiest core", "Network Tester's own CPU", "Network card · now in / out", "Other traffic on the PC", "Card errors · discards", "UDP receive drops · TCP retransmits", "Connection" — "Wired · no VPN client · clock ±0.8 ms"), `design/mockups/Settings.dc.html` ("Instrument floor", "This PC can send", "Last self-test … · all green", Run self-test) |

### Existing code to read first
| File | Why |
| --- | --- |
| `src/NetworkTester.Domain/HostMetrics/HostMetricsSample.cs`, `ConnectionKind.cs` (PRP 02) | The sample shape you fill (this PRP is its "13 fills it" extender). |
| `src/NetworkTester.Domain/Badges/BadgeInputs.cs`, `Findings/FindingsInput.cs` (PRP 04) | Exactly which host fields the evaluators read — fill those, add none silently. |
| `src/NetworkTester.Engine/Runs/RunCoordinator.cs`, `RunSnapshot.cs`, `SampleChunkCodec.cs` (PRP 08) | Where samples are paired, stored, and where badge inputs are built. |
| `src/NetworkTester.Engine/Sessions/ResponderSessionHost.cs` (PRP 08) | Responder-side start/stop of sampling per run, and how `Progress` is sent on the run's control connection. |
| `src/NetworkTester.Engine/HostMetrics/TestTrafficMeter.cs` (PRP 10) | Test bytes for "other traffic". |
| `src/NetworkTester.Engine/Runners/UdpEcho/UdpEchoRunner.cs`, `TcpThroughput/ThroughputSender.cs` (PRPs 09/10) | Named dedicated threads ("nt-echo-send", "nt-tput-send") whose CPU is the pacing load. |
| `src/NetworkTester.Engine/Sessions/SessionTable.cs`, `HeavyLease.cs` (PRP 08) | The self-test arms a loopback session and takes the heavy lease for its TCP part. |
| `src/NetworkTester.Engine/Platform/ILocalSystemInfo.cs` (PRP 05) | `OsBuild` for the due check. |
| `docs/spike-report.md` | Anything about Native Wifi / location permission and WMI availability. |

### Library / API notes
- `NtQuerySystemInformation(SystemProcessorPerformanceInformation = 8, SYSTEM_PROCESSOR_PERFORMANCE_INFORMATION[n])`
  (ntdll) → per logical processor `IdleTime`, `KernelTime` (**includes idle**), `UserTime`. Busy % of core i =
  1 − Δidle / (Δkernel + Δuser). No localisation, no admin, no package.
- `GetProcessTimes(GetCurrentProcess())` (or a cached `Process` + `Refresh()` + `TotalProcessorTime`) for the
  app's own CPU; `GetThreadTimes(GetCurrentThread())` from the pacing thread for its own CPU.
- `GetBestInterfaceEx(sockaddr*, out uint ifIndex)` (iphlpapi) → egress interface for the peer;
  `GetIfEntry2(ref MIB_IF_ROW2)` → `InOctets`, `OutOctets`, `InErrors`, `OutErrors`, `InDiscards`,
  `OutDiscards`, `ReceiveLinkSpeed`, `TransmitLinkSpeed` (bit/s), `Type` (IF_TYPE_*), `PhysicalMediumType`,
  `Description`, `Alias`, `InterfaceGuid`, `TunnelType`.
- `GetUdpStatisticsEx(ref MIB_UDPSTATS, AF_INET / AF_INET6)` → `dwInErrors` (receive drops incl. buffer
  overflow); `GetTcpStatisticsEx(ref MIB_TCPSTATS, AF_INET / AF_INET6)` → `dwRetransSegs`, `dwOutSegs`. Sum both
  families; deltas only. Counters are 32-bit and wrap — use unchecked uint subtraction.
- Native Wifi: `WlanOpenHandle(2, …)`, `WlanQueryInterface(…, wlan_intf_opcode_current_connection, …)` →
  `wlanAssociationAttributes.wlanSignalQuality` (0–100), `WlanFreeMemory`, `WlanCloseHandle`.
- Duplex: CIM `MSFT_NetAdapter` in `root\StandardCimv2`, property `FullDuplex` (bool), matched by
  `InterfaceIndex` — via `System.Management` (pinned by PRP 00).
- Session locked: `WTSQuerySessionInformationW(WTS_CURRENT_SERVER_HANDLE, WTS_CURRENT_SESSION, WTSSessionInfoEx)`
  → `WTSINFOEX_LEVEL1.SessionFlags == WTS_SESSIONSTATE_LOCK (0)`; polled once per second, no window handle.
  Implemented ONCE in `src/NetworkTester.Platform.Windows/Power/SessionLockState.cs` (internal, this PRP creates it):
  `bool IsLocked()` (the WTS query; no package, no window). `IHostMetricsSource.IsSessionLocked()` calls it here, and
  PRP 14's `PowerEventsSource` confirms every `SessionSwitch` notification with the same `IsLocked()` before raising
  Locked/Unlocked — one source for one fact (contracts § 5.1).
- `PeriodicTimer(TimeSpan.FromSeconds(1), TimeProvider)` is fine in `Engine.HostMetrics` / `Engine.SelfTest`
  (not a measurement-path namespace; PRP 22's ban covers `Engine.Timing` and `Engine.Runners.*` only).

### Known gotchas
| # | What bites | Fix |
| --- | --- | --- |
| G1 | `PerformanceCounter("Processor", …)` uses category names that are **localised** on non-English Windows, needs the `System.Diagnostics.PerformanceCounter` package and is slow to first value. | `NtQuerySystemInformation` class 8 (no names). Never `PerformanceCounter`. |
| G2 | `KernelTime` in `SYSTEM_PROCESSOR_PERFORMANCE_INFORMATION` already includes `IdleTime`; treating them as disjoint makes every core read ~100 % idle-adjusted wrong. | busy = (Δkernel + Δuser − Δidle) / (Δkernel + Δuser). Unit-test the arithmetic on hand-built deltas. |
| G3 | Class 8 returns the processors of the caller's **processor group** only (≤ 64); a > 64-core box shows a subset. | Acceptable for the MVP (record in the log once); verify in Spike if such a PC is in the fleet. |
| G4 | Process CPU % "of one machine" — `TotalProcessorTime` delta / wall time is % of ONE core. | Own CPU % = Δprocess / (Δwall × logical processor count) × 100 (M-20 "all cores = 100 %"). |
| G5 | The pacing threads spin by design (FEATURES 2.3.0); their core shows near 100 % and would fire the CPU-bound badge on every run. | Each pacing thread reads `GetThreadTimes(GetCurrentThread())` once per second into `PacingCpuMeter`; the sampler reports `PacingCpuPct`; the badge input is busiest core − pacing % of one core, floored at the second-busiest core (approximation: the spinning thread's core is the busiest one). Counted as tool load (own CPU unchanged). |
| G6 | `GetIfEntry2` octets include link-layer headers; the app counts payload bytes. "Other traffic" goes positive by the overhead alone (~3 % for TCP, up to 40 % for 72 B probes). | Add per-packet overhead estimates when the meter records bytes (UDP: +28/+48 IP+UDP +14 Ethernet per datagram; TCP: +40 per MSS + 14), floor other traffic at 0. The finding threshold (≥ 10 % of rate or ≥ 10 Mbit/s, M-17) absorbs the residue. |
| G7 | `ReceiveLinkSpeed` of virtual, teamed or VPN adapters is nominal (often 10 Gbit/s or 100 Gbit/s). | Report it; NIC limit badge is an upper bound only (M-20); `VpnAdapterInPath` explains it. |
| G8 | Windows 11 24H2+ may require **location permission** before `WlanQueryInterface(current_connection)` returns data (`ERROR_ACCESS_DENIED`). | Signal = null when denied; connection still `WiFi` from the medium type. Never prompt. Verify in Spike. |
| G9 | Adapter type: `IF_TYPE_PROP_VIRTUAL (53)` covers Hyper-V switches AND VPN clients; descriptions are driver strings ("TAP-Windows Adapter V9", "WireGuard Tunnel", "Cisco AnyConnect Secure Mobility Client Virtual Miniport Adapter", "Cisco Secure Client …"). | Pure `AdapterClassifier` over (`Type`, `PhysicalMediumType`, `TunnelType`, `Description`): Wi-Fi = medium `Native802_11` or `IF_TYPE_IEEE80211 (71)`; VPN = description contains TAP-Windows / WireGuard / AnyConnect / Secure Client / OpenVPN / Fortinet / GlobalProtect / "PANGP" (case-insensitive) or `Type == IF_TYPE_TUNNEL (131)` / `PPP (23)`; else Wired for Ethernet, Unknown otherwise. Table-driven tests. |
| G10 | `GetBestInterfaceEx` needs a `sockaddr` the right size per family; passing an `IPEndPoint`'s serialised `SocketAddress` buffer works. | Build from `new IPEndPoint(peer, 0).Serialize()` once per run (not hot). |
| G11 | Two consecutive samples less than ~0.5 s apart give noisy % (scheduler jitter of the 1 s tick under load). | Divide deltas by the measured interval (monotonic ns), not by 1 s. |
| G12 | WMI (`MSFT_NetAdapter`) can take 100–500 ms and occasionally hangs when the WMI service is busy. | Read duplex once per run in `DescribeRouteTo`, on a pool thread with a 2 s timeout; null when it times out. Never inside the 1 s sample. |
| G13 | The self-test on 127.0.0.1 fails when the data port is bound to a specific interface address (Settings > Interface). | Target `127.0.0.1` when bound to Any, otherwise the bound address (still the local stack; say so in the result's `Target`). |
| G14 | Running the self-test while a peer tests this device perturbs both. | Refuse to start while a run is active or a heavy lease is held; during the TCP part hold this device's heavy lease (peers get `busy` with detail "self-test"); light peer sessions may still run (P-9.4) — record `PeerSessionsDuringTest` so the floor can be distrusted. |
| G15 | `SelfTestResult` serialised with `System.Text.Json` into `SelfTest.LastJson`: value tuples serialise as `{}` (fields), and a renamed property silently loses the stored value. | Records with properties only (`NicSpeed` record, no tuples); a round-trip test with a frozen JSON sample. |
| G16 | The self-test's TCP part has no link to protect, but `LimitPolicy` would clamp it to the 100 Mbit/s unknown-link cap. | It arms the loopback session directly (in-process, `SessionTable` seam) with a spec of 100,000 Mbit/s and 4 streams; this bypass exists only for 127.0.0.1 / the own bound address and is asserted by a test. |

## 5. Implementation blueprint

### Data model / contracts

```csharp
namespace NetworkTester.Engine.Platform;          // contracts.md § 5.1, plus C-G10..C-G12 additions

public interface IHostMetricsSource
{
    NicFacts DescribeRouteTo(IPAddress peer);                                       // once per run
    HostMetricsSample Sample(NicFacts nic, long testBytesIn, long testBytesOut);    // once per second
    bool IsSessionLocked();                                                         // gap C-G12
}
public sealed record NicFacts(string InterfaceId, string Name, long SpeedBps, bool? FullDuplex,
    ConnectionKind Connection, bool VpnAdapterInPath, int? WifiSignalPct);

public interface IThreadCpuTime { long CurrentThreadCpuNs(); }                      // gap C-G10
```
`ILocalSystemInfo` (PRP 05) gains `string PowerPlanName { get; }` (gap C-G11): known scheme GUIDs → "Balanced",
"High performance", "Power saver", "Ultimate Performance"; else `PowerReadFriendlyName`.

```csharp
namespace NetworkTester.Domain.HostMetrics;      // gap C-G13: not listed in contracts § 3.1 although RunSummary uses it

public sealed record HostSideSummary(string DeviceName, double MaxBusiestCorePct, double MaxBusiestCoreExPacingPct,
    double MaxOwnCpuPct, string NicName, long NicSpeedBps, bool? FullDuplex, double MaxNicLoadPct,
    long NicErrors, long NicDiscards, long UdpReceiveDrops, double TcpRetransmitPct,
    double MaxOtherTrafficBps, ConnectionKind Connection, int? MinWifiSignalPct, bool VpnAdapterInPath);
public sealed record HostMetricsSummary(HostSideSummary Local, HostSideSummary? Peer);
public static class HostMetricsSummarizer
{
    public static HostMetricsSummary Summarize(IReadOnlyList<HostMetricsSample> local,
        IReadOnlyList<HostMetricsSample> peer, string localName, string peerName);
}
```
`HostMetricsSample` gains `double? PacingCpuPct = null` (gap C-G14; null = unknown, e.g. a peer on an older build) — extended here per its "13 fills it" row;
`HostMetricsDto` (PRP 06) gains the same member (unknown members are ignored by older peers, P-3).

```csharp
namespace NetworkTester.Engine.HostMetrics;

public sealed class HostMetricsSampler
{
    public HostMetricsSampler(IHostMetricsSource source, PacingCpuMeter pacing, InteractiveStateTracker interactive,
        TimeProvider timeProvider, IMonotonicClock clock, ILogger<HostMetricsSampler> logger);
    // Starts 1 s sampling for one run; each sample goes to onSample (engine thread). Dispose stops it.
    public IAsyncDisposable Start(RunId runId, IPAddress peer, TestTrafficMeter traffic,
        Func<ClockStatus> clockText, Action<HostMetricsSample> onSample);
}

public sealed class PacingCpuMeter                   // pacing threads report their own CPU once per second
{
    public PacingCpuMeter(IThreadCpuTime threadCpu, IMonotonicClock clock);
    public void ReportFromCurrentThread(string threadName);   // called by nt-echo-send / nt-tput-send loops
    public double TakePercentOfOneCore();                     // since the last call, summed over pacing threads
}

public sealed class InteractiveStateTracker          // gap C-G12
{
    public void ReportMinimised(bool minimised);              // App (PRP 15 shell) calls on WindowState changes
    public bool WasMinimisedOrLockedSince(long sinceNs, out bool minimised, out bool locked);
    internal void PollLocked(bool locked, long nowNs);        // the sampler polls IHostMetricsSource.IsSessionLocked
}

namespace NetworkTester.Engine.SelfTest;

public interface ISelfTestService
{
    SelfTestResult? Last { get; }
    bool IsRunning { get; }
    event EventHandler? Changed;                              // engine thread
    Task<SelfTestResult?> RunAsync(string startedBy, CancellationToken ct);   // null when cancelled (Stop)
    Task RunIfDueAsync(CancellationToken ct);                 // first start, app version or OS build changed
}

public sealed record NicSpeed(string Name, long SpeedBps);
public sealed record SelfTestResult(
    DateTimeOffset AtUtc, string AppVersion, string OsBuild, string Target,
    double LoopbackRttP99Ms, double LoopbackJitterMeanMs, double SchedulingErrorP99Ms, double FloorMs,
    double MaxTcpMbps, int UdpPpsAchieved, long UdpLost, string PowerPlan, string AutoTuningLevel,
    IReadOnlyList<NicSpeed> NicSpeeds, Level Level, IReadOnlyList<string> Issues, int PeerSessionsDuringTest);

public sealed class SelfTestService : ISelfTestService
{
    public SelfTestService([FromKeyedServices(TestKind.UdpEcho)] ITestRunner echoRunner,
        [FromKeyedServices(TestKind.UdpEcho)] ITestResponder echoResponder,
        [FromKeyedServices(TestKind.TcpThroughput)] ITestRunner tputRunner,
        [FromKeyedServices(TestKind.TcpThroughput)] ITestResponder tputResponder,
        SessionTable sessions, HeavyLease heavyLease, IRunCoordinator runs, ISettingsStore settings,
        IActivityLog activity, ILocalSystemInfo system, ITcpSettingsInfo tcp, IMonotonicClock clock,
        TimeProvider timeProvider, IOptions<EngineOptions> options, ILogger<SelfTestService> logger);
}
```
Internal: `LoopbackTestSession : ITestSession` and `LoopbackResponderSession : IResponderSession` (in-process
pair joined by a `Channel<ProgressBody>` and a result `TaskCompletionSource`), in `Engine/SelfTest/`.

Windows (`src/NetworkTester.Platform.Windows/`): `Counters/WindowsHostMetricsSource.cs`,
`Counters/ProcessorTimesReader.cs`, `Counters/ThreadCpuTime.cs`, `Network/InterfaceCounters.cs`,
`Network/IpStatisticsReader.cs`, `Network/AdapterClassifier.cs` (pure, public for tests or `InternalsVisibleTo`),
`Network/WlanSignalReader.cs`, `Network/AdapterDuplexReader.cs`, `Interop/HostMetricsNativeMethods.cs`.

### Task list — in order

1. **READ** `BadgeInputs`/`FindingsInput` (PRP 04) and list every host field; that list is this PRP's output.
2. **CREATE** `src/NetworkTester.Engine/Platform/IHostMetricsSource.cs`, `NicFacts.cs`, `IThreadCpuTime.cs`.
3. **MODIFY** `src/NetworkTester.Engine/Platform/ILocalSystemInfo.cs` (+ PRP 05's Windows implementation): add
   `PowerPlanName` (C-G11).
4. **MODIFY** `src/NetworkTester.Domain/HostMetrics/HostMetricsSample.cs`: add `double? PacingCpuPct = null` as the
   LAST positional member, so every existing call site still compiles (C-G14);
   **MODIFY** `src/NetworkTester.Protocol/Messages/HostMetricsDto.cs` the same way (`double? PacingCpuPct = null`,
   omitted on write when null, so an old peer's `Progress` without the field reads as null — "unknown", never 0)
   and its golden frame twin (a protocol change: regenerate the `Progress` golden only through PRP 06's opt-in test
   and note it under *Deviations*). The badge input builder treats null as 0 % pacing.
5. **CREATE** `src/NetworkTester.Domain/HostMetrics/HostSideSummary.cs`, `HostMetricsSummary.cs`,
   `HostMetricsSummarizer.cs` (C-G13) + Domain tests.
6. **CREATE** the Windows implementation files (above), including `Power/SessionLockState.cs` (shared with PRP 14);
   register them in `AddNetworkTesterWindowsPlatform` (PRP 05's extension).
7. **CREATE** `src/NetworkTester.Engine/HostMetrics/PacingCpuMeter.cs`, `InteractiveStateTracker.cs`,
   `HostMetricsSampler.cs`; **MODIFY** PRP 09/10 pacing loops to call
   `PacingCpuMeter.ReportFromCurrentThread` once per second (they already have a once-per-second branch).
8. **MODIFY** `src/NetworkTester.Engine/Runs/RunCoordinator.cs` (PRP 08):
   - at run start: `DescribeRouteTo(peer)`, start the sampler with the run's `TestTrafficMeter`;
   - per second: pair the local sample with the peer's latest (`Progress.host` → `HostMetricsSample` mapping in
     Engine, C-5) → `progress.Report(new RunSample.HostSecond(local, peer))`; append to the snapshot lists;
   - store both series as `HostMetricsLocal` / `HostMetricsPeer` chunks (hourly, PRP 08 codec — extend the codec
     for `HostMetricsSample` if PRP 08 left these kinds unimplemented);
   - at each test's end: fill `BadgeInputs` host fields (both sides' per-second series for the measuring phase,
     busiest core ex-pacing, NIC speed both ends and goodput, UDP drop deltas, responder received vs initiator
     sent, adapter facts, minimised/locked from `InteractiveStateTracker`, self-test floor from
     `ISelfTestService.Last`) and `FindingsInput` host fields; at run end `RunSummary.Host`.
9. **MODIFY** `src/NetworkTester.Engine/Sessions/ResponderSessionHost.cs` (PRP 08): on the first
   `TestRequest` of a `RunId` start a sampler towards the initiator's IP; send `Progress{second, host}` on the
   run's control connection each second; stop at `ResultAck`, `Stop`, connection close or dead-man; store the
   responder's own copy (`HostMetricsLocal` = its samples, `HostMetricsPeer` = the initiator's if PRP 08 forwards
   them — default: the responder stores only its own series, §8 Q2). Put `hostSummary` in each `Result`.
10. **CREATE** `src/NetworkTester.Engine/SelfTest/` files: `ISelfTestService.cs`, `SelfTestResult.cs`,
    `NicSpeed.cs`, `SelfTestService.cs`, `LoopbackTestSession.cs`, `LoopbackResponderSession.cs`.
    Sequence: refuse if busy (G14) → echo 10 s at 1,000 pps, 72 B, no large probes, fixed schedule (batched by
    PRP 09's scheduler) → take heavy lease → TCP forward 5 s, 4 streams, omit 1 s (§8 Q4), 100,000 Mbit/s (G16)
    → release lease → compute: RTT p99 and jitter mean via `LatencyAnalyzer`, scheduling error p99 from
    `ScheduleDriftStats`, floor = max(jitter mean, scheduling p99) (M-21), max TCP Mbit/s via
    `ThroughputAnalyzer`, pps achieved = received / 10 s, power plan, auto-tuning level, NIC speeds
    (`NetworkInterface.GetAllNetworkInterfaces()` — BCL, Up, non-loopback), `Level` = worst of the schedule-drift
    rule (M-16 thresholds), loopback loss > 0 (amber), pps achieved < 95 % (amber) → `Issues` texts.
    Persist `SelfTest.LastJson`, `SelfTest.LastAppVersion` (assembly informational version),
    `SelfTest.LastOsBuild` (`ILocalSystemInfo.OsBuild`); Activity row `SelfTest` ("Self-test", outcome level).
11. **MODIFY** `src/NetworkTester.Engine/Hosting/EngineServiceCollectionExtensions.cs`: singletons
    `HostMetricsSampler`, `PacingCpuMeter`, `InteractiveStateTracker`, `ISelfTestService → SelfTestService`;
    capability `host-metrics-v1`.
12. **MODIFY** `src/NetworkTester.Engine/Hosting/EngineHost.cs`: after the Responder is listening, start
    `RunIfDueAsync` in the background (after a 10 s settle; `Task.Delay` is allowed here — not a measurement
    namespace); log and swallow nothing — a failed self-test is logged with its exception and leaves `Last`
    unchanged.
13. **MODIFY** the App only if PRP 15 is already done: in the shell's window-state handling call
    `InteractiveStateTracker.ReportMinimised` (one line, through the view model or the existing `StateChanged`
    handler). If PRP 15 is not done, leave it and add the item to PRP 15's open work in *Deviations*.
14. **CREATE** tests (§6). Run §6 until green; fill *Deviations*.

### Pseudocode for the non-obvious parts

**One sample (Windows).**
```csharp
public HostMetricsSample Sample(NicFacts nic, long testBytesIn, long testBytesOut)
{
    long now = _clock.NowNs(); double dt = (now - _lastNs) / 1e9;
    var cores = _cpu.ReadDeltas();                                  // per-core busy % (G2)
    double total = cores.Average(), busiest = cores.Max();
    double own = _process.DeltaCpuSeconds() / (dt * cores.Length) * 100;      // G4
    var row = _if.Read(nic.InterfaceId);                            // GetIfEntry2
    double inBps = (row.InOctets - _last.InOctets) * 8 / dt, outBps = (row.OutOctets - _last.OutOctets) * 8 / dt;
    double testBps = (testBytesIn - _lastTestIn + testBytesOut - _lastTestOut) * 8 / dt;   // includes G6 overhead
    double other = Math.Max(0, inBps + outBps - testBps);
    var (udpDrops, retransPct) = _ip.ReadDeltas();                 // both families, uint wrap-safe
    return new HostMetricsSample(UtcTicks: _time.GetUtcNow().UtcTicks, CpuTotalPct: total, BusiestCorePct: busiest,
        OwnCpuPct: own, NicName: nic.Name, NicSpeedBps: nic.SpeedBps, FullDuplex: nic.FullDuplex,
        InBps: inBps, OutBps: outBps, OtherTrafficBps: other, NicErrors: Δerrors, NicDiscards: Δdiscards,
        UdpReceiveDrops: udpDrops, TcpRetransmitPct: retransPct, Connection: nic.Connection,
        WifiSignalPct: _wlan.Signal(nic), VpnAdapterInPath: nic.VpnAdapterInPath, ClockText: "", PacingCpuPct: 0);
    // the sampler sets ClockText (PRP 12's ClockStatus.DisplayText) and PacingCpuPct (PacingCpuMeter) — `with` expression
}
```
(Positional names above follow PRP 02's record; use its actual parameter order.)

### Integration points
| Concern | Change |
| --- | --- |
| DI (engine) | step 11; (platform) step 6 |
| Coordinator / responder host | steps 8, 9 |
| Wire | `HostMetricsDto.PacingCpuPct` — step 4 |
| Settings | `SelfTest.LastJson`, `SelfTest.LastAppVersion`, `SelfTest.LastOsBuild` (existing `SettingKeys`) |
| Activity | `ActivityKind.SelfTest` |
| Storage | `HostMetricsLocal` / `HostMetricsPeer` chunks; no migration |
| App | `InteractiveStateTracker.ReportMinimised` from the shell — step 13 |

## 6. Validation loop

### Level 1 — build & style
```bash
dotnet build NetworkTester.sln -warnaserror
dotnet format NetworkTester.sln --verify-no-changes
```

### Level 2 — unit tests
Domain: `tests/NetworkTester.Domain.Tests/HostMetrics/`; Engine and Windows: `tests/NetworkTester.Engine.Tests/`.
Badge tests feed fake `IHostMetricsSource` series through the coordinator's input builder and assert the
`BadgeInputs` / evaluator output from PRP 04 (one test per trigger).

| Test | Asserts |
| --- | --- |
| `HostMetricsSummarizerTests.Summarize_TwoSides_TakesMaximaAndDeltas` | Max busiest core, max NIC load %, summed drop deltas. |
| `HostMetricsSummarizerTests.Summarize_NoPeerSamples_PeerNull` | Older peer without `host-metrics-v1`. |
| `ProcessorTimesReaderTests.BusyPercent_KernelIncludesIdle_ComputedCorrectly` | G2 arithmetic on hand-built deltas (pure helper). |
| `AdapterClassifierTests.Classify_KnownAdapters_ReturnExpectedKind` | Table: Ethernet → Wired; Native802_11 → WiFi; "TAP-Windows Adapter V9" → Vpn; "WireGuard Tunnel" → Vpn; "Cisco AnyConnect … Virtual Miniport" → Vpn; Hyper-V vEthernet → Wired (virtual, not VPN). |
| `IpStatisticsReaderTests.Delta_CounterWrapped_IsSmallPositive` | uint wrap. |
| `HostMetricsSamplerTests.Start_FakeSource_SamplesOncePerSecondUntilDisposed` | `FakeTimeProvider` advanced 5 s → 5 samples, then none. |
| `HostMetricsSamplerTests.OtherTraffic_InterfaceMinusTestBytes_NeverNegative` | Test bytes > interface bytes → 0. |
| `HostMetricsSamplerTests.ClockText_CopiedFromClockStatusEachSecond` | PRP 12 text present. |
| `BadgeInputTests.BusiestCore90For4s_CpuBoundAmber` | → PRP 04 amber "Sender CPU-bound…" input. |
| `BadgeInputTests.BusiestCore97For3s_CpuBoundRed` | red ≥ 95 %. |
| `BadgeInputTests.BusiestCore99ButPacingThread95_NotCpuBound` | Pacing exemption (G5). |
| `BadgeInputTests.BusiestCore90For2s_NotCpuBound` | Needs ≥ 3 s. |
| `BadgeInputTests.PeerSideCpuBound_BadgeOnPeerSide` | `Side = Peer`. |
| `BadgeInputTests.Goodput95PercentOfNic_LocalNicLimitRed` | NIC limit (≥ 94 %). |
| `BadgeInputTests.WifiAdapter_AdapterTypeAmber` / `..._VpnAdapter_AdapterTypeAmber` | Adapter badge inputs. |
| `BadgeInputTests.UdpReceiveDropsRose_HostReceiveDrops` | First trigger. |
| `BadgeInputTests.ResponderReceivedMoreThanInitiatorSent_HostReceiveDrops` | Second trigger. |
| `BadgeInputTests.JitterWithinTwiceFloor_NearInstrumentFloor` | Floor from a fake `ISelfTestService.Last`. |
| `BadgeInputTests.NoSelfTestYet_NearFloorNotJudged` | No badge, no crash. |
| `BadgeInputTests.MinimisedDuringRun_InformationalGreen` / `..._LockedDuringRun_InformationalGreen` | `InteractiveStateTracker`. |
| `RunCoordinatorHostTests.Run_PeerProgressHost_StoredAsPeerChunkAndInSnapshot` | Both chunk kinds; `IRunQueries` returns the same lists as live. |
| `ResponderHostMetricsTests.FirstTestRequestOfRun_StartsSampling_StopsAtResultAck` | Responder side. |
| `HostMetricsLoopbackTests.QuickCheck_TwoEngines_HostSecondsHaveLocalAndPeer` | `[Timing]` — loopback; peer samples present every second (±1). |
| `WindowsHostMetricsSourceTests.DescribeRouteTo_Loopback_ReturnsAnInterface` | Real API smoke; no exception; speed ≥ 0. |
| `WindowsHostMetricsSourceTests.Sample_TwiceOneSecondApart_PercentagesInRange` | `[Timing]`: 0 ≤ CPU ≤ 100, bytes ≥ 0. |
| `SelfTestResultJsonTests.RoundTrip_FrozenSample_EqualAfterDeserialise` | G15. |
| `SelfTestServiceTests.RunAsync_WhileRunActive_Refused` | G14. |
| `SelfTestServiceTests.RunAsync_FakeRunners_FloorIsMaxOfJitterAndSchedulingError` | M-21. |
| `SelfTestServiceTests.RunAsync_Cancelled_ReturnsNullStoresNothingWithinOneSecond` | Stop. |
| `SelfTestServiceTests.RunAsync_Completed_StoresThreeSettingsAndOneActivityRow` | Settings keys + Activity. |
| `SelfTestServiceTests.RunIfDue_SameVersionAndOs_DoesNotRun` / `..._OsBuildChanged_Runs` / `..._NoPreviousResult_Runs` | Due check. |
| `SelfTestServiceTests.TcpPart_ArmsOnlyLoopbackOrOwnAddress` | G16 bypass bounded. |
| `SelfTestLoopbackTests.RunAsync_RealRunners_CompletesWithPositiveThroughputAndPps` | `[Timing]` ≈ 16 s smoke: floor > 0, MaxTcpMbps > 0, UdpPpsAchieved > 900. |

```bash
dotnet test tests/NetworkTester.Domain.Tests/NetworkTester.Domain.Tests.csproj -c Release
dotnet test tests/NetworkTester.Engine.Tests/NetworkTester.Engine.Tests.csproj -c Release
dotnet test NetworkTester.sln -c Release
```

### Level 3 — run it
- [ ] Delete `SelfTest.*` rows from a throwaway copy's `data\` (or start from a fresh folder): the self-test runs
      ~10 s after start; `SelfTest.LastJson` holds a floor in the 0.01–0.5 ms range on a normal PC.
- [ ] Two PCs, Quick check: per-second host samples for both PCs are stored; on a Wi-Fi PC the Connection reads
      Wi-Fi with a signal (or null signal on 24H2 without location access — G8).
- [ ] Run a CPU burner (`stress`-style loop on all cores) on B during a throughput run: B's busiest core is high,
      the CPU-bound badge input fires for the peer side.
- [ ] Copy a large file over the same NIC during a throughput run: other traffic shows it.
- [ ] Nothing new appears outside the folder (no performance-counter registration, no WMI subscription).

## 7. Anti-patterns

- ❌ Don't use `PerformanceCounter` or any localised counter path (G1).
- ❌ Don't sample on a measurement thread or with a measurement thread's priority — the sampler is ordinary
  background work.
- ❌ Don't send `HostMetricsDto` into Domain or view models — map to `HostMetricsSample` at the Engine boundary.
- ❌ Don't judge badges here — fill inputs; PRP 04 decides levels and words.
- ❌ Don't let the self-test go through `LimitPolicy` for a real peer, and don't let its bypass work for any
  address but loopback / the own bound address.
- ❌ Don't prompt the user for location permission or elevate for any counter.
- ❌ Don't write the self-test result anywhere but the Settings table.

## 8. Open questions

| # | Question | Blocking? | Default if unanswered |
| --- | --- | --- | --- |
| 1 | Is the self-test stored as a `Run` (ProfileKind.SelfTest) with a Run detail screen? | no | No: there is no peer; the result lives in `SelfTest.LastJson` + one Activity row; progress via `ISelfTestService.Changed` (PRP 20 shows it). |
| 2 | Does the responder's stored copy of a run include the initiator's host series? | no | No — it stores its own series only; the initiator's copy holds both. Revisit if Activity/Run detail on the responder must show both. |
| 3 | CPU-bound exemption: subtract the pacing thread from the busiest core or report it separately? | no | Report `PacingCpuPct` separately and compute busiest-core-ex-pacing in the input builder (G5); PRP 04 reads that field; null (old peer) counts as 0 %. |
| 4 | Self-test TCP omit period: the 2 s production omit leaves 3 s of a 5 s test. | no | 1 s omit on loopback (no slow start worth excluding); stated in the result. |
| 5 | "Last self-test … · all green" — what is "all green"? | no | `Level == Green` (no drift, no loopback loss, pps ≥ 95 % of 1,000); PRP 20 formats it. |
| 6 | Settings mockup says "Instrument floor"; FEATURES 2.3.0 says "Measurement floor". | no | UI wording is PRP 20's decision; the engine field is `FloorMs`. |

## Deviations

Built 29 Nov 2026. Contracts updated in `PRPs/ai_docs/contracts.md` (§ 3.1 `HostMetricsSample`, § 3.5, § 5.1, § 5.3,
`SampleChunkCodec`, `TestTrafficMeter`, component orders).

1. **Busiest core ex-pacing (§8 Q3, G5).** `HostMetricsSample` gains `PacingCpuPct` (last positional member, C-G14) and
   a computed `BusiestCoreExPacingPct` = max(busiest − pacing, `CpuTotalPct`). G5 says "floored at the second-busiest
   core", but a sample carries no second-busiest core; the total (the mean over cores, never above the second-busiest
   when one core is pegged) is the floor instead, so no wire field was added. `BusiestCorePct` stays the measured value
   (the old doc comment said it already excluded pacing; corrected). The input builder (`Engine/HostMetrics/HostBadgeInputs`)
   hands PRP 04 the series with `BusiestCorePct` replaced by the ex-pacing value, for badges AND findings, so the CPU
   badge and the "Sender CPU-bound" finding read the same seconds; stored and live series keep the measured value.
2. **`PacingCpuMeter.TakePercentOfOneCore()` became `CurrentPercentOfOneCore()`**: a taking (consuming) read would split
   the figure between two samplers running at once (this device initiating one run while serving another). It is the
   sum of the latest per-second rate of each pacing thread that reported within 2 s.
3. **`SelfTestService` takes `IOptionsMonitor<EngineOptions>`**, not `IOptions<EngineOptions>`: the options are loaded
   from the database at engine start (contracts § 5.3 "never in a constructor"), so `IOptions.Value` would be stale.
4. **The automatic self-test is engine component 600** (`SelfTestService` implements the internal `IEngineComponent`)
   instead of a change to `EngineHost` (task 12): components start after the Responder is bound, which is the order the
   task asks for, and stop with the engine, without adding a dependency to `EngineHost`'s constructor. The 10 s settle
   is `Task.Delay(…, TimeProvider)`; while a run is active it retries every minute (`SelfTestBusyRetry`). A failed
   self-test is logged with its exception and `Last` is left as it was. `SettleDelay` is internal so the loopback
   harness can switch the automatic run off (`LoopbackOptions.SelfTestSettleDelay`, infinite by default: otherwise a
   self-test would start inside other tests' runs after 10 s).
5. **Peer host samples are kept as they arrive** (`RunSession.OnPeerProgress`), not only when paired: `RunSample.HostSecond`
   still carries (local, the peer's latest unpaired) once a second, but the pump adds only the local half, so a peer
   second that arrives between two local ticks is never lost or stored twice. A peer sample is wire input: it is
   accepted only when plausible (`HostSampleValidation`: percentages 0–101, counters ≥ 0, text ≤ 256 chars, a defined
   connection kind) and at most one per 0.5 s.
6. **Responder (task 9, §8 Q2 default).** One sampler per served run, from its first `TestRequest` (after `TestAccept`)
   to `ResultAck`, `Stop`, the dead-man or the connection's end; a run whose sampling stopped starts again on its next
   `TestRequest`. Each sample goes out as `Progress{second, host, clockAnchor}` (the anchor every responder Progress
   carries, M-19). The copy stores its own series only (`HostMetricsLocal` chunks + `Summary.Host` with `Peer` null),
   through the new `ResponderRunRecorder.AddHostAsync`, before the outcome is saved. `Result.hostSummary` is the
   responder's latest second (the whole series already went out in Progress).
7. **Busy flags:** while mapping the peer's Progress, `RunSession` now also sets the existing
   `BadgeInputs.ResponderReportedBusy` from `responder.busy` / `cpuShort` (nothing filled it before), and
   `ResponderReceived` from each echo test's report (`HostBadgeInputs.WithResponderReceived`).
8. **Host inputs are filled when the run ends** (where `TrustBadgeEvaluator` already runs), not "at each test's end":
   badges are evaluated once per run, so filling them earlier would change nothing.
9. **G6 overhead:** the estimates are added where the meter is fed (`WireOverhead`: 42 B per UDP datagram, IPv4
   assumed because an `EchoSample` does not record its family; 54 B per 1,460 B TCP segment). The echo RESPONDER does
   not add its echoes to the meter (it never did, PRP 10): on the responder "other traffic" includes the echo traffic
   (≈ 1.1 Mbit/s at 1,000 pps), well under the 10 Mbit/s finding floor. TCP ACKs in the reverse direction are not
   estimated either.
10. **Host chunks:** `PacingCpuPct` is stored as a trailing section after the samples (format version stays 1; a chunk
    written before reads with every pacing value null, tested). The in-process `ResponderReport` chunk keeps
    `HostSummary` without pacing (nothing reads it back). The hourly chunk builder moved from `RunSession` into
    `Runs/HostMetricsChunks` (second user: the responder recorder).
11. **Protocol change:** `HostMetricsDto.PacingCpuPct` (`double? = null`, omitted when null). The golden `Host` gained
    `PacingCpuPct: 3.5` and the goldens were regenerated through PRP 06's opt-in regenerator (un-skipped for one run,
    skipped again): only `Progress` and `Result` (`.bin` + `.json`) changed. `ProtocolVersions` unchanged (an older peer
    ignores the member, P-3). New `HostMetricsDtoTests` pin the mirror with `HostMetricsSample` and the omit-when-null rule.
12. **`NicFacts.None`** (static, the no-route value) and **`NicFacts.InterfaceId`** = the interface index as text; the
    card speed is max(receive, transmit) link speed (G7: nominal for virtual cards; 0 when unknown).
13. **Concurrent sampling in the Windows source:** several runs may sample at once, so system-wide figures (CPU, own CPU,
    UDP drops, TCP retransmits) are re-read at most every 0.5 s (a sooner call reuses them) and each card keeps its own
    previous counters. The sampler does one priming read after `DescribeRouteTo`, so the first second's deltas start
    then. A counter that goes backwards (card reset) counts 0, never a wrapped huge value.
14. **Self-test details.** Echo: 10 s at 1,000 pps, 72 B, no large probes, no warm-up, fixed schedule, late threshold
    500 ms (`SelfTestEchoLateThreshold`: the default 3 s would add 2.5 s of waiting on loopback). TCP: forward,
    100,000 Mbit/s (`SelfTestThroughputRateMbps`), 1 s omit (§8 Q4), 4 streams, under this device's heavy lease held as
    `BusyInfo("self-test", <device>)`. Each part is armed in `SessionTable` with `ProfileKind.SelfTest`, peer
    `default(DeviceId)` and source = the target; `IsSelfTarget` refuses anything but loopback / the bound address (G16).
    `MaxTcpMbps` = the goodput after the omit (the "upper bound"). `UdpPpsAchieved` = echoes received / 10 s.
    `PeerSessionsDuringTest` = the most light sessions seen before or after the echo part. Issues: "Schedule drift: N%
    sent late" (M-16 thresholds), "Loopback lost N of M probes", "UDP reached N of 1,000 pps", "No echo came back on
    loopback" (red), "The loopback TCP test did not run". Activity row: event "Self-test", devices = this device,
    started by the caller ("Network Tester" when automatic), outcome "All green" or the first issue (tone Warn / Error).
    New defaults in `NetworkTesterDefaults`: `SelfTestEchoLateThreshold`, `SelfTestThroughputOmit`,
    `SelfTestThroughputRateMbps`, `SelfTestSettleDelay`, `SelfTestBusyRetry`, `SelfTestMinPpsFraction`,
    `HostSampleInterval`, `NicDuplexTimeout`.
15. **Runner constructors:** `UdpEchoRunner`, `TcpThroughputRunner` and `TcpThroughputResponder` take `PacingCpuMeter`
    after `TestTrafficMeter` (and the internal `EchoProbeStream` / `ThroughputSender`). PRP 14 reuses `EchoProbeStream`
    and must pass it. The echo send loop reports once at start and then about once a second (one extra clock read per
    batch); the hot-path allocation tests still measure 0 B.
16. **Task 13 (App) not done: PRP 15 is not built.** Open work for PRP 15: in the shell's window-state handling call
    `InteractiveStateTracker.ReportMinimised(WindowState == Minimized)` (one line); until then only "locked" can raise
    the "Minimised / locked" badge.
17. **Test harness:** `LoopbackEngine` registers a scripted `FakeHostMetricsSource` (a busy test PC would otherwise raise
    CPU badges in other tests' runs); the real Windows source has its own tests (`WindowsHostMetricsSourceTests`, incl. a
    `MIB_IF_ROW2` layout check: 1,352 B). New fakes: `FakeHostMetricsSource`, `FakeRunCoordinator`; helpers
    `EchoOutputs`, `InMemorySettingsStore.Values`. `BadgeInputTests.WifiAdapter_VpnAdapter_AdapterTypeAmber` and
    `MinimisedDuringRun_LockedDuringRun_InformationalGreen` are the PRP's `…_VpnAdapter_…` / `…_LockedDuringRun_…`
    rows. `RunCoordinatorHostTests.Run_PeerProgressHost_StoredAsPeerChunkAndInSnapshot` lives in class
    `HostMetricsLoopbackTests` (it needs the loopback pair that class sets up). A source scan
    `Code_NoPerformanceCounter_InSource` (App.Tests) enforces G1.
18. **Spike report:** it has no Native Wifi / location-permission or `MSFT_NetAdapter` rows; G8 (signal null when
    refused) and G12 (2 s cap) are handled in code but not proven on a Wi-Fi PC or a busy WMI service here.
19. **Level 3 on this PC (no second PC).** Not launched as the GUI app: starting a fresh copy that listens on every
    address would raise Windows' firewall prompt for a new exe, a system dialog that is the user's to answer. Done
    instead with the real engine, real runners and responders on this PC (`SelfTestLoopbackTests`): the self-test took
    17.1 s with floor 0.306 ms (in the expected 0.01–0.5 ms range; RTT p99 0.22 ms, jitter mean 0.026 ms, scheduling
    error p99 0.306 ms), 14,232 Mbit/s loopback TCP, 1,000 pps, 0 lost, power plan "Balanced", level Green; and the
    automatic run after the settle delay with no previous result (`EngineStart_NoPreviousResult_SelfTestRunsByItself…`).
    The auto-tuning level read "unknown" in that test host (PRP 09's `WindowsTcpSettingsInfo` WMI read; not changed
    here). **Needs a second PC / a human:** the two-PC Quick check with per-second samples of both PCs, the Wi-Fi
    signal (G8), the CPU burner on B during a throughput run, the large file copy showing as other traffic, and the
    "nothing outside the folder" check of a real run (no performance counter is used and WMI is only queried, never
    subscribed, by construction).
20. **Review fixes (29 Nov 2026).**
    - **Session lock read the wrong field.** `WTSINFOEXW`'s union is 8-byte aligned (`WTSINFOEX_LEVEL1_W` holds
      LARGE_INTEGERs), so `SessionFlags` is at offset 16, not 12; offset 12 is `SessionState`, and `WTSActive` (0) equals
      `WTS_SESSIONSTATE_LOCK` (0), so every unlocked desktop read as locked and every real run would have raised
      "Minimised / locked". `SessionLockState` now reads the declared `WtsInfoEx` / `WtsInfoExLevel1W` structs; tests pin
      the layout (232 B, union at 8, flags at 16) and read this process's own session id through it.
    - **Responder copy after a dead-man.** `ResponderRunRecorder.AddHostAsync` took only the first hand-over of a run's
      series; the seconds sampled after a dead-man restart were sent in Progress but never stored. Each hand-over of the
      longer series now re-summarises it and rewrites the chunks from the hour of the first new second (upserted by
      index, so none is stored twice); a shorter or equal series changes nothing.
    - **G11 first tick.** A tick that fell due while the route was described (WMI up to 2 s) came right after the priming
      read; the sampler now skips a first tick less than half an interval after it.
    - **Concurrent samplers' counts.** The Windows source shared one previous UDP/TCP read and one previous card read per
      interface, so two runs sampled at once each got only part of their seconds' drops, errors and discards. Each
      caller (keyed by its own `NicFacts` instance; a no-route answer is a fresh copy of `None`) now keeps its own previous
      raw counters; the system-wide re-read is still shared within 0.5 s. `IpStatisticsReader` keeps no previous read.
    - **Self-test.** Bound to `::` it targets `::1` (that socket is IPv6 only) and `IsSelfTarget` refuses the unspecified
      addresses; a Stop waits (within the 1 s budget) for the responder half to end before its MACs are disposed and the
      key zeroed; once measured the result is stored with no cancellation, whole or not at all; an unreadable
      `SelfTest.LastJson` makes the self-test due; loading `Last` at engine start raises `Changed`.
    - **Tests.** The cancellation test and the automatic-run test carry `[Trait("Category", "Timing")]`; the automatic
      run waits up to 40 s (a real self-test took 17 s). The `IHostMetricsSource` doc now states the concurrent contract.
    - **Storage timing test.** A full run in review failed `DbLogger_100kEntriesFrom8Threads_NeverBlocksOver1ms` once
      (worst call 55.7 ms against 50 ms) beside Engine.Tests' CPU-saturating loopback tests; recorded and bounded in
      PRP 05 Deviation 16.
    - **Engine failure in the fixer's first full run** (trx kept): `SessionTableTests.SessionTable_TryGetArmed_DoesNotAllocate`
      found 5,352 B on the test thread; recorded under PRP 07 Deviation 33 and fixed there (warm-up pass, no OSR).
