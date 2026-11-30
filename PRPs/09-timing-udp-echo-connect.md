---
id: 09-timing-udp-echo-connect
title: Timing, UDP echo latency and TCP connect time
status: done
depends_on: [03-domain-statistics, 08-engine-host-responder]
milestone: mvp
confidence: 7/10
---

# PRP 09 — Timing, UDP echo latency and TCP connect time

## 1. Goal

Give the engine its measuring instrument. At the end of this PRP the engine has a nanosecond monotonic
clock, a precise pacer (high-resolution waitable timer + spin) behind a platform port, a send scheduler that
records every packet's drift, the two shared data ports (one UDP, one TCP, both on `Ports.Data`) with the
P-12 admission pipeline, and four keyed plug-ins — `UdpEchoRunner`/`UdpEchoResponder` and
`TcpConnectRunner`/`TcpConnectResponder` — so that the **Quick check** and **Latency** profiles run end to
end between two engines over loopback and produce a stored `LatencySummary` + `ConnectTimeSummary` through
PRP 03's analysers. The large-packet check (review M1) and everything the coverage line (review M4) needs on
the engine side (sizes, DSCP 0, data port, duration, start time) are recorded with the run.

**Definition of done**
- [x] `IMonotonicClock`/`TimeProviderMonotonicClock`, `SendScheduler`, `ScheduleDriftStats`, `TokenBucket`
      exist in `NetworkTester.Engine.Timing`; the Engine project still references no WPF/EF/Registry
      (`ArchitectureTests` green).
- [x] Ports `IPreciseWaiter`, `IPreciseWaiterFactory`, `IProcessTimingPolicy`, `IKeepAwake`,
      `IUdpSocketOptions`, `ITcpSettingsInfo` exist in `NetworkTester.Engine.Platform`, each with exactly
      one Windows implementation in `NetworkTester.Platform.Windows`.
- [x] `UdpDataPort` and `TcpDataPort` start and stop with `EngineHost`; nothing on either port answers an
      unarmed source (tests prove silence).
- [x] `UdpEchoRunner`, `UdpEchoResponder`, `TcpConnectRunner`, `TcpConnectResponder` are registered keyed by
      `TestKind.UdpEcho` / `TestKind.TcpConnect` inside `AddNetworkTesterEngine`.
- [x] Every echo probe and every echo reply is sent with DF set (test reads the option back on both sockets).
- [x] Every 10th probe (`i % 10 == 9`) is 1,300 B (clamped to the family maximum) with `ProbeFlags.Large`;
      padding is fresh random bytes per probe; the first 5 probes carry `ProbeFlags.Warmup`.
- [x] Zero heap allocations per packet on the initiator send loop, the initiator receive loop and the
      responder echo path (steady state, measured with `GC.GetAllocatedBytesForCurrentThread`).
- [x] An echo test with no echoes ends with "Responder unreachable on UDP <data port> (firewall?)" input
      (a `Finding` from PRP 04, never "100 % loss").
- [x] A Quick check between two in-process engines over loopback completes, both ends store the run, and
      `Run.Summary.Latency` and `Run.Summary.Connect` are non-null.
- [x] Stop during an echo test ends both ends within 1 s; outstanding seqs are `InFlightAtStop`.
- [x] `docs/spike-report.md` was read; every item it marks *not proven* for this PRP is recorded under
      *Deviations* with the degradation used.
- [x] `dotnet build NetworkTester.sln -warnaserror`, `dotnet format NetworkTester.sln --verify-no-changes`,
      `dotnet test NetworkTester.sln -c Release` all pass.

## 2. Why

- Every number the product shows rests on this PRP's clock and pacer (FEATURES 2.3.0). A pacer built on
  `Task.Delay` has 15.6 ms granularity and makes a 20 ms schedule meaningless.
- It delivers the two light tests behind Quick check and Latency (FEATURES 2.3.1, 2.3.2, 2.4 Run a test),
  the tests a site engineer runs most, and the review must-fixes M1 (large packets with DF) and M4 (coverage
  line inputs).
- It creates the shared data ports and the shared timing that PRP 10 (throughput + under load), PRP 11
  (Find MTU), PRP 13 (self-test runs these runners on loopback) and PRP 14 (monitoring is a never-ending
  echo session) all reuse. Getting zero-allocation and admission right here means nobody re-does it.
- Design references: `RunDetail.dc.html` (RTT chart "Round-trip time, per second", the stats row
  "12.4 / 14.1 / 18.9 ms", "1 of 2,900 · 20 ms", "0.9 / 2.4 ms", "0 of 290 lost") is fed by this PRP's
  `RunSample.EchoSecond` and stored samples; the screen itself is PRP 18.

## 3. Scope

**In scope**
- Timing: `IMonotonicClock`, `TimeProviderMonotonicClock`, `SendScheduler` (fixed / Poisson, batching from
  500 pps, per-packet drift), `ScheduleDriftStats`, `TokenBucket` (shared with PRP 10 — see §8 Q1), the
  internal measurement-mode scope (`GCSettings.LatencyMode = SustainedLowLatency`, power-throttling opt-out,
  keep-awake) for the duration of any run.
- Platform ports + Windows implementations: `IPreciseWaiter` (+ factory), `IProcessTimingPolicy`,
  `IKeepAwake`, `IUdpSocketOptions`, `ITcpSettingsInfo`.
- `UdpDataPort`: the one shared UDP socket per address family on the data port, P-12.2 receive pipeline,
  P-12.3 NAT rebind, per-session packet-rate limit, dispatch by `ProbeType` (Echo here; Mtu/MtuAck slot for
  PRP 11).
- `UdpEchoRunner` / `UdpEchoResponder` (FEATURES 2.3.1, protocol P-8, P-12).
- `TcpDataPort` (shared TCP data listener, P-12.4 admission and stream-hello dispatch slot for PRP 10) and
  `TcpConnectRunner` / `TcpConnectResponder` (FEATURES 2.3.2, M-12).
- Keyed DI registration; `EngineHost` starts/stops both data ports.
- Mapping runner raw data to PRP 03's `LatencyRaw` and `ConnectAttempt` lists in `TestRunnerOutput`.

