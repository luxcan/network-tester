---
id: 08-engine-host-responder
title: Engine host — responder, sessions, caps, leases, runs, peer links
status: done
depends_on: [04-domain-verdicts-badges-findings, 05-storage-sqlite, 06-protocol-wire, 07-identity-tls-pairing]
milestone: mvp
confidence: 7/10
---

# PRP 08 — Engine host — responder, sessions, caps, leases, runs, peer links

## 1. Goal

Turn the authenticated control channel of PRP 07 into a working engine. At the end of this PRP the Generic Host
starts an `EngineHost` that loads `EngineOptions` from the Settings table, loads the identity, recovers orphaned
runs, binds the Responder (reporting "port in use" / "reserved by Windows (excluded range)" with a suggested
port), keeps one long-lived peer link per paired peer (Ping heartbeat, `AddressAnnounce`, `PeerStatus`, `Bye`),
and stops within 1 s on app close, sending `Stop{appClosing}` and `Bye{appClosing}`. The Responder admits
`TestRequest`s through `LimitPolicy.Grant`, the heavy lease, the light-session cap and the "one Latency run per
pair" rule, arms data-port sessions, runs a dead-man and records its copy of every run. The Initiator side runs a
`RunPlan` as a suite of `ITestRunner`s under one `RunId` on one control connection, both ends recording it,
Stop ending it within 1 s with the partial kept. Live runs and stored runs produce the same `RunSnapshot`.
Samples are stored as hourly Brotli chunks. **No real test runner ships here** (PRPs 09–11); every behaviour is
proved with a fake `ITestRunner`/`ITestResponder` pair on the loopback harness PRP 22 specifies and **this PRP
builds** (task 8).

**Definition of done**
- [x] `IEngineHost`/`EngineHost` start the engine from the Generic Host (`IHostedService`) and
      `StopAsync(EngineStopReason.AppClosing, …)` returns within 1 s with `Stop` sent on every run connection
      and `Bye{appClosing}` on every peer link (`EngineHost_StopAppClosing_SendsStopAndByeWithinOneSecond`).
- [x] An app close mid-run ends the run as Stop does and BOTH ends record "Stopped: app closed at <device> ·
      partial" with the partial kept (FEATURES 2.4): `RunCoordinator_PeerSendsStopAppClosing_RunEndsStoppedAppClosedAtPeerPartial`,
      `EngineHost_StopAppClosingDuringRun_LocalRunSavedStoppedAppClosedAtThisDevice`,
      `ResponderSessionHost_InitiatorStopAppClosing_ResponderCopyStoppedAppClosedAtInitiator`. "Failed: app closed at
      hh:mm" is only for a crash or reboot (orphan recovery).
- [x] `ResponderStatus` reports `IsListening` + endpoint + since, or `PortInUse` / `ExcludedRange` /
      `AddressUnavailable` with a `SuggestedPort` that binds and lies outside every excluded range.
- [x] `EngineOptions` are built from the Settings table over `NetworkTesterDefaults` and validated with
      `IValidateOptions<EngineOptions>`; invalid stored values fall back to defaults with a logged warning,
      never a crash.
- [x] `ResponderSessionHost` answers `TestRequest` with `TestAccept` (granted spec, token, MAC key, reasons) or
      `TestReject` (busy with who/until, notAllowed, limitExceeded, unknownKind, disabled), arms the session
      **before** `TestAccept`, enforces the heavy lease (granted + 10 s, one per device), ≤ 8 light sessions, one
      Latency run per pair, and the dead-man (granted + 5 s after `Start`).
- [x] `RunCoordinator` runs every phase of a `RunPlan` from `ProfilePlanner` in order on one `test` connection,
      concurrent specs of a phase concurrently, acquires leases in ascending `DeviceId` order, and records the run
      on both ends with one `RunId`; `IRunSession.StopAsync` ends within 1 s and the stored run is
      "Stopped by a.lee at 0:14 · partial".
- [x] `IRunCoordinator.PreflightAsync` returns granted values and the responder's reasons without arming
      anything or loading the link (`TestRequest{preflight: true}`).
- [x] `IRunQueries.LoadSnapshotAsync` of a finished run equals the last live `RunSnapshot` except `IsLive`
      (`RunQueries_StoredRun_SnapshotEqualsLastLiveSnapshot`).
- [x] `SampleChunkCodec` round-trips every `SampleChunkKind`; chunks are per hour.
- [x] `OrphanRunRecovery` marks every `Running` row "Failed: app closed at hh:mm" or "Failed: PC restarted at
      hh:mm" on start.
- [x] `IPeerDirectory` lists peers (non-revoked first) with `PeerStatus` from the peer links: `Up` while Pings
      arrive, `NotRunning` after `Bye{appClosing}` or a refused dial, `Revoked` for revoked rows; `RevokeAsync`
      kills open connections and sessions at once and writes the `Revoked` Activity row.
- [x] Every Activity row this PRP writes (Test on both ends, App closed) matches `Activity.dc.html` wording.
- [x] `dotnet build NetworkTester.sln -warnaserror`, `dotnet format NetworkTester.sln --verify-no-changes`,
      `dotnet test NetworkTester.sln -c Release` pass.

## 2. Why

