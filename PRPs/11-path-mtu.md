---
id: 11-path-mtu
title: Path MTU discovery (Find MTU)
status: done
depends_on: [09-timing-udp-echo-connect]
milestone: mvp
confidence: 7/10
---

# PRP 11 — Path MTU discovery (Find MTU)

## 1. Goal

Add Find MTU. At the end of this PRP `PathMtuRunner` and `PathMtuResponder` are registered keyed by
`TestKind.PathMtu`, use the `Mtu` / `MtuAck` probe types on PRP 09's shared UDP data port, and find the path
MTU **in both directions** by a DF-set, packetisation-layer binary search (RFC 8899 style, no reliance on
ICMP) from 548 B (IPv4) / 1,232 B (IPv6) up to 1,472 / 1,452 B payload, 3 tries per size, with a per-try
timeout of max(300 ms, 3 × idle RTT). A local `WSAEMSGSIZE` is recorded as the local PMTU cache, never as
loss; whether ICMP Fragmentation Needed came back or the oversized probes were blackholed is recorded; one
non-DF 1,472 B probe checks whether fragments pass. The Commission link's "Find MTU · both directions"
phase runs, its raw steps become `MtuSummary` through PRP 03's `MtuAnalyzer` and the PathMtu findings
through PRP 04, and both devices log the run in Activity.

**Definition of done**
- [x] `PathMtuRunner` / `PathMtuResponder` exist in `NetworkTester.Engine.Runners.PathMtu` and are registered
      keyed by `TestKind.PathMtu`; capability `path-mtu-v1` advertised.
- [x] `UdpDataPort` dispatches `ProbeType.Mtu` / `MtuAck` to the session's handler and drops MTU probes outside
      `ProbeLimits` (548–8,972 B v4 / 1,232–8,952 B v6) and any probe whose type does not match the armed
      session's test kind.
- [x] Forward (initiator → responder) and reverse (responder → initiator, responder probing the learned
      initiator endpoint) both produce `MtuProbeResult` steps; the initiator needs no inbound firewall rule.
- [x] Through the impairment proxy capped at 1,372 B payload, the result is "Path MTU 1400 (IPv4)" input
      (`MtuSummary` forward 1,400).
- [x] A fake channel returning `MessageSize` above a size records `LocalMessageSize` and the cache value; a
      silent drop above the cap records blackholed.
- [x] Every Find MTU run writes one `ActivityKind.FindMtu` row on each device.
- [x] Commission link's FindMtu phase shows "Find MTU 1,400 B" (`PhaseProgress.ValueText` input) and the stored
      run has `Summary.Mtu`.
- [x] The three `CLAUDE.md` validation commands pass.

## 2. Why

- "MTU faults are the most common commissioning failure on tunnels" (FEATURES 2.3.8); IPsec is a stated
  link type, so Find MTU is MVP and part of Commission link (decided Q7). Quick check and Latency only carry
  the large-packet check (PRP 09) and point here ("Run Find MTU").
- It unblocks PRP 18's Phases column ("Find MTU 1,400 B") and findings ("Large packets pass both ways (path MTU
  1,400 B): no tunnel fragmentation problem"), and PRP 19's Activity rows.
- Design references: `RunDetail.dc.html` phases `ok('Find MTU', '1,400 B')` and the findings list;
  `TestModal.dc.html` phase "Find MTU · both directions".

## 3. Scope

**In scope**
- `PathMtuRunner` (initiator): forward search on its own connected UDP socket; in reverse mode it
  announces its endpoint and answers the responder's probes with `MtuAck`.
- `PathMtuResponder`: forward mode acknowledges each `Mtu` probe with a 72 B `MtuAck` (P-8.5); reverse mode
  runs the search towards the learned initiator endpoint from the data port.
- Binary search, tries, per-try timeout, probe spacing (keeps the session light), `WSAEMSGSIZE` handling,
  ICMP-returned vs blackholed detection, forward non-DF fragment check.