**Explicitly out of scope** (owner in brackets)
- All statistics: percentiles, loss/late/reorder classification, jitter, PDV, per-direction delay, level
  shift, connect-time stats — **PRP 03** (this PRP only records raw samples and calls nothing but the
  analysers' inputs).
- Badge and finding wording ("Schedule drift: 4% sent late", "Responder unreachable…", "Large packets lost,
  small fine…") — **PRP 04**; this PRP supplies inputs only.
- Throughput, `TcpThroughputRunner`, stream hello *writers*, latency under load, `ILoadContext` population —
  **PRP 10** (this PRP reads `ITestSession.Load` to tag samples and leaves the TCP hello dispatch slot).
- Mtu/MtuAck handling — **PRP 11** (this PRP leaves the dispatch slot and the size bounds).
- Clock offset / time-step detection — **PRP 12** (this PRP exposes the per-probe t1..t4 it already has).
- Host metrics, CPU-bound and pacing-thread exemption numbers — **PRP 13** (this PRP names the pacing threads
  so PRP 13 can measure them).
- Monitoring session (10 pps, never-ending, rollups) — **PRP 14**; it reuses `UdpEchoRunner`'s send/receive
  core, so keep that core free of "a run has an end" assumptions (§5 pseudocode).
- Session table, arming, leases, dead-man, `RunCoordinator`, `SampleChunkCodec` — **PRP 08**.
- Probe codec and MAC — **PRP 06** (`ProbeCodec`, `ProbeMac`, `SessionToken`, `ProbeLimits`).
- Run test / Run detail UI — **PRP 18**. Settings "Measurement floor" line — **PRP 20** (value from PRP 13).
- Poisson exposed in the UI, Voice-like / Large presets in the UI — not in the MVP mockups; the engine
  supports them through `UdpEchoSpec` only.
- `IP_RECVTTL`/`IP_RECVTOS` reading through `WSARecvMsg` is **only** enabled if the Spike proved it; route
  change detection that consumes TTL is Phase 2 (FEATURES 2.3.9).

## 4. Context

> Assume the agent has read `CLAUDE.md` and nothing else.

### Design references
| What | Where |
| --- | --- |
| Authoritative types, ports, owners | `PRPs/ai_docs/contracts.md` § 3.1 (`UdpEchoSpec`, `TcpConnectSpec`, `EchoSample`, `EchoStatus`, `ConnectAttempt`), § 4 (`ProbeCodec`, `ProbeMac`, `ProbeLimits`), § 5.1 (platform ports), § 5.3 (`ITestRunner`, `ITestResponder`, `ITestSession`, `IResponderSession`, `RunSample`) |
| Probe layout, MACs, sizes, DF, admission, NAT rebind, timeouts | `PRPs/ai_docs/protocol.md` P-1, P-8, P-8.1–P-8.4, P-12.1–P-12.5, P-13 |
| RTT, warm-up, late, in flight at stop, loss direction, no-echo wording, size classes, connect time | `PRPs/ai_docs/measurement.md` M-1, M-4, M-5, M-9, M-11, M-12, M-16 (Schedule drift) |
| Feature text | `docs/FEATURES.md` 2.3.0, 2.3.1, 2.3.2, 2.4 *Run a test* (Quick check / Latency defaults), 2.7.6, 2.8 *Testability* |
| Review must-fixes | `docs/reviews/latency-test-review.md` M1 (large probes, DF, random padding, WSAEMSGSIZE), M4 (coverage line), S4 (receive times), S8 (NAT rebind) |
| Live chart the samples feed | `design/mockups/RunDetail.dc.html` (RTT section) |
| Spike numbers and proven/not-proven table | `docs/spike-report.md` (waitable timer p99, minimised behaviour, `WSARecvMsg` TTL/TOS) |

### Existing code to read first
| File | Why |
| --- | --- |
| `src/NetworkTester.Engine/Runs/ITestRunner.cs`, `ITestResponder.cs`, `ITestSession.cs`, `IResponderSession.cs`, `RunSample.cs`, `TestRunnerOutput.cs`, `ResponderReport.cs` (PRP 08) | The plug-in shape you implement. Use PRP 08's exact member names; this PRP's pseudocode assumes the contract signatures. |
| `src/NetworkTester.Engine/Sessions/SessionTable.cs`, `ArmedSession.cs` (PRP 08) | Admission lookups (token → session, source IP, granted spec, MAC key). The data ports call it; they never arm anything themselves. |
| `src/NetworkTester.Engine/Hosting/EngineHost.cs`, `EngineServiceCollectionExtensions.cs`, `EngineOptions.cs` (PRP 08) | Where the data ports start/stop and where registrations go; `EngineOptions.DataPort`, `InterfaceAddress`. |
| `src/NetworkTester.Protocol/Probes/*` (PRP 06) | `ProbeCodec.Write/TryRead`, offset constants, `ProbeMac.ComputeProbeMac/ComputeEchoMac/Verify*`, `ProbeLimits`. Never re-implement offsets. |
| `src/NetworkTester.Domain/Latency/LatencyRaw.cs`, `Latency/IntervalAggregator.cs`, `Latency/SecondInterval.cs` (PRP 03) | The raw shape the runner must hand back, and the per-second aggregator used for live progress. |
| `src/NetworkTester.Domain/Specs/UdpEchoSpec.cs`, `TcpConnectSpec.cs`, `NetworkTesterDefaults.cs` (PRP 02) | Every default (50 pps, 72 B, 1,300 B, every 10th, 5 warm-up, 3 s late, 10 attempts, 500 ms) comes from `NetworkTesterDefaults` — never a literal here. |
| `tests/NetworkTester.Engine.Tests/Support/*` (PRP 22 spec; proxy built by 22, loopback harness by 08, clock fakes by **this PRP**, task 16) | The UDP impairment proxy and the loopback initiator+responder harness: use them; never write a second proxy. |
| `docs/spike-report.md` | Measured pacing error, which socket options are proven, minimised-window results. |

### Library / API notes
- **.NET 10 BCL only** for sockets. Allocation-free UDP APIs (added in .NET 8):
  `int Socket.SendTo(ReadOnlySpan<byte>, SocketFlags, SocketAddress)`,
  `int Socket.ReceiveFrom(Span<byte>, SocketFlags, SocketAddress)`; on a **connected** socket
  `int Socket.Send(ReadOnlySpan<byte>, SocketFlags, out SocketError)` and
  `int Socket.Receive(Span<byte>, SocketFlags, out SocketError)` (no exception, no allocation).
- `Socket.Poll(int microSeconds, SelectMode.SelectRead)` to wait for readability with a bounded timeout so a
  dedicated receive thread notices cancellation without exceptions.
- `TimeProvider.GetTimestamp()` / `TimeProvider.TimestampFrequency` (BCL) behind `IMonotonicClock`; tests use
  `Microsoft.Extensions.Time.Testing.FakeTimeProvider` (pinned by PRP 00).
- Win32 (Platform.Windows, `[LibraryImport]`, needs `<AllowUnsafeBlocks>true</AllowUnsafeBlocks>` in
  `NetworkTester.Platform.Windows.csproj` — add it if PRP 07 did not):
  `CreateWaitableTimerExW(IntPtr, string?, CREATE_WAITABLE_TIMER_HIGH_RESOLUTION = 0x2, TIMER_ALL_ACCESS = 0x1F0003)`,
  `SetWaitableTimerEx` (negative due time in 100 ns units = relative), `WaitForSingleObject`, `CloseHandle`;
  `SetProcessInformation(GetCurrentProcess(), ProcessPowerThrottling = 4, PROCESS_POWER_THROTTLING_STATE)`;
  `SetThreadInformation(GetCurrentThread(), ThreadPowerThrottling = 3, THREAD_POWER_THROTTLING_STATE)`;
  `PowerCreateRequest` / `PowerSetRequest(PowerRequestSystemRequired)` / `PowerClearRequest` (§8 Q4).
- Socket options: `Socket.DontFragment = true` (IPv4 `IP_DONTFRAGMENT`); IPv6
  `SetSocketOption(SocketOptionLevel.IPv6, (SocketOptionName)14 /* IPV6_DONTFRAG */, 1)`;
  `SIO_UDP_CONNRESET = 0x9800000C` and `SIO_UDP_NETRESET = 0x9800000F` via
  `Socket.IOControl(code, [0,0,0,0], null)` (managed, but Windows-only → lives behind `IUdpSocketOptions`).
- `ITcpSettingsInfo` Windows: CIM class `MSFT_NetTCPSetting` in `root\StandardCimv2`
  (`InitialRtoMs`, `AutoTuningLevelLocal`) via `System.Management` — pinned by PRP 00 (10.0.15; §8 Q5). Read
  once at engine start, cached; no admin needed.

### Known gotchas
| # | What bites | Fix |
| --- | --- | --- |
| G1 | `Stopwatch` ticks × 1,000,000,000 overflows `long` after ~15 minutes of uptime at a 10 MHz frequency (`2^63 / 1e9 / 1e7 ≈ 922 s`). | Convert as `(t / f) * 1_000_000_000 + (t % f) * 1_000_000_000 / f`. Unit-test with a timestamp of 30 days. |
| G2 | `FakeTimeProvider.TimestampFrequency` is `TimeSpan.TicksPerSecond` (10 MHz), not the hardware frequency; tests that hard-code `Stopwatch.Frequency` lie. | Always convert through `IMonotonicClock`; never read `Stopwatch` directly in Engine (PRP 22's scan may add it). |
| G3 | `SendTo(byte[], EndPoint)` / `ReceiveFrom(..., ref EndPoint)` allocate an `EndPoint` per call; `ReceiveMessageFrom` allocates `IPPacketInformation`. | Initiator: **connected** UDP socket, `Send`/`Receive` on spans. Responder: `ReceiveFrom(Span, SocketFlags, SocketAddress)` with ONE pre-allocated `SocketAddress` per receive thread. Banned by CLAUDE.md; PRP 22 scans for it. |
| G4 | `SocketAddress` has no allocation-free "get IP" — `SocketAddress.Buffer` is the raw `sockaddr`: family at bytes 0–1, port big-endian at 2–3, IPv4 at 4–7, IPv6 at 8–23. Building an `IPEndPoint` from it allocates. | Internal `SocketAddressBytes` helper: compare the family/port/address bytes in place against the session's pre-serialised `sockaddr`. Only allocate an `IPEndPoint` on the (rare) NAT-rebind log path. |
| G5 | A datagram larger than the receive buffer throws/returns `SocketError.MessageSize` on Windows and the data is truncated. MTU probes (PRP 11) go up to 8,972 B. | The data port receive buffer is 65,536 B; `MessageSize` on receive = drop and count, never crash the receive thread. |
| G6 | Without `SIO_UDP_CONNRESET` off, an ICMP Port Unreachable makes the NEXT `ReceiveFrom` on the shared socket throw `ConnectionReset` — one closed peer kills the receive loop for every session. | `IUdpSocketOptions.DisableConnReset` on the responder socket AND the initiator's connected socket, right after bind/connect. Also `SIO_UDP_NETRESET`. |
| G7 | `Socket.Send(ReadOnlySpan<byte>, SocketFlags)` **throws** on `WSAEMSGSIZE`; an exception allocates and costs ~20 µs. | Use the `out SocketError` overload; `SocketError.MessageSize` → `EchoStatus.SendFailedMessageSize` for that seq ("local PMTU cache says X" is PRP 04's wording). The responder's `SendTo(…, SocketAddress)` has no `out SocketError` overload: catch `SocketException` with `MessageSize`, count it, carry on (rare, not per packet). |
| G8 | `Socket.ReceiveTimeout` signals timeout by throwing `SocketException` (allocates). | Never set `ReceiveTimeout` on a hot socket. Loop `Poll(50_000 µs, SelectRead)` then `Receive`; check the `CancellationToken` between polls. |
| G9 | `SetThreadExecutionState` is **per thread**: it is released when the calling thread exits and must be cleared on the same thread. An `await` hops threads. | Implement `IKeepAwake` with `PowerCreateRequest`/`PowerSetRequest` (handle-based, thread-independent) — verify in Spike, fallback: a dedicated keep-awake thread. §8 Q4. |
| G10 | Waitable timers with `CREATE_WAITABLE_TIMER_HIGH_RESOLUTION` need Windows 10 1803+; `CreateWaitableTimerExW` returns NULL with `ERROR_INVALID_PARAMETER` on older builds. | Factory falls back to a normal waitable timer + wider spin (2 ms) and reports `hires-timer` absent in `OsFeatures` (protocol P-6). Log once. |
| G11 | A spin window of 1 ms at 1,000 pps is a 100 % busy core; at 10 pps it is fine. | Spin window = `min(1 ms, 20 % of interval)` (FEATURES 2.3.0), computed by `SendScheduler`, passed to the waiter per wait. |
| G12 | Windows 11 EcoQoS throttles timers of a minimised/background process; `IGNORE_TIMER_RESOLUTION` is Windows 11 only (`SetProcessInformation` returns `ERROR_INVALID_PARAMETER` with that bit on Windows 10). | Opt out with `ControlMask = EXECUTION_SPEED (0x1) [| IGNORE_TIMER_RESOLUTION (0x4)]`, `StateMask = 0`; on failure retry without bit 0x4. Also opt each measurement thread out with `SetThreadInformation(ThreadPowerThrottling)`. Never call `timeBeginPeriod` (banned). |
| G13 | `GCSettings.LatencyMode` is process-wide; two overlapping runs restoring it in the wrong order leave the process stuck in `SustainedLowLatency` or drop it mid-run. | A ref-counted `MeasurementModeScope`: first enter sets it, last exit restores the saved value. Same scope acquires keep-awake and calls the power-throttling opt-out once. |
| G14 | A TCP accept completes the three-way handshake in the kernel **before** the app sees it, so an unarmed source cannot be "refused" at SYN level without `SO_CONDITIONAL_ACCEPT`. | Accept, check source IP against armed sessions, otherwise close at once with `LingerState = new LingerOption(true, 0)` (RST). Do not use conditional accept in the MVP. |
| G15 | Closing a TCP socket gracefully on the side that closes first puts it in TIME_WAIT; 10 connects × many runs exhausts nothing on the initiator only because it RSTs. | Initiator: `LingerState(true, 0)` then `Dispose` → RST. Responder: never close first; wait for RST/EOF, 2 s backstop close at linger 0 (P-12.4, FEATURES 2.3.2). |
| G16 | `MSFT_NetTCPSetting` has several setting names (Internet, Datacenter, Compat, …); which one a connection uses is decided by transport filters — there is no single "the" InitialRto. | Read the `Internet` setting (Windows' default template for non-datacenter traffic); fall back to 3 s if unreadable and record "InitialRto unknown, assumed 3 s" in the log. Verify in Spike on Server builds. |
| G17 | The responder's `Result.receiveTimesNs` is described as unsigned LEB128 deltas "from the first"; a reordered probe makes a delta negative, and an hour at 50 pps (180,000 times ≈ 700 KB base64) cannot fit a 64 KiB frame. | protocol.md P-4.1 now states it once: zig-zag signed deltas between successive entries, Result chunks of at most `ResultBody.MaxProbesPerChunk` (8,192, PRP 06). Encode and decode only with PRP 06's `ResultEncoding`; no codec and no constant of this PRP's own. |
| G18 | `IProgress<T>.Report` on `Progress<T>` posts to a captured `SynchronizationContext`; from a dedicated thread with none, it queues to the thread pool — fine — but it allocates a closure per report. | Report at most once per second per kind (contract); never per packet. |
| G19 | The impairment proxy sits between two loopback sockets; a connected initiator socket must be connected to the **proxy's** port, and the responder learns the proxy's source port — admission binds to source IP 127.0.0.1, which still matches. | Harness gives `ITestSession.PeerDataPort` = proxy port. Never special-case loopback in admission. |
| G20 | `ThreadPriority.Highest` on a thread-pool thread is lost when the thread returns to the pool and harms unrelated work. | Only on threads this PRP creates (`new Thread { IsBackground = true, Priority = Highest, Name = "nt-echo-send" }`). Names are a contract for PRP 13 (pacing-thread exemption). |

```
# Verify in Spike (docs/spike-report.md) — do not assume:
#   - waitable timer + spin p99 error on the target builds (badge floor uses it)
#   - IP_RECVTTL / IP_HOPLIMIT / IP_RECVTOS through WSARecvMsg (else bytes 28/29 stay 0xFF)
#   - IPV6_DONTFRAG on Windows 10 builds in use
#   - PowerSetRequest(PowerRequestSystemRequired) keeps the PC awake with the window minimised
```

## 5. Implementation blueprint

### Data model / contracts

```csharp
namespace NetworkTester.Engine.Timing;

public interface IMonotonicClock
{
    long NowNs();                                   // monotonic nanoseconds, process-local origin
}

public sealed class TimeProviderMonotonicClock(TimeProvider timeProvider) : IMonotonicClock
{
    public long NowNs();                            // G1-safe conversion of GetTimestamp()
}

public readonly record struct ScheduleDriftStats(
    long Sent, long LateCount, long DriftLimitNs, long P99DriftNs, long MaxDriftNs);  // late = drift > limit

public sealed class SendScheduler
{
    // intervalNs = 1e9 / ratePps; spin window = min(1 ms, 20 % of interval); batching when ratePps >= 500
    public SendScheduler(IMonotonicClock clock, IPreciseWaiter waiter, ProbeSchedule schedule,
        int ratePps, long firstSlotNs, ulong poissonSeed);
    public long IntervalNs { get; }
    public long SpinWindowNs { get; }
    public long DriftLimitNs { get; }               // max(10 % of interval, 1 ms)
    // Blocks until the next batch is due; writes each due packet's intended send time; returns count (>= 1),
    // or 0 when ct is cancelled. Batch window = 1 ms when batching, else exactly one slot.
    public int WaitNextBatch(Span<long> intendedNs, CancellationToken ct);
    public void RecordSent(long intendedNs, long actualNs);      // O(1), no allocation (pre-sized buffer)
    public ScheduleDriftStats GetDrift();                        // p99 by nearest rank over recorded drifts
}

public sealed class TokenBucket                      // unit-agnostic: packets (09) or bytes (10)
{
    public TokenBucket(IMonotonicClock clock, long tokensPerSecond, long depthTokens);
    public bool TryTake(long tokens);                // refills from elapsed monotonic time, never above depth
    public long NanosUntilAvailable(long tokens);    // for a pacer: how long to wait for `tokens`
}
```

```csharp
namespace NetworkTester.Engine.Platform;   // signatures exactly as contracts.md § 5.1, plus the factory (gap C-G3)

public interface IPreciseWaiter : IDisposable
{
    void WaitUntil(long targetNs, CancellationToken ct);   // timer to targetNs - spin, then spin to targetNs
}
public interface IPreciseWaiterFactory
{
    IPreciseWaiter Create(long spinWindowNs);              // one per dedicated thread; owns a timer handle
}
public interface IProcessTimingPolicy { void OptOutOfPowerThrottling(); void OptOutCurrentThread(); }
public interface IKeepAwake { IDisposable Acquire(string reason); }
public interface IUdpSocketOptions
{
    void SetDontFragment(Socket socket, bool on);
    void DisableConnReset(Socket socket);
    bool TryEnableReceiveTtlTos(Socket socket);
}
public interface ITcpSettingsInfo { TimeSpan InitialRto { get; } string AutoTuningLevel { get; } }
```
`OptOutCurrentThread` is an addition to `IProcessTimingPolicy` (gap C-G4); if contracts.md is not updated,
keep the single method and call `SetThreadInformation` inside `WaitableTimerPreciseWaiter`'s constructor
(it runs on the dedicated thread) instead.

```csharp
namespace NetworkTester.Engine.Runners.UdpEcho;

public sealed class UdpDataPort : IAsyncDisposable
{
    public UdpDataPort(SessionTable sessions, IUdpSocketOptions socketOptions, IMonotonicClock clock,
        IOptions<EngineOptions> options, ILogger<UdpDataPort> logger);
    public void Start();                             // bind IPv4 (and IPv6 if configured) on EngineOptions.DataPort
    public ValueTask StopAsync();                    // closes sockets → receive threads exit within 100 ms
    public IPEndPoint? LocalEndPointV4 { get; }
    // Registration slot per probe type; Echo is registered by UdpEchoResponder, Mtu by PRP 11.
    internal void Register(SessionToken token, IUdpProbeHandler handler);
    internal void Unregister(SessionToken token);
    internal void SendTo(ReadOnlySpan<byte> datagram, SocketAddress to, AddressFamily family); // DF already set
}

internal interface IUdpProbeHandler                  // invoked ON the receive thread; must not block or allocate
{
    ProbeType Type { get; }
    void OnProbe(Span<byte> datagram, in ProbeHeader header, SocketAddress from, long receiveNs, byte ttl, byte tos);
}

public sealed class UdpEchoRunner : ITestRunner      // keyed TestKind.UdpEcho
{
    public UdpEchoRunner(IUdpSocketOptions socketOptions, IPreciseWaiterFactory waiters,
        IProcessTimingPolicy timing, MeasurementModeScope.Factory measurementMode, ILogger<UdpEchoRunner> logger);
    public TestKind Kind => TestKind.UdpEcho;
    public Task<TestRunnerOutput> RunAsync(TestSpec granted, ITestSession session,
        IProgress<RunSample> progress, CancellationToken ct);
}

public sealed class UdpEchoResponder : ITestResponder // keyed TestKind.UdpEcho
{
    public UdpEchoResponder(UdpDataPort dataPort, ILogger<UdpEchoResponder> logger);
    public TestKind Kind => TestKind.UdpEcho;
    public Task<ResponderReport> ServeAsync(TestSpec granted, IResponderSession session, CancellationToken ct);
}
```

```csharp
namespace NetworkTester.Engine.Runners.TcpConnect;

public sealed class TcpDataPort : IAsyncDisposable
{
    public TcpDataPort(SessionTable sessions, IMonotonicClock clock, IOptions<EngineOptions> options,
        ILogger<TcpDataPort> logger);
    public void Start();
    public ValueTask StopAsync();
    // Connect-time slot: armed source IP with a TcpConnect session and NO hello within 2 s.
    internal void RegisterConnectTarget(ArmedSession session, ITcpConnectSink sink);
    // Stream slot for PRP 10: a valid 32-byte hello with purpose 2/3 hands the socket over.
    internal void RegisterStreamTarget(SessionToken token, ITcpStreamSink sink);
    internal void Unregister(SessionToken token);
}

public sealed class TcpConnectRunner : ITestRunner   // keyed TestKind.TcpConnect
{
    public TcpConnectRunner(ITcpSettingsInfo tcpSettings, ILogger<TcpConnectRunner> logger);
    public TestKind Kind => TestKind.TcpConnect;
    public Task<TestRunnerOutput> RunAsync(TestSpec granted, ITestSession session,
        IProgress<RunSample> progress, CancellationToken ct);
}

public sealed class TcpConnectResponder : ITestResponder // keyed TestKind.TcpConnect
{
    public TcpConnectResponder(TcpDataPort dataPort, ILogger<TcpConnectResponder> logger);
    public TestKind Kind => TestKind.TcpConnect;
    public Task<ResponderReport> ServeAsync(TestSpec granted, IResponderSession session, CancellationToken ct);
}
```

Internal helpers (all `internal`, one per file, in the runner's folder): `SocketAddressBytes`,
`EchoProbeWriter` (fills one pre-allocated probe buffer per seq: header via `ProbeCodec.Write`, random padding
from a per-thread `Xoshiro256` fill, probe MAC), `EchoRecorder` (pre-sized arrays: seq, sendNs, receiveNs,
turnaroundNs, responderReceiveNs, status, size class, load direction; duplicate bitmap), `EchoResponderState`
(received bitmap, receive times, counters, per-session `TokenBucket` for P-12.2 rate; encoding via PRP 06's
`ResultEncoding`, G17), `IDatagramChannel` + `SocketDatagramChannel` (Send/Receive seam so tests can force
`MessageSize`; PRP 11 reuses it), `StreamHello` (32-byte P-12.4 parse/verify; PRP 10 adds `Write`),
`ITcpConnectSink`, `ITcpStreamSink`, `Xoshiro256`
(in `Engine/Timing/` — also reused by PRP 10's `PayloadGenerator`; search first, §8 Q2).

### Task list — in order

0. **MODIFY** `PRPs/ai_docs/contracts.md` first if not already done: `TokenBucket` in `.Timing`, owner 09,
   extended by 10; the `IKeepAwake` comment reads "PowerSetRequest(PowerRequestSystemRequired); equivalent of
   SetThreadExecutionState(ES_SYSTEM_REQUIRED), thread-independent"; `IMonotonicClock` interface 08,
   `TimeProviderMonotonicClock` 09.
1. **READ** `docs/spike-report.md`. Note the waitable-timer p99, whether `IPV6_DONTFRAG`, `WSARecvMsg`
   TTL/TOS and `PowerSetRequest` were proven. Anything not proven goes into *Deviations* now.
2. **MODIFY** (created by PRP 08 as interface only, `long NowNs()`) `src/NetworkTester.Engine/Timing/IMonotonicClock.cs`
   — no member added; **CREATE** `TimeProviderMonotonicClock.cs`.
3. **CREATE** `src/NetworkTester.Engine/Platform/IPreciseWaiter.cs`, `IPreciseWaiterFactory.cs`,
   `IProcessTimingPolicy.cs`, `IKeepAwake.cs`, `IUdpSocketOptions.cs`, `ITcpSettingsInfo.cs` (one type per file).
4. **CREATE** `src/NetworkTester.Engine/Timing/ScheduleDriftStats.cs`, `SendScheduler.cs`, `TokenBucket.cs`,
   `Xoshiro256.cs` (internal), `MeasurementModeScope.cs` (**public** sealed, with a public nested `Factory`: public runner constructors take it, so an internal type there is CS0051; gap C-G17).
5. **CREATE** Windows implementations:
   - `src/NetworkTester.Platform.Windows/Interop/TimingNativeMethods.cs` (internal, `[LibraryImport]`).
   - `src/NetworkTester.Platform.Windows/Timing/WaitableTimerPreciseWaiter.cs`,
     `WaitableTimerPreciseWaiterFactory.cs` (G10 fallback), `ProcessTimingPolicy.cs` (G12).
   - `src/NetworkTester.Platform.Windows/Power/KeepAwake.cs` (G9).
   - `src/NetworkTester.Platform.Windows/Network/WindowsUdpSocketOptions.cs` (DF v4/v6, CONNRESET/NETRESET off,
     TTL/TOS only if the Spike proved it; otherwise returns `false`).
   - `src/NetworkTester.Platform.Windows/Network/WindowsTcpSettingsInfo.cs` (G16; cached at construction).
   - **MODIFY** `src/NetworkTester.Platform.Windows/NetworkTester.Platform.Windows.csproj`: `AllowUnsafeBlocks`
     if absent; `PackageReference System.Management` (no `Version=`).
6. `System.Management` is **already pinned by PRP 00** (10.0.15) in `Directory.Packages.props`: add only the
   `PackageReference` above. A second `PackageVersion` for the same id is NU1506, an error under warnings-as-errors.
7. **CREATE** `src/NetworkTester.Engine/Runners/UdpEcho/` internals: `SocketAddressBytes.cs`,
   `IDatagramChannel.cs`, `SocketDatagramChannel.cs`, `IUdpProbeHandler.cs`,
   `EchoProbeWriter.cs`, `EchoRecorder.cs`, `EchoResponderState.cs`.
8. **CREATE** `src/NetworkTester.Engine/Runners/UdpEcho/UdpDataPort.cs` (receive pipeline below).
9. **CREATE** `src/NetworkTester.Engine/Runners/UdpEcho/UdpEchoResponder.cs`.
10. **CREATE** `src/NetworkTester.Engine/Runners/UdpEcho/UdpEchoRunner.cs`.
11. **CREATE** `src/NetworkTester.Engine/Runners/TcpConnect/StreamHello.cs`, `ITcpConnectSink.cs`,
    `ITcpStreamSink.cs`, `TcpDataPort.cs`, `TcpConnectResponder.cs`, `TcpConnectRunner.cs`.
12. **MODIFY** `src/NetworkTester.Engine/Hosting/EngineServiceCollectionExtensions.cs` — inside
    `AddNetworkTesterEngine`:
    ```csharp
    services.AddSingleton<IMonotonicClock>(sp => new TimeProviderMonotonicClock(sp.GetRequiredService<TimeProvider>()));
    services.AddSingleton<MeasurementModeScope.Factory>();
    services.AddSingleton<UdpDataPort>();
    services.AddSingleton<TcpDataPort>();
    services.AddKeyedSingleton<ITestRunner, UdpEchoRunner>(TestKind.UdpEcho);
    services.AddKeyedSingleton<ITestResponder, UdpEchoResponder>(TestKind.UdpEcho);
    services.AddKeyedSingleton<ITestRunner, TcpConnectRunner>(TestKind.TcpConnect);
    services.AddKeyedSingleton<ITestResponder, TcpConnectResponder>(TestKind.TcpConnect);
    ```
    (`TimeProvider.System` is registered by PRP 08; if not, `TryAddSingleton(TimeProvider.System)` here.)
13. **MODIFY** `src/NetworkTester.Engine/Hosting/EngineHost.cs` — start `UdpDataPort` and `TcpDataPort` after
    the control listener binds; a data-port bind failure sets `ResponderStatus.Failure` exactly as the control
    port does (port in use / excluded range, PRP 08 logic — reuse it, do not duplicate). Stop them in
    `StopAsync` after `Stop`/`Bye` are sent (the 1 s budget is PRP 08's).
14. **MODIFY** `src/NetworkTester.Platform.Windows/WindowsPlatformServiceCollectionExtensions.cs`
    (`AddNetworkTesterWindowsPlatform`, created by PRP 05): register the six Windows implementations as singletons.
15. **MODIFY** `src/NetworkTester.Engine/Hosting/...` HelloAck/`OsFeatures` population (PRP 07/08 code that
    fills `osFeatures`): add `hires-timer` when the factory created a high-resolution timer, `ip-recvttl` /
    `ip-recvtos` when `TryEnableReceiveTtlTos` succeeded on the data socket.
16. **CREATE** the timing fakes PRP 22 specifies (paths and signatures exactly as its Stage B table):
    `tests/NetworkTester.Engine.Tests/Support/Timing/FakeClock.cs` (an `IMonotonicClock` the test advances),
    `Support/Timing/FakePreciseWaiter.cs` (+ factory; `WaitUntil` advances the fake clock), and the permanent scan
    `tests/NetworkTester.Engine.Tests/Architecture/BannedApiScanTests.cs` case
    `Code_EngineNeverReadsStopwatchDirectly` (no `Stopwatch.` in `src/NetworkTester.Engine/**` outside
    `Timing/TimeProviderMonotonicClock.cs`). Then the tests (§6); add cases to PRP 22's harness only where it lacks something (e.g. a proxy mode
    that drops *all* echoes but forwards probes — "return path blocked").
17. Run §6 until green; fill *Deviations*.

### Pseudocode for the non-obvious parts

**Precise wait (Windows).**
```csharp
public void WaitUntil(long targetNs, CancellationToken ct)
{
    while (true)
    {
        long now = _clock.NowNs();
        long remaining = targetNs - now;
        if (remaining <= 0) return;
        if (ct.IsCancellationRequested) return;               // caller checks ct after return
        if (remaining > _spinWindowNs)
        {
            long sleepNs = Math.Min(remaining - _spinWindowNs, 50_000_000);   // cap 50 ms so ct is noticed
            long due = -(sleepNs / 100);                                         // relative, 100 ns units
            SetWaitableTimerEx(_timer, ref due, 0, 0, 0, 0, 0);
            WaitForSingleObject(_timer, INFINITE);
            continue;
        }
        while (_clock.NowNs() < targetNs) Thread.SpinWait(20); // spin phase; no Sleep, no Yield
        return;
    }
}
```

**Send loop (initiator, dedicated thread "nt-echo-send", Highest).**
```csharp
using var mode = _measurementMode.Enter();                  // GC latency, throttling opt-out, keep awake (ref-counted)
using var waiter = _waiters.Create(scheduler.SpinWindowNs);
Span<long> due = stackalloc long[64];
for (uint i = 0; ; )
{
    int n = scheduler.WaitNextBatch(due, ct);
    if (n == 0 || i >= totalProbes) break;                  // totalProbes = long.MaxValue for monitoring (PRP 14)
    for (int k = 0; k < n && i < totalProbes; k++, i++)
    {
        bool large = spec.LargeEvery > 0 && i % spec.LargeEvery == spec.LargeEvery - 1;   // P-8.2: i % 10 == 9
        bool warm = i < spec.WarmupProbes;
        int size = large ? largeSize : smallSize;              // largeSize clamped to ProbeLimits for the family
        uint seq = firstSeq + i;                               // firstSeq random (RandomNumberGenerator), wraps
        long sendNs = _clock.NowNs();                          // stamped just before Send (M-1 t1)
        writer.Write(buffer[..size], seq, flags(large, warm), sendNs);   // header + fresh padding + probe MAC
        int sent = channel.Send(buffer[..size], out SocketError err);
        recorder.OnSent(i, seq, sendNs, size, large, warm, session.Load.CurrentLoad,
            err == SocketError.MessageSize ? EchoStatus.SendFailedMessageSize : null);
        scheduler.RecordSent(due[k], sendNs);
    }
}
```

**Receive loop (initiator, dedicated thread "nt-echo-recv", Highest).**
```csharp
while (!stopReceiving)
{
    if (!socket.Poll(50_000, SelectMode.SelectRead)) { TickSecond(); continue; }
    int len = channel.Receive(rx, out SocketError err);
    long t4 = _clock.NowNs();                                  // stamped just after Receive (M-1 t4)
    if (err != SocketError.Success || len < ProbeLimits.HeaderBytes) { recorder.CountBadEcho(); continue; }
    if (!ProbeCodec.TryRead(rx[..len], out var h) || !h.Flags.HasFlag(ProbeFlags.IsReply)
        || !h.Token.Equals(token) || !mac.VerifyEcho(rx[..len])) { recorder.CountBadMac(); continue; }
    recorder.OnEcho(h.Seq, t4, h.TurnaroundNs, h.ResponderReceiveNs, len);   // duplicate => count only
    TickSecond();                                              // once per second: IntervalAggregator → progress.Report(EchoSecond)
}
// stopReceiving: normal end → last send + LateThreshold (3 s) passed; Stop → ct cancelled now.
```
On a normal end the runner keeps receiving until `lastSendNs + LateThreshold`, then finalises (no probe in
flight, M-4). On Stop (ct cancelled) it stops at once, marks every seq whose `sendNs > stopNs - LateThreshold`
and that has no echo as `InFlightAtStop`, and returns within 1 s. Echoes that arrive after the threshold but
before the end are recorded with their RTT and marked `Late` by the analyser (PRP 03 decides; the recorder
keeps the times).

**Runner output.** The runner does **not** await or decode the responder's `Result`: PRP 08's coordinator awaits
`ITestSession.PeerResultAsync` (its `ResultMapper` merges the chunks via PRP 06's `ResultEncoding`) and then calls
`output.ApplyTo(summary, report)`. `RunAsync` returns a `UdpEchoRunnerOutput : TestRunnerOutput` holding the local
raw data; its `ApplyTo(summary, ResponderReport peer)` builds `LatencyRaw` from the local samples plus
`peer.ReceivedBitmap` and `peer.ReceiveTimesNs` (start UTC, interval ns, loaded spans from `session.Load`) and
calls PRP 03's analyser. The output also carries
`ScheduleDriftStats`, the counts of bad MACs, and the coverage facts (small/large sizes, DSCP 0, data port,
duration, start UTC). If **no echo at all** arrived, set the output's unreachable flag (PRP 08's
`TestRunnerOutput` field or the `LatencyRaw` "no echoes" state PRP 03 defines) so PRP 04 says "Responder
unreachable on UDP <port> (firewall?)"; if the bitmap shows the responder received everything and the
initiator nothing, set "return path blocked" (M-5).

**UDP data port receive pipeline (P-12.2, cheapest check first, one thread per socket "nt-data-udp4").**
```csharp
int len = socket.ReceiveFrom(rx, SocketFlags.None, from);     // rx = 65,536 B; from = pre-allocated SocketAddress
long t2 = _clock.NowNs();
if (len < ProbeLimits.HeaderBytes) { drops.Short++; continue; }
if (!ProbeCodec.TryRead(rx[..len], out var h)) { drops.BadHeader++; continue; }   // magic, version, type, reserved
if (!ProbeLimits.IsValidSize(h.Type, len, family)) { drops.Size++; continue; }     // echo 72–1472/1452, MTU 548–8972/1232–8952
if (!_sessions.TryGetArmed(h.Token, out var s)) { drops.Unarmed++; continue; }       // constant-time token compare
if (!SocketAddressBytes.SameAddress(from, s.SourceAddressBytes)) { drops.WrongIp++; continue; }
if (!s.Mac.VerifyProbe(rx[..len])) { s.Counters.DroppedBadMac++; continue; }
if (!SocketAddressBytes.SamePort(from, s.LearnedPort)) {                             // P-12.3
    if (s.LearnedPort == 0) s.LearnPort(from);
    else if (SequenceArithmetic.IsAfter(h.Seq, s.HighestSeq)) { s.LearnPort(from); LogRebind(s, from); }   // logged, not loss
    else { drops.WrongPort++; continue; }
}
if (!s.RateBucket.TryTake(1)) { s.Counters.DroppedRateLimited++; continue; }       // granted pps × 1.2, 1 s depth
handlers[h.Type].OnProbe(rx[..len], h, from, t2, ttl, tos);                           // Echo → UdpEchoResponder
```
All drops are silent. `TryGetArmed` and `SessionToken` equality are PRP 08 / PRP 06 code; if PRP 08's
`SessionTable` has no allocation-free lookup by token, add one there (it is the owner) rather than keeping a
second table here.

**Echo (responder, on the receive thread).**
```csharp
public void OnProbe(Span<byte> d, in ProbeHeader h, SocketAddress from, long t2, byte ttl, byte tos)
{
    state.MarkReceived(h.Seq, t2);                              // bitmap + receive time; duplicate counted
    ProbeCodec.WriteReplyFields(d, ttl, tos, responderReceiveNs: t2);   // flags |= IsReply, bytes 28/29, 48..56
    long t3 = _clock.NowNs();
    ProbeCodec.WriteTurnaround(d, t3 - t2);                     // ns, own clock
    mac.WriteEchoMac(d);                                        // over [0..64)
    _dataPort.SendTo(d, from, family);                          // same size as the probe; DF set on the socket
}
```
`WriteReplyFields`/`WriteTurnaround`/`WriteEchoMac` are `ProbeCodec`/`ProbeMac` members (PRP 06); if they do
not exist with span signatures, add them there (owner extends, C-1). The turnaround is written immediately
before the echo MAC, so t3 is the last instant before `SendTo`.

`ServeAsync` registers the session's handler with `UdpDataPort`, then waits for the end: `Start` received +
granted duration + `LateThreshold` + 500 ms (normal end, gap C-G5), Stop, or the PRP 08 dead-man. Once per
second it sends `Progress{second, responder: ResponderCountsDto}` with received, highestSeq, duplicates,
droppedBadMac, droppedRateLimited, busy, cpuShort. At the end it unregisters, then returns `ResponderReport`
with the bitmap (LSB-first, from `firstSeq`), receive times (G17), TTL/TOS seen (when proven); PRP 08's
`ResultMapper` splits it into `Result` chunks at `ResultBody.MaxProbesPerChunk`. The once-per-second cadence comes from the data-port thread noticing second boundaries
(it wakes at least every 50 ms through `Poll`) and writing a counts snapshot to a bounded `Channel` that
`ServeAsync` awaits — **no timer type** in `Runners.*` (PRP 22's scan bans `Timer` there).

**TCP data port.** Accept loop on its own thread (`AcceptAsync` is fine here — accept latency is not
measured). Per accepted socket: source IP not in any armed session → linger 0, close (G14). Else read up to
32 bytes with a 2 s deadline (`ReceiveAsync` + `CancellationTokenSource(2 s)` — not in `Runners.*`
measurement code; if PRP 22's scan includes the data port's folder, use `Socket.Poll`). Then:
- 32 bytes, valid `StreamHello` (token armed, HMAC ok, purpose 2/3) → hand to the registered stream sink
  (PRP 10). Purpose 1 is not used (connect sends no hello, P-12.4).
- EOF/RST with zero bytes and the IP has an armed TcpConnect session → `sink.OnAttemptClosedByPeer()`.
- Nothing within 2 s → backstop: linger 0, close; counted.
- Anything else → linger 0, close.

**Connect runner.** For `i in 0..Attempts`: new `Socket` (family of the peer), `LingerState = (true, 0)`,
`NoDelay`, `t0 = NowNs`, `await socket.ConnectAsync(peer, cts(timeout))`, `t1 = NowNs`; classify
`Connected` / `Refused` (`ConnectionRefused`) / `TimedOut` / `Reset`; `SynRetransmitted = duration >=
InitialRto`; `Dispose` (RST). Report `RunSample.ConnectDone` per attempt. Attempts are 500 ms apart measured
from attempt start (`spec.Interval`); the spacing does not need the precise waiter — it is not a measured
interval — but `Task.Delay` is banned in `Runners.*`, so wait with `IPreciseWaiter` on the runner's
dedicated thread, or (simpler) run the attempts on one dedicated thread with blocking `Socket.Connect` and a
timeout implemented by `Socket.Poll(timeoutUs, SelectWrite)` after a non-blocking connect (§8 Q3).
Timeout = `InitialRto × 3 + 1 s` from `ITcpSettingsInfo` (M-12), unless the granted spec says less.

### Integration points
| Concern | Change |
| --- | --- |
| DI (engine) | `AddNetworkTesterEngine` — step 12 |
| DI (platform) | Windows platform registration — step 14 |
| Host lifecycle | `EngineHost.StartAsync/StopAsync` start/stop the data ports — step 13 |
| Capabilities | `udp-echo-v1`, `tcp-connect-v1` advertised in `Hello`/`HelloAck` (PRP 07/08 code reads registered runners — if it hard-codes the list, add them there) |
| OS features | `hires-timer`, `ip-recvttl`, `ip-recvtos` — step 15 |
| Storage | none directly: samples reach `IRunStore.AppendChunkAsync` through PRP 08's coordinator and `SampleChunkCodec` (`SampleChunkKind.Echo`, `.Connect`, `.ResponderReport`, `.Intervals1s`) |
| Migrations | none |
| Packages | `System.Management` `PackageReference` only (PRP 00 pins it) — step 6 |

## 6. Validation loop

### Level 1 — build & style
```bash
dotnet build NetworkTester.sln -warnaserror
dotnet format NetworkTester.sln --verify-no-changes
```

### Level 2 — unit and loopback tests
All in `tests/NetworkTester.Engine.Tests` (net10.0-windows; it references Platform.Windows for the
`Platform/` folder tests — add the reference if PRP 22 did not). Wall-clock tests carry
`[Trait("Category", "Timing")]`; correctness tests use `FakeTimeProvider` or the impairment proxy (seeded).

| Test | Asserts |
| --- | --- |
| `TimeProviderMonotonicClockTests.NowNs_FakeTimeAdvancedOneSecond_ReturnsOneBillionMore` | Conversion via `TimestampFrequency`. |
| `TimeProviderMonotonicClockTests.NowNs_ThirtyDayTimestamp_DoesNotOverflow` | G1: monotonic, positive, exact to 1 ns. |
| `SendSchedulerTests.WaitNextBatch_Fixed50Pps_SlotsTwentyMillisecondsApart` | Fake clock + fake waiter that advances time: intended times 0, 20, 40 ms… |
| `SendSchedulerTests.WaitNextBatch_At1000Pps_ReturnsBatchesWithinOneMillisecond` | Batching from 500 pps: every intended time in a batch ≤ batch wake + 1 ms; none skipped. |
| `SendSchedulerTests.WaitNextBatch_At499Pps_NeverBatches` | Threshold is exactly 500. |
| `SendSchedulerTests.WaitNextBatch_PoissonSeeded_MeanIntervalWithinTwoPercent` | 10,000 slots, fixed seed, mean ≈ interval; same seed → same slots. |
| `SendSchedulerTests.SpinWindowNs_At10Pps_IsOneMillisecond_At1000Pps_IsTwoHundredMicroseconds` | min(1 ms, 20 %). |
| `SendSchedulerTests.GetDrift_TwoPercentLateBeyondLimit_CountsThem` | Limit = max(10 % interval, 1 ms); p99 nearest rank. |
| `SendSchedulerTests.WaitNextBatch_Cancelled_ReturnsZero` | ct honoured. |
| `TokenBucketTests.TryTake_AfterIdle_NeverExceedsDepth` | Depth cap. |
| `TokenBucketTests.TryTake_SteadyRate_AdmitsRateWithinOnePercent` | Fake clock, 10 s. |
| `WaitableTimerPreciseWaiterTests.WaitUntil_1000WaitsAt20ms_P99ErrorBelowOneMillisecond` | `[Timing]`, real timer; generous bound (1 ms; spike number recorded in the log). |
| `WaitableTimerPreciseWaiterTests.WaitUntil_Cancelled_ReturnsWithin60ms` | Cancellation noticed through the 50 ms cap. |
| `WindowsUdpSocketOptionsTests.SetDontFragment_IPv4Socket_ReadsBackTrue` | `socket.DontFragment == true`. |
| `WindowsUdpSocketOptionsTests.SetDontFragment_IPv6Socket_ReadsBackOne` | `GetSocketOption(IPv6, 14)` = 1 (skip with reason if the Spike says not proven). |
| `WindowsUdpSocketOptionsTests.DisableConnReset_ClosedPeer_ReceiveDoesNotThrow` | Send to a closed loopback port, then `Receive` with `out SocketError` ≠ `ConnectionReset`. |
| `UdpDataPortTests.Start_BothSockets_HaveDontFragmentAndConnResetOff` | DF set on the responder socket (echo direction). |
| `UdpEchoRunnerTests.RunAsync_ConnectedSocket_HasDontFragment` | DF on the initiator socket (probe direction) — together with the previous row: "DF set on both directions". |
| `UdpEchoLoopbackTests.RunAsync_CleanPath_AllProbesReceivedNoLoss` | 2 s at 50 pps via harness: received = sent − 0, statuses `Received`. |
| `UdpEchoLoopbackTests.RunAsync_ProxyDropsSeeded10PercentForward_LossMatchesAndBitmapSaysForward` | Lost seqs = the proxy's drop list exactly; all absent from the responder bitmap (M-5 "lost A → B"). |
| `UdpEchoLoopbackTests.RunAsync_ProxyDropsEchoesOnly_LossIsReverse` | Seqs present in the bitmap, no echo → reverse. |
| `UdpEchoLoopbackTests.RunAsync_ProxyReorders_ReceiveOrderDiffersFromSeqOrder` | Raw samples keep receive times; PRP 03's analyser reports the reorder count the proxy produced. |
| `UdpEchoLoopbackTests.RunAsync_ProxyDuplicates_FirstCopyWinsDuplicateCounted` | One sample per seq; duplicates counted. |
| `UdpEchoLoopbackTests.RunAsync_ProxyDelays3500msOnFiveProbes_RecordedLateNotLost` | Raw receive time present; analyser classifies `Late`; normal end waited the late threshold. |
| `UdpEchoLoopbackTests.RunAsync_StopAtOneSecond_InFlightMarkedAndReturnsWithinOneSecond` | Outstanding seqs `InFlightAtStop`; elapsed after cancel < 1 s. |
| `UdpEchoLoopbackTests.RunAsync_ResponderSilent_OutputSaysUnreachable` | Proxy drops all → no-echo state set; no "100 %" anywhere in output. |
| `UdpEchoLoopbackTests.RunAsync_EveryTenthProbe_IsLargeWithLargeFlag` | Seq index 9, 19, … are 1,300 B and flagged; others 72 B. |
| `UdpEchoLoopbackTests.RunAsync_LargeSizeOnIPv6_ClampedTo1452` | Clamp per family (unit test on the size function if no IPv6 loopback). |
| `UdpEchoLoopbackTests.RunAsync_FirstFiveProbes_FlaggedWarmup` | `ProbeFlags.Warmup` and `IsWarmup` on samples 0–4. |
| `UdpEchoLoopbackTests.RunAsync_Padding_DiffersBetweenProbes` | Proxy captures 100 probes: no two paddings equal, none all-zero. |
| `UdpEchoLoopbackTests.RunAsync_EchoWithTamperedTurnaround_DroppedAsBadMac` | Proxy flips a byte in [40..48) of echoes → `droppedBadMac`, sample not received. |
| `UdpEchoRunnerTests.RunAsync_ChannelReturnsMessageSize_RecordedSendFailedNotLost` | Fake `IDatagramChannel` → status `SendFailedMessageSize` for large probes. |
| `UdpEchoResponderTests.ServeAsync_UnarmedToken_NoBytesReturned` | Raw socket sends a well-formed probe with a random token: nothing comes back in 500 ms. |
| `UdpEchoResponderTests.ServeAsync_WrongSourceAddress_NoReply` | Session armed for 127.0.0.2; probe from 127.0.0.1 dropped. |
| `UdpEchoResponderTests.ServeAsync_BadProbeMac_NoReplyCounted` | `droppedBadMac` increments; nothing sent. |
| `UdpEchoResponderTests.ServeAsync_ShortAndOversizeProbes_DroppedBeforeMac` | 71 B and 1,473 B (v4) dropped; MAC never computed (spy). |
| `UdpEchoResponderTests.ServeAsync_RateAbove1Point2xGranted_DropsAndCounts` | 100 pps granted, 200 pps sent → ~120 echoed, rest `droppedRateLimited`. |
| `UdpEchoResponderTests.ServeAsync_NatRebindWithHigherSeq_AcceptedAndLogged` | New source port accepted, one log entry, no loss. |
| `UdpEchoResponderTests.ServeAsync_NewPortWithLowerSeq_Dropped` | Replay from another port refused (review S8). |
| `UdpEchoResponderTests.ServeAsync_Echo_SameSizeAsProbe` | Amplification ≤ 1 (P-8.4). |
| `UdpEchoResponderTests.ServeAsync_Report_BitmapMatchesReceivedSeqs` | LSB-first bitmap from `firstSeq`, across a seq wrap at `uint.MaxValue`. |
| `UdpEchoResponderTests.ServeAsync_Report_ReceiveTimesRoundTripIncludingReorder` | Zig-zag codec round-trips a reordered sequence (G17). |
| `UdpEchoResponderTests.ServeAsync_LongSession_ReportChunkedAtMaxProbesPerChunk` | 1 h at 50 pps → chunks of at most `ResultBody.MaxProbesPerChunk`; every chunk serialises under 65,536 B framed. |
| `UdpEchoRunnerOutputTests.ApplyTo_PeerReport_BuildsLatencyRawFromLocalSamplesAndPeerBitmap` | The runner never awaits the `Result`; `ApplyTo` is the only consumer. |
| `HotPathAllocationTests.SendLoop_SteadyState_AllocatesZeroBytes` | `[Timing]`: after 200 warm-up packets, 2,000 packets on the send thread → `GC.GetAllocatedBytesForCurrentThread()` delta = 0. |
| `HotPathAllocationTests.ReceiveLoop_SteadyState_AllocatesZeroBytes` | Same on the initiator receive thread (excluding the once-per-second report, measured over < 1 s). |
| `HotPathAllocationTests.ResponderEchoPath_SteadyState_AllocatesZeroBytes` | Same on the data-port receive thread. |
| `UdpEchoTimingTests.RunAsync_RealWaiter50Pps10s_DriftBelowOnePercent` | `[Timing]`: `ScheduleDriftStats.LateCount / Sent < 1 %`. |
| `TcpConnectLoopbackTests.RunAsync_TenAttempts_AllConnectedAndPositive` | 10 `ConnectAttempt`, durations > 0, outcome `Connected`. |
| `TcpConnectLoopbackTests.RunAsync_InitialRtoTiny_EveryAttemptLabelledSynRetransmitted` | Fake `ITcpSettingsInfo.InitialRto = 1 ns` → all `SynRetransmitted` (M-12 rule, deterministic). |
| `TcpConnectRunnerTests.RunAsync_ConnectorTimesOut_OutcomeTimedOutAfterRtoTimes3Plus1` | Fake connector seam; timeout computed from `InitialRto`. |
| `TcpConnectLoopbackTests.RunAsync_ResponderNeverClosesFirst` | After connect the initiator sees no FIN/data for 1 s (`Poll(SelectRead)` false) before it RSTs. |
| `TcpDataPortTests.Accept_UnarmedSource_ClosedWithReset` | Client sees `ConnectionReset`/EOF immediately; no bytes. |
| `TcpDataPortTests.Accept_ArmedSourceNoHelloNoRst_ClosedAfterTwoSeconds` | Backstop close (`[Timing]`, bound 2–4 s). |
| `TcpDataPortTests.Accept_HelloWithBadMac_Closed` | Not handed to any sink. |
| `StreamHelloTests.TryParse_ValidHello_ReturnsTokenIndexPurpose` | P-12.4 layout, big-endian. |
| `QuickCheckEndToEndTests.QuickCheck_TwoLoopbackEngines_BothStoreRunWithLatencyAndConnect` | `[Timing]` (≈ 35 s): PRP 08 coordinator + harness; both ends' `IRunStore` hold the run, `Summary.Latency` and `Summary.Connect` non-null, outcome Completed. |
| `LatencyEndToEndTests.Latency_StopAfterFiveSeconds_BothEndsStoppedPartialWithinOneSecond` | Outcome `Stopped · partial` both ends; Stop-to-closed < 1 s. |
| PRP 22 scan `BannedApiScanTests.*` | Still green: no `Task.Delay`/`Thread.Sleep`/`Timer`/allocating `SendTo`/`ReceiveFrom` in `Engine/Timing` and `Engine/Runners/*`. |

```bash
dotnet test tests/NetworkTester.Engine.Tests/NetworkTester.Engine.Tests.csproj -c Release
dotnet test tests/NetworkTester.Engine.Tests/NetworkTester.Engine.Tests.csproj -c Release --filter "Category=Timing"
dotnet test NetworkTester.sln -c Release
```

### Level 3 — run it
Single instance per PC means two apps cannot run on one PC. Use two PCs (or a PC and a VM) on the same LAN,
each with its own folder copy, already paired (PRP 16 UI if built; otherwise the PRP 07 pairing test console
or the loopback E2E test):
- [x] Quick check from A to B completes; the stored run has ~1,500 probes, every 10th 1,300 B. *(On this PC with two in-process engines over loopback: `QuickCheckEndToEndTests`, 1,500 probes stored, 150 large. Two PCs: not run, see Deviations.)*
- [ ] With `clumsy` (manual tool, FEATURES 2.8) dropping 5 % inbound on B, the loss direction reads A → B. *(Needs a second PC and a person; the impairment-proxy tests prove the same rule on loopback.)*
- [ ] Minimise the window on A during a 1-minute Latency run: drift stays < 1 % (logged
      `ScheduleDriftStats`), the PC does not sleep (`powercfg /requests` lists Network Tester while running and
      not after).
- [ ] Block UDP 47201 inbound on B (B's own firewall, then remove the rule): the run ends with the
      unreachable state, not 100 % loss.
- [ ] After the run, `data\` is the only folder that changed; nothing in `%TEMP%`. *(Needs the app on two PCs; the loopback tests write only to their sandbox folders.)*

## 7. Anti-patterns

- ❌ Don't pace with `Task.Delay`, `Thread.Sleep`, `SpinWait.SpinUntil` with a timeout, `PeriodicTimer` or any
  `Timer` in `Engine.Timing` / `Engine.Runners.*`; never `timeBeginPeriod`.
- ❌ Don't read `Stopwatch` or `DateTime` in Engine for intervals — `IMonotonicClock` only; wall clock
  (`TimeProvider.GetUtcNow`) is a label (start UTC of the run, burst times).
- ❌ Don't send raw ticks on the wire — nanoseconds only (protocol P-8).
- ❌ Don't allocate per packet: no `new byte[]`, no LINQ, no `IPEndPoint`, no string interpolation, no
  `IProgress.Report`, no logging on the hot path (log counts once per second at most, and never from the
  data-port receive thread synchronously — `ILogger` there goes to PRP 05's bounded channel, still: counts only).
- ❌ Don't answer anything on a data port before a session is armed; don't send an error, ICMP or RST for UDP.
- ❌ Don't compute statistics in the runner — return raw data; PRP 03 analyses.
- ❌ Don't reuse a random padding buffer across probes or send zeros (review M1).
- ❌ Don't set `SO_RCVBUF` on TCP sockets (PRP 10 rule); for UDP the 4 MB receive buffer (FEATURES 2.3.1) is
  fine and is set on the data socket and the initiator socket.
- ❌ Don't write numbers into user-visible strings here; wording is PRP 04 / `DisplayText`.
- ❌ Don't create a second session table, impairment proxy or varint codec when one exists — search first.

## 8. Open questions

| # | Question | Blocking? | Default if unanswered |
| --- | --- | --- | --- |
| 1 | `contracts.md` gives `TokenBucket` to PRP 10 in `Runners.TcpThroughput`, but P-12.2's per-session packet rate limit needs one here first. | no | Create the unit-agnostic `TokenBucket` in `Engine/Timing/` (namespace `Engine.Timing`) in this PRP; PRP 10 reuses it; update `contracts.md` row and record a Deviation. |
| 2 | Where does the fast PRNG live (padding here, payload in PRP 10)? | no | `internal sealed class Xoshiro256` in `Engine/Timing/`; PRP 10's `PayloadGenerator` wraps it. |
| 3 | Connect attempts: async `ConnectAsync` with a CTS timeout vs. blocking connect + `Poll`? | no | Blocking non-blocking-mode connect + `Poll(SelectWrite)` on a dedicated thread — no timers in `Runners.*`, precise duration. `ConnectAsync` only if the scan allows CTS timeouts. |
| 4 | `IKeepAwake` via `PowerSetRequest` (thread-independent) vs. `SetThreadExecutionState` (contract comment, FEATURES 2.3.0)? | no | `PowerCreateRequest`/`PowerSetRequest(PowerRequestSystemRequired)` (G9) — same effect, no thread affinity; record it as a Deviation and update the contract comment. Fallback: a dedicated keep-awake thread calling `SetThreadExecutionState`. |
| 5 | `System.Management` is not among PRP 00's pins. | — | Closed: PRP 00 already pins it at 10.0.15; this PRP adds only the `PackageReference`. If the user objects to WMI, read `InitialRto` as unknown (3 s) and auto-tuning as "unknown". |
| 6 | IPv6: one dual-mode socket or one socket per family? | no | One socket per family (IPv4 always; IPv6 only when `EngineOptions.InterfaceAddress` is IPv6 or unset and IPv6 is enabled). Dual-mode sockets make v4 sources appear as `::ffff:` and DF options per family uncertain (verify in Spike). Record as Deviation of "one shared UDP socket". |
| 7 | Memory for a 24 h Latency run (4.3 M probes): full `EchoSample` structs ≈ 270 MB. | no | `EchoRecorder` keeps compact parallel arrays (~28 B/probe ≈ 120 MB at 24 h) and hands hourly segments to PRP 08's chunking; `LatencyRaw` is built from them at the end. Flag if PRP 03's `LatencyRaw` forces full structs. |
| 8 | How does the runner get the responder's `Result` and when does a normal echo test end on the responder? | — | Closed: PRP 08 `ITestSession.PeerResultAsync`, awaited by the coordinator only; the runner's output consumes it in `ApplyTo`. The responder ends at `Start` + granted duration + late threshold + 500 ms. |

## Deviations

Built 29 Nov 2026 in one pass. Measured on this PC (Windows 11 26300, Release, `[Timing]` tests in the serial collection):
waitable timer + 1 ms spin at 20 ms: error p50 1 µs, p99 80 µs, max 353 µs; echo at 50 pps for 10 s: 1 of 500 sent late,
drift p99 515 µs, max 3.4 ms; Quick check between two loopback engines 38 s; Stop to saved 44 ms; 0 B per packet on the send,
receive and responder echo threads.

**Spike report (`docs/spike-report.md`) items for this PRP**

1. *Waitable timer + spin, 20 % rule: not proven* (the timer wakes 0.3–1.0 ms late). Degradation used, as the report and
   contracts.md § 8 say: spin window = **min(1 ms, interval)**, plus the throttling opt-out. `SendScheduler.SpinWindowFor`;
   the §6 test `SpinWindowNs_At10Pps_IsOneMillisecond_At1000Pps_IsTwoHundredMicroseconds` became
   `SpinWindowNs_At10Pps_IsOneMillisecond_At1000Pps_IsWholeInterval` (1 ms at 10 and 1,000 pps, 0.2 ms at 5,000 pps).
   A ≥ 1,000 pps test therefore spins about one core (the report's cost).
2. *`WSARecvMsg` TTL/TOS: proven on loopback only.* Not used in the MVP: reading it needs a `WSARecvMsg` receive path on the
   shared data socket (a platform receive port the contracts do not have, zero-allocation control buffers), and nothing in
   the MVP consumes TTL/TOS (route-change detection is Phase 2, FEATURES 2.3.9). `TryEnableReceiveTtlTos` returns false,
   probe bytes 28/29 stay 0xFF, and `ip-recvttl` / `ip-recvtos` are not advertised.
3. *`IPV6_DONTFRAG`: not run by the Spike.* Proven on this PC by `WindowsUdpSocketOptionsTests.SetDontFragment_IPv6Socket_ReadsBackOne`
   and `UdpDataPortTests.Start_BothSockets_HaveDontFragmentAndConnResetOff` (the `::1` socket).
4. *`PowerSetRequest(PowerRequestSystemRequired)` with the window minimised: not run by the Spike.* Implemented (`Power/KeepAwake.cs`,
   §8 Q4 default: handle-based, no thread affinity); the `powercfg /requests` check needs an elevated prompt and a person (Level 3).

**Contract changes (contracts.md and protocol.md updated in the same piece of work)**

5. `IPreciseWaiterFactory` gained `bool HighResolution` (feeds `hires-timer`, step 15); `IProcessTimingPolicy.OptOutCurrentThread`
   added (gap C-G4); `IUdpSocketOptions.SetDontFragment(Socket, bool enabled)` — `on` is CA1716.
6. **The peer's data port (PRP 08 gap):** `TestAcceptBody` gained `int? DataPort = null` (protocol.md P-4.1 `dataPort?:int`,
   omitted when null, validated 1–65,535): the responder says where its data port is; the coordinator's `TestSession` uses it
   (default 47201 when absent) and the Findings' coverage line now names the peer's data port. Golden frames unchanged.
7. `ProbeMac.ComputeStreamHelloMac` (P-12.4 hello MAC, owner 06 extended); `ArmedSession.StreamMac` (a second `ProbeMac`: the first
   is the UDP receive thread's, a `ProbeMac` is not thread-safe) and `SessionTable.TryGetArmedFrom(source, kind)` (owner 08 extended).
8. **Handlers per probe type, not per token.** `UdpDataPort.Register(token, handler)` / `Unregister(token)` became
   `RegisterHandler(IUdpProbeHandler)` (Echo here, Mtu for PRP 11): the initiator starts sending the instant it has sent `Start`,
   so probes routinely reach the responder before its `ServeAsync` runs; a per-token registration made there would drop the first
   probes. The echo state of a session is created by its first admitted probe or by `ServeAsync`, whichever comes first, kept in a
   copy-on-write array (allocation-free lookup and iteration), and pruned once the session is disarmed. `IUdpProbeHandler.OnProbe`
   takes the `ArmedSession` (no TTL/TOS parameters, item 2) and gained `OnTick(nowNs)`: the data port's receive thread calls it at
   least every 50 ms — the responder's once-per-second clock and normal end, no timer type in `Runners.*`. `SendTo` is named
   `SendReply(span, SocketAddress toAddress)`. The TCP side has the same race, so `RegisterConnectTarget(session, sink)` became
   `TallyFor(ArmedSession)` (a `TcpConnectTally : ITcpConnectSink` created by the first attempt or the responder).
9. Constructors: `UdpDataPort` and `TcpDataPort` take `IOptionsMonitor<EngineOptions>` (read at `Start`, PRP 08's rule), and
   `TcpDataPort` no `IMonotonicClock` (it times nothing); `UdpEchoResponder(UdpDataPort, IMonotonicClock, SessionTable, ILogger)`
   (t3 and pruning); `UdpEchoRunner(…, TimeProvider, ILogger)` and `TcpConnectRunner(ITcpSettingsInfo, TimeProvider, ILogger)` (the
   run's start UTC label, `LatencyRaw.StartUtc`). Internal seams: `UdpEchoRunner(…, Func<IPEndPoint, IDatagramChannel>)`,
   `TcpConnectRunner(…, ITcpConnector)`.
10. The data ports are not `IEngineComponent` 200: `EngineHost.Bind` starts them right after the control listener (and stops them
    before it, on stop and on a rebind, which now also follows a changed data port). A data port that cannot bind is reported
    through the same `PortAvailability.Classify` / `SuggestFree` path as the control port (`ResponderStatus.Failed`, `FailedPort` =
    the data port); the control listener keeps running, so pairing and peer links still work.
11. `LocalHelloFactory` reads `TimeProvider.TimestampFrequency` instead of `Stopwatch.Frequency` (the new scan bans `Stopwatch.` in
    Engine), and takes `LocalOsFeatures` (new internal twin of `LocalCapabilities`; `hires-timer` when the factory has a
    high-resolution timer). `AddNetworkTesterEngine` advertises `udp-echo-v1` and `tcp-connect-v1`.
12. `Runs/EngineClock.cs` deleted; `TimeProviderMonotonicClock` registered with `AddSingleton` (contracts.md said so).
13. New internal `Timing/DedicatedThread` (named Highest background thread as a `Task`; echo and connect runners, reused by 10/14)
    and `Runners/UdpEcho/EchoProbeStream` (the send/receive core, kept free of "a run has an end" except its probe count, for PRP 14).

**Behaviour choices inside the PRP's room**

14. §8 Q7: `EchoRecorder` is compact parallel arrays sized for the whole test (≈ 34 B a probe; 24 h at 50 pps ≈ 150 MB; at most
    100 M probes). No hourly hand-off of segments: the stored per-probe data already leaves once a second as `EchoBatch` into PRP 08's
    hourly chunks. PRP 14's never-ending monitoring needs a rolling recorder.
15. A probe is "settled" for its `EchoBatch` once its send time is older than the late threshold; an echo that arrives after that
    (later than 3 s plus up to 1 s) is Late in the run's summary but stays Lost in the stored chunk. Live seconds are reported with
    1 s of grace, so an echo slower than 1 s counts as lost in the live chart only.
16. The responder's bitmap starts at the lowest seq it received (it never learns the initiator's first seq); the runner's output
    re-bases it onto its own first seq, and fills the responder receive time of probes whose echo was lost from the report.
17. `UdpEchoRunnerOutput.ApplyTo`: `MeasureUnderLoad` echoes leave the summary to PRP 10; otherwise the first echo phase fills
    `RunSummary.Latency` and a later one (latency after load) leaves it.
18. Large probe = the spec's `LargePayloadBytes` (1,300 B by default) clamped to the family maximum, so the IPv6 clamp test uses a
    1,500 B spec (1,300 never exceeds 1,452).
19. §8 Q3 default: non-blocking connect + `Socket.Select` on the write and error sets (Windows signals a refused connect in the error
    set, not the write set); attempts spaced by `ct.WaitHandle.WaitOne`, so Stop ends the wait at once.
20. `TcpDataPort` uses `AcceptAsync` and `ReceiveAsync` with `CancelAfter(2 s)` for the hello window (allowed by the scan; no timer
    type). The connect responder ends when every granted attempt has been reset by the initiator, or after attempts × interval +
    time-out + 1 s.

**Tests (PRP 22)**

21. Runner-level loopback tests use a harness of their own, `Support/Echo/EchoLoopback` (real data port + responder + `SessionTable`,
    the PRP 22 proxy in front, the runner's peer port = the proxy's, G19) and `TcpLoopback`, instead of an `options.Udp` slot on
    `LoopbackOptions`; the two end-to-end tests use `LoopbackPair` with the real plug-ins (`Runners = []`, `Responders = []`).
    `LoopbackEngine` now reserves a data port free for TCP and UDP (it used control + 1, unreserved, which the data ports would bind).
22. `[Timing]` tests and every test that enters the measurement mode run in one non-parallel collection
    (`MeasurementModeCollection`): GC latency mode is process-wide, and wall-clock bounds should never share the CPU with the suite.
23. Test adjustments: `ShortAndOversizeProbes_DroppedBeforeMac` proves "before the MAC" with the per-reason drop counters
    (`ProbeMac` is sealed, no spy); `RateAbove1Point2xGranted` sends a burst of 400 (≈ 120 echoed = the 1 s bucket) rather than 200 pps;
    `ResponderSilent_OutputSaysUnreachable` checks PRP 04's finding text; allocation tests read
    `GC.GetAllocatedBytesForCurrentThread` on the measured thread itself (a reflecting channel for the runner, a wrapping handler on the
    data port thread) with a frozen fake clock so no once-per-second report falls in the window. Added: drift, token-bucket depth,
    measurement-mode ref counting, data-port stop and bind failure, valid stream hello hand-over, refused connect, Stop between
    attempts, `ReturnPathBlocked`, per-second progress coverage, Windows TCP settings, two platform fakes.
24. One bug was caught by the suite on the first run and fixed: the data port's tick started from `long.MinValue`, so
    `now − last` overflowed and the responder never ticked (no `Progress`, normal end only by the dead-man). Failing test:
    `UdpEchoLoopbackTests.RunAsync_ProgressOncePerSecond_EchoSecondsAndBatchesCoverEveryProbe` — "Expected
    run.ResponderSession.Progress not to be empty because the responder sends Progress once a second." Two test-expectation fixes
    in the same run (warm-up is outside the per-second counts; the capturing logger also writes the message template line).

    Two intermittent failures of the allocation tests, both in the measurement rather than the code under test, each captured
    from its trx and fixed: (a) full run 3, `HotPathAllocationTests.ReceiveLoop_SteadyState_AllocatesZeroBytes` — "Expected
    channel.ReceiveAllocatedBytes to be 0L because 2,000 echoes after a 200-echo warm-up, with no per-second report in the
    window, but found 280L"; (b) then about one run in two, `ResponderEchoPath_SteadyState_AllocatesZeroBytes` — "Expected
    spy.AllocatedBytes to be 0L … but found 48L". A diagnostic pinned (b) to one call of `Socket.SendTo` right after an idle gap,
    and it vanished with `DOTNET_TieredCompilation=0`: a JIT tier-up, once, not per packet. Fixes: the test channel became a
    lock-free single-producer / single-consumer ring with a spinning wait (a contended `Lock` and a blocking
    `ManualResetEventSlim` each allocate lazily on first wait, which (a) may also have been), and every allocation test now warms
    the same path up and pauses 500 ms before its window. 15 of 15 consecutive runs of the three tests then passed.
25. PRP 07 Deviation 33 (one unnamed Engine.Tests failure in 32 runs): not seen in the implementer's full and Engine runs (all
    with trx). The fixer's first full run did fail one Engine test, recorded in Deviation 37 and noted under PRP 07 Deviation 33.
26. Line endings: the CRLF normaliser run over `PRPs/` also rewrote `PRPs/00-foundation-scaffold.md`, `PRPs/02-domain-model.md` and
    `PRPs/templates/prp_base.md` to CRLF / no BOM (whitespace only, no text changed).

**Review fixes (after the two independent reviews)**

27. The responder side now holds the measurement mode too: `UdpEchoResponder` takes `MeasurementModeScope.Factory` and enters it for
    the whole of `ServeAsync` (keep-awake, throttling opt-out, low-latency GC on the responder PC for a 24 h Latency run), and
    `UdpDataPort` takes `IProcessTimingPolicy` and opts each "nt-data-udp4/6" receive thread out of power throttling (G12). Both are
    constructor changes (`contracts.md` §5 updated). The connect test is left as it was on both sides: its phase lasts attempts ×
    interval (10 s in a Quick check), the initiator's connect runner holds no scope either, and the echo phase around it does.
    `UdpEchoResponderTests` joined `MeasurementModeCollection` because `ServeAsync` now changes the process-wide GC mode.
28. A must-fix race: `ResponderSessionHost.Finish` disarms and then disposes the session's `ProbeMac`s, while the data port's receive
    thread may already hold the session from `TryGetArmed`; the MAC then threw `ObjectDisposedException` on a dedicated thread and
    would have ended the process. `UdpDataPort` now catches `ObjectDisposedException` around the admission pipeline, counts the
    datagram (`DroppedSessionEnded`) and goes on. No catch-all was added (the codebase filters every catch; an unexpected handler
    fault should stay loud). Test: `UdpDataPortTests.Admit_SessionDisposedUnderTheProbe_DroppedAndPortStillEchoes`.
29. Echo states are pruned once their session is no longer armed, whether `ServeAsync` ran or not (a state made by probes whose
    `Start` never came leaked for the life of the process), and a pruned state's progress channel is completed. Safe because the host
    disarms only after `ServeAsync` returned or once it can no longer start. Test: `OnTick_SessionDisarmedBeforeStart_StateDropped`.
30. Receive-thread failures are no longer silent: a `Poll` failure while not stopping is logged (9103, Error) before the thread ends,
    and the first other receive error is logged (9104, Warning) and counted (`ReceiveErrors`).
31. DSCP: admission accepts 0..63, but the MVP's probes always carry DSCP 0, so `UdpEchoRunner.RunAsync` refuses a granted
    `Dscp` other than `EchoDscp` (`ArgumentOutOfRangeException`) instead of recording a DSCP the probes did not carry. Test:
    `RunAsync_DscpOtherThanZero_RefusedBeforeAnyProbe`.
32. `UdpEchoRunnerOutput` no longer carries coverage facts nobody read (`Dscp`, `Duration`, `NoEchoes`, `BadEchoes`, `SmallPayloadBytes`,
    `LargePayloadBytes`, `DataPort`). The coverage line takes DSCP and duration from `Run.Granted` and the data port from the peer's
    `TestAccept`; the size each probe was actually sent at (the family-clamped large size included) is stored per sample in
    `EchoSample.PayloadBytes`. `BadMacs` stays (asserted by the tampered-echo test); the other bad echoes are in the 9120 log line.
33. The live jitter in `EchoProbeStream` now calls Domain's `HeadlineEcho.IsUsable` (made public) instead of a private copy of the rule.
34. `RunSample`'s "≤ 1 report per second per kind" is recorded in `contracts.md` as the steady-state rule: a catch-up tick and the final
    flush after the threads may report several due seconds at once (never per packet, G18).
35. §6's `LatencyEndToEndTests.Latency_StopAfterFiveSeconds_BothEndsStoppedPartialWithinOneSecond` lives in `QuickCheckEndToEndTests`
    (both end-to-end tests share `LoopbackPair` setup); it now also times the responder's copy: Stop to the responder's `Stopped`
    copy < 1 s, as well as Stop to the initiator's saved run.
36. Wall-clock tests that lacked `[Trait("Category", "Timing")]` now carry it: `RunAsync_StopAtOneSecond_InFlightMarkedAndReturnsWithinOneSecond`,
    `RunAsync_ProxyDelays3500msOnFiveProbes_RecordedLateNotLost` (also widened from 2 s to 3 s of sending, so the last delayed echo
    lands about 1.3 s, not 0.3 s, before the receiver's cut-off), `ServeAsync_RateAbove1Point2xGranted_DropsAndCounts` and
    `StopAsync_ReceiveThreadEndsAndPortIsFree`.
37. An intermittent failure, captured from the fixer's first full Release run (trx) and fixed in production code:
    `TcpConnectLoopbackTests.RunAsync_TenAttempts_AllConnectedAndPositive` — "System.TimeoutException : The operation has timed out."
    at `serve.WaitAsync(TimeSpan.FromSeconds(5))`: the runner had finished, but the connect responder never saw its attempts close.
    Reproduced deterministically by holding 64 thread-pool threads busy while the test ran: every attempt was lost with "an accept
    failed (ConnectionReset)" (9132), tally accepted 0, closed 0. `TcpDataPort` accepted with `AcceptAsync` on the thread pool,
    and a busy pool completed each accept only after the initiator's immediate reset (G15), when the source is no longer known,
    so the attempt could not be counted and the responder waited for its time limit. Each listener now accepts with a blocking
    `Accept` on a dedicated thread ("nt-data-tcp4"/"nt-data-tcp6", Highest; `DedicatedThread`); the admission and the attempt count
    run on it synchronously. The same starvation run then passed 5 of 5. The test's time-out now says what the data port saw
    (tally, drop counters, attempts, log), so a recurrence names its cause. No permanent starvation test: starving the
    process-wide pool would slow every test running beside it.

**Level 3** needs two PCs (single instance per PC) and, for the firewall step, a person adding and removing a rule on B (the agent
never touches firewall rules); `powercfg /requests` needs an elevated prompt. None of that was run. Done on this PC instead: the Quick
check and Stop between two in-process engines over loopback, loss direction and the unreachable / return-path-blocked states through the
impairment proxy, and the 50 pps drift on the real timer. The app itself was not started: binding the data ports on every interface
would raise the Windows Firewall first-listen prompt on this PC.