- It is the engine every screen talks to (FEATURES 2.8 *Processes*: "manual runs and monitoring share one code
  path"). PRP 15's shell needs `IEngineHost` and `ResponderStatus`; PRP 16–18 bind to `IPeerDirectory`,
  `IRunCoordinator`, `IRunSession`; PRP 19 to `IRunQueries`.
- It makes "the responder decides" real (FEATURES 2.7.2, 2.7.3, 2.7.6, 2.7.11): clamping, one heavy lease,
  admission, dead-man — before any runner can load a link.
- It fixes the test plug-in shape (FEATURES 2.8 *Test plug-in shape*) so PRPs 09, 10 and 11 only add keyed
  runners and responders.
- FEATURES 2.2 *While the app is closed* (Bye, "Not running (app closed)") and 2.4 *Run a test — how it works*
  (suite under one Run ID, Stop within 1 s, orphan marking) live here.
- Design references: `RunDetail.dc.html` (phase list, outcome texts), `Activity.dc.html` (Test and App closed rows),
  `Main.dc.html` (Reachable column states), `Settings.dc.html` ("Responder listening on 10.1.2.3:47200 since 08:02").

## 3. Scope

**In scope**
- `Engine.Hosting`: `EngineOptions`, `EngineOptionsValidator`, `IEngineHost`, `EngineHost`, `EngineStopReason`,
  `ResponderStatus`, `ResponderFailure`, `EngineServiceCollectionExtensions` (extended, created by PRP 07 if it had
  to), internal `IEngineComponent`, `PortAvailability` (bind checks + suggested port, reused by PRP 20),
  `EngineSettingsCache`.
- `Engine.Sessions`: `SessionTable`, `ArmedSession`, `SessionCounters`, `HeavyLease`, `BusyInfo`,
  `ResponderSessionHost` (+ the `test` purpose handler), `InboundContactEventArgs`.
- `Engine.Runs`: `ITestRunner`, `ITestResponder`, `ITestSession`, `IResponderSession`, `ILoadContext`,
  `RunSample` (+ `EchoBatch`), `LiveCounters`, `TestRunnerOutput`, `ResponderReport`, `IRunCoordinator`,
  `RunCoordinator`, `IRunSession`, `RunSnapshot`, `RunUpdatedEventArgs`, `RunSessionEventArgs`, `RunPreflight`,
  `PhaseGrant`, `IRunQueries`, `RunQueries`, `SampleChunkCodec`, `OrphanRunRecovery`, internal `RunRegistry`,
  `RunSnapshotBuilder`, `HourlyChunkWriter`, `RunActivityText`, `ResultMapper`.
- `Engine.Peers`: `IPeerDirectory`, `PeerDirectory`, `PeerView`, `PeerStatus`, `Reachability`,
  `LiveLinkSummary` (shape only; PRP 14 fills it), `PeerLinkManager`, internal `PeerLinkFacts`,
  `ReachabilityRules` (heartbeat-only rules), `IPeerLinkMessageHandler`.
- Activity rows: Test (both ends), App closed (peer's Bye), Address changed.

**Explicitly out of scope** (owner in brackets)
- Real runners/responders and the data ports: UDP echo, TCP connect, `UdpDataPort`, `TcpDataPort` — **PRP 09**;
  throughput, `ILoadContext` population, token bucket at the socket — **PRP 10**; Find MTU — **PRP 11**.
- Degraded (60 s) / Unreachable (2 min) timing, echo input to reachability, staleness, `LiveLinkSummary` values,
  `RunTestDisabledReason` texts, monitoring sessions and pausing — **PRP 14** (this PRP leaves `ReachabilityRules`
  and the peer-link message seam for it).
- Clock status in `HelloAck`/`PeerStatus` and time-step splits — **PRP 12**.
- Host metrics in `Progress.host`, badge inputs — **PRP 13**. Badge/finding evaluation itself — **PRP 04** (this
  PRP calls `FindingsEngine` / `TrustBadgeEvaluator` with what it has).
- Statistics — **PRP 03** (the coordinator calls analysers through `TestRunnerOutput.ApplyTo`; it computes nothing).
- Settings screen, port inline messages, "Check reachability", firewall — **PRP 20** (it calls
  `IEngineHost.ApplySettingsAsync` and reuses `PortAvailability`).
- CSV export, Copy summary — **PRP 19**. All UI — **PRPs 15–20**.
- "Run when free" queueing, impact watchdog, pulling peer views — **Phase 2**.

## 4. Context

### Design references
| What | Where |
| --- | --- |
| Message bodies, connection kinds, close, versioning | `PRPs/ai_docs/protocol.md` P-4, P-5, P-6 |
| Caps, leases, refusals, no remote control | `protocol.md` P-9 |
| Admission, dead-man | `protocol.md` P-12 |
| Timeouts | `protocol.md` P-13 |
| Plug-in shape, view-model seam, store ports, tables | `PRPs/ai_docs/contracts.md` § 5.2, § 5.3 (incl. *Test plug-in shape* and *View-model ↔ engine seam*), § 6 |
| Product rules | `docs/FEATURES.md` 2.2 (heartbeat, close), 2.4 *Run a test* (How it works, Long Latency runs), 2.7.2, 2.7.3, 2.7.6, 2.7.10, 2.7.11, 2.8 (*Config*, *Test plug-in shape*) |
| Phase lists and outcome texts | `docs/FEATURES.md` 2.4; `design/mockups/RunDetail.dc.html`; `TestModal.dc.html` |
| Activity wording | `design/mockups/Activity.dc.html` |

### Files to read first
| File | Why |
| --- | --- |
| `src/NetworkTester.Engine/Control/*`, `Security/*`, `Pairing/*` (PRP 07) | `ControlListener`, `ControlConnection`, `IControlDialer`, the `IControlConnectionHandler` seam, `PinnedCertificateValidator`, `ConnectionRegistry`, `LocalCapabilities`, `PairingActivity` |
| `src/NetworkTester.Domain/Limits/LimitPolicy.cs`, `Profiles/ProfilePlanner.cs`, `Profiles/*`, `Runs/*`, `Specs/*` (PRP 02) | The ONE clamp and the ONE planner; `Run`, `RunOutcome`, `PhaseProgress` |
| `src/NetworkTester.Domain/Findings/FindingsEngine.cs`, `CoverageLine.cs`, `Badges/TrustBadgeEvaluator.cs` (PRP 04) | Called at the end of a run and for live "so far" findings |
| `src/NetworkTester.Engine/Persistence/*` (PRP 05) | `IRunStore` (incl. `MarkOrphansFailedAsync`, `AppendChunkAsync`), `IDeviceStore`, `IActivityLog`, `ISettingsStore`, `SettingKeys`, `IStorageMaintenance` |
| `src/NetworkTester.Engine/Platform/ILocalSystemInfo.cs` (PRP 05) | `ExcludedPortRanges()`, `Hostname`, `UserName` |
| `src/NetworkTester.Protocol/Messages/*.cs` (PRP 06) | Every body this PRP sends and validates |
| `PRPs/09-timing-udp-echo-connect.md` §5 | The names PRP 09 already assumes on `SessionTable`/`ArmedSession`/`ITestSession` (gap C-G5) — match them |
| `PRPs/22-testing-strategy.md` Stage B table | **PRP 22 spec, built by 08**: paths and signatures of `LoopbackPair`, the `InMemory*` stores and the fake runner/responder this PRP creates (task 8) |

### Library / API notes
- `Microsoft.Extensions.Hosting` 10.0.x: `IHostedService`; `HostOptions.ShutdownTimeout` stays at its default —
  the engine's own 1 s budget is enforced inside `StopAsync`.
- `Microsoft.Extensions.Options`: `IOptionsMonitor<EngineOptions>` + an internal `IOptionsChangeTokenSource`
  so a Settings save (PRP 20) takes effect without restart; `IValidateOptions<EngineOptions>`.
- Keyed DI (`Microsoft.Extensions.DependencyInjection` 8+): `services.AddKeyedSingleton<ITestRunner, T>(TestKind.X)`;
  resolve with `provider.GetKeyedService<ITestRunner>(kind)` (returns `null` when absent → `TestReject{disabled}`
  "this device has no runner for <kind>").
- `System.IO.Compression.BrotliEncoder`/`BrotliDecoder` (BCL) for chunk payloads (quality 5, window 22).
- `System.Threading.Channels` for the per-run sample pump (bounded, `FullMode = Wait` for control frames,
  `DropOldest` never — samples are not droppable; the producer is ≤ 1 report per second per kind).
- `TimeProvider` for every wall-clock label and control-plane timer (`CreateTimer`, `Task.Delay(…, TimeProvider, ct)`);
  `IMonotonicClock` is declared here for the session interfaces only (PRP 09 implements it) — the coordinator
  measures nothing.

### Known gotchas
| # | What bites | Fix |
| --- | --- | --- |
| G1 | `WSAEACCES` (10013) on bind is what Hyper-V/WSL/Docker excluded port ranges produce; `WSAEADDRINUSE` (10048) is a real listener; `WSAEADDRNOTAVAIL` (10049) is an interface address no longer on the PC. | `PortAvailability.Classify(SocketException)`: 10048 → `PortInUse`; 10013 → `ExcludedRange` if the port is in `ILocalSystemInfo.ExcludedPortRanges()`, else `PortInUse` (another program with exclusive use); 10049 → `AddressUnavailable`. |
| G2 | Without `ExclusiveAddressUse = true` another local process can bind the same port on a more specific address and steal traffic. | Every listener (control TCP; PRP 09's data ports follow) sets `ExclusiveAddressUse = true` before `Bind`. |
| G3 | The suggested port must work for TCP control, TCP data **and** UDP data (the data port number is shared, P-1). | `PortAvailability.SuggestFree(startAt, kind)` walks upward from the failed port, skipping excluded ranges, and test-binds each candidate (TCP, and for the data port also UDP) with exclusive use, then releases it. Upper bound 65535, then wraps to 49152; at most 200 candidates. |
| G4 | `Start` begins **every** session armed for the run since the previous `Start` (a phase with two specs — throughput + echo — sends two `TestRequest`s, then one `Start`). The body is `{}` (P-4.1). | Implement exactly that; document it in protocol.md P-4.1 (gap list). `Result` carries `test` (TestKind), so results are matched per spec. |
| G5 | `IProgress<T>` (`Progress<T>`) captures a `SynchronizationContext`; created on a thread with one it posts to it. | Never use `Progress<T>`. The coordinator passes its own `IProgress<RunSample>` implementation that writes to a `Channel` synchronously. |
| G6 | `SslStream` writes are serialised by `ControlConnection` (PRP 07), but `Stop` must jump the queue on a busy connection. | Progress frames are at most one per second per kind, so the queue is short; `StopAsync` sends `Stop` through the same `SendAsync` and then closes the local sockets — it never waits for the peer before cancelling runners. |
| G7 | The 1 s close budget includes database writes. A slow disk can blow it. | On `AppClosing`: cancel runners, send `Stop{appClosing}`/`Bye` (fire and await together), and save each active run's outcome **first** as `RunOutcome.StoppedAppClosed(<this device>)` (one small `SaveAsync`), then flush partial chunks, all inside a 700 ms cap — the run is never left `Running` by an orderly close. `OrphanRunRecovery` ("Failed: app closed at hh:mm") is only for a crash or reboot, never the fallback wording of an orderly close. The far end, on `Stop{appClosing}`, records `StoppedAppClosed(<closing device>)` with its partial. |
| G8 | Both sides of a pair that can dial each other will both try to own the peer link after a drop. | Designated dialler = the side that can dial; if both can, the lower `DeviceId` (`DeviceId.CompareTo`). The other side dials only to classify a dead peer (after 30 s without a link, every 30 s); if two links exist, keep the one opened by the designated dialler, close the other with `Bye{done}`. |
| G9 | A probe-dial that connects TCP and closes without TLS counts as a failed handshake on the peer (per-IP backoff, "Refused connections" row). | Classification dials are full `peerLink` dials (TLS + Hello). Never a bare TCP probe to a paired peer. |
| G10 | `Environment.TickCount64` includes sleep time on Windows (uptime); it is the only BCL source of boot time. | `OrphanRunRecovery` takes a `Func<TimeSpan>` uptime (default `() => TimeSpan.FromMilliseconds(Environment.TickCount64)`); boot UTC = now − uptime. A run whose last stored activity is before boot → "PC restarted at <boot hh:mm>". |
| G11 | `RunSnapshot` is "replaced at most once per second" and read by the UI thread while the engine replaces it. | Immutable record, swapped with `Volatile.Write`; lists are `ImmutableArray`/arrays built per snapshot, never mutated after publish. `Updated` is raised on the engine thread (view models marshal via `IUiDispatcher`). |
| G12 | A 24 h Latency run at 50 pps is ~4.3 M probes; keeping all `EchoSample`s for the snapshot is ~270 MB. | The coordinator keeps only `SecondInterval`s (86,400 × small) for the snapshot and writes raw echo samples to hourly chunks as `RunSample.EchoBatch` arrives; the final `LatencyRaw` is assembled by the runner output (PRP 09 §8 Q7). |
| G13 | `TestRequest` from the wire is hostile: an unknown `$kind` fails deserialisation before any handler sees it. | Catch the polymorphic-deserialisation failure for `spec` only and answer `TestReject{unknownKind}` (P-4.1); any other body failure → `Error{BadMessage}` and close (P-3). |
| G14 | `Settings` values are invariant-culture text; a value saved under another culture ("1,5") must not crash start. | `EngineSettingsCache` parses with `CultureInfo.InvariantCulture`; a bad value → default + one warning log (key, not value, for secrets — there are none in Settings). |
| G15 | Heavy-tests-per-hour must survive a restart or a restart resets the cap. | Count from the `Runs` table (responder copies with `IsHeavy` granted in the last hour) at start, then in memory. |

## 5. Implementation blueprint

### Data model / contracts

Signatures marked *(contracts)* are verbatim from `contracts.md` § 5.3; the rest are new or completed here and are
listed in the reply's gap list for contracts.md.

```csharp
// ---------- Engine/Hosting ----------
namespace NetworkTester.Engine.Hosting;

public sealed record EngineOptions
{
    public int ControlPort { get; init; } = NetworkTesterDefaults.ControlPort;     // 47200
    public int DataPort { get; init; } = NetworkTesterDefaults.DataPort;           // 47201
    public string? InterfaceAddress { get; init; }                                 // null = all IPv4 interfaces
    public string? DeviceName { get; init; }                                       // null = hostname
    public string? AdvertisedAddress { get; init; }
    public DeviceLimits Limits { get; init; } = NetworkTesterDefaults.Limits;
    public LogLevel LogMinLevel { get; init; } = LogLevel.Information;
    public int LogMaxRows { get; init; } = NetworkTesterDefaults.LogMaxRows;
    public long DiskBudgetBytes { get; init; } = NetworkTesterDefaults.DiskBudgetBytes;
    public long FreeFloorBytes { get; init; } = NetworkTesterDefaults.FreeFloorBytes;
    public string? TimeServerOverride { get; init; }
    public string? ExportFolder { get; init; }
}
public sealed class EngineOptionsValidator : IValidateOptions<EngineOptions> { /* ports 1–65535, Control ≠ Data, limits within NetworkTesterDefaults ranges */ }

public enum EngineStopReason { AppClosing }
public enum ResponderFailure { PortInUse, ExcludedRange, AddressUnavailable }
public sealed record ResponderStatus(bool IsListening, IPEndPoint? Endpoint, DateTimeOffset? SinceUtc,
    ResponderFailure? Failure, int? FailedPort, int? SuggestedPort);               // (contracts) + FailedPort

public interface IEngineHost
{
    ResponderStatus Responder { get; }
    event EventHandler? ResponderStatusChanged;          // engine thread
    Task StartAsync(CancellationToken ct);               // idempotent; also called by IHostedService.StartAsync
    Task StopAsync(EngineStopReason reason, CancellationToken ct);   // ≤ 1 s for AppClosing
    Task ApplySettingsAsync(CancellationToken ct);       // PRP 20 after Save: reload options, rebind if ports/interface changed,
                                                         // AddressAnnounce if the address changed, recycle peer links if the name changed
}
public sealed class EngineHost : IEngineHost, IHostedService { /* … */ }

internal interface IEngineComponent { int Order { get; } Task StartAsync(CancellationToken ct); Task StopAsync(EngineStopReason reason, CancellationToken ct); }
// Order: 100 listener (this PRP), 200 data ports (PRP 09), 300 peer links (this PRP), 400 clock (PRP 12),
//        500 monitoring (PRP 14), 900 retention timer (this PRP). Stop runs in reverse order.

internal sealed class PortAvailability   // reused by PRP 20's LocalDeviceSettings
{
    public PortCheck Check(IPAddress bindTo, int port, bool alsoUdp);   // Ok | PortInUse | ExcludedRange | AddressUnavailable
    public int? SuggestFree(IPAddress bindTo, int startAt, bool alsoUdp, IReadOnlySet<int> avoid);
}

// ---------- Engine/Sessions ----------
namespace NetworkTester.Engine.Sessions;

public sealed record BusyInfo(string UserName, string FromDevice, DateTimeOffset UntilUtc);   // PeerStatus.Busy, TestReject.busy

public sealed class ArmedSession
{
    public RunId RunId { get; }
    public DeviceId Peer { get; }
    public string PeerName { get; }
    public ProfileKind Profile { get; }
    public TestKind Kind { get; }
    public TestSpec Granted { get; }
    public SessionToken Token { get; }
    public ProbeMac Mac { get; }                         // keyed with the 32-byte MAC key; key bytes kept private
    public IPAddress SourceAddress { get; }              // normalised; P-12 binding
    public ReadOnlyMemory<byte> SourceAddressBytes { get; } // for PRP 09's allocation-free compare
    public bool IsHeavy { get; }
    public DateTimeOffset ExpiresUtc { get; }            // granted duration + 10 s (P-12.1); extended by Start
    public int LearnedPort { get; }                      // 0 until the first valid packet (P-12.3)
    public uint HighestSeq { get; set; }                 // maintained by the probe handler
    public SessionCounters Counters { get; }             // DroppedBadMac, DroppedRateLimited, NatRebinds (Interlocked)
    public void LearnPort(SocketAddress from);           // raises SessionTable.InboundContact the first time
}

public sealed class SessionTable
{
    public bool TryGetArmed(in SessionToken token, [NotNullWhen(true)] out ArmedSession? session); // allocation-free, constant-time compare
    public bool HasArmedSessionFrom(IPAddress source);   // TCP data port admission (P-12.4)
    public void NotifyTcpAdmitted(ArmedSession session); // raises InboundContact for the TCP data port
    public int LightSessionCount { get; }
    public event EventHandler<InboundContactEventArgs>? InboundContact;   // PRP 20 "Reachable: Yes · … at 09:31"
    internal void Arm(ArmedSession session);
    internal void Disarm(SessionToken token);
    internal void DisarmAll(DeviceId peer);              // revoke
}
public sealed record InboundContactEventArgs(DeviceId Peer, string PeerName, string Transport, int LocalPort, DateTimeOffset AtUtc); // Transport: "tcp-data" | "udp-data"

public sealed class HeavyLease
{
    public HeavyLease(TimeProvider time);
    public BusyInfo? Holder { get; }                     // null when free or expired
    public bool TryAcquire(RunId run, BusyInfo holder, TimeSpan grantedDuration);   // expiry = granted + 10 s
    public void Release(RunId run);
}

public sealed class ResponderSessionHost
{
    public event EventHandler<ResponderSessionEventArgs>? SessionStarted;   // PRP 14: pause/under-load on this pair
    public event EventHandler<ResponderSessionEventArgs>? SessionEnded;
    public BusyInfo? ServingHeavy { get; }               // RunCoordinator refuses to start a heavy run while set (P-9.2)
    internal Task ServeConnectionAsync(ControlConnection connection, CancellationToken ct);   // the "test" purpose
    internal Task<bool> HandleRequestAsync(ControlConnection connection, Envelope request, CancellationToken ct); // reused on peer links by PRP 14
}
public sealed record ResponderSessionEventArgs(DeviceId Peer, RunId RunId, ProfileKind Profile, TestKind Kind, bool IsHeavy);

// ---------- Engine/Runs ----------
namespace NetworkTester.Engine.Runs;

public interface ITestRunner { TestKind Kind { get; } Task<TestRunnerOutput> RunAsync(TestSpec granted, ITestSession session, IProgress<RunSample> progress, CancellationToken ct); }   // (contracts)
public interface ITestResponder { TestKind Kind { get; } Task<ResponderReport> ServeAsync(TestSpec granted, IResponderSession session, CancellationToken ct); } // (contracts)

public interface ITestSession                            // (contracts) + PeerResultAsync (gap C-G5)
{
    RunId RunId { get; }
    SessionToken Token { get; }
    ReadOnlyMemory<byte> MacKey { get; }
    IPAddress PeerAddress { get; }
    int PeerDataPort { get; }
    string LocalName { get; }
    string PeerName { get; }
    IMonotonicClock Clock { get; }                       // interface created here (task 1); PRP 09 implements it
    ILoadContext Load { get; }
    Task<ProgressBody?> NextPeerProgressAsync(CancellationToken ct);
    Task<ResponderReport> PeerResultAsync(CancellationToken ct);   // the responder's Result for THIS test (all chunks merged)
}

public interface IResponderSession                       // (contracts)
{
    RunId RunId { get; }
    ArmedSession Armed { get; }
    IMonotonicClock Clock { get; }
    ValueTask SendProgressAsync(ProgressBody progress, CancellationToken ct);
}

public interface ILoadContext                            // full shape here (contracts § 5.3); PRP 10 implements the internal LoadContext behaviour
{
    TestDirection? CurrentLoad { get; }                  // volatile read per probe by UdpEchoRunner
    void MarkLoaded(TestDirection direction, long fromNs);   // initiator monotonic ns, after omit
    void MarkIdle(long atNs);
    IReadOnlyList<LoadedSpan> Spans { get; }             // for RunSnapshot.LoadedSpans and LatencyRaw
}
public readonly record struct LoadedSpan(long FromNs, long ToNs, TestDirection Direction);   // Runs/LoadedSpan.cs — the ONE span shape

public abstract record RunSample                         // (contracts) + EchoBatch
{
    public sealed record EchoSecond(SecondInterval Interval, LiveCounters Counters) : RunSample;
    public sealed record ThroughputSecond(ThroughputInterval Interval) : RunSample;
    public sealed record ConnectDone(ConnectAttempt Attempt) : RunSample;
    public sealed record MtuStep(MtuProbeResult Step) : RunSample;
    public sealed record HostSecond(HostMetricsSample Local, HostMetricsSample? Peer) : RunSample;
    public sealed record EchoBatch(EchoSample[] Samples) : RunSample;   // finalised probes (echoed, or lost past the late threshold), ≤ 1 per second
}
public sealed record LiveCounters(long Sent, long Received, long Lost, long Late, long Duplicates, long InFlight);

public abstract record TestRunnerOutput
{
    public abstract TestKind Kind { get; }
    public abstract RunSummary ApplyTo(RunSummary summary, ResponderReport? peer);   // calls the PRP 03 analyser
    public virtual IReadOnlyList<SampleChunk> FinalChunks(RunId run, DateTimeOffset runStartUtc) => [];   // non-echo raw data
    public virtual BadgeInputs ContributeTo(BadgeInputs inputs) => inputs;          // PRP 13 / runners add facts
}

public sealed record ResponderReport(TestKind Test, long Received, byte[] ReceivedBitmap, long[] ReceiveTimesNs, uint FirstSeq,
    int? TtlSeen, int? TosSeen, IReadOnlyList<StreamTcpStats> TcpStreams, MtuSummary? Mtu,
    IReadOnlyList<TrustBadge> Badges, HostMetricsSample? HostSummary);

public interface IRunCoordinator                         // (contracts)
{
    Task<RunPreflight> PreflightAsync(RunRequest request, CancellationToken ct);
    Task<IRunSession> StartAsync(RunRequest request, CancellationToken ct);
    IReadOnlyList<IRunSession> ActiveRuns { get; }
    event EventHandler<RunSessionEventArgs>? RunStarted;
    event EventHandler<RunSessionEventArgs>? RunEnded;
}
public sealed record RunSessionEventArgs(IRunSession Session, DeviceId Peer, ProfileKind Profile, bool IsHeavy);

public interface IRunSession                             // (contracts)
{
    RunId Id { get; }
    RunSnapshot Current { get; }
    event EventHandler<RunUpdatedEventArgs>? Updated;
    Task StopAsync(string stoppedBy, CancellationToken ct);
    Task<Run> Completion { get; }
}
public sealed record RunUpdatedEventArgs(RunSnapshot Snapshot);
// RunSnapshot: verbatim from contracts § 5.3 (incl. StartedUtc, PeerId, PeerName, LocalName, Label, Notes, Request
// and IReadOnlyList<LoadedSpan> LoadedSpans — never a ValueTuple, WPF cannot bind its fields).

public sealed record RunPreflight(RunPlan Plan, IReadOnlyList<PhaseGrant> Grants, BusyInfo? PeerBusy, BusyInfo? LocalBusy,
    DialFailure? Failure, string? FailureText, string? MissingCapabilityText, bool CanStart);
public sealed record PhaseGrant(PhaseKind Phase, TestSpec Requested, TestSpec? Granted, IReadOnlyList<string> Reasons,
    TestRejectReason? Reject, string? RejectText);

public interface IRunQueries                             // (contracts)
{
    Task<RunSnapshot?> LoadSnapshotAsync(RunId id, CancellationToken ct);
    Task<IReadOnlyList<RunListItem>> ListForPeerAsync(DeviceId peerId, DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken ct);
}

public static class SampleChunkCodec
{
    public const byte FormatVersion = 1;
    public static byte[] EncodeEcho(ReadOnlySpan<EchoSample> samples);            public static EchoSample[] DecodeEcho(ReadOnlySpan<byte> payload);
    public static byte[] EncodeConnect(ReadOnlySpan<ConnectAttempt> attempts);    public static ConnectAttempt[] DecodeConnect(ReadOnlySpan<byte> payload);
    public static byte[] EncodeThroughput(IReadOnlyList<ThroughputInterval> s);   public static ThroughputInterval[] DecodeThroughput(ReadOnlySpan<byte> payload);
    public static byte[] EncodeStreams(IReadOnlyList<StreamTcpStats> s);          public static StreamTcpStats[] DecodeStreams(ReadOnlySpan<byte> payload);
    public static byte[] EncodeMtu(ReadOnlySpan<MtuProbeResult> s);               public static MtuProbeResult[] DecodeMtu(ReadOnlySpan<byte> payload);
    public static byte[] EncodeHostMetrics(IReadOnlyList<HostMetricsSample> s);   public static HostMetricsSample[] DecodeHostMetrics(ReadOnlySpan<byte> payload);
    public static byte[] EncodeResponderReport(ResponderReport r);                public static ResponderReport DecodeResponderReport(ReadOnlySpan<byte> payload);
    public static byte[] EncodeIntervals(IReadOnlyList<SecondInterval> s, IReadOnlyList<LoadedSpan> loadedSpans);
    public static IntervalsChunk DecodeIntervals(ReadOnlySpan<byte> payload);   // internal record IntervalsChunk(SecondInterval[] Seconds, LoadedSpan[] LoadedSpans)
}
// Payload = FormatVersion (1 B) ‖ kind (1 B) ‖ Brotli( binary body: varint counts, zig-zag varint deltas for ns/seq, fixed-width doubles ).
// Unknown FormatVersion → InvalidDataException naming the run and kind (never a silent empty list).

public sealed class OrphanRunRecovery
{
    public OrphanRunRecovery(IRunStore runs, IActivityLog activity, TimeProvider time, ILogger<OrphanRunRecovery> logger, Func<TimeSpan>? uptime = null);
    public Task<int> RecoverAsync(CancellationToken ct);   // every Running row → Failed: "app closed at hh:mm" | "PC restarted at hh:mm"
}

// ---------- Engine/Peers ----------
namespace NetworkTester.Engine.Peers;

public interface IPeerDirectory { /* (contracts), verbatim */ }
public sealed record PeerView(PeerDevice Peer, LinkSettings Link, PeerStatus Status);                 // (contracts)
public sealed record PeerStatus(Reachability Reachability, DateTimeOffset? LastHeardUtc, ClockStatus Clock,
    BusyInfo? Busy, LiveLinkSummary? Live, string? RunTestDisabledReason);                             // (contracts)
public enum Reachability { Unknown, Up, Degraded, Unreachable, NotRunning, Revoked }                  // (contracts)
public sealed record LiveLinkSummary(double? RttP50Ms, double? LossPercent, long Lost, long Sent, double? JitterMs,
    double? LastForwardMbps, double? LastReverseMbps, DateTimeOffset? LastThroughputUtc,
    DateTimeOffset AsOfUtc, bool IsStale, string MeasuredByDevice);                                     // shape here; PRP 14 fills it

public sealed class PeerDirectory : IPeerDirectory { /* store + PeerLinkManager facts → PeerView list */ }

public sealed class PeerLinkManager
{
    public bool IsConnected(DeviceId peer);
    public ValueTask<bool> TrySendAsync<T>(DeviceId peer, string type, T body, CancellationToken ct);
    internal event EventHandler<PeerLinkFactsChangedEventArgs>? FactsChanged;   // PeerDirectory, PRP 12, PRP 14
    internal ValueTask<Envelope?> RequestAsync<T>(DeviceId peer, string type, T body, string replyType, TimeSpan timeout, CancellationToken ct);
    internal Task AnnounceAddressAsync(string address, CancellationToken ct);
    internal Task RecycleAsync(CancellationToken ct);    // after a device rename: Bye{done} + re-dial so Hello carries the new name
}
internal interface IPeerLinkMessageHandler { IReadOnlyCollection<string> Types { get; } Task HandleAsync(DeviceId peer, ControlConnection link, Envelope message, CancellationToken ct); }
// PRP 12 registers PeerStatus clock handling, PRP 14 the monitoring session frames, PRP 20 ReachabilityRequest/Report.
internal sealed record PeerLinkFacts(DeviceId Peer, bool Connected, DateTimeOffset? LastFrameUtc, DateTimeOffset? LastPingReplyUtc,
    string? LastByeReason, DateTimeOffset? ByeUtc, DialFailure? LastDialFailure, string? LastDialFailureText,
    DateTimeOffset? LastDialUtc, PeerStatusBody? LastPeerStatus);
internal static class ReachabilityRules { public static Reachability Evaluate(PeerDevice peer, PeerLinkFacts facts, DateTimeOffset now); } // PRP 14 extends
```

### Task list — in order

1. **CREATE** `src/NetworkTester.Engine/Timing/IMonotonicClock.cs` — this PRP owns the interface (contracts.md
   § 5.3): `long NowNs()` only (nothing in 08–14 reads a frequency). PRP 09 adds `TimeProviderMonotonicClock`.
   Do not implement anything else in `Engine.Timing`.
2. **CREATE** `Engine/Hosting/`: `EngineOptions.cs`, `EngineOptionsValidator.cs`, `EngineStopReason.cs`,
   `ResponderFailure.cs`, `ResponderStatus.cs`, `IEngineHost.cs`, `EngineHost.cs`, internal `IEngineComponent.cs`,
   `EngineSettingsCache.cs` (loads `ISettingsStore.GetAllAsync` once at start and on `ApplySettingsAsync`; maps
   `SettingKeys` → `EngineOptions`), `EngineOptionsSetup.cs` (`IConfigureOptions<EngineOptions>` from the cache),
   `EngineOptionsChangeTokenSource.cs`, `PortAvailability.cs`, `PortCheck.cs` (internal enum),
   `RetentionTimer.cs` (internal `IEngineComponent`, hourly `IStorageMaintenance.RunRetentionAsync`, first run 5 min
   after start; logs and continues on failure).
3. **CREATE** `Engine/Sessions/`: `BusyInfo.cs`, `SessionCounters.cs`, `ArmedSession.cs`, `SessionTable.cs`
   (copy-on-write array of sessions; `TryGetArmed` linear scan with `SessionToken` constant-time equality — ≤ 32
   entries, no dictionary, no allocation), `InboundContactEventArgs.cs`, `HeavyLease.cs`, `HeavyTestCounter.cs`
   (internal; G15), `ResponderSessionEventArgs.cs`, `ResponderSessionHost.cs`, `TestConnectionHandler.cs`
   (internal `IControlConnectionHandler` for `test`), `ResponderRunRecorder.cs` (internal: the responder's copy of
   the run). No reason-text helper: the grant sentences come from `GrantDecision.Reasons` (PRP 02's
   `LimitPolicy.Grant`, the ONE place that writes them).
4. **CREATE** `Engine/Runs/`: the contract interfaces and records above, one file each (`ITestRunner.cs`,
   `ITestResponder.cs`, `ITestSession.cs`, `IResponderSession.cs`, `ILoadContext.cs`, `LoadedSpan.cs`, `RunSample.cs`,
   `LiveCounters.cs`, `TestRunnerOutput.cs`, `ResponderReport.cs`, `IRunCoordinator.cs`, `RunSessionEventArgs.cs`,
   `IRunSession.cs`, `RunUpdatedEventArgs.cs`, `RunSnapshot.cs`, `RunPreflight.cs`, `PhaseGrant.cs`,
   `IRunQueries.cs`, `SampleChunkCodec.cs`), then the implementations `RunCoordinator.cs`, `RunQueries.cs`,
   `OrphanRunRecovery.cs` and internal `RunSession.cs`, `TestSession.cs`, `ResponderSession.cs`, `LoadContext.cs`,
   `RunRegistry.cs` (active runs per peer, both roles), `RunSnapshotBuilder.cs`, `HourlyChunkWriter.cs`,
   `ResultMapper.cs` (`ResultBody` ↔ `ResponderReport`, merging `chunk`/`last` Results), `RunActivityText.cs`,
   `ChannelProgress.cs` (G5), `VarintWriter.cs`/`VarintReader.cs` (search first — PRP 03 `LogHistogram` and
   PRP 06 `ResultEncoding` also need LEB128; reuse the one that exists, C-2).
5. **CREATE** `Engine/Peers/`: `IPeerDirectory.cs`, `PeerView.cs`, `PeerStatus.cs`, `Reachability.cs`,
   `LiveLinkSummary.cs`, `PeerDirectory.cs`, `PeerLinkManager.cs`, internal `PeerLinkFacts.cs`,
   `PeerLinkFactsChangedEventArgs.cs`, `ReachabilityRules.cs`, `IPeerLinkMessageHandler.cs`,
   `PeerLinkConnectionHandler.cs` (`IControlConnectionHandler` for `peerLink`), `PeerActivityText.cs`.
6. **MODIFY** `Engine/Hosting/EngineServiceCollectionExtensions.cs` (`AddNetworkTesterEngine`; created by PRP 07,
   contracts.md § 5.3): `AddOptions<EngineOptions>()`, validator, cache, change-token source; `TryAddSingleton(TimeProvider.System)`;
   singletons `EngineHost` (as `IEngineHost` and `IHostedService` — **one instance**, `AddHostedService(sp =>
   sp.GetRequiredService<EngineHost>())`), `SessionTable`, `HeavyLease`, `ResponderSessionHost`,
   `RunCoordinator` (as `IRunCoordinator`), `RunQueries`, `PeerDirectory`, `PeerLinkManager`, `OrphanRunRecovery`,
   `PortAvailability`; the `test` and `peerLink` `IControlConnectionHandler`s; `IEngineComponent`s; add
   `Capabilities.PeerLink` to `LocalCapabilities`.
7. **MODIFY** `src/NetworkTester.App/Composition/AppServiceCollectionExtensions.cs` (PRP 00's) — call
   `AddNetworkTesterEngine()` if not already called. Do not touch `App.xaml.cs` startup order (PRP 15).
8. **CREATE** the harness PRP 22 specifies (Stage B table; paths and signatures exactly as there):
   `tests/NetworkTester.Engine.Tests/Support/Loopback/LoopbackPair.cs` (two engines, random ports, throwaway
   stores), `Support/Fakes/InMemory<Store>.cs` for every § 5.2 store port (`InMemoryDeviceStore`, `InMemoryRunStore`,
   `InMemoryRollupStore`, `InMemoryGapStore`, `InMemoryActivityLog`, `InMemorySettingsStore`,
   `InMemoryTimelineNoteStore`, `InMemoryRawSampleGate`), and `Support/Fakes/FakeTestRunner.cs` /
   `FakeTestResponder.cs` (configurable kind and heavy flag; the echo and throughput fakes below are instances of
   them, not separate types). Then the tests (§6) in `tests/NetworkTester.Engine.Tests/Hosting/`, `Sessions/`,
   `Runs/`, `Peers/`.
9. Run §6; tick §1; `status: done`.

### Pseudocode for the non-obvious parts

**Engine start (`EngineHost.StartAsync`).**
```
await settingsCache.LoadAsync(ct)                     // before anything resolves IOptionsMonitor<EngineOptions>
paths.EnsureDataDirectory()
await identity.LoadOrCreateAsync(ct); await pins.ReloadAsync(ct)
await orphanRecovery.RecoverAsync(ct)                 // before the listener: no new run can race it
heavyCounter.Seed(await runs …last hour…)
foreach component in components.OrderBy(Order): try StartAsync; on listener failure → Responder = Failed(classify)
   // a failed Responder does NOT stop the engine: peer links still dial out, Settings opens first (U-2 step 5)
Responder = Listening(endpoint, now) ; raise ResponderStatusChanged
```

**Responder: one `TestRequest` (inside `ResponderSessionHost.HandleRequestAsync`).**
```
req = TryUnwrap<TestRequestBody>                      // unknown $kind → TestReject{unknownKind}; other failure → Error{BadMessage}, close
peer = connection.RemoteDeviceId (pinned; PRP 07 guarantees)
link = await devices.GetLinkSettingsAsync(peer)
runner = keyed ITestResponder(req.spec.Kind) ?? → TestReject{disabled, "this device has no responder for <kind>"}
heavy  = IsHeavy(req.spec, link)                      // LimitPolicy heavy rule (P-9.2)
if req.profile == Latency && registry.HasLatencyRun(peer, otherThan: runId) → TestReject{busy, detail: "latencyRun"}
if !heavy && sessions.LightSessionCount >= 8       → TestReject{busy, detail: "light sessions"}
decision = LimitPolicy.Grant(req.spec, options.Limits, link,
             new GrantContext(localName, peerName, HeavyLeaseFree: heavy ? lease.Holder is null : true,
                              HeavyTestsInLastHour: heavyCounter.CountInLastHour(now)))
             // the per-hour limit and every reason sentence are applied by the Domain call (PRP 02), never here
if decision.Reject is { } r                         → TestReject{r, detail, busy: lease.Holder}
if req.preflight                                    → TestAccept{empty token/key, granted, reasons} ; return   // nothing armed
if heavy && !lease.TryAcquire(runId, holder(req.requestedBy), Duration(granted)) → TestReject{busy, busy: lease.Holder}
token = SessionToken.Random(); key = RandomNumberGenerator.GetBytes(32)
sessions.Arm(new ArmedSession(... source = connection.RemoteEndPoint.Address, expires = now + duration + 10 s))
recorder.EnsureRunRow(runId, req)                     // responder's copy, IsInitiator = false, State = Running
send TestAccept{token, key, granted, grantReasons, expiresAfterMs, heavy}
on Start: deadMan = now + duration + 5 s ; serveTask = responder.ServeAsync(granted, session, cts.Token)
on Stop / deadMan / connection closed: cts.Cancel(); await serveTask (≤ 1 s) ; disarm ; lease.Release
on Stop{appClosing, atDevice: I}: recorder.SaveOutcome(StoppedAppClosed(I)) with the partial (no ResultAck will come)
send Result (chunked by ResultMapper) unless the connection is gone
on ResultAck: recorder.SaveOutcome(ack.outcome)   // same outcome as the initiator
connection closed without ResultAck → outcome Failed "<initiator> stopped answering at hh:mm" (§8 Q3)
```

**Initiator: `RunCoordinator.StartAsync`.**
```
peer = directory.Find(request.PeerId) ; refuse (InvalidOperationException with the RunTestDisabledReason) if NotRunning/Revoked
plan = ProfilePlanner.Plan(request, localName, peer.Name, link)
if plan.IsHeavy && responderHost.ServingHeavy is not null → refuse "This device is serving a heavy test for <user> (from <device>) until hh:mm." (§8 Q4)
if request.Profile == Latency && registry.HasLatencyRun(peer) → refuse "A Latency run is already in progress on this pair."
runId = RunId.New(); await runStore.CreateAsync(run{State = Running, IsInitiator = true, Plan, StartedBy}) ; Activity row later
session = new RunSession(...) ; registry.Add ; RunStarted?.Invoke
_ = Task.Run(() => ExecuteAsync(session))            // returns the session at once; Run detail opens immediately
return session

ExecuteAsync:
  phase Connecting: dial (purpose test, ExpectedPeer) → failure ⇒ outcome Failed(DialOutcome.FailureText)
  if plan.IsHeavy: leases in ascending DeviceId order:
       local < peer ? (localLease.TryAcquire, then peer via TestRequest) : (peer via TestRequest, then localLease)
  for each phase in plan (skip Connecting/Saving pseudo-phases):
       foreach spec in phase.Specs: send TestRequest{phase, spec, profile, requestedBy, preflight:false, runStartedUtc} → TestAccept|TestReject (5 s)
       any reject ⇒ phase Failed with RejectText; heavy phases after it NotRun; continue with light phases (§8 Q5)
       if phase.Concurrent: send ONE Start ; run all runners of the phase together with linked cts
       else: for each spec in list order: TestRequest → Start → run that runner alone → await its Result
       progress → ChannelProgress
       on each RunSample: update SecondIntervals / throughput / host lists; EchoBatch → HourlyChunkWriter
       on completion: report = await testSession.PeerResultAsync ; summary = output.ApplyTo(summary, report)
       chunks: output.FinalChunks(...) + writer.Flush → runStore.AppendChunkAsync
  phase Saving: badges = TrustBadgeEvaluator(...); findings = FindingsEngine.Evaluate(final input)
       run = run with { Outcome = Completed, Summary, Badges, Findings, ThresholdsUsed = CallsThresholds.Provisional, EndedUtc }
       runStore.SaveAsync ; send ResultAck{outcome} ; Bye{done} ; Activity Test row ; registry.Remove ; RunEnded

StopAsync(stoppedBy): stopRequestedAtElapsed = elapsed ; cts.Cancel()            // runners must return ≤ 1 s
       send Stop{user, by: stoppedBy, atDevice: local} (do not await the peer) ; close local data sockets (runners do, on ct)
       wait ≤ 1 s for runners + Result ; outcome = Stopped(by, at elapsed, partial: true) ; save as above
on Stop{appClosing, atDevice: P} from the peer: cts.Cancel() ; outcome = StoppedAppClosed(P) ; save partial as above
EngineHost.StopAsync(AppClosing) with runs active: outcome = StoppedAppClosed(local) saved first, within 700 ms (G7)
Snapshot publish: a 1 s TimeProvider timer rebuilds RunSnapshot from the session's state (RunSnapshotBuilder) when anything changed.
```

**Live = stored.** `RunSnapshotBuilder.Build(Run run, SecondInterval[] seconds, spans, ThroughputInterval[] tput,
HostMetricsSample[] local, HostMetricsSample[] peer, bool isLive, TimeSpan elapsed)` is the ONLY way a snapshot is
made. The live session calls it with in-memory lists; `RunQueries.LoadSnapshotAsync` calls it with the decoded
`Intervals1s`, `ThroughputIntervals`, `HostMetricsLocal`/`HostMetricsPeer` chunks and the stored `Run`. On completion
the coordinator writes the `Intervals1s` chunk(s) so the stored chart equals the live one.

**Hourly chunks.** `ChunkIndex = (int)((sampleUtc − run.StartedUtc).TotalHours)`; a chunk is flushed when the
next sample falls in the next hour, at the end of a run, and at Stop. `StartUtc`/`EndUtc` = first/last sample UTC.
`IRunStore.AppendChunkAsync` honours `IRawSampleGate` (PRP 05) — the coordinator does not check the gate itself,
but `Intervals1s` and the summary are always saved (the gate pauses raw probes only).

**Peer links (`PeerLinkManager`).**
```
for each non-revoked peer: role = Designated(local, peer)   // ThisToPeer only → us; PeerToThis only → them; Both → lower DeviceId
designated: loop { outcome = dial(peerLink); if ok → run link; else facts.LastDialFailure = outcome ; delay backoff 5,10,20,40,60 s }
not designated but can dial: if no link for 30 s → classification dial every 30 s (G8, G9); an accepted link is kept unless a designated one exists
run link: send PeerStatus{busy, clock (unknown until PRP 12), appVersion, monitoring} and AddressAnnounce{our advertised address}
          on each frame: facts.LastFrameUtc = now ; Ping replies → LastPingReplyUtc (PRP 07's connection surfaces them via an event)
          AddressAnnounce → if ≠ stored: PreviousAddress = old, AdvertisedAddress = new, AddressChangedUtc = now, Activity AddressChanged
          PeerStatus → facts.LastPeerStatus (Busy for the Run test header; PRP 12 maps clock)
          Bye{appClosing} → facts.LastByeReason = appClosing ; Activity "App closed" row ; close
          other types → IPeerLinkMessageHandler by type ; unknown → Error{UnsupportedType}
dial Refused → ReachabilityRules gives NotRunning (FEATURES 2.2: "TCP refused on the control port" = not running)
StopAsync(AppClosing): Bye{appClosing} on every link concurrently, ≤ 1 s, then close.
```
`ReachabilityRules` here: `Revoked` if `peer.RevokedUtc` set; `NotRunning` if the last event was `Bye{appClosing}`
or `LastDialFailure == Refused` and no frame since; `Up` if connected and a frame arrived in the last 30 s; else
`Unknown`. PRP 14 adds Degraded/Unreachable timing and the echo input.

### Integration points
| Concern | Change |
| --- | --- |
| DI | `AddNetworkTesterEngine()` (task 6); App composition calls it (task 7) |
| Hosted service | `EngineHost` registered once as both `IEngineHost` and `IHostedService` |
| Storage | No new table or column. Reads/writes `Runs`, `RunSamples`, `Activity`, `Devices`, `LinkSettings`, `Settings` through PRP 05's stores |
| Files written | none beyond `data\networktester.db*` |
| Capabilities | `peer-link-v1` added to `LocalCapabilities` |
| Activity rows | Test (both ends): EventText = profile name ("Commission link"), DevicesText "HQ ↔ Branch-02", StartedByText "a.lee on HQ", GrantedText "400 Mbit/s · 10 s each way · 4 streams" / "Asked 800 Mbit/s, granted 400 Mbit/s · 20 s" / "50 pps · 30 s", VolumeBytes = bytes moved, OutcomeText = `RunOutcome.DisplayText`, RunId, PeerId. App closed: "App closed", "DR-Site", "—", "—", null, "Not running (app closed)". Address changed: "Address changed", "Branch-02", "—", "10.20.0.5 → 10.20.0.9", null, "Saved". |
| PRP 09/10/11 hooks | keyed `ITestRunner`/`ITestResponder`; `SessionTable.TryGetArmed`, `HasArmedSessionFrom`, `NotifyTcpAdmitted`, `ArmedSession.LearnPort`; `IEngineComponent` for data ports; `RunSample.EchoBatch`; `ITestSession.PeerResultAsync` |
| PRP 12/14/20 hooks | `IPeerLinkMessageHandler`, `PeerLinkManager.FactsChanged`, `ReachabilityRules`, `ResponderSessionHost.SessionStarted/Ended`, `IRunCoordinator.RunStarted/RunEnded`, `IEngineHost.ApplySettingsAsync`, `PortAvailability` |

## 6. Validation loop

### Level 1 — build & style
```bash
dotnet build NetworkTester.sln -warnaserror
dotnet format NetworkTester.sln --verify-no-changes
```

### Level 2 — unit and loopback tests
Fakes (built in task 8): `FakeTestRunner` configured as echo (reports one `EchoSecond` + `EchoBatch` per fake
second, honours `ct` within 50 ms) or as heavy throughput, with the matching `FakeTestResponder`. Two engines on
`LoopbackPair`, random ports, `InMemory*` stores, `FakeTimeProvider` where time matters.

| Test | Asserts |
| --- | --- |
| `EngineSettingsCache_StoredValues_OverrideDefaults` | `Ports.Control = "47300"` → `ControlPort 47300`; absent keys → `NetworkTesterDefaults` |
| `EngineSettingsCache_UnparsableValue_FallsBackToDefaultAndLogs` | G14 |
| `EngineOptionsValidator_SamePortForControlAndData_Fails` · `_PortOutOfRange_Fails` | — |
| `PortAvailability_PortHeldByOtherSocket_ReturnsPortInUseAndSuggestsNextFree` | Suggested port binds for TCP and UDP |
| `PortAvailability_AccessDeniedInsideExcludedRange_ReturnsExcludedRange` | Fake `ILocalSystemInfo` ranges + fake bind error 10013 |
| `PortAvailability_Suggestion_SkipsEveryExcludedRange` | Ranges 47200–47299 and 47300–47350 → suggestion 47351 |
| `EngineHost_ControlPortInUse_ReportsFailureAndKeepsEngineRunning` | `ResponderStatus.Failure == PortInUse`, `SuggestedPort` set, peer links still start |
| `EngineHost_Started_ReportsListeningEndpointAndSince` | — |
| `EngineHost_StopAppClosing_SendsStopAndByeWithinOneSecond` | Running fake run + peer link → peer receives `Stop{appClosing}` and `Bye{appClosing}`; `StopAsync` < 1 s (Timing trait, generous bound 1.5 s) |
| `EngineHost_StartTwice_IsIdempotent` | Hosted service + explicit call |
| `ResponderSessionHost_TestRequest_ArmsSessionBeforeAccept` | `SessionTable.TryGetArmed(token)` true when `TestAccept` is read |
| `ResponderSessionHost_Preflight_GrantsWithoutArming` | Empty token/key; `LightSessionCount` unchanged |
| `ResponderSessionHost_RateAboveLimit_GrantsClampedWithReason` | Requested 800, limit 600 → granted 600, reason "Branch-02 allows at most 600 Mbit/s, so the test runs at that" |
| `ResponderSessionHost_ThroughputNotAllowed_RejectsNotAllowed` | `AllowThroughputFromPeer = false` |
| `ResponderSessionHost_HeavyLeaseHeld_RejectsBusyWithWhoAndUntil` | `busy{userName, fromDevice, untilUtc}` |
| `ResponderSessionHost_SeventhHeavyTestInOneHour_RefusedWithDomainReason` | Default 6 per hour; the count reaches `GrantContext.HeavyTestsInLastHour` and the refusal and its text come from `LimitPolicy.Grant`; survives restart (G15) |
| `ResponderSessionHost_NinthLightSession_RejectsBusy` | P-9.4 |
| `ResponderSessionHost_SecondLatencyRunOnPair_RejectsBusyLatencyRun` | Either direction (P-9.5) |
| `ResponderSessionHost_UnknownKind_RejectsUnknownKind` | Raw JSON with `$kind: "udpBlast"` (G13) |
| `ResponderSessionHost_InitiatorFallsSilent_DeadManEndsSessionAtGrantedPlusFive` | `FakeTimeProvider`; session disarmed, lease released at granted + 10 s |
| `ResponderSessionHost_ResultAck_SavesResponderCopyWithSameOutcome` | Responder `Runs` row `IsInitiator = false`, same `RunId`, same outcome text |
| `HeavyLease_Expired_IsFreeAgain` · `HeavyLease_ReleaseOtherRun_KeepsLease` | — |
| `SessionTable_TryGetArmed_DoesNotAllocate` | `GC.GetAllocatedBytesForCurrentThread` delta 0 over 10,000 lookups (Timing trait not needed) |
| `SessionTable_RevokedPeer_AllSessionsDisarmed` | — |
| `SessionTable_FirstLearnedPort_RaisesInboundContactOnce` | — |
| `RunCoordinator_QuickCheckPlan_RunsPhasesInOrderOnOneConnection` | Fake runners; listener counts exactly one `test` connection; phases Connecting → Connect time → Latency → Saving |
| `RunCoordinator_ConcurrentSpecsInPhase_OneStartBeginsBoth` | G4, `PhasePlan.Concurrent = true` |
| `RunCoordinator_NonConcurrentPhase_RunsSpecsInOrder` | `Concurrent = false` (Find MTU): the second spec's `TestRequest` is sent only after the first spec's `Result`; one `Start` each |
| `RunCoordinator_PeerSendsStopAppClosing_RunEndsStoppedAppClosedAtPeerPartial` | Initiator side: outcome = `RunOutcome.StoppedAppClosed("Branch-02")`, partial samples kept, Activity outcome "Stopped: app closed at Branch-02 · partial" |
| `EngineHost_StopAppClosingDuringRun_LocalRunSavedStoppedAppClosedAtThisDevice` | Closing side: run saved `StoppedAppClosed("HQ")` within the 700 ms cap, never left `Running` (G7) |
| `ResponderSessionHost_InitiatorStopAppClosing_ResponderCopyStoppedAppClosedAtInitiator` | Responder copy "Stopped: app closed at HQ · partial", no `ResultAck` needed |
| `RunCoordinator_HeavyRun_AcquiresLeasesInAscendingDeviceIdOrder` | Recorded acquisition order for both id orders |
| `RunCoordinator_ServingHeavyTest_RefusesToStartHeavyRun` | P-9.2 |
| `RunCoordinator_Stop_EndsWithinOneSecondAndKeepsPartial` | Outcome `Stopped`, `IsPartial`, `DisplayText` "Stopped by a.lee at 0:14 · partial"; responder copy agrees |
| `RunCoordinator_PeerRejectsHeavyPhase_LightPhasesStillRun` | §8 Q5 |
| `RunCoordinator_DialFails_RunFailedWithDialText` | "Network Tester is not running there." |
| `RunCoordinator_BothEnds_RecordOneRunIdAndActivityRow` | Both stores: one `Runs` row and one Test Activity row each, same `RunId` |
| `RunCoordinator_SnapshotUpdates_AtMostOncePerSecond` | `FakeTimeProvider`; 10 fake samples within a second → one `Updated` |
| `RunCoordinator_Preflight_ReturnsGrantsAndReasonsWithoutLoad` | No session armed at the responder |
| `RunQueries_StoredRun_SnapshotEqualsLastLiveSnapshot` | Deep equality except `IsLive` |
| `SampleChunkCodec_EveryKind_RoundTrips` | Theory over all `SampleChunkKind`s incl. seq wrap, null fields, negative deltas |
| `SampleChunkCodec_UnknownFormatVersion_ThrowsNamingKind` | — |
| `HourlyChunkWriter_SamplesAcrossHourBoundary_WritesTwoChunks` | ChunkIndex 0 and 1 |
| `OrphanRunRecovery_RunningRowAfterAppClose_FailedAppClosedAt` | "Failed: app closed at 09:14" |
| `OrphanRunRecovery_RunningRowBeforeBoot_FailedPcRestartedAt` | Uptime fake → "Failed: PC restarted at 07:58" |
| `PeerLinkManager_BothCanDial_LowerDeviceIdDials` · `_OnlyPeerCanDial_WaitsForInbound` | G8 |
| `PeerLinkManager_ByeAppClosing_PeerNotRunningAndActivityRow` | `Reachability.NotRunning`; "Not running (app closed)" row |
| `PeerLinkManager_DialRefused_PeerNotRunning` · `_DialTimedOut_PeerNotNotRunning` | Refused vs timeout (FEATURES 2.2) |
| `PeerLinkManager_AddressAnnounce_StoresPreviousAndChangedTime` | `PreviousAddress`, `AddressChangedUtc`, Activity row |
| `EngineHost_ApplySettingsAddressChanged_SendsAddressAnnounceOnEveryPeerLink` | FEATURES 2.1 *Peer address changes*: every connected peer receives `AddressAnnounce{new}` |
| `PeerLinkManager_Redial_ReResolvesFqdnEachConnect` | Fake resolver returns 10.20.0.5 then 10.20.0.9 for `branch02.example.lan`; the second dial targets .9 (no cached IP) |
| `PeerLinkManager_LinkDrops_RedialsWithBackoff` | 5, 10, 20 s with `FakeTimeProvider` |
| `PeerLinkManager_TwoLinksForOnePair_KeepsDesignatedOne` | — |
| `PeerDirectory_Peers_NonRevokedFirstThenRevoked` | — |
| `PeerDirectory_Revoke_KillsConnectionsSessionsAndWritesRevokedRow` | Open run connection closed at once; sessions disarmed; deny list; Activity "Revoked … Identity added to deny list" |
| `PeerDirectory_SaveLinkSettings_RaisesChanged` | — |
| `Engine_NoRemoteControlMessage_ExistsInCatalogue` | Reflection over `MessageTypes`: no type besides P-4's (P-9.6) |

```bash
dotnet test tests/NetworkTester.Engine.Tests/NetworkTester.Engine.Tests.csproj -c Release --filter "FullyQualifiedName~Hosting|FullyQualifiedName~Sessions|FullyQualifiedName~Runs|FullyQualifiedName~Peers"
dotnet test NetworkTester.sln -c Release
```

### Level 3 — run it
```bash
dotnet run --project src/NetworkTester.App -c Release
```
- [x] The app starts (PRP 00's shell); the Logs table has "Responder listening on <ip>:47200" at Information.
- [ ] Start a second copy of the app's engine on the same PC with the same port (a test host) → the first logs
      nothing new; the second reports `PortInUse` with a suggestion.
- [ ] With `netsh int ipv4 add excludedportrange protocol=tcp startport=47200 numberofports=1` (admin, then delete
      it) → `ExcludedRange` and a suggestion outside the range.
- [ ] Close the app: a paired test peer logs `Bye{appClosing}` and shows `NotRunning`; the close takes < 1 s.
- [x] Nothing outside `data\` changed.

## 7. Anti-patterns

- ❌ Don't clamp anywhere but `LimitPolicy.Grant` (Domain) — and don't skip it on the responder because "the UI
      validated it" (P-9.1).
- ❌ Don't answer on a data port, or send `TestAccept`, before the session is armed (P-12.1, P-4.1).
- ❌ Don't add a message that changes the other device's settings or limits (P-9.6, FEATURES 2.7.11).
- ❌ Don't compute statistics, verdicts or text in the coordinator — analysers (PRP 03), findings/badges (PRP 04),
      `DisplayText` (PRP 02).
- ❌ Don't make two snapshot builders (live vs stored); don't raise `Updated` more than once per second.
- ❌ Don't let a Responder failure stop the engine or the app; don't show a MessageBox.
- ❌ Don't use `Progress<T>`, `Task.Run` per sample, or unbounded channels on the sample path.
- ❌ Don't store one row per probe — hourly chunks only (FEATURES 2.5).
- ❌ Don't hard-code ports or paths; everything from `EngineOptions` / `IAppPaths`.
- ❌ Don't log session tokens, MAC keys or granted secrets (CLAUDE.md § Security).

## 8. Open questions

| # | Question | Blocking? | Default if unanswered |
| --- | --- | --- | --- |
| 1 | `IMonotonicClock` ownership. | — | Closed: contracts.md § 5.3 gives the interface (`long NowNs()` only) to 08 and `TimeProviderMonotonicClock` to 09. |
| 2 | Rows for `LiveLinkSummary`, `BusyInfo`, `ILoadContext`, `LoadedSpan`, `LiveCounters`, `PhaseGrant`, `EngineStopReason`, `RunSessionEventArgs`. | — | Closed: added to contracts.md § 5.3 (owner 08). `ResponderFailure`, `InboundContactEventArgs`, `ResponderSessionEventArgs` are added in the same piece of work if still missing. |
| 3 | Responder outcome when the initiator vanishes without `Stop` (FEATURES: "marks its copy the same way"). | no | `Failed`, reason "<initiator> stopped answering at hh:mm" — `RunOutcome.DisplayText` "Failed: HQ stopped answering at 09:14". |
| 4 | Text when this device is serving a heavy test and the operator starts a heavy run here. | no | "This device is serving a heavy test for r.singh (from Branch-03) until 09:40." (mirrors the TestModal busy line). |
| 5 | A heavy phase rejected mid-run (lease taken between preflight and Start). | no | That phase and later heavy phases `Failed`/`NotRun` with the reject text; light phases still run; outcome `Completed` with the finding from PRP 04 if it has one, else the phase text. |
| 6 | Where do monitoring sessions run (peer link vs. a `test` connection), and do they count toward the 8 light sessions? | no | PRP 14 decides (default there: on the peer link, counted separately). This PRP only exposes `HandleRequestAsync` and the peer-link message seam. |
| 7 | Should `ApplySettingsAsync` rebind while a run is in progress? | no | Rebind the control listener only when no run is active; otherwise defer until the last run ends and log it. Data ports (PRP 09) follow the same rule. |
| 8 | Heavy-tests-per-hour counting basis after a crash (G15). | no | Count responder copies with `granted.heavy` started in the last 60 min from `Runs`. |

## Deviations

_Built 29 Nov 2026 in one pass._

**Contract and shape changes (contracts.md / protocol.md updated in the same work)**
1. `EngineOptions` is made by an internal `IOptionsFactory<EngineOptions>` (`EngineOptionsFactory`) over
   `EngineSettingsCache`, not by an `IConfigureOptions` (`EngineOptionsSetup.cs` does not exist): the record is
   init-only, so nothing can mutate it. `IOptionsMonitor<EngineOptions>` still rebuilds on the change token the cache
   signals after every load. Consequence for later PRPs: read `CurrentValue` when starting, never in a constructor.
2. `RunSessionEventArgs`, `RunUpdatedEventArgs`, `InboundContactEventArgs`, `ResponderSessionEventArgs` are sealed
   classes deriving `EventArgs` (CA1711 refuses a `...EventArgs` record), same members as the PRP's records.
3. *Protocol (additive):* `OutcomeDto` gained `StoppedAtMs?` (`ResultAck.outcome.stoppedAtMs`, optional, omitted when
   null): without it the responder's copy of a stopped run could only read "Stopped by a.lee · partial", not "... at
   0:14 ..." (§1, `RunCoordinator_Stop_...` "responder copy agrees"). The golden `ResultAck` is unchanged (null is
   omitted); `BodyValidator` checks it is >= 0. protocol.md P-4.1 also states G4 (`Start` begins every session armed
   since the previous `Start`).
4. `ControlConnection` (PRP 07) extended: `LastReceivedUtc` (any frame, Ping included) and the internal
   `PingReplyReceived` event, so "Up while Pings arrive" can be evaluated (Pings are never surfaced as frames).
5. `OrphanRunRecovery` also takes `IDeviceStore` (the Test Activity row needs the two device names). "app closed at
   hh:mm" uses the run's start time: the store's callback gets the run before its last chunk is read, so the start is
   the last moment this copy knowably ran it. A run started before boot reads "PC restarted at <boot hh:mm>".
6. `IMonotonicClock` has a stand-in implementation, internal `Runs/EngineClock` over `TimeProvider` timestamps,
   registered with `TryAddSingleton`; PRP 09 registers its `TimeProviderMonotonicClock` with `AddSingleton` (wins) and
   deletes `EngineClock`.
7. `ITestSession.PeerDataPort` is `NetworkTesterDefaults.DataPort`: the peer's data port travels in `PairIdentity`
   but is not stored on `PeerDevice`, and `HelloAck` does not carry it. **Gap for PRP 09** (store it, or add it to
   `HelloAck`). Every test of a concurrent phase sees every peer `Progress` (it carries no test kind); `Result`s are
   matched by `test`.
8. `SessionCounters` increments are methods (`CountBadMac()`, `CountRateLimited()`, `CountNatRebind()`, Interlocked);
   PRP 09's pseudocode `s.Counters.DroppedBadMac++` becomes `s.Counters.CountBadMac()`. `ArmedSession` is
   `IDisposable` (its `ProbeMac`) and is disposed when its session finishes: PRP 09's receive thread must tolerate a
   session finishing between `TryGetArmed` and the MAC check.
9. `SampleChunkCodec.EncodeHostMetrics(samples, kind)` overload writes the local or peer kind (the one-argument form
   writes local); `DecodeHostMetrics` reads both. Varint helpers are new internal `VarintWriter`/`VarintReader`:
   the LEB128 code of `LogHistogram` and `ResultEncoding` is private to their formats (searched first, C-2).
10. `PeerLinkManager` takes `HeavyLease` (for `PeerStatus.busy`) instead of `ResponderSessionHost`; `PeerDirectory`
    is also an internal `IEngineComponent` (order 310, refresh every 10 s so "Up" lapses) with an internal
    `PeerRevoked` event the coordinator subscribes to (avoids a DI cycle coordinator <-> directory).
11. No separate `peerLink` connection counter: per peer the link manager keeps exactly one link (G8 rule) and closes
    any other with `Bye{done}`; unpaired identities cannot open one.

**Behaviour decisions (no contract change)**
12. A served heavy run keeps the responder's heavy lease until its connection ends (or the lease expires at granted
    + 10 s), not per test, so a Commission link's two heavy directions are one lease; heavy-tests-per-hour counts
    runs, a run's second heavy phase is not counted again (`HeavyTestCounter.CountInLastHour(except: run)`).
13. The responder copy's plan is built from the TestRequests it received (phase names "Throughput forward/reverse",
    no estimate), its summary is empty (the initiator computes), its Test row's `VolumeBytes` is null.
14. Activity `GrantedText`: unclamped throughput "400 Mbit/s · 10 s each way · 4 streams"; clamped "Asked 800 Mbit/s,
    granted 400 Mbit/s · 20 s" (sum of the directions, as Activity.dc.html); otherwise "50 pps · 30 s"; connect-only "—".
15. `RunSnapshot.Request` is derived from the stored plan (`RunSnapshotBuilder.RequestOf`), and `SetupText` from the
    granted specs and the link settings, in both the live and the stored path, so the two snapshots are equal.
16. Control-path safety budgets in the coordinator (5 s TestRequest reply, 30 s Result wait, 1 s after Stop) are real
    time, not the injected `TimeProvider`: a `FakeTimeProvider` test can never hang on them. When either app is
    closing or the peer is gone the Result is not waited for at all (the 700 ms cap of G7 must hold).
17. The local device row follows the settings at start and on `ApplySettingsAsync` (`Device.Name`, advertised and
    interface address, ports), so Hello/HelloAck carry them.
18. New peers are picked up by the link manager's reconcile pass (every 30 s, on an inbound link, after Edit /
    revoke); PRP 16 may call the internal `ReconcileAsync` after pairing for an immediate link.
19. App composition (task 7): besides `AddNetworkTesterEngine()`, a `DatabaseStartup` hosted service migrates the
    database before the engine starts (without it the engine fails on a missing table; stand-in until PRP 15 moves
    the step before the host; App.xaml.cs untouched) and `StorageSettingsBridge` hands `Logging.*`/`Storage.*` to
    `DbLoggerProvider` and `DiskSpaceGuard` (contracts.md § 6 "PRP 08 sets them").

**Tests and harness**
20. PRP 07's `FakeDeviceStore` / `FakeActivityLog` serve as the in-memory device store and activity log (T-9: not
    duplicated as `InMemoryDeviceStore`/`InMemoryActivityLog`); added `InMemoryStorageMaintenance`,
    `FixedOptionsMonitor<T>`, `PortReservation.ReserveStaticTcp()`. `TestDevice` (PRP 07) now registers an
    `InMemoryRunStore` and `InMemorySettingsStore`, which the new `test`/`peerLink` handlers need to be built. The
    `LoopbackOptions.Udp` impairment slot is left to PRP 09 (no data path exists yet). PRP 22 Stage B rows ticked.
21. `PeerLinkManager_Redial_ReResolvesFqdnEachConnect` asserts that every dial names `branch02.example.lan` (never a
    cached IP); `ControlDialer` re-resolves on every call (PRP 07). There is no resolver seam to return .5 then .9.
22. `RunCoordinator_QuickCheckPlan_...` proves the phase order through the stored phase list and the granted-spec
    order. Extra tests beyond §6: `EngineSettingsCache_InvalidSet_...`, `EngineOptionsValidator_Defaults_Succeed`,
    `..._InterfaceAddressNotAnIp_Fails`, `PortAvailability_SuggestionAtTheTop_WrapsToTheDynamicRange`,
    `EngineHost_RetentionTimer_RunsFiveMinutesAfterStartAndHourly`, `SessionTable_LightSessions_...`,
    `ResponderSessionHost_HeavyTestsBeforeRestart_StillCountTowardTheHourlyCap` (G15),
    `SampleChunkCodec_PayloadOfAnotherKind_IsRefused`, `OrphanRunRecovery_EndedRuns_AreLeftAlone`,
    `RunQueries_UnknownRun_ReturnsNull`.

**Failures seen while building (each captured from its .trx, none dismissed)**
23. *Real bug, fixed:* `PeerLinkManager_ByeAppClosing_PeerNotRunningAndActivityRow` failed once in 20 full runs:
    "System.TimeoutException : PeerLinkManager_ByeAppClosing_PeerNotRunningAndActivityRow: the awaited task did not
    complete within 10 s." (line 69, waiting for NotRunning). Cause: `PeerLinkManager.StopAsync` cancelled the link
    loops BEFORE sending `Bye{appClosing}`; the cancelled loop closed the connection first, the Bye never left, and a
    non-designated peer only learnt "not running" 30 s later. Fixed: Bye first, then cancel (also in `RemoveAsync`);
    `RunSession` likewise starts its `Stop` write before cancelling the runners.
24. *Test race, fixed:* `EngineHost_ControlPortInUse_ReportsFailureAndKeepsEngineRunning` failed once (first runs):
    "Expected a value." (`SuggestedPort` null). Most likely cause (not proven): the control port came from the
    ephemeral range, and the 200-candidate upward walk met the suite's own ephemeral / TIME_WAIT loopback sockets. The
    test (and `PortAvailability_PortHeldByOtherSocket_...`, whose re-bind failed once with "Only one usage of each
    socket address (protocol/network address/port) is normally permitted.") now use a static port below the dynamic
    range (`PortReservation.ReserveStaticTcp`). Product note: a Responder configured on an ephemeral port can get no
    suggestion; `SuggestedPort` is nullable for that.
25. *Test race, fixed:* `RunCoordinator_SnapshotUpdates_AtMostOncePerSecond` failed once in 20 runs: "Expected
    session.Current.RttSeconds not to be empty." (`FirstSecond` completes when the fake runner reports, before the
    sample pump has taken the sample). That assertion was removed there; live seconds are asserted deterministically
    in `RunQueries_StoredRun_SnapshotEqualsLastLiveSnapshot`.
26. *Not this PRP, recorded:* PRP 05's `DbLogger_100kEntriesFrom8Threads_NeverBlocksOver1ms` ([Timing]) failed in 6
    of one batch of 20 runs, e.g. "Expected worst to be less than 50.0 because only a GC pause, never SQLite's busy
    wait (up to 30 s), may stretch one call, but found 55.2429" (others 55.8, 130.6, 100.8, 52.7 ms), all while
    `scripts/trace-snapshot.ps1` walked 1.5 M files on the same disk for Level 3; zero failures of it in the other
    batches. Left to PRP 05/22 to judge the bound; not changed here.
27. PRP 07 Deviation 33 (unnamed Engine failure): no PRP 07 test failed in any of the 50+ full Release runs made here
    (each with a .trx kept); still unexplained, still open.

**Level 3 (run it)**
28. Done on this PC: the Release app started (database pre-created from `dotnet-ef migrations script` with
    `Device.InterfaceAddress = 127.0.0.1`, so the first listen could not raise a Windows Firewall prompt); the Logs
    table had "Responder listening on 127.0.0.1:47200" (Information) and 127.0.0.1:47200 was listening; closing the
    window (WM_CLOSE) took 162 ms and logged "Engine stopped"; no `NetworkTester-` KSP key remained;
    `trace-snapshot.ps1` before/after: "Result: CLEAN apart from OS run records" (0 attributed changes, 0 firewall
    rules, 0 event-log entries). The throwaway `data\` folder in bin was deleted afterwards.
29. Not run, covered by automated tests instead: a second copy on the same port (`EngineHost_ControlPortInUse_...`;
    two app instances would share one data folder until PRP 15's single-instance guard); the excluded-port range
    (needs an admin `netsh` change to this PC; `PortAvailability_AccessDeniedInsideExcludedRange_...` with a fake bind
    error); a paired peer seeing `Bye{appClosing}` (needs a second PC; `EngineHost_StopAppClosing_SendsStopAndBye...`
    and `PeerLinkManager_ByeAppClosing_...` on the loopback pair).

**Review fixes (after the build; each with a test)**
30. *Protocol (bound added):* a hostile `ResultAck{outcome.stoppedAtMs}` above `TimeSpan.MaxValue` ms made
    `TimeSpan.FromMilliseconds` throw after the run was marked acknowledged, so the responder's copy stayed `Running` and
    no `Error` was sent. `BodyValidator` now bounds it (protocol.md P-4.1), and the outcome is converted before `Acked`
    is set (`ResponderSessionHost_ResultAckStoppedAtBeyondTimeSpan_BadMessageAndCopyNotLeftRunning`,
    `Unwrap_OversizedFields_ThrowInvalidData("stoppedAtMs")`).
31. *Admission is atomic:* the light-session cap, the lease and the "one Latency run per pair" rule were check-then-act
    across `await`s, so concurrent `TestRequest`s on different connections could arm more than 8 light sessions. All
    synchronous admission steps (decide, lease, register, arm) now run under one lock; `RunRegistry.TryAdd` refuses a
    second Latency run on a pair in the same step as the insert, on both the responder and the coordinator
    (`ResponderSessionHost_ConcurrentLightRequests_NeverArmMoreThanTheCap`).
32. *Protocol (responder rule, no new message):* a half-refused concurrent phase (or the initiator's own lease lost after
    the peer accepted) left an accepted session pending, and the next phase's `Start` served it (G4). A `TestRequest`
    for a different `phase` now disarms the sessions still pending from the abandoned one (protocol.md P-4.1;
    `ResponderSessionHost_HalfRefusedPhase_NextStartBeginsOnlyTheNextPhasesSession`).
33. A session that expired before `Start` stayed in the pending list and a late `Start` served it with a disposed MAC
    and an undisposed dead-man timer. Expiry removes it from the pending list under the connection's lock, and
    `StartPending` skips cancelled entries (`ResponderSessionHost_SessionExpiredBeforeStart_IsNeverServed`).
34. A runner exception (other than the run's own cancel) failed the whole run as "internal error" and skipped
    `Unregister`. It now fails that test only and the run goes on (`RunCoordinator_RunnerThrows_ThatPhaseFailsAndLaterPhasesRun`).
    A `TestRequest` with no reply in 5 s fails the phase and the run with "Branch-02 did not answer the test request.";
    unlike the review's suggestion, later phases are NOT requested: replies are matched in order, so after a missing
    one no later reply on that connection can be trusted (`RunCoordinator_PeerNeverAnswersTestRequest_RunFailedWithNoAnswerText`).
35. `PeerStatus` was sent only at link-up, so the peer's `Busy` missed a heavy test that started later. `HeavyLease` has
    an internal `Changed` event (taken or released); the link manager re-sends `PeerStatus` on every open link; expiry
    needs no event since `PeerDirectory` already drops a `Busy` past its `UntilUtc`
    (`PeerLinkManager_HeavyLeaseTakenAndReleased_PeerSeesBusyThenFree`).
36. §6's `PeerLinkManager_AddressAnnounce_StoresPreviousAndChangedTime` was missing; added (a raw `AddressAnnounce` on
    a peer link). `EngineHost` now takes `ILocalSystemInfo` so a cleared device name falls back to the hostname
    (`EngineHost_DeviceNameCleared_FallsBackToHostname`). `PortAvailability.SuggestFree` is bounded by steps as well as
    by bind attempts, so excluded ranges covering every candidate return null instead of looping
    (`PortAvailability_EveryCandidateExcluded_ReturnsNullInsteadOfLooping`).
37. Smaller: the lease-race refusal sentence now comes from `LimitPolicy.Grant` (as contracts.md § 5.3 says); the
    coordinator's sentences (serving-heavy, Latency-run, refused-request, missing-capability, no-answer) moved to
    `RunActivityText`; the unused `StopAllAsync(reason)` parameter and `ServedTest.Started` were removed.