- `UdpDataPort` changes: MTU size bounds and type/kind match (extends PRP 09's pipeline).
- Coordinator: set `PathMtuSpec.PerTryTimeout` from the run's idle RTT before the `TestRequest`; map steps
  to `RunSample.MtuStep` progress and to `PhaseProgress` value text input.
- Activity row on both ends.

**Explicitly out of scope** (owner in brackets)
- `MtuAnalyzer`, `MtuSummary` maths (path MTU = largest passing payload + 28/48, overhead guess) — **PRP 03**.
- Finding wording ("Path MTU 1400 (IPv4), about 100 B tunnel overhead likely", "TCP may work while large
  UDP/VPN frames fail", "local PMTU cache says X") — **PRP 04**.
- Run detail / Activity UI — **PRPs 18 / 19**.
- Jumbo frames above 1,472 B (ceiling up to 8,972) — the probe bounds allow it, the MVP planner does not
  search above 1,472 / 1,452 (FEATURES 2.3.8 "up to 8972 for jumbo frames" is not in the MVP phase text).
- Sizing UDP throughput packets from the result and the expected goodput ceiling — **Phase 2** (2.3.5, 2.9),
  not built.
- A standalone "Find MTU" button outside Commission link — not in the MVP mockups (the profile phase only).
- Reverse-direction fragment check — not built (§8 Q2).

## 4. Context

### Design references
| What | Where |
| --- | --- |
| Types and owners | `PRPs/ai_docs/contracts.md` § 3.1 (`PathMtuSpec`, `TestDirection`, `MtuProbeResult`), § 3.2 (`MtuAnalyzer`, `MtuSummary`), § 4 (`ProbeType`, `ProbeFlags.NoDf`, `ProbeLimits`), § 5.3 (`ITestRunner`, `ITestResponder`) |
| Probe and ack layout, sizes, DF, reverse direction | `PRPs/ai_docs/protocol.md` P-8, P-8.2, P-8.3, P-8.5, P-12.2, P-12.3, P-13 (MTU per-try timeout) |
| Maths and findings | `PRPs/ai_docs/measurement.md` M-14, M-17 (`PathMtu`) |
| Feature text | `docs/FEATURES.md` 2.3.8, 2.4 *Run a test* (Commission link phases), 2.7.6, 2.7.9 |
| Screens fed | `design/mockups/RunDetail.dc.html`, `design/mockups/TestModal.dc.html`, `design/mockups/Activity.dc.html` |

### Existing code to read first
| File | Why |
| --- | --- |
| `src/NetworkTester.Engine/Runners/UdpEcho/UdpDataPort.cs`, `IUdpProbeHandler.cs`, `IDatagramChannel.cs`, `SocketDatagramChannel.cs`, `SocketAddressBytes.cs` (PRP 09) | Shared socket, handler registration, the send/receive seam reused here. |
| `src/NetworkTester.Engine/Platform/IUdpSocketOptions.cs`, `IPreciseWaiterFactory.cs` (PRP 09) | DF on/off on the initiator's own socket; probe spacing. |
| `src/NetworkTester.Protocol/Probes/ProbeCodec.cs`, `ProbeMac.cs`, `ProbeLimits.cs` (PRP 06) | Header write/read, `MtuAck` received-size field (bytes 32..36), echo MAC over [0..64). |
| `src/NetworkTester.Engine/Runs/RunCoordinator.cs` (PRP 08) | Where the spec is adjusted before `TestRequest` and where phase value text is produced. |
| `src/NetworkTester.Engine/Persistence/IActivityLog.cs` (PRP 05), `Domain/Activity/ActivityEntry.cs` (PRP 02) | Activity row. |
| `src/NetworkTester.Domain/Profiles/ProfilePlanner.cs` (PRP 02) | How the FindMtu phase carries its `PathMtuSpec`(s). |

### Library / API notes
- Initiator: `Socket.DontFragment` toggled on its **own** connected socket for the single non-DF probe, then
  restored (never on the shared data socket — G3).
- Sends: `Socket.Send(ReadOnlySpan<byte>, SocketFlags, out SocketError)` → `SocketError.MessageSize` is the
  local PMTU cache refusing the size. Responder (shared socket): `SendTo(…, SocketAddress)` throws
  `SocketException` with `MessageSize` — catch, record, continue.
- Waiting for an ack: the initiator's dedicated thread uses `Socket.Poll(timeoutUs, SelectRead)` (no timers);
  the responder's reverse search thread waits on a `ManualResetEventSlim` signalled by the data-port receive
  thread (`Wait(TimeSpan)`).

### Known gotchas
| # | What bites | Fix |
| --- | --- | --- |
| G1 | Windows caches path MTU per destination after an ICMP Fragmentation Needed; later DF sends above it fail locally with `WSAEMSGSIZE`, and a fresh socket does not reset it (FEATURES 2.3.8). A second run may never see the ICMP again. | Record `LocalMessageSize` and treat the size as failing without waiting; cache value = largest size that did not fail locally; `IcmpSeen` only when a timed-out size is followed by a local `MessageSize` at or below it in the same run (M-14). |
| G2 | The data port receive buffer must hold the largest MTU probe; a 1,472 B buffer truncates and Windows reports `MessageSize` on receive. | PRP 09 sized it 65,536 B (its G5). Do not shrink it. |
| G3 | Toggling DF on the **shared** responder socket would let other sessions' echo replies leave without DF for that instant (violates P-8.3). | The fragment check runs forward only, from the initiator's own socket (§8 Q2). |
| G4 | Per-try timeout must not mistake a satellite/LTE RTT for loss. | `PerTryTimeout = max(300 ms, 3 × idle RTT p50)` set by the coordinator from the Latency phase result before the `TestRequest`; if no latency phase ran, 1 s. |
| G5 | On a LAN each ack returns in < 1 ms; an unspaced search sends 1,472 B probes back to back — up to ~1,000 pps ≈ 12 Mbit/s, a heavy session by FEATURES 2.7.2. | Space probes ≥ 50 ms apart (≤ 20 pps × 1,472 B ≈ 235 kbit/s, under the 256 kbit/s heavy floor), waited with `IPreciseWaiter`. |
| G6 | Reverse mode: the responder cannot dial the initiator, and a NAT/stateful firewall in front of the initiator drops unsolicited UDP. | The initiator first sends one `Mtu` probe at the floor size from the socket it will answer on; the responder `MtuAck`s it, which learns the endpoint (P-12.3) and opens the pinhole; then the responder probes that endpoint. |
| G7 | The ack is 72 B and DF-set, so it always fits; but an MTU probe's echo MAC covers only [0..64) — the padding is not authenticated. | Fine: the size is what is being measured; the responder writes the **received** payload size into bytes 32..36 of the ack (P-8.5), and the initiator compares it with what it sent. A mismatch is a failed try. |
| G8 | Loopback (127.0.0.1) has a ~64 KB MTU, so loopback tests always "pass" every size. | Correctness comes from the impairment proxy's size cap and the fake channel, never from loopback MTU. |
| G9 | IPv6 has no in-path fragmentation; a non-DF 1,452 B probe on IPv6 is meaningless. | Fragment check IPv4 only; IPv6 reports `FragmentsPass = null`. |
| G10 | Find MTU traffic looks like abuse to an IDS (FEATURES 2.3.8). | Activity row on both devices with the pair, who started it, and the result. |

## 5. Implementation blueprint

### Data model / contracts

```csharp
namespace NetworkTester.Engine.Runners.PathMtu;

public sealed class PathMtuRunner : ITestRunner          // keyed TestKind.PathMtu
{
    public PathMtuRunner(IUdpSocketOptions socketOptions, IPreciseWaiterFactory waiters, IActivityLog activity,
        TimeProvider timeProvider, ILogger<PathMtuRunner> logger);
    public TestKind Kind => TestKind.PathMtu;
    public Task<TestRunnerOutput> RunAsync(TestSpec granted, ITestSession session,
        IProgress<RunSample> progress, CancellationToken ct);   // granted is PathMtuSpec
}

public sealed class PathMtuResponder : ITestResponder    // keyed TestKind.PathMtu
{
    public PathMtuResponder(UdpDataPort dataPort, IPreciseWaiterFactory waiters, IActivityLog activity,
        TimeProvider timeProvider, ILogger<PathMtuResponder> logger);
    public TestKind Kind => TestKind.PathMtu;
    public Task<ResponderReport> ServeAsync(TestSpec granted, IResponderSession session, CancellationToken ct);
}
```

Internal (one per file, `Runners/PathMtu/`):
```csharp
internal sealed class MtuSearch                          // pure; unit-tested without sockets
{
    public MtuSearch(int floorBytes, int ceilingBytes);
    public int? NextSize { get; }                        // null when finished
    public void Report(int size, MtuTryOutcome outcome); // Acked | TimedOut | LocalMessageSize
    public int? LargestPassing { get; }
    public int? LocalCacheBytes { get; }                 // largest size not refused locally, when any was refused
    public bool IcmpSeen { get; }
    public bool FloorFailed { get; }
}
internal enum MtuTryOutcome { Acked, TimedOut, LocalMessageSize }
internal sealed class MtuProber                          // sends one size up to N tries over IDatagramChannel / data port
internal sealed class MtuAckWriter                       // builds the 72 B ack (P-8.5)
```

### Task list — in order

1. **READ** PRP 02's `ProfilePlanner` FindMtu phase: one `PathMtuSpec` per direction in the phase's `Specs`
   (**sequential**: `PhasePlan.Concurrent = false`, PRP 02; PRP 08 runs them in list order, one `Start` each) —
   the runner and responder must still be safe running both at once, as robustness only (separate sessions,
   separate sockets on the initiator).
2. **CREATE** `src/NetworkTester.Engine/Runners/PathMtu/MtuTryOutcome.cs`, `MtuSearch.cs` (search order below).
3. **CREATE** `MtuAckWriter.cs`, `MtuProber.cs`.
4. **MODIFY** `src/NetworkTester.Engine/Runners/UdpEcho/UdpDataPort.cs` (PRP 09): size bounds per `ProbeType`
   via `ProbeLimits` (Mtu: 548–8,972 / 1,232–8,952; MtuAck: exactly 72), and drop when the registered
   handler's `Type` does not match the probe's (`Echo` probe on an MTU session, `Mtu` on an echo session).
5. **CREATE** `PathMtuResponder.cs`:
   - forward: register an `IUdpProbeHandler` (`Type = Mtu`) that writes an `MtuAck` with the received size and
     sends it to the source (on the receive thread, no allocation), and sends one
     `Progress{mtu:{direction, sizeBytes, acked:true}}` per new size per second at most;
   - reverse: register a handler for `Mtu` (endpoint announce, acked like forward) and `MtuAck` (signals the
     search thread); on the first announce, start a dedicated thread "nt-mtu-rev" running `MtuSearch` towards
     the learned endpoint via `UdpDataPort.SendTo`; return `ResponderReport` with
     `mtu:{pathMtuBytes, localPmtuCacheBytes, fragmentsPass: null, icmpSeen}` plus the raw steps
     (`SampleChunkKind.Mtu` through the report, PRP 08's mapping);
   - append the Activity row (G10) at the end.
6. **CREATE** `PathMtuRunner.cs`:
   - open a connected UDP socket to `session.PeerAddress:PeerDataPort`, DF on, CONNRESET off (PRP 09 port);
   - forward: run `MtuSearch` with `MtuProber` (spacing ≥ 50 ms, `PerTryTimeout` from the granted spec), report
     `RunSample.MtuStep` per try; then (IPv4 only) the fragment check: DF off, one 1,472 B `Mtu` probe with
     `ProbeFlags.NoDf`, 3 tries, DF back on; `FragmentsPass` = acked (only meaningful when the forward path MTU
     < 1,500, else null);
   - reverse: send the endpoint announce (floor size), wait its ack, then answer every valid `Mtu` probe from the
     responder with `MtuAck` (verify token, probe MAC, size bounds; source is the connected peer) until the
     responder's `Result` arrives or the granted time + 10 s passes;
   - return the steps in `TestRunnerOutput` (forward) or the responder's steps (reverse); append the Activity row.
7. **MODIFY** `src/NetworkTester.Engine/Runs/RunCoordinator.cs` (PRP 08): before a FindMtu `TestRequest`, set
   `PerTryTimeout = max(300 ms, 3 × idle small-probe RTT p50 of this run's Latency phase)` (1 s when absent);
   after the phase, run PRP 03's `MtuAnalyzer` over both directions' steps → `Run.Summary.Mtu`; phase value
   text input = the smaller direction's path MTU (PRP 02/18 format "1,400 B").
8. **MODIFY** `src/NetworkTester.Engine/Hosting/EngineServiceCollectionExtensions.cs`:
   `AddKeyedSingleton<ITestRunner, PathMtuRunner>(TestKind.PathMtu)`,
   `AddKeyedSingleton<ITestResponder, PathMtuResponder>(TestKind.PathMtu)`; capability `path-mtu-v1`.
9. **MODIFY** `tests/NetworkTester.Engine.Tests/Support/` impairment proxy (PRP 22, living): add a per-direction
   `MaxPayloadBytes` cap that silently drops larger datagrams, and a `PassNoDf` switch that forwards probes
   flagged `NoDf` regardless of the cap (simulated fragmentation). Do not fork a second proxy.
10. **CREATE** tests (§6). Run §6 until green; fill *Deviations*.

### Pseudocode for the non-obvious parts

**Search order (both directions).**
```csharp
// Try the ceiling first: on a healthy path one size finishes the search.
// Then classic binary search on [lo, hi] where lo = largest passing (initially floor, verified), hi = smallest failing - 1.
int? Next()
{
    if (!_ceilingTried) return _ceiling;
    if (!_floorVerified) return _floor;                 // floor failing => FloorFailed, stop
    if (_lo >= _hi) return null;
    return _lo + (_hi - _lo + 1) / 2;                   // upper middle, so the loop ends
}
void Report(int size, MtuTryOutcome o)
{
    switch (o)
    {
        case Acked: _lo = Math.Max(_lo, size); if (size == _ceiling) _hi = size; break;
        case LocalMessageSize: _localRefused = true; _hi = Math.Min(_hi, size - 1); _cache = _lo; break;
        case TimedOut: _timedOutSizes.Add(size); _hi = Math.Min(_hi, size - 1); break;
    }
    // IcmpSeen: a size that timed out, then a LATER local MessageSize at a size <= it (M-14).
}
```

**One size, up to 3 tries (initiator forward).**
```csharp
for (int t = 1; t <= spec.TriesPerSize; t++)
{
    waiter.WaitUntil(Math.Max(clock.NowNs(), lastSendNs + 50_000_000), ct);    // G5 spacing
    writer.WriteMtu(buf[..size], seq++, flags);                                  // header + random padding + probe MAC
    lastSendNs = clock.NowNs();
    channel.Send(buf[..size], out var err);
    if (err == SocketError.MessageSize) { Record(size, t, localMessageSize: true); return LocalMessageSize; }
    if (WaitAck(seq - 1, spec.PerTryTimeout, out int receivedSize) && receivedSize == size)
    { Record(size, t, acked: true); return Acked; }
    Record(size, t, acked: false);
}
return TimedOut;
```

### Integration points
| Concern | Change |
| --- | --- |
| DI | `AddNetworkTesterEngine` — step 8 |
| Data port | size bounds + type/kind match — step 4 |
| Coordinator | per-try timeout, `MtuAnalyzer`, phase value — step 7 |
| Activity | `ActivityKind.FindMtu` row on both ends via `IActivityLog` |
| Storage | `SampleChunkKind.Mtu` via PRP 08's codec (extend it for `MtuProbeResult` if PRP 08 left it unimplemented) |
| Test harness | proxy size cap + `PassNoDf` — step 9 |

## 6. Validation loop

### Level 1 — build & style
```bash
dotnet build NetworkTester.sln -warnaserror
dotnet format NetworkTester.sln --verify-no-changes
```

### Level 2 — unit and loopback tests
`tests/NetworkTester.Engine.Tests/Runners/PathMtu/`.

| Test | Asserts |
| --- | --- |
| `MtuSearchTests.Search_CeilingPasses_FinishesAfterTwoSizes` | Ceiling + floor verification only. |
| `MtuSearchTests.Search_CapAt1372_FindsExactly1372` | Simulated oracle; at most 3 + ⌈log₂(924)⌉ sizes. |
| `MtuSearchTests.Search_FloorFails_StopsWithFloorFailed` | No further sizes. |
| `MtuSearchTests.Report_LocalMessageSizeAbove1400_RecordsCacheAndNoIcmp` | Cache = largest passing; `IcmpSeen` false (no prior time-out at or above). |
| `MtuSearchTests.Report_TimeoutThenLocalMessageSizeAtOrBelow_IcmpSeen` | M-14 rule. |
| `MtuSearchTests.Report_OnlyTimeouts_BlackholedNotIcmp` | `IcmpSeen` false, cache null. |
| `PathMtuLoopbackTests.Forward_ProxyCap1372_LargestPassing1372` | Through the proxy; analyser → path MTU 1,400 (IPv4). |
| `PathMtuLoopbackTests.Reverse_ProxyCap1372OnReturnOnly_ReverseFindsCapForwardFull` | Asymmetric caps per direction: forward 1,472, reverse 1,372. |
| `PathMtuLoopbackTests.Reverse_InitiatorNeedsNoListener` | The only initiator socket is the connected ephemeral one; the responder's probes arrive on it. |
| `PathMtuLoopbackTests.FragmentCheck_ProxyPassesNoDf_FragmentsPassTrue` | `PassNoDf` on, cap 1,372 → true. |
| `PathMtuLoopbackTests.FragmentCheck_ProxyDropsNoDf_FragmentsPassFalse` | → false. |
| `PathMtuLoopbackTests.FragmentCheck_PathAt1500_ReportsNull` | Not meaningful → null. |
| `PathMtuRunnerTests.Forward_FakeChannelMessageSizeAbove1400_LocalPmtuCacheRecordedNotLoss` | `LocalMessageSize` steps; no `TimedOut` for those sizes. |
| `PathMtuRunnerTests.Probes_SpacedAtLeastFiftyMilliseconds` | Fake clock/waiter: send times ≥ 50 ms apart. |
| `PathMtuRunnerTests.PerTryTimeout_FromSpec_Honoured` | Fake channel never acks → each try waits the granted timeout. |
| `UdpDataPortTests.MtuProbeBelow548_Dropped` / `UdpDataPortTests.MtuProbeAbove8972_Dropped` | Admission bounds, no ack sent. |
| `UdpDataPortTests.EchoTypeOnMtuSession_Dropped` | Type/kind match. |
| `UdpDataPortTests.MtuAck_NotExactly72Bytes_Dropped` | P-8.5. |
| `PathMtuResponderTests.Ack_CarriesReceivedPayloadSizeAndValidEchoMac` | Bytes 32..36 = received size; echo MAC verifies. |
| `RunCoordinatorMtuTests.PerTryTimeout_IdleRtt200ms_SetTo600ms` / `..._IdleRtt20ms_SetTo300ms` | max(300 ms, 3 × p50). |
| `PathMtuActivityTests.FindMtuRun_WritesOneActivityRowPerDevice` | Kind `FindMtu`, devices "HQ ↔ Branch-02", outcome text input present. |
| `CommissionEndToEndTests.CommissionLink_ProxyCap1372_SummaryMtu1400BothDirections` | `[Timing]`, shortened test plan (PRP 10 §8 Q5 hook). |

```bash
dotnet test tests/NetworkTester.Engine.Tests/NetworkTester.Engine.Tests.csproj -c Release
dotnet test NetworkTester.sln -c Release
```

### Level 3 — run it
Two PCs, paired, one of them behind a VPN or with a lowered interface MTU
(`netsh interface ipv4 set subinterface "<name>" mtu=1400 store=active` on a lab PC by its owner — this is a
system setting outside the folder; revert with `mtu=1500` afterwards, never done by the app):
- [ ] Commission link shows Find MTU 1,400 B; the stored run's `Summary.Mtu` forward/reverse match.
- [ ] Activity on both PCs shows the Find MTU row.
- [ ] A second run straight after shows the local PMTU cache path (no waiting at sizes above the cache).

## 7. Anti-patterns

- ❌ Don't rely on ICMP — the search must work when every ICMP is filtered.
- ❌ Don't count a local `WSAEMSGSIZE` as loss or as a timed-out try.
- ❌ Don't toggle DF on the shared data socket.
- ❌ Don't let the responder dial or probe anything but the endpoint learned from the initiator's own announce.
- ❌ Don't send probes back to back (G5) or wait with `Task.Delay`/`Thread.Sleep`.
- ❌ Don't compute the path MTU (+28/+48) or the overhead guess in the runner — PRP 03.

## 8. Open questions

| # | Question | Blocking? | Default if unanswered |
| --- | --- | --- | --- |
| 1 | Search to the exact byte, or stop at a granularity (e.g. 8 B)? | no | Exact byte (≈ 10 sizes, a few seconds per direction). |
| 2 | Fragment check in the reverse direction? | no | Forward only (G3); `MtuSummary.FragmentsPass` describes initiator → responder. |
| 3 | `PathMtuSpec` has no rate field; what rate limit does admission apply to an MTU session (P-12.2 "granted pps × 1.2")? | no | 20 pps (1 probe per 50 ms) → limit 24 pps; propose `NetworkTesterDefaults.MtuProbeSpacing = 50 ms` (gap C-G9). |
| 4 | Idle RTT for the per-try timeout: p50 or max? | no | Small-probe p50 of the run's Latency phase. |
| 5 | FEATURES 2.3.8 says the user sees "Find MTU per pair", and PRP 04's finding says "Run Find MTU", but the TestModal mockup offers Find MTU only inside Commission link (a heavy profile). | no | No standalone Find MTU in the MVP (§3). The finding reads "Run Find MTU (part of Commission link)." (PRP 04 § 8). A light standalone Find MTU profile is deferred and built only if the user asks. Flag it to the user. |

## Deviations

Built 29 Nov 2026 in one pass on this development PC (Windows 11 26300, .NET SDK 10.0.404, Release). Loopback results are
in the tests' output (`ITestOutputHelper`) and the trx files of the validation runs.

1. **Activity row: one per run per device, written by the run recorders, not by the runner/responder.** The two
   directions are two tests on two singleton plug-ins, so a row per test would be two rows per run. `RunSession.FinishAsync`
   (initiator) and `ResponderRunRecorder.SaveOutcomeAsync` (responder) append `RunActivityText.FindMtuRow` right after the
   Test row whenever the run granted a `PathMtuSpec`. Neither `PathMtuRunner` nor `PathMtuResponder` takes `IActivityLog`
   (§5 listed it). Wording (`Activity.dc.html` has no Find MTU row, so this is a proposal for PRP 19 to confirm): event
   "Find MTU", devices "HQ ↔ Branch-02", started by "a.lee on HQ", granted "both directions", outcome
   "Path MTU 1,400 B both ways" or "HQ → Branch-02 1,500 B · Branch-02 → HQ 1,400 B" ("not found" for a direction whose
   floor failed); with no MTU result, the run's outcome text and tone.
2. **Constructors** (contracts.md updated): `PathMtuRunner(IUdpSocketOptions, IPreciseWaiterFactory, TimeProvider, ILogger)`
   plus an internal one taking the `IDatagramChannel` factory (as `UdpEchoRunner`); `PathMtuResponder(UdpDataPort,
   IPreciseWaiterFactory, IMonotonicClock, SessionTable, ILogger)` (the clock and the session table, as `UdpEchoResponder`;
   no `TimeProvider`). The responder registers itself for `Mtu` and a private nested handler for `MtuAck`.
3. **No end message; the passive side ends by replaying the search (`MtuSearchMirror`).** A real bug, found by
   `CommissionEndToEndTests` on its first run (forward result 1,384 B instead of 1,400 B; tries
   `… 1356:ok 1414:lost×3 1385:lost×3 1370:lost×3 …`): the first end rule ("quiet for per-try + 1 s") ended the responder
   in the middle of the search. Sizes a tunnel blackholes never arrive, so two lost sizes in a row (1.8 s) looked like
   the end and every later probe went unanswered. The MtuLoopback tests had passed only because their 150 ms tries made
   six losses 0.9 s. Fix: the passive side (responder forward, initiator reverse) replays the deterministic `MtuSearch`
   from what arrives (a size arriving where another was expected = the expected one was given up) and waits
   (remaining sizes + 1) × tries × (per-try + 50 ms) + 1 s after the last arrival; an arrival the replay cannot explain
   (only possible when all of one size's acks were lost) falls back to the session budget. `MtuSearchMirrorTests` checks
   caps of 600, 1,200, 1,372 and 1,471 B: every gap between arrivals, and the end, fit the window. §5 step 6 said the
   reverse initiator answers "until the responder's Result arrives": runners never await the peer's Result (PRP 09
   convention; the loopback test session throws on it), so it uses the same replay, the budget (granted + 5 s) and Stop.
4. **Reverse announce** is resent at per-try intervals, up to `TriesPerSize` times; a valid probe from the responder also
   counts as announced (its ack may be the one that was lost). With no answer the reverse test ends with no steps.
5. **Responder side of the reverse result.** `Result.mtu` comes from `MtuAnalyzer` over the responder's own tries (path
   MTU, ICMP returned or blackholed). `localPmtuCacheBytes` stays null there: `MtuAnalyzer` derives the cache from forward
   (initiator-side) refusals only, and `MtuSummary.LocalPmtuCacheBytes` is this initiator's cache. A local `WSAEMSGSIZE`
   on the responder still fails its size at once (G1), through `UdpDataPort.SendProbe`.
6. **Reverse summary on the initiator.** The responder's `Result.mtu` is authoritative (`ReversePathMtu`,
   `IcmpReturnedReverse`; `ReverseLargestPayload` = path MTU − `MtuAnalyzer.OverheadBytes`). The sizes the initiator
   answered are its reverse steps (stored as that direction's chunk, index 1) and stand in only when no Result came. Each
   direction's output fills its own half of `Summary.Mtu` (`MtuSummaryMerge`), so after the phase `Summary.Mtu` is the
   analyser over both directions, as step 7 asks.
7. **Forward responder report.** It carries what arrived (analysed), so this device's own copy of the run gets
   `Summary.Mtu` too (`ResponderRunRecorder.AddMtuAsync`, read by its FindMtu row); `ResponderSessionHost` strips it from
   the forward `Result`, which describes only the responder's own (reverse) search.
8. **Coordinator (`RunCoordinator.ForRun`).** Besides the per-try timeout (G4: max(300 ms, 3 × the Latency phase's small
   p50), 1 s without one) it sets the floor and ceiling of the family the run's connection uses: the planner always plans
   IPv4 (FEATURES Q21), and the runner refuses a spec for a family other than its peer's.
9. **`GrantedDuration`** (PRP 08): the MTU extra sizes went from 2 to 4 (ceiling, floor, reverse announce, fragment check).
10. **Defaults** (§8 Q3 default adopted): `NetworkTesterDefaults.MtuProbeSpacing` 50 ms, `MtuProbeRatePps` 20 (the
    responder's token bucket admits × 1.2, 1 s deep, probes and acks alike), `MtuPerTryTimeoutWithoutLatency` 1 s.
11. **Data port.** PRP 09 already checked MTU sizes per type (`ProbeLimits.IsValidLength`); this PRP adds the type ↔ kind
    match (counted as `DroppedWrongType`, after the source-IP check) and `SendProbe(span, SocketAddress)` → `SocketError`
    (`SendReply` now uses it).
12. **`IDatagramChannel.SetDontFragment(bool)`** added (the two test fakes implement it): the fragment check toggles DF on
    the runner's own socket only (G3), restored in a `finally`.
13. **Impairment proxy (PRP 22, living):** the existing per-direction `SizeCapBytes` is the cap (no second
    `MaxPayloadBytes` property); `PassNoDf` added.
14. **Progress.** Both directions send `Progress.mtu` at most once a second, with the latest decided size.
15. **Tests** (every §6 name exists, plus): `MtuSearchTests.Report_SizeOutsideTheRange_Throws`, `MtuSearchMirrorTests`
    (3), `PathMtuRunnerTests.Forward_SilentDropAboveCap_RecordedBlackholed` and `RunAsync_SpecForAnotherFamily_Throws`,
    `PathMtuResponderTests.Probe_WithBadMac_NotAnswered`, `UdpDataPortTests.MtuTypeOnEchoSession_Dropped`,
    `RunCoordinatorMtuTests.PerTryTimeout_NoLatencyPhase_OneSecond` and two `ForRun` cases. `PathMtuActivityTests` runs
    Commission link trimmed to its Find MTU phase between two loopback engines; `CommissionEndToEndTests` runs the whole
    shortened Commission link with the REAL runner redirected (`Support/PathMtu/RedirectedMtuRunner`) through a proxy
    capped at 1,372 B each way in front of the responder's data port: forward and reverse 1,400 B, overhead guess 100 B,
    blackholed, fragments dropped, phase value "1,400 B", two Mtu chunks, and the responder's copy has the reverse result.
16. **Level 3 not run: it needs two PCs and an interface MTU lowered by the PC's owner** (`netsh`, a system setting outside
    the folder that this work must not touch). The two-engine loopback Commission run through the capped proxy is the
    closest proof on one PC. "A second run straight after shows the local PMTU cache path" cannot be shown on loopback (no
    ICMP, G8); the fake-channel test covers that code path (`LocalMessageSize`, try 1, never a time-out).
17. **§8 defaults taken:** Q1 exact byte; Q2 forward fragment check only; Q3 20 pps; Q4 small-probe p50; Q5 no standalone
    Find MTU in the MVP (Find MTU runs only inside Commission link) — **flagged to the user**.
18. **PRP 07 Deviation 33** (one unnamed Engine.Tests failure seen once in 32 runs): not reproduced here. Every full run
    of this PRP passed (two full Engine.Tests runs, 437 passed / 3 skipped each), so there is no name or message to add.
19. **Review fixes (29 Nov 2026).**
    - **An `MtuAck` could rebind a session before its MAC was checked.** `UdpDataPort.Admit` skipped the MAC for acks
      ("the handler verifies it") but ran P-12.3 port learning first, so a forged ack with a high seq from another port
      could take over the learned port and every real packet became a "replay". Now the ack's echo MAC is verified in
      `Admit` where the probe MAC is, and an ack is admitted only from the port already learned, never learning,
      rebinding or moving `HighestSeq` (ack seqs are the responder's own). The second check in `OnAck` is gone. Tests:
      `UdpDataPortTests.MtuAck_BadMacFromAnotherPortWithHigherSeq_DoesNotRebindTheSession`,
      `UdpDataPortTests.MtuAck_ValidMacFromAnotherPort_DroppedWithoutRebinding`.
    - **The responder's raw reverse tries were stored nowhere** (§5 step 5 asked for them through the report). `Result`
      (P-4.1) has no field for tries and this PRP does not change the wire, so they travel in process only:
      `ResponderReport.MtuSteps`, which `ResponderSessionHost` hands to `ResponderRunRecorder.AddMtuAsync`; the
      responder's copy of the run stores them as its `Mtu` chunk index 1 (losses and local refusals included). On the
      initiator's copy the index-1 chunk stays "sizes that arrived here" (all acked) and is documented as such, so PRP
      18/19 must not draw it as the search. Asserted in `PathMtuLoopbackTests` and `CommissionEndToEndTests`.
    - **A peer's `Result.mtu.pathMtuBytes` was trusted unchecked.** `PathMtuRunnerOutput.ApplyTo` now uses it only when
      it is null ("not found") or its payload lies inside the granted floor..ceiling; otherwise the initiator's own
      arrivals stand in. `ResultMapper.FromDto` turns a non-positive `localPmtuCacheBytes` into null. The payload is
      worked out by `MtuAnalyzer.LargestPayload` (PRP 03, extended) rather than by subtracting in the runner (§7).
      Tests: `PathMtuRunnerOutputTests` (3).
    - **Reverse send failures are counted**: `ReverseMtuAnswerer.SendFailures` (announces and acks), logged by
      `PathMtuRunner` when non-zero, so a local send failure is not read as path loss without a trace.
    - Full run after these fixes (`-c Release`, trx kept): Engine.Tests 444 passed / 3 skipped, no failure, so PRP 07
      Deviation 33 still has no name or message.
