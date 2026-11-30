# Contracts — the authoritative registry

Every namespace, public type, seam signature, table and data file the MVP needs, with its **owning PRP**.
Order of authority: `CLAUDE.md` → **this file** → `protocol.md` · `measurement.md` · `ui-conventions.md` →
the PRPs. Where a PRP disagrees with this file, the PRP is wrong; where implementation proves this file
wrong, fix this file in the same piece of work and record a *Deviation* in the PRP.

Rules for using it:

- **C-1 Owner creates, others extend.** Only the owning PRP creates a type's file. A later PRP that adds
  members says so in the *Extended by* column; it never creates a parallel type.
- **C-2 Search before adding.** A type a PRP needs that is not in this file is either a private/internal
  detail of that PRP (fine, keep it `internal` or `private`) or a missing contract (add it here first).
- **C-3 One public type per file**, file name = type name, namespace = folder. Paths below are relative to
  the repository root.
- **C-4 Engine is WPF-free and EF-free.** Engine owns both kinds of port: platform interfaces
  (`NetworkTester.Engine.Platform`) and store interfaces (`NetworkTester.Engine.Persistence`).
- **C-5 Wire types never leak upward.** Protocol bodies (`*Body`) are mapped to Domain records at the Engine
  boundary; view models never see a `*Body`.
- **C-6 Time.** In memory: `DateTimeOffset` (UTC) for wall-clock labels, `long` nanoseconds for intervals.
  Stored: UTC ticks (`long`). Never `DateTime.Now`.

## 1. Projects and namespaces

| Project | Namespace roots | Owner | Notes |
| --- | --- | --- | --- |
| `src/NetworkTester.Domain` | `NetworkTester.Domain`, `.Devices`, `.Specs`, `.Profiles`, `.Limits`, `.Runs`, `.Samples`, `.HostMetrics`, `.Clock`, `.Statistics`, `.Latency`, `.Throughput`, `.Mtu`, `.Badges`, `.Verdicts`, `.Findings`, `.Formatting`, `.Activity`, `.Validation` | 00 creates; 02/03/04/12 fill | References nothing |
| `src/NetworkTester.Protocol` | `NetworkTester.Protocol`, `.Framing`, `.Messages`, `.Messages.Pairing`, `.Probes`, `.Serialization` | 00 creates; 06 fills | References Domain |
| `src/NetworkTester.Engine` | `NetworkTester.Engine.Hosting`, `.Platform`, `.Persistence`, `.Timing`, `.Control`, `.Security`, `.Pairing`, `.Sessions`, `.Runs`, `.Runners.UdpEcho`, `.Runners.TcpConnect`, `.Runners.TcpThroughput`, `.Runners.PathMtu`, `.Peers`, `.Monitoring`, `.Clock`, `.HostMetrics`, `.SelfTest`, `.Export`, `.Maintenance` | 00 creates; 05, 07–14, 19, 20 fill | References Protocol, Domain |
| `src/NetworkTester.Platform.Windows` | `NetworkTester.Platform.Windows`, `.Interop`, `.Security`, `.Timing`, `.Network`, `.Counters`, `.Firewall`, `.Clock`, `.Power`, `.Files` | 00 creates; 07, 09–14, 20 fill | References Engine |
| `src/NetworkTester.Storage` | `NetworkTester.Storage`, `.Entities`, `.Stores`, `.Logging`, `.Maintenance`, `.Migrations` | 00 creates; 05 fills | References Engine, Domain |
| `src/NetworkTester.App` | `NetworkTester.App`, `.Composition`, `.Shell`, `.Theme`, `.Navigation`, `.Dialogs`, `.Infrastructure`, `.Controls`, `.Features.<Area>` | 00 creates; 15–20 fill | References everything |
| `spike/NetworkTester.Spike` | `NetworkTester.Spike` | 01 | Never referenced, never published |
| `tests/NetworkTester.*.Tests` | mirror the project under test | 00 creates; every PRP adds | `NetworkTester.Engine.Tests.Support` holds the impairment proxy (built by 22) and the loopback harness + in-memory stores (**specified by 22, built by 08**: `Loopback/LoopbackPair`, `LoopbackEngine`, `LoopbackOptions`; `Fakes/InMemory{Run,Settings,Rollup,Gap,TimelineNote}Store`, `InMemoryRawSampleGate`, `FakeRunCoordinator` (13; 18 adds recorded `Preflights` / `Starts`, `OnPreflight` / `OnStart` answers and `Raise(session, started)`; linked into App.Tests with `InMemoryRunStore`), `InMemoryStorageMaintenance`, `FakeTestRunner`, `FakeTestResponder`, `FixedOptionsMonitor<T>` — PRP 07's `FakeDeviceStore` and `FakeActivityLog` ARE the in-memory device store and activity log, not duplicated; 19 adds `FakeActivityLog.Queries` and links it, `InMemorySettingsStore` and `InMemoryTimelineNoteStore` into App.Tests; 20 adds `FakeFirewallInfo` (linked into App.Tests with `InMemoryStorageMaintenance`), `FakeFirewallRuleReader`, `FakeFirewallRuleRemover`, `RecordingEngineHost`); timing fakes are built by 09; `tests/Shared/` (00) holds cross-project helpers linked as files, not a project: `RepositoryRootLocator` (00); `Golden`, `TestTimes`, `AsyncAssert`, `SandboxFolder`, `SourceScanner`, `SourceMatch` (22) |

## 2. Data files (`IAppPaths`, PRP 05)

| File | Path (from `AppContext.BaseDirectory`) | Owner | Contents |
| --- | --- | --- | --- |
| Data folder | `data\` | 05 | Created on first start; the only folder the app writes |
| Database | `data\networktester.db` (+ `-wal`, `-shm`) | 05 | Everything: devices, runs, samples, rollups, activity, settings, logs |
| Identity key | `data\identity.key` | 07 | DPAPI CurrentUser-protected blob: `{ version, deviceId, pkcs8 private key, certificate DER }` |
| Startup error | `data\startup-error.txt` | 15 | One line, written only when the database cannot be opened at all |

```csharp
namespace NetworkTester.Engine.Hosting;
public interface IAppPaths
{
    string AppDirectory { get; }        // AppContext.BaseDirectory, trailing separator trimmed
    string DataDirectory { get; }       // AppDirectory\data
    string DatabasePath { get; }        // DataDirectory\networktester.db
    string IdentityKeyPath { get; }     // DataDirectory\identity.key
    string StartupErrorPath { get; }    // DataDirectory\startup-error.txt
    string ExecutablePath { get; }      // Environment.ProcessPath (for firewall-rule matching)
    void EnsureDataDirectory();
}
```
`AppPaths(string appDirectory)` is the only implementation; tests construct it over a throwaway folder.

## 3. Domain (`src/NetworkTester.Domain`)

### 3.1 Root, devices, limits, specs, profiles — PRP 02

| Type | Namespace | File | Kind | Purpose | Extended by |
| --- | --- | --- | --- | --- | --- |
| `NetworkTesterDefaults` | `NetworkTester.Domain` | `NetworkTesterDefaults.cs` | static class | The ONE defaults location: ports 47200/47201, rates, durations, caps, thresholds' defaults, retention, disk budget (FEATURES 2.1–2.7); also the responder's hard admission caps for connect and MTU specs (`MaxConnectAttempts`, `MinConnectInterval`, `MaxConnectInterval`, `MaxConnectTimeout`, `MaxMtuTriesPerSize`, `MaxMtuPerTryTimeout`, `MaxDscp`) and for throughput specs (`ThroughputMaxWriteBytes` 1 MiB, `ThroughputMaxWindowOverrideBytes` 16 MiB) and the Commission link estimate's fixed extra (`CommissionExtraEstimate`, 15 s); the retentions FEATURES does not set (`PerSecondSampleRetention` and `GapRetention` = 2 years, `ClockCheckRetention` = 30 days) | 05 (the three retentions); 07 (`ControlConnectTimeout` 5 s, `PairingExchangeTimeout` 15 s, `PairingDialBackTimeout` 5 s, `PairingPendingPinLifetime` 30 s — P-13); 11 (`MtuProbeSpacing` 50 ms, `MtuProbeRatePps` 20 — the MTU session's admission rate, × 1.2 at the socket — and `MtuPerTryTimeoutWithoutLatency` 1 s); 17 (`MaxLinkSpeedMbps` 100,000: Edit device's link speed bound); 20 (`ReachabilityCheckTimeout` 20 s, `ReachabilityAnswerWithin` 15 s, `ReachabilityConnectTimeout` 3 s, `ReachabilityEchoRatePps` 5, `ReachabilityEchoDuration` 600 ms, `ReachabilityEchoLateThreshold` 1 s: Check reachability's one connect and three echoes) |
| `AssemblyMarker` | `NetworkTester.Domain` | `AssemblyMarker.cs` | static class | Reflection anchor for architecture tests (PRP 00) | — |
| `DeviceId` | `.Devices` | `Devices/DeviceId.cs` | readonly record struct (`Guid Value`) | Device identity; `CompareTo` used for lease order and designated initiator | — |
| `Fingerprint` | `.Devices` | `Devices/Fingerprint.cs` | readonly record struct (`byte[32]` SHA-256 of cert DER) | `ShortForm` = first 6 bytes, upper hex, groups of 4 (`9C11-07D2-A4E8`); `FromCertificateDer` | — |
| `DialDirections` | `.Devices` | `Devices/DialDirections.cs` | `[Flags] enum` | `None, ThisToPeer, PeerToThis, Both` | — |
| `LocalDevice` | `.Devices` | `Devices/LocalDevice.cs` | record | Id, Name, Hostname, AdvertisedAddress, InterfaceAddress, ControlPort, DataPort | — |
| `PeerDevice` | `.Devices` | `Devices/PeerDevice.cs` | record | Id, Name, Hostname, AdvertisedAddress, LastResolvedAddress, Fingerprint, AppVersion, ProtocolVersion, PairedUtc, PairedBy, DialDirections, ViaNat, AddressChangedUtc, PreviousAddress, RevokedUtc | 19: init `int? UtcOffsetMinutes` (the peer's last reported offset from UTC, Hello / HelloAck; null = unknown) — stored by pairing (both sides) and by `PeerLinkManager` at every link-up; column `Devices.UtcOffsetMinutes` (migration `AddPeerUtcOffset`) |
| `LinkSettings` | `.Devices` | `Devices/LinkSettings.cs` | record | PeerId, LinkSpeedMbps (`int?`), MonitoringEnabled, AllowThroughputFromPeer, Metered, MeteredReportedByWindows, LastLightProfile; `static DefaultFor(DeviceId)`, `EffectiveLinkSpeedMbps` (blank → 100), `DefaultRateMbps` (half, half-up, min 1); `LinkSpeedMbps` is checked (blank or > 0) on `with` too | — |
| `DeviceLimits` | `.Limits` | `Limits/DeviceLimits.cs` | record | MaxThroughputMbps (`int?` = follow link speed), MaxDurationPerDirection, MaxStreams, MaxProbeRatePps, MaxHeavyTestsPerHour, MaxLightLatencyDuration, MaxHeavyLatencyDuration; every value is checked against the P-9.1 absolute caps on construction and on `with` (throughput blank or > 0; per direction 5 s–1 h; streams 1–16; probe rate 1–1,000; heavy per hour 0–6; light latency ≤ 24 h, heavy ≤ 1 h, both > 0); `static Default` | — |
| `GrantContext` | `.Limits` | `Limits/GrantContext.cs` | record | `ResponderName, RequesterName, HeavyLeaseFree, HeavyTestsInLastHour` — what `Grant` needs to word its reasons and apply the per-hour heavy limit; names non-blank, count ≥ 0 (checked on `with` too) | — |
| `GrantDecision` | `.Limits` | `Limits/GrantDecision.cs` | record | `TestSpec? Granted`, `IReadOnlyList<string> Reasons` (the display sentences, written ONLY here), `TestRejectReason? Reject`, `bool IsHeavy`; `IsGranted`; `static Accept(...)`, `static Refuse(reason, detail, heavy)` | — |
| `TestRejectReason` | `.Limits` | `Limits/TestRejectReason.cs` | enum | `Busy, LimitExceeded, OutsideWindow, Disabled, UnknownKind, NotAllowed` (protocol.md P-9) | — |
| `LimitPolicy` | `.Limits` | `Limits/LimitPolicy.cs` | static class | Pure clamp: `GrantDecision Grant(TestSpec requested, DeviceLimits limits, LinkSettings link, GrantContext context)` — clamps, writes the reason sentences, applies the heavy lease and heavy-tests-per-hour rules; `IsHeavy(TestSpec, LinkSettings)`, `EchoBitsPerSecond(UdpEchoSpec)`, `HeavyThresholdBitsPerSecond(LinkSettings)`; heavy rule max(1 % of link speed, 256 kbit/s); `EchoBitsPerSecond` saturates at `long.MaxValue`. Admission (refused, never clamped): throughput per direction ≥ 5 s, rate ≥ 1, 0 ≤ omit < 5 s in whole seconds (PRP 10: the receiver's omit seconds and the span start must agree), write ≤ 1 MiB, window override ≤ 16 MiB; connect interval ≤ 10 s | — |
| `TestKind` | `.Specs` | `Specs/TestKind.cs` | enum | `UdpEcho, TcpConnect, TcpThroughput, PathMtu` | — |
| `TestSpec` | `.Specs` | `Specs/TestSpec.cs` | abstract record | Base of the `$kind` hierarchy (`[JsonPolymorphic(TypeDiscriminatorPropertyName = "$kind")]`); `abstract TestKind Kind` | — |
| `UdpEchoSpec` | `.Specs` | `Specs/UdpEchoSpec.cs` | sealed record | RatePps, SmallPayloadBytes, LargePayloadBytes, LargeEvery, Duration, WarmupProbes, LateThreshold, Schedule, Dscp, MeasureUnderLoad | — |
| `ProbeSchedule` | `.Specs` | `Specs/ProbeSchedule.cs` | enum | `Fixed, Poisson` | — |
| `TcpConnectSpec` | `.Specs` | `Specs/TcpConnectSpec.cs` | sealed record | Attempts, Interval, Timeout | — |
| `TcpThroughputSpec` | `.Specs` | `Specs/TcpThroughputSpec.cs` | sealed record | Direction, RateMbps, DurationPerDirection, Omit, Streams, WriteBytes, WindowOverrideBytes (`int?`) | — |
| `PathMtuSpec` | `.Specs` | `Specs/PathMtuSpec.cs` | sealed record | Direction, AddressFamily (`IpVersion`), FloorBytes, CeilingBytes, TriesPerSize, PerTryTimeout | — |
| `IpVersion` | `.Specs` | `Specs/IpVersion.cs` | enum | `IPv4, IPv6` with `[JsonStringEnumMemberName("ipv4")]` / `("ipv6")` (protocol.md P-3) | — |
| `TestDirection` | `.Specs` | `Specs/TestDirection.cs` | enum | `InitiatorToResponder, ResponderToInitiator` | — |
| `ProfileKind` | `.Profiles` | `Profiles/ProfileKind.cs` | enum | `QuickCheck, Latency, Throughput, CommissionLink, Monitoring, SelfTest` | — |
| `PhaseKind` | `.Profiles` | `Profiles/PhaseKind.cs` | enum | `Connecting, ConnectTime, Latency, FindMtu, ThroughputForward, ThroughputReverse, LatencyAfterLoad, Saving` | — |
| `RunRequest` | `.Profiles` | `Profiles/RunRequest.cs` | record | PeerId, Profile, LatencyDuration?, RateMbps?, DurationPerDirection?, StartedBy (`ReportedUser`) | — |
| `PhasePlan` | `.Profiles` | `Profiles/PhasePlan.cs` | record | Kind, DisplayName, Detail, `ShortName`, `IReadOnlyList<TestSpec> Specs`, `bool Concurrent` (true = one `Start` begins every spec, e.g. throughput + echo; false = specs run in list order, one `Start` each, e.g. Find MTU's two directions) | — |
| `RunPlan` | `.Profiles` | `Profiles/RunPlan.cs` | record | Profile, Phases, EstimatedTotal, `TotalIsApproximate` ("of about 1:45" vs "of 0:24"), IsHeavy | — |
| `ProfilePlanner` | `.Profiles` | `Profiles/ProfilePlanner.cs` | static class | `RunPlan Plan(RunRequest, string localName, string peerName, LinkSettings link)` — phase lists word for word from FEATURES 2.4 / TestModal mockup; `TimeSpan EstimateTotal(ProfileKind, TimeSpan latencyDuration, TimeSpan durationPerDirection)` (the footer and `RunPlan` share it); `bool IsUserProfile(ProfileKind)` | — |
| `DurationUnit` | `.Profiles` | `Profiles/DurationUnit.cs` | enum | `Seconds, Minutes, Hours` — the Run test (and Settings limit) unit drop-downs | — |
| `RunTestInput` | `.Profiles` | `Profiles/RunTestInput.cs` | record | The Run test modal's raw fields: Profile, LatencyText, LatencyUnit, RateText, DurationPerDirectionText, DurationPerDirectionUnit, Acknowledged; `static Default(LinkSettings)` | — |
| `RunTestValidation` | `.Profiles` | `Profiles/RunTestValidation.cs` | record | Field errors (exact mockup messages), `CanStart`, `FooterHint`, typed LatencyDuration?/RateMbps?/DurationPerDirection?, `LoadBox?`; `ErrorFor(field)` | — |
| `RunTestValidator` | `.Profiles` | `Profiles/RunTestValidator.cs` | static class | The ONE validator shared by the UI and the Responder (FEATURES 2.3): `Validate(RunTestInput, LinkSettings, localName, peerName, startOffReason)` (UI) and `Validate(RunRequest, LinkSettings)` (engine); range helpers `IsLatencyDurationValid`, `IsDurationPerDirectionValid`, `IsRateValid`, `RateRangeMessage`; field names and `HeavyBusyReason` / `AppClosedReason` constants | 20: `DurationPerDirectionRangeMessage` public (Settings › Limits words its limit with it) |
| `LoadBox` | `.Profiles` | `Profiles/LoadBox.cs` | record | Rate text, load lines, volume, amber/red, warning, long-load line, tick text (TestModal mockup) | — |
| `LoadBoxBuilder` | `.Profiles` | `Profiles/LoadBoxBuilder.cs` | static class | Pure builder of `LoadBox` | — |
| `ReportedUser` | `.Runs` | `Runs/ReportedUser.cs` | record | UserName, DeviceName; `OnText` "a.lee on HQ", `ReportedByText` "a.lee (reported by HQ)" | — |
| `RunId` | `.Runs` | `Runs/RunId.cs` | readonly record struct (`Guid`) | One id recorded on both ends | — |
| `RunState` | `.Runs` | `Runs/RunState.cs` | enum | `Pending, Running, Completed, Stopped, Failed` | — |
| `RunOutcome` | `.Runs` | `Runs/RunOutcome.cs` | record | State, Reason, StoppedBy, StoppedAtElapsed, IsPartial; `DisplayText` ("Stopped by a.lee at 0:14 · partial", "Failed: app closed at Branch-02"), `HeaderText` ("Stopped by a.lee · partial"), `Level` | — |
| `PhaseState` | `.Runs` | `Runs/PhaseState.cs` | enum | `Waiting, Current, Done, Stopped, NotRun, Failed` | — |
| `PhaseProgress` | `.Runs` | `Runs/PhaseProgress.cs` | record | Kind, DisplayName, State, ValueText | — |
| `Run` | `.Runs` | `Runs/Run.cs` | record | The stored run: Id, PeerId, Profile, Plan, Granted specs, ProtocolVersion, StartedUtc, EndedUtc, StartedBy, Outcome, Phases, `RunSummary Summary`, Badges, Findings, ThresholdsUsed, Verdict, Label, Notes, IsInitiator | 04 (Badges/Findings/Verdict typed), 12 (clock), 13 |
| `RunSummary` | `.Runs` | `Runs/RunSummary.cs` | record | `LatencySummary? Latency`, `ConnectTimeSummary? Connect`, `ThroughputSummary? Throughput`, `LoadedLatencySummary? UnderLoad`, `MtuSummary? Mtu`, `HostMetricsSummary? Host` | 03, 10, 11, 13 |
| `RunListItem` | `.Runs` | `Runs/RunListItem.cs` | record | Row of link detail's Runs table (Started, Profile, Summary text, Trust text+level, Started by, Outcome); `static From(Run)` builds the row from a stored run ("12.4 ms p50 · 0 % loss · 482 / 471 Mbit/s · +6 ms under load", `TrustBadgeEvaluator.TrustText`, `ReportedUser.ReportedByText`, `RunOutcome.DisplayText`/`Level`), `static ProfileName(ProfileKind)` ("Quick check", "Commission link", …) | 05 (`From`, `ProfileName`; PRP 05 contract gap 5) |
| `SampleChunkKind` | `.Runs` | `Runs/SampleChunkKind.cs` | enum | `Echo, Connect, ThroughputIntervals, ThroughputStreams, Mtu, HostMetricsLocal, HostMetricsPeer, ResponderReport, Intervals1s` | — |
| `SampleChunk` | `.Runs` | `Runs/SampleChunk.cs` | record | RunId, Kind, ChunkIndex (hour), StartUtc, EndUtc, Count, `byte[] Payload` (opaque, compressed by Engine) | — |
| `EchoSample` | `.Samples` | `Samples/EchoSample.cs` | readonly record struct | Seq, SizeClass, PayloadBytes, SendNs, ReceiveNs?, TurnaroundNs?, ResponderReceiveNs?, Status, IsWarmup, LoadDirection? | — |
| `SizeClass` | `.Samples` | `Samples/SizeClass.cs` | enum | `Small, Large` | — |
| `EchoStatus` | `.Samples` | `Samples/EchoStatus.cs` | enum | `Received, Lost, Late, InFlightAtStop, SendFailedMessageSize` | — |
| `ConnectAttempt` | `.Samples` | `Samples/ConnectAttempt.cs` | readonly record struct | Index, DurationNs?, Outcome (`ConnectOutcome`), SynRetransmitted | — |
| `ConnectOutcome` | `.Samples` | `Samples/ConnectOutcome.cs` | enum | `Connected, Refused, TimedOut, Reset` | — |
| `ThroughputInterval` | `.Samples` | `Samples/ThroughputInterval.cs` | readonly record struct | Direction, Second, ReceivedBytes, IsOmit, `IReadOnlyList<long> StreamBytes` (not `long[]`: CA1819; compares by reference, PRP 02 G4) | — |
| `StreamTcpStats` | `.Samples` | `Samples/StreamTcpStats.cs` | record | Stream, RttUs, RetransmittedBytes, BytesSent, CwndBytes, CongestionControl | — |
| `MtuProbeResult` | `.Samples` | `Samples/MtuProbeResult.cs` | readonly record struct | Direction, SizeBytes, Try, Acked, LocalMessageSize, IcmpSeen, `NoDf` (the non-DF fragment probe, M-14) | — |
| `HostMetricsSample` | `.HostMetrics` | `HostMetrics/HostMetricsSample.cs` | record | UtcTicks, CpuTotalPct, BusiestCorePct, OwnCpuPct, NicName, NicSpeedBps, FullDuplex?, InBps, OutBps, OtherTrafficBps, NicErrors, NicDiscards, UdpReceiveDrops, TcpRetransmitPct, Connection, WifiSignalPct?, VpnAdapterInPath, ClockText | 13 fills it: adds `double? PacingCpuPct = null` as the LAST positional member (gap C-G14; the pacing threads' CPU as % of one core, null = unknown, e.g. an older peer) and the computed `BusiestCoreExPacingPct` (busiest − pacing, floored at `CpuTotalPct`; = busiest when pacing is null or 0). `BusiestCorePct` stays the measured value |
| `ConnectionKind` | `.HostMetrics` | `HostMetrics/ConnectionKind.cs` | enum | `Wired, WiFi, Vpn, Unknown` | — |
| `ClockStatusKind` | `.Clock` | `Clock/ClockStatusKind.cs` | enum | `Synced, Unverified, OutOfSync, Unknown` | — |
| `ClockStatus` | `.Clock` | `Clock/ClockStatus.cs` | record | Kind, BoundMs?, Reason; `static Unknown`; `DisplayText` ("Synced ±1.2 ms", "Unverified", "Out of sync", "Unknown"), `ShortText` ("±1.2 ms", "—"), `Level` | 12 |
| `ActivityKind` | `.Activity` | `Activity/ActivityKind.cs` | enum | `Test, AppClosed, RefusedConnections, LimitsChanged, Paired, Revoked, IdentityChanged, AddressChanged, SettingsChanged, FindMtu, SelfTest, RemoveFromPc` | — |
| `OutcomeTone` | `.Activity` | `Activity/OutcomeTone.cs` | enum | `Normal, Muted, Warn, Error` — Activity outcome colour (plain, grey app closed, amber stopped, red refused/failed) | — |
| `ActivityEntry` | `.Activity` | `Activity/ActivityEntry.cs` | record | Id, Utc, Kind, EventText, DevicesText, StartedByText, GrantedText, VolumeBytes?, OutcomeText, `OutcomeTone OutcomeTone`, RunId?, PeerId? | — |
| `Level` | `.Badges` | `Badges/Level.cs` | enum | `Green, Amber, Red` — shared by badges, findings, clock and run-outcome colour (moved from 04: 02 needs it first) | — |
| `PeerAddress` | `.Devices` | `Devices/PeerAddress.cs` | record + parser | **Owner 07.** Parses `host`, `host:port`, `[v6]`, `[v6]:port` (a bare IPv6 literal is a host); used by `ControlDialer` (07), Pair device (16) and Edit device (17). Built: `PeerAddress(string Host, int Port)`, `static bool TryParse(string? text, int defaultPort, out PeerAddress?)`, `static Parse` (`FormatException`), `ToDisplayText(int defaultPort)` ("host", or "host:port" / "[v6]:port" when not the default) | — |
| `ActivityQuery` | `.Activity` | `Activity/ActivityQuery.cs` | record | PeerId?, Kind?, FromUtc, ToUtc, Limit | — |
| `DisplayText` | `.Formatting` | `Formatting/DisplayText.cs` | static class (14 adds `Date`: "26 Nov" / "26 Nov 2025") | ALL number/duration/size/time formats (`ui-conventions.md` U-12): `Duration`, `Mbps`, `Ms`, `Percent`, `CountOf` ("1 of 2,900"), `Volume` ("about 1.0 GB"), `Clock` ("1:18 of about 1:45"), `RelativeTime` ("Up · 4 s ago"), `Pair` ("HQ ↔ Branch-02"), `Direction` ("HQ → Branch-02"); also `MsShort`, `MsSeries`, `MbpsPair`, `LinkSpeed`, `PercentShort`, `LossPercent`, `Count`, `Bytes`, `Elapsed`, `VolumeExact`, `WallTime`/`WallTimeInline`/`WallTimeRecent`, `TimeOfDay`/`TimeOfDaySeconds`, `Age`, `Span`, `PairingCode`, `PortRange`, constants `Dash`, `TooFewSamples` (PRP 02 § 5); `NumberShort` ("200", "1.5": a bare limit in a verdict sentence, added by 04); `NameList` ("A", "A and B", "A, B and C": the close prompt's peer list, added by 15); `WhoCanStartTests(DialDirections, localName, peerName)` ("Both devices", "HQ only", "Branch-05 only", "Neither device (no direction can dial)": the ONE producer of that wording, added by 16); `VolumeRounded` ("about 5 GB", "about 520 MB": whole GB from 1 GB, else MB to the nearest 10; Edit device's monitoring volume, added by 17); `RunStateHeader(RunOutcome)` ("Running", "Completed", "Stopped by a.lee · partial", "Failed: app closed at Branch-02": `RunOutcome.HeaderText`) and `MsSeries(params ReadOnlySpan<double?>)` ("12.4 / 14.1 / — ms": a gated percentile reads "—", all missing "—"; the Run detail stats row), added by 18; `MsNumber` ("11.9": one decimal, no unit — "min 11.9 · p95 14.1 · p99 18.9"), added by 19; `MsFine` ("0.05 ms": the instrument floor), `VolumeShort` ("5 GB", "312 MB": no needless ".0", "312 MB of 5 GB budget") and `PortPair(control, data)` ("47200–47201" when the data port follows, else "47300 and 47201"; `PortRange` throws on a backward range), added by 20. PRP 19's planned `Size` is the existing `VolumeExact` ("1.0 GB", "0.1 MB") | 04, 12, 15, 16, 17, 18, 19, 20 |
| `ValidationMessage` | `.Validation` | `Validation/ValidationMessage.cs` | record | Field, Text | — |

### 3.2 Statistics — PRP 03 (normative maths: `measurement.md`)

| Type | Namespace | File | Kind | Purpose |
| --- | --- | --- | --- | --- |
| `ITestAnalyzer<TRaw, TSummary>` | `.Statistics` | `Statistics/ITestAnalyzer.cs` | interface | `TSummary Analyze(TRaw raw)` — pure, socket-free |
| `Percentiles` | `.Statistics` | `Statistics/Percentiles.cs` | static class | Nearest-rank exact (M-2) over a sorted span; `MinSamplesFor(double p)` (M-3) |
| `PercentileValue` | `.Statistics` | `Statistics/PercentileValue.cs` | readonly record struct | `double? Value`, `bool TooFewSamples` |
| `LogHistogram` | `.Statistics` | `Statistics/LogHistogram.cs` | sealed class | Mergeable log-bucket histogram, 1 µs, 3 significant digits; `Record`, `Merge`, `MergeBytes` (serialised bytes straight into one accumulator, G10), `ValueAtPercentile`, `ToBytes`/`FromBytes` (M-2.2) |
| `SequenceArithmetic` | `.Statistics` | `Statistics/SequenceArithmetic.cs` | static class | RFC 1982 serial compare for `uint` (M-4) |
| `LossAnalyzer` | `.Latency` | `Latency/LossAnalyzer.cs` | static class | Loss, late, duplicates, reordering (RFC 4737), in flight at stop, episodes, longest gap ms, direction split (M-4, M-5) |
| `LossSummary` | `.Latency` | `Latency/LossSummary.cs` | record | Sent, Received, Lost, Late, Duplicates, Reordered, MaxReorderExtent, InFlightAtStop, Episodes, LongestBurstProbes, LongestGapMs, LostForward?, LostReverse?, `IReadOnlyList<LossEpisode> Bursts`; computed `Denominator`, `LossPercent?`, `ReorderedPercent?` (null, never NaN) |
| `RttJitterEstimator` | `.Latency` | `Latency/RttJitterEstimator.cs` | static class | RFC 3550 estimator on RTT; mean J + max J per 1 s (M-6) |
| `JitterSummary` | `.Latency` | `Latency/JitterSummary.cs` | record | MeanMs?, WorstSecondMs?, MeanAbsIpdvMs?, `PercentileValue IpdvP1Ms`, `PercentileValue IpdvP99Ms` (gated like p99), Pairs |
| `DirectionalDelayAnalyzer` | `.Latency` | `Latency/DirectionalDelayAnalyzer.cs` | static class | Lower-envelope fit; per-direction delay variation and RFC 3550 jitter (M-8) |
| `DirectionalDelaySummary` | `.Latency` | `Latency/DirectionalDelaySummary.cs` | record | Flat members: ForwardJitterMs?, ForwardVariationP50Ms/P95Ms (`PercentileValue`), ForwardLargestRiseMs?, ForwardLargestRiseAtUtc?, the same five Reverse*, Segments (1 + time steps that split the fit) |
| `LatencyRaw` | `.Latency` | `Latency/LatencyRaw.cs` | record | `ReadOnlyMemory<EchoSample> Samples` (one per sent seq, incl. warm-up), FirstSeq, `ReadOnlyMemory<byte> ReceivedBitmap` (empty = unavailable), `IReadOnlyList<uint> Duplicates` (extra copies only), StartUtc, IntervalNs, LateThresholdNs, `IReadOnlyList<long> TimeStepsNs` (filled by 12; splits the M-8 fit), LocalPmtuCacheBytes?; loaded spans from `EchoSample.LoadDirection` |
| `LatencySummary` | `.Latency` | `Latency/LatencySummary.cs` | record | Small/Large `RttStats`, SmallLoss/LargeLoss `LossSummary`, `JitterSummary`, `DirectionalDelaySummary?`, `byte[] HistogramBytes` (small, µs), WarmupSent, WarmupLost, DiscardedSamples, LargeSendFailures, LocalPmtuCacheBytes?, NoEchoes, ReturnPathBlocked, MtuHint, LevelShiftEvaluated, `LevelShift?`, FirstSendUtc, Duration |
| `RttStats` | `.Latency` | `Latency/RttStats.cs` | record | MinMs?, P50Ms?, AvgMs?, P95Ms, P99Ms, MaxMs?, PdvMs (`PercentileValue` where gated), Count, RawAvgMs? |
| `LatencyAnalyzer` | `.Latency` | `Latency/LatencyAnalyzer.cs` | sealed class : `ITestAnalyzer<LatencyRaw, LatencySummary>` | Builds the whole latency summary; headline from small probes only (M-9) |
| `HeadlineEcho` | `.Latency` | `Latency/HeadlineEcho.cs` | static class | Which echoes feed RTT statistics (M-1, M-4, M-9): `IsUsable(sample, sizeClass)`, `IsDiscarded`, `InSendOrder`. Public since PRP 09 so the echo runner's live jitter uses the stored statistics' rule |
| `LevelShiftDetector` | `.Latency` | `Latency/LevelShiftDetector.cs` | static class | Min-RTT shift > 20 % held 5 min (M-10) |
| `LevelShift` | `.Latency` | `Latency/LevelShift.cs` | record | FromMs, ToMs, AtUtc — the first level shift of a run (M-10) |
| `LossEpisode` | `.Latency` | `Latency/LossEpisode.cs` | record | StartUtc, EndUtc, Probes, GapMs, `TestDirection? Direction` — one loss burst with gap ≥ 1 s (M-5) |
| `SecondInterval` | `.Latency` | `Latency/SecondInterval.cs` | record | Second, StartUtc, Sent, Received, Lost, MinMs?, P50Ms?, MaxMs?, JitterEndMs?, JitterWorstMs?, `TestDirection? UnderLoad` (M-11; max, not p99) |
| `IntervalAggregator` | `.Latency` | `Latency/IntervalAggregator.cs` | static class | 1 s intervals for live/stored charts; 60 s for monitoring; max not p99 at low pps. 14 adds `MergeSameMinute(records)` (two rows of one minute merged by the `MergeToHour` rules, G5) |
| `MinuteRollup` | `.Latency` | `Latency/MinuteRollup.cs` | record | PeerId, MinuteUtc, Sent, Received, LostForward?, LostReverse?, MinUs?, HistogramBytes, JitterMeanUs?, LongestGapMs, UnderLoad, Label?, `bool IsHourly` (set by `IntervalAggregator.MergeToHour`); `RollupResolution Resolution` (added by 05) is computed from `IsHourly`, so the two never disagree, and is what the `Rollups.Resolution` column stores |
| `RollupResolution` | `.Latency` | `Latency/RollupResolution.cs` | enum | **Owner 05.** `Minute, Hour` — the Rollups table holds both |
| `BufferbloatGrade` | `.Verdicts` | `Verdicts/BufferbloatGrade.cs` | enum | **Owner 03** (moved from 04: `LoadedLatencySummary` stores it). `Good, Fair, Poor` (< 30 / 30–200 / > 200 ms) |
| `ConnectTimeAnalyzer` | `.Latency` | `Latency/ConnectTimeAnalyzer.cs` | static class | min/p50/p95/max, failures n/N by kind, SYN retransmitted (M-12) |
| `ConnectTimeSummary` | `.Latency` | `Latency/ConnectTimeSummary.cs` | record | Attempts, Completed, MinMs?, P50Ms?, `PercentileValue P95Ms`, MaxMs?, Refused, TimedOut, Reset, SynRetransmitted; computed `Failures` |
| `ThroughputAnalyzer` | `.Throughput` | `Throughput/ThroughputAnalyzer.cs` | static class | Receiver goodput after omit, p10/p90 of 1 s, per stream, fastest/slowest ratio, window-limited, `SuggestStreams` (M-13) |
| `ThroughputDirectionRaw` | `.Throughput` | `Throughput/ThroughputDirectionRaw.cs` | record | Direction, RateMbps, GrantedDuration, receiver `Intervals` (incl. omit), BytesAfterOmit, SpanAfterOmitNs (receiver clock), `SenderStats`, AutoTuningLevel — built by 10 |
| `ThroughputSummary` | `.Throughput` | `Throughput/ThroughputSummary.cs` | record | Forward/Reverse `DirectionThroughput` |
| `DirectionThroughput` | `.Throughput` | `Throughput/DirectionThroughput.cs` | record | Direction, GoodputMbps, P10Mbps?, P90Mbps?, StreamMbps, StreamStats, RetransmitPct?, SmoothedRttMs?, CongestionControl?, PercentOfLinkSpeed?, StreamRatio? (null + `AnyStreamEmpty` when a stream got nothing; never ∞), RateMbps, ReachedRate, WindowLimited, AnyStreamEmpty |
| `LoadedLatencySummary` | `.Throughput` | `Throughput/LoadedLatencySummary.cs` | record | IdleP50Ms?, IdleP95Ms, Forward/Reverse LoadedP50Ms?, LoadedP95Ms, IncreaseMs?, `BufferbloatGrade?` Grade, `LossSummary?` Loss, AfterLoadP50Ms?, Dscp; `static Grade(double)`, `static Compute(...)` (M-13.1). Since PRP 10, `Compute` analyses every probe tagged with the direction: the engine tags only from the omit boundary on (PRP 10 G12), so `Compute` no longer drops a further 2 s |
| `MtuAnalyzer` | `.Mtu` | `Mtu/MtuAnalyzer.cs` | static class | Binary-search outcome per direction, overhead guess, ICMP seen/blackholed (M-14); `OverheadBytes(IpVersion)`; (11) `LargestPayload(pathMtuBytes, IpVersion)` = path MTU − overhead, for a peer's `Result.mtu`, which carries only the path MTU |
| `MtuSummary` | `.Mtu` | `Mtu/MtuSummary.cs` | record | Family, Forward/Reverse PathMtu?, Forward/Reverse LargestPayload?, LocalPmtuCacheBytes?, FragmentsPass?, IcmpReturnedForward?/Reverse?; computed SmallerPathMtu?, OverheadGuessBytes?, BothPassLargeProbe |

### 3.3 Verdicts, badges, findings — PRP 04

| Type | Namespace | File | Kind | Purpose |
| --- | --- | --- | --- | --- |
| `CallsThresholds` | `.Verdicts` | `Verdicts/CallsThresholds.cs` | record | `(Version, Name, IsProvisional, MaxLossPercent, MaxGapMs, MaxRttP95Ms, MaxPdvMs, MaxDirectionalJitterMs)`. Provisional set: loss < 1 %, gap ≤ 200 ms, RTT p95 < 300 ms, PDV < 50 ms, per-direction jitter < 30 ms; `static Provisional` (built from `NetworkTesterDefaults.Calls*`; read only by the engine at test time); `Version` stored with runs (M-15) |
| `CallsMetric` | `.Verdicts` | `Verdicts/CallsMetric.cs` | enum | `Loss = 1, Gap, RttP95, Pdv, ForwardJitter, ReverseJitter` — the M-15 check order (added by 04) |
| `CallsVerdict` | `.Verdicts` | `Verdicts/CallsVerdict.cs` | record | IsGood, `Level`, FailingMetric?, Text (no final period), `Failures` (every failure text in order, for Copy summary), `NotJudged` (the "… not judged: …" phrases; any → amber, never green) |
| `CallsVerdictEvaluator` | `.Verdicts` | `Verdicts/CallsVerdictEvaluator.cs` | static class | `Evaluate(LatencySummary, CallsThresholds, ProfileKind, string initiatorName, string responderName)` — judge small-probe stats in M-15 order; name the first failing metric; per-direction jitter only, never RTT jitter |
| `BadgeKind` | `.Badges` | `Badges/BadgeKind.cs` | enum | MVP badges of FEATURES 2.3.7, explicit values, append only (stored in `BadgesJson`): `CpuBound = 1 … ImpossibleNumbers = 14` incl. `TcpStatsUnavailable`, `ImpossibleNumbers` |
| `BadgeSide` | `.Badges` | `Badges/BadgeSide.cs` | enum | `Run, Local, Peer` — whose host a badge is about (`Run` = run-wide) (added by 04) |
| `TrustBadge` | `.Badges` | `Badges/TrustBadge.cs` | record | Kind, `Level` (02), Text, `BadgeSide Side`; computed `MarksNotAMeasureOfTheLink` (= Red) |
| `PhaseSpan` | `.Runs` | `Runs/PhaseSpan.cs` | record | `(PhaseKind Kind, string ShortName, DateTimeOffset StartUtc, DateTimeOffset EndUtc, TestDirection? LoadDirection, int TestRateMbps)` — a measuring phase's wall-clock span ("during <direction>") for **badges and findings only**; charts and `RunSnapshot` use Engine's `LoadedSpan` (08). A host sample is in a span when `StartUtc ≤ UtcTicks ≤ EndUtc` |
| `BadgeInputs` | `.Badges` | `Badges/BadgeInputs.cs` | record | Everything the evaluator reads, all from test time: names, `LocalIsInitiator`, profile, `RunSummary`, measuring spans, host samples both sides (NIC speeds come from them), packets scheduled / sent late (sent late ≤ scheduled, else `ArgumentOutOfRangeException`), instrument floor, link speed (null or > 0, else `ArgumentOutOfRangeException`), responder busy, responder received vs initiator sent, sender stats missing, time step, minimised / locked |
| `TrustBadgeEvaluator` | `.Badges` | `Badges/TrustBadgeEvaluator.cs` | static class | Pure (M-16): `Evaluate(BadgeInputs)` ordered Red, Amber, Green, stable within a level; `TrustText(badges)` → ("All green", Green) or the first badge of the worst level (Runs table, Devices rows); threshold constants |
| `FindingCode` | `.Findings` | `Findings/FindingCode.cs` | enum | One per row of FEATURES 2.4 Findings table (MVP rows), explicit values `CallsVerdict = 1 … BadgeEcho = 23`, append only (stored in `FindingsJson`) |
| `Finding` | `.Findings` | `Findings/Finding.cs` | record | Code, Level, Text (exactly one final ".") |
| `FindingsInput` | `.Findings` | `Findings/FindingsInput.cs` | record | Profile, names, `LocalIsInitiator` (default true), summaries so far, badges, measuring spans, `CompletedPhases` (on a stopped or failed final run, only the phases that finished: MTU and bufferbloat make no claim about a phase not listed), outcome, thresholds, host metrics both sides, `DataPort`, `TimeZone` (the computing device's zone; wall-clock words are rendered once and stored), `PeerNotRunning`, IsFinal |
| `FindingsEngine` | `.Findings` | `Findings/FindingsEngine.cs` | static class | `IReadOnlyList<Finding> Evaluate(FindingsInput)` (M-17), in rule order; never includes the Not-tested line |
| `CoverageLine` | `.Findings` | `Findings/CoverageLine.cs` | static class | `ResultLine(profile, dataPort, duration, startUtc, zone)` (null for Throughput) and `NotTested(profile)` — the fixed coverage sentence and the "Not tested:" line per profile (M-18) |

`Level` (moved to PRP 02) and `BufferbloatGrade` (moved to PRP 03) are consumed by 04, not created.

### 3.4 Clock — PRP 12

| Type | Namespace | File | Kind | Purpose |
| --- | --- | --- | --- | --- |
| `WindowsTimeStatus` | `.Clock` | `Clock/WindowsTimeStatus.cs` | record | IsKnown, Source, LastSyncUtc?, IsSyncing, ErrorEstimateMs?; `static Unknown` (IsKnown false: never better than Amber) |
| `SntpMeasurement` | `.Clock` | `Clock/SntpMeasurement.cs` | record | Server, OffsetMs (server − this PC), BoundMs, AtUtc; `IsFreshAt(now)` (within `SntpStaleAfter`, 30 min, on either side: a future-stamped check is fresh only 30 min ahead) |
| `PeerOffsetEstimate` | `.Clock` | `Clock/PeerOffsetEstimate.cs` | record | OffsetMs (peer − this clock, at the last kept probe), BoundMs, DriftPpm, SampleCount |
| `ClockOffsetSample` | `.Clock` | `Clock/ClockOffsetSample.cs` | readonly record struct | T1WallNs, T2WallNs, T3WallNs, T4WallNs (ns since 1970; T1/T4 this device, T2/T3 the peer) |
| `PeerOffsetEstimator` | `.Clock` | `Clock/PeerOffsetEstimator.cs` | static class | `Estimate(ReadOnlySpan<ClockOffsetSample>)`: fastest 10 % per 10 s window, bound = min RTT / 2, least-squares drift once the kept probes span 60 s over ≥ 3 windows; null below 20 samples or 5 kept (M-19, PRP 12 G9) |
| `PeerClockEvidence` | `.Clock` | `Clock/PeerClockEvidence.cs` | record | PeerId (`DeviceId`, the blame key), PeerName (text only), Estimate, PeerOwnCheck?, AtUtc |
| `CrossCheckOutcome` | `.Clock` | `Clock/CrossCheckOutcome.cs` | record | Consistent, Compared, WrongDeviceName? (this device when it is blamed), WrongByMs?, Text; init `BlamedPeers` (peer `DeviceId` → red reason; names are not unique); `SameAs(other)` (value comparison incl. `BlamedPeers`); `static None` ("No reachable devices to compare with yet") |
| `ClockInputs` | `.Clock` | `Clock/ClockInputs.cs` | record | Windows, OwnCheck?, OwnCheckFailure?, CrossCheck?, UnresolvedStep?, LocalName, TimeServer, NowUtc; init `TimeZone` (the step's hh:mm, default UTC) |
| `ClockStatusEvaluator` | `.Clock` | `Clock/ClockStatusEvaluator.cs` | static class | `Evaluate(ClockInputs)` (PRP 12 § 5 rules, first match wins), `CrossCheck(localName, ownCheck, evidence, now)`, `ForPeer(reportedByPeer, peerId, crossCheck)`, const `NoPeersText` (M-19) |
| `TimeStep` | `.Clock` | `Clock/TimeStep.cs` | record | AtUtc, MonotonicNs, StepMs (+ forward) |
| `TimeStepDetector` | `.Clock` | `Clock/TimeStepDetector.cs` | sealed class | `(TimeSpan window, TimeSpan threshold)` (defaults `TimeStepWindow` 60 s / `TimeStepThreshold` 200 ms); `Observe(wallUtc, monotonicNs)` → a step once; wall − monotonic delta jump > 200 ms within 60 s |

Built (12): `ClockStatus` gains init `OwnCheck` (travels as `ClockStatusDto.own*`) and `StripText` ("Clock: synced ±0.8 ms", "Clock: unverified", "Clock: out of sync", "Clock: not checked yet"); `ShortText` was already there. `DisplayText` gains `SignedMs` ("+0.3 ms", "-1.2 ms"), `MsWhole` ("40 ms", the cross-check's "about" figures) and `StepSize` ("250 ms", "2.0 s"). `Run` gains init `LocalClock?`, `PeerClock?`, `TimeSteps` (stored as `Runs.ClockJson`, migration `AddRunClock`). The least-squares line moved out of `DirectionalDelayAnalyzer` into internal `Statistics/LinearFit` (its second user is `PeerOffsetEstimator`). Clock defaults in `NetworkTesterDefaults`: `SntpTimeout`, `SntpAttempts`, `SntpPort`, `SntpStaleAfter`, `PeerEvidenceMaxAge`, `PeerOffsetWindow`, `PeerOffsetFastestFraction`, `PeerOffsetMinSamples`, `PeerOffsetMinKept`, `PeerOffsetMinSpanForDrift`, `PeerOffsetMinWindowsForDrift`, `ClockRecheckAfterStep`, `ClockObserveInterval`, `PeerStatusMinInterval`.

### 3.5 Host metrics summary — PRP 13

| Type | Namespace | File | Kind | Purpose |
| --- | --- | --- | --- | --- |
| `HostSideSummary` | `.HostMetrics` | `HostMetrics/HostSideSummary.cs` | record | One device's per-run host summary (gap C-G13). Built: `(DeviceName, MaxBusiestCorePct, MaxBusiestCoreExPacingPct, MaxOwnCpuPct, NicName, NicSpeedBps, FullDuplex?, MaxNicLoadPct, NicErrors, NicDiscards, UdpReceiveDrops, TcpRetransmitPct, MaxOtherTrafficBps, Connection, MinWifiSignalPct?, VpnAdapterInPath)`: counters summed, `TcpRetransmitPct` the mean of the seconds, `Connection` the worst seen (VPN, then Wi-Fi, then the last), `MaxNicLoadPct` 0 when the card's speed is unknown |
| `HostMetricsSummary` | `.HostMetrics` | `HostMetrics/HostMetricsSummary.cs` | record | `HostSideSummary Local`, `HostSideSummary? Peer` — `RunSummary.Host`, filled for every run (the peer side null without the peer's samples; the responder's copy keeps its own side only, PRP 13 §8 Q2) |
| `HostMetricsSummarizer` | `.HostMetrics` | `HostMetrics/HostMetricsSummarizer.cs` | static class | `Summarize(local, peer, localName, peerName)` (peer null when empty), `Side(samples, deviceName)` (empty → zeros, `Unknown`), `NicLoadPct(sample)` |

## 4. Protocol (`src/NetworkTester.Protocol`) — PRP 06 (normative: `protocol.md`)

| Type | Namespace | File | Kind | Purpose |
| --- | --- | --- | --- | --- |
| `ProtocolVersions` | `NetworkTester.Protocol` | `ProtocolVersions.cs` | static class | `Min = 1`, `Max = 1`, `Choose(peerMin, peerMax)` |
| `Capabilities` | `NetworkTester.Protocol` | `Capabilities.cs` | static class | Capability strings (P-6) |
| `OsFeatures` | `NetworkTester.Protocol` | `OsFeatures.cs` | static class | OS feature strings (P-6) |
| `ErrorCodes` | `NetworkTester.Protocol` | `ErrorCodes.cs` | static class | Error code strings (P-10) |
| `MessageTypes` | `.Messages` | `Messages/MessageTypes.cs` | static class | Every `type` string (P-4); `All`, `IsKnown(type)` |
| `Envelope` | `.Framing` | `Framing/Envelope.cs` | sealed record | `Type, V, RunId?, Seq, JsonElement Body`; `ToString()` never prints `Body` (it may carry a token, MAC key or pairing tag) |
| `FrameCodec` | `.Framing` | `Framing/FrameCodec.cs` | static class | `ValueTask WriteAsync(Stream, Envelope, ct)` (one write), `ValueTask<Envelope?> ReadAsync(Stream, ct)` (null = clean EOF); 4-byte BE length, ≤ 65,536; `EnsureSeqIncreasing(previousSeq, seq)` — the seq state itself lives in `ControlConnection` (07) |
| `FrameTooLargeException` | `.Framing` | `Framing/FrameTooLargeException.cs` | exception | Over-limit or zero-length frame |
| `ProtocolJsonContext` | `.Serialization` | `Serialization/ProtocolJsonContext.cs` | `JsonSerializerContext` (source-gen) | Every body + `TestSpec` hierarchy; camelCase; unknown members ignored |
| `MessageSerializer` | `.Serialization` | `Serialization/MessageSerializer.cs` | static class | `Envelope Wrap<T>(string type, T body, RunId?, long seq)` (validates; `v` = `ProtocolVersions.Max`), `T Unwrap<T>(Envelope)` (`JsonException` = shape, `InvalidDataException` = size/range, a `null` list element or a non-finite number, message = JSON field name), `bool TryReadSpecKind(Envelope, out string?)` |
| `SpecKinds` | `.Serialization` | `Serialization/SpecKinds.cs` | static class | The four `$kind` strings; `IsKnown(kind)` (unknown → `TestReject{unknownKind}`, connection kept) |
| `HelloBody`, `HelloAckBody`, `TestRequestBody`, `TestAcceptBody`, `TestRejectBody`, `StartBody`, `ProgressBody`, `StopBody`, `ResultBody`, `ResultAckBody`, `PingBody`, `ByeBody`, `ErrorBody`, `AddressAnnounceBody`, `PeerStatusBody`, `ReachabilityRequestBody`, `ReachabilityReportBody` | `.Messages` | `Messages/<Name>.cs` | sealed records | Message bodies, fields exactly as `protocol.md` P-4/P-5; `TestAcceptBody` never prints its token/key; `ResultBody.MaxProbesPerChunk = 8_192`; `TestAcceptBody.DataPort` (`int? = null`, omitted when null: the responder's data port, added by 09) |
| `HelloPurpose`, `StopReason`, `ByeReason`, `ReachabilityResult` | `.Messages` | `Messages/<Name>.cs` | enums | Wire enums of P-4.1 (camelCase on the wire) |
| `ResponderCountsDto`, `HostMetricsDto`, `StreamStatsDto`, `BadgeDto`, `BusyInfoDto`, `ClockStatusDto`, `RequestedByDto`, `ProgressThroughputDto`, `ProgressMtuDto`, `ClockAnchorDto`, `ResultResponderDto`, `ResultMtuDto`, `OutcomeDto` | `.Messages` | `Messages/<Name>.cs` | sealed records | Nested body parts; `BadgeDto.Level` is Domain `Level` (camelCase on the wire); `HostMetricsDto` mirrors `HostMetricsSample` type for type (`InBps`/`OutBps`/`OtherTrafficBps` are `long`); `HostMetricsDto.PacingCpuPct` is `double? = null` (13); `ClockStatusDto` carries `OwnOffsetMs?`/`OwnBoundMs?`/`OwnCheckedUtc?` (12); `ClockAnchorDto(WallUtcNs, MonotonicNs)` rides in every responder `Progress` (12); `OutcomeDto` carries `StoppedAtMs?` (long, default null, 08) so the responder copy of a stopped run keeps "at 0:14" |
| `ResultEncoding` | `.Messages` | `Messages/ResultEncoding.cs` | static class | The ONE codec for `receivedBitmap` / zig-zag LEB128 `receiveTimesNs` and chunking at `ResultBody.MaxProbesPerChunk = 8_192` (P-4.1); the encoder refuses (`ArgumentException`) a difference that overflows int64, as the decoder does; PRP 09 reuses it |
| `PairStartBody`, `PairChallengeBody`, `PairConfirmBody`, `PairIdentityBody`, `PairResultBody` | `.Messages.Pairing` | `Messages/Pairing/<Name>.cs` | sealed records | CPace exchange (P-7); the first three never print `ya`/`yb`/tags |
| `DialBackResult`, `PairCanDial` | `.Messages.Pairing` | `Messages/Pairing/<Name>.cs` | enums | `PairResult.dialBack` / `canDial` (P-7.5) |
| `ProbeType` | `.Probes` | `Probes/ProbeType.cs` | enum : byte | `Echo = 1, Mtu = 2, MtuAck = 3` |
| `ProbeFlags` | `.Probes` | `Probes/ProbeFlags.cs` | `[Flags] enum : byte` | `IsReply = 1, Large = 2, Warmup = 4, NoDf = 8` |
| `ProbeHeader` | `.Probes` | `Probes/ProbeHeader.cs` | readonly record struct | Decoded 72-byte header (P-8); `MtuAckReceivedBytes` |
| `ProbeCodec` | `.Probes` | `Probes/ProbeCodec.cs` | static class | `Write(Span<byte>, in ProbeHeader)`, `bool TryRead(ReadOnlySpan<byte>, out ProbeHeader)`, `TryPeek` (type + token only), `WriteReply` (in place), `WriteMtuAck`, offsets as consts |
| `ProbeMac` | `.Probes` | `Probes/ProbeMac.cs` | sealed class | HMAC-SHA256 truncated to 8 B; `ComputeProbeMac`, `ComputeEchoMac`, `Verify*`; no allocation per call; `ComputeStreamHelloMac` (the P-12.4 hello's MAC over its first 24 bytes, added by 09) |
| `SessionToken` | `.Probes` | `Probes/SessionToken.cs` | readonly struct | 16 random bytes; constant-time equality |
| `ProbeLimits` | `.Probes` | `Probes/ProbeLimits.cs` | static class | Echo 72–1472 (v4) / 72–1452 (v6); MTU 548–8972 / 1232–8952 |

## 5. Engine (`src/NetworkTester.Engine`)

### 5.1 Platform ports — `NetworkTester.Engine.Platform` (interface owner in brackets; Windows impl in `Platform.Windows` by the same PRP)

```csharp
namespace NetworkTester.Engine.Platform;

// PRP 07 — identity key (DPAPI CurrentUser on Windows)
public interface IKeyStore
{
    KeyLoadResult TryLoad(string path);                     // Loaded | Missing | NotForThisUser | Corrupt
    void Save(string path, ReadOnlySpan<byte> plaintextBlob);
}

// PRP 07 — makes an in-memory private key usable by SChannel (Spike decides how).
// Spike (PRP 01, docs/spike-report.md § 3): SChannel refuses every in-memory key (SEC_E_NO_CREDENTIALS), so the
// Windows implementation imports the PKCS#8 into a NAMED Microsoft Software KSP key (NCryptImportKey with
// NCRYPTBUFFER_PKCS_KEY_NAME) whose name is derived from the device id, deletes it when the certificate is released,
// and RemoveLeftoverKey deletes one a killed process left behind (call it at start, before CreateServerCertificate).
// That key file lives in %APPDATA%\Microsoft\Crypto\Keys while the app runs: an exception to "no trace" ACCEPTED by
// the user on 29 Nov 2026 (PRP 01 §8 Q1). The key name starts with the fixed prefix "NetworkTester-" so that
// Remove.cmd (PRP 21) can delete any leftover one while no instance is running.
// Built (PRP 07): the key name is "NetworkTester-<DeviceId>" (WindowsCertificateLoader.KeyNamePrefix + upper-case
// "D" id), so both methods take the DeviceId; IdentityProvider calls RemoveLeftoverKey(id) before
// CreateServerCertificate and again on dispose, after releasing the certificate (that is the "delete on release").
public interface ICertificateLoader
{
    X509Certificate2 CreateServerCertificate(DeviceId deviceId, ReadOnlySpan<byte> pkcs8PrivateKey, ReadOnlySpan<byte> certificateDer);
    void RemoveLeftoverKey(DeviceId deviceId);           // no-op when there is none
}

// PRP 09 — precise pacing
public interface IPreciseWaiter : IDisposable
{
    // Blocks the calling (dedicated) thread until monotonic time >= targetNs; timer to just before, then spin.
    void WaitUntil(long targetNs, CancellationToken ct);
}
public interface IPreciseWaiterFactory                     // gap C-G3 (built by 09)
{
    bool HighResolution { get; }                           // CREATE_WAITABLE_TIMER_HIGH_RESOLUTION available → "hires-timer" (P-6)
    IPreciseWaiter Create(long spinWindowNs);              // one per dedicated thread; owns a timer handle
}
public interface IProcessTimingPolicy
{
    void OptOutOfPowerThrottling();                       // SetProcessInformation(ProcessPowerThrottling), EcoQoS off
    void OptOutCurrentThread();                           // SetThreadInformation(ThreadPowerThrottling); gap C-G4 (built by 09)
}
public interface IKeepAwake
{
    IDisposable Acquire(string reason);                    // PowerCreateRequest + PowerSetRequest(PowerRequestSystemRequired);
                                                           // equivalent of SetThreadExecutionState(ES_SYSTEM_REQUIRED), thread-independent (PRP 09 G9)
}
public interface IUdpSocketOptions
{
    void SetDontFragment(Socket socket, bool enabled);     // IP_DONTFRAGMENT / IPV6_DONTFRAG ("on" is CA1716)
    void DisableConnReset(Socket socket);                  // SIO_UDP_CONNRESET off
    bool TryEnableReceiveTtlTos(Socket socket);            // IP_RECVTTL / IP_RECVTOS where the Spike proved it
}                                                          // Built (09): false in the MVP — reading needs a WSARecvMsg receive path
public interface ITcpSettingsInfo
{
    TimeSpan InitialRto { get; }                           // Get-NetTCPSetting InitialRto equivalent
    string AutoTuningLevel { get; }                        // normal | disabled | restricted | highlyrestricted | experimental
    string? CongestionProvider { get; }                    // gap C-G7, added by 10: "CUBIC", "NewReno", "CTCP", "DCTCP", "LEDBAT", "BBR2"; null unreadable
}

// PRP 10 — sender-side TCP stats
public interface ITcpInfoReader
{
    bool TryRead(Socket socket, out StreamTcpStats stats); // SIO_TCP_INFO v1; Stream = 0 and CongestionControl "" (caller fills); false, never a throw (G10)
    int? IdealSendBacklog(Socket socket);                  // SIO_IDEAL_SEND_BACKLOG_QUERY; null when unreadable
}
// Built (10): Platform.Windows/Network/WindowsTcpInfoReader.cs (Socket.IOControl 0xD8000027 with version 1, 0x4004747B) over
// Interop/TcpInfoV1.cs (136 B); registered in AddNetworkTesterWindowsPlatform. WindowsTcpSettingsInfo reads CongestionProvider
// from the same MSFT_NetTCPSetting "Internet" row. OS feature "tcp-info-v1" is advertised when one read on a loopback pair
// works at engine start (internal Runners/TcpThroughput/TcpInfoProbe).

// PRP 12 — Windows' view of the clock
public interface ITimeSyncStatusSource
{
    WindowsTimeStatus Read();                              // language-independent (Spike)
    string? ConfiguredTimeServer();
}
// Built (12): Platform.Windows/Clock/WindowsTimeSyncStatusSource.cs: registry W32Time\Parameters Type/NtpServer (read-only)
// + W32TimeQueryNTPProviderStatus("NtpClient") with the 24 / 56 B struct sizes checked (Interop/TimeNativeMethods.cs,
// W32TimeNtpProviderData.cs, W32TimeNtpPeerInfo.cs). NoSync → known, not syncing; service stopped (0x80070426) → known,
// no last sync; any other failure or an unknown Type → Unknown. NT5DS server = %LOGONSERVER%. The Time-Service event-log
// fallback is not built (PRP 12 Deviations).

// PRP 13 — host metrics, NIC facts, adapter type
public interface IHostMetricsSource
{
    NicFacts DescribeRouteTo(IPAddress peer);              // egress interface, speed, duplex, type
    HostMetricsSample Sample(NicFacts nic, long testBytesIn, long testBytesOut); // once per second, per caller (see below)
    bool IsSessionLocked();                                // WTS query; shares Platform.Windows Power/SessionLockState with 14
}
public sealed record NicFacts(string InterfaceId, string Name, long SpeedBps, bool? FullDuplex,
    ConnectionKind Connection, bool VpnAdapterInPath, int? WifiSignalPct);   // + static None (no route: empty card fields)
public interface IThreadCpuTime { long CurrentThreadCpuNs(); }  // gap C-G10: the calling thread's kernel + user time (pacing threads)
// Built (13): Platform.Windows/Counters/WindowsHostMetricsSource.cs (+ ProcessorTimesReader: NtQuerySystemInformation class 8,
// busy = (Δkernel + Δuser − Δidle) / (Δkernel + Δuser); ThreadCpuTime: GetThreadTimes), Network/InterfaceCounters.cs (GetIfEntry2;
// InterfaceId = the interface index as invariant text; speed = max(receive, transmit) link speed), IpStatisticsReader.cs (both families,
// 32-bit wrap-safe deltas against the caller's own previous read), AdapterClassifier.cs (pure, G9), WlanSignalReader.cs (Native Wifi; null when refused, G8),
// AdapterDuplexReader.cs (CIM MSFT_NetAdapter.FullDuplex, once per run, 2 s cap), Power/SessionLockState.cs (WTSSessionInfoEx;
// SessionFlags at offset 16 — WTSINFOEXW's union is 8-byte aligned — read through the declared WtsInfoEx struct; PRP 14
// reuses it), Power/PowerPlanReader.cs, Interop/HostMetricsNativeMethods.cs. Thread-safe; several runs may sample at once: the
// system-wide figures are re-read at most every 0.5 s (a sooner call reuses them), and each CALLER — keyed by the NicFacts
// instance its own DescribeRouteTo returned (a no-route answer is a fresh copy of None) — keeps its own previous card and UDP/TCP
// counters, so each run's counts cover its own seconds. All registered with
// TryAdd in AddNetworkTesterWindowsPlatform (WindowsHostMetricsSource needs the Engine's IMonotonicClock).

// PRP 14 — power and session events that label gaps "measuring host down"
public interface IPowerEventsSource
{
    event EventHandler<PowerEventArgs> PowerEvent;         // Suspend, Resume, Shutdown, Locked, Unlocked
}                                                          // Locked/Unlocked confirmed by the same Power/SessionLockState.IsLocked() (13 creates, 14 reuses)
public interface INetworkCostInfo
{
    bool IsMetered(IPAddress peer);                        // NetworkCostType
}
// Built (14): PowerEventArgs is a sealed CLASS deriving EventArgs (Kind, AtUtc), not a record (CA1003/CA1711, as every other
// event args here); PowerEventKind enum beside it. Platform.Windows/Power/PowerEventsSource.cs: PowerRegisterSuspendResumeNotification
// (Interop/PowrProf.cs, a static [UnmanagedCallersOnly] callback whose context is a GCHandle) for Suspend/Resume; Locked/Unlocked
// from a 1 s TimeProvider poll of SessionLockState.IsLocked() - no Microsoft.Win32.SystemEvents package, no STA thread; Shutdown is
// never raised there (the app's close path). Platform.Windows/Network/NetworkCostInfo.cs: [ComImport] INetworkCostManager
// (Interop/NetworkListManager.cs) GetCost(dest) then GetCost(null), false + one log line on any COM failure. Both TryAdd-registered.

// PRP 20 — firewall detection (read-only) and removal (delete-only, elevated)
public interface IFirewallInfo
{
    Task<FirewallStatus> GetStatusAsync(CancellationToken ct); // ManagedBy, IsWindowsFirewall, profile per NIC (Public hint)
}
public interface IFirewallRuleRemover
{
    Task<RemovalReport> RemoveRulesForProgramAsync(string exePath, CancellationToken ct); // one UAC prompt; deletes, verifies none remain
}
public interface IFirewallRuleReader
{
    int CountRulesForProgram(string exePath);              // before and after deletion; Group Policy rules counted, never deleted
}
// Windows impl: NetshFirewallRuleRemover (20) with
//   public const string DeleteRuleArgumentsFormat = "advfirewall firewall delete rule name=all program=\"{0}\"";
// Remove.cmd (21) is tested against that constant; `name=all` is never sent without `program=`.
// Built (20): FirewallStatus(ManagedBy, IsWindowsFirewall, Source, ActiveProfiles, PublicProfileActive) with the constants
// SecurityCenterSource / FirewallServiceSource / WindowsFirewallName / NoFirewallName / UnknownName and static Unknown;
// RemovalReport(FoundBefore, RemainingAfter, RemainingNames, Cancelled, NeededElevation, Error) + static NothingFound and
// computed Removed. IFirewallRuleReader keeps the contract's count-only shape (the PRP's `out names` was dropped): the
// remover names what is left itself. Platform.Windows/Firewall/: WindowsFirewallInfo (SecurityCenter2 FirewallProduct, then
// HNetCfg.FwPolicy2 profiles, late-bound IDispatch like the Spike; cached 1 min; internal static Decide), WindowsFirewallRuleReader,
// NetshFirewallRuleRemover (runas netsh, 1223 = cancelled, counts before/after), internal FirewallPolicy (COM reads only),
// ProductStateDecoder ((state >> 12) & 0xF != 0 = on), FirewallRulePathMatcher (env vars, full path, 8.3 → long via LongPath,
// ordinal-ignore-case, whole path only), NetshCommand (refuses a quote or a relative path). All TryAdd-registered.

// PRP 05 — folder suitability and identity of the signed-in user
public interface IPortableLocationCheck
{
    LocationCheckResult Check(string appDirectory);        // Ok | NotWritable | NetworkShare | ProgramFiles
}
public interface ILocalSystemInfo
{
    string Hostname { get; }
    string UserName { get; }
    string OsBuild { get; }
    string PowerPlanName { get; }                          // gap C-G11 (13): built-in schemes by GUID ("Balanced", "High performance",
                                                           // "Power saver", "Ultimate Performance"), else PowerReadFriendlyName; "Unknown"
    IReadOnlyList<LocalAddress> LocalIPv4Addresses();      // for the Settings interface picker
    IReadOnlyList<PortRange> ExcludedPortRanges();         // netsh int ipv4 show excludedportrange equivalent
}
```

PRP 09's (built), all in `Platform.Windows`: `Timing/WaitableTimerPreciseWaiterFactory.cs` (+ `WaitableTimerPreciseWaiter.cs`,
high-resolution timer, fallback normal timer + 2 ms spin), `Timing/ProcessTimingPolicy.cs` (EXECUTION_SPEED | IGNORE_TIMER_RESOLUTION,
retried without the second bit), `Power/KeepAwake.cs` (PowerCreateRequest + PowerSetRequest(SystemRequired)),
`Network/WindowsUdpSocketOptions.cs`, `Network/WindowsTcpSettingsInfo.cs` (CIM `MSFT_NetTCPSetting` "Internet", read once on first
use; 3 s / "unknown" when unreadable), `Interop/TimingNativeMethods.cs`. Test fakes: `Support/Timing/FakeClock.cs`,
`FakePreciseWaiter.cs`, `FakePreciseWaiterFactory.cs`; `Support/Fakes/FakeProcessTimingPolicy.cs`, `FakeKeepAwake.cs`,
`FakeTcpSettingsInfo.cs` (UDP socket options are tested on the real implementation).

PRP 07's (built): `KeyLoadResult` = `Loaded(byte[] PlaintextBlob)` (printed redacted) | `Missing` | `NotForThisUser` |
`Corrupt(string Reason)`; `IKeyStore.Save` is atomic (`<path>.tmp` then `File.Move(overwrite)`). Windows implementations:
`Platform.Windows/Security/DpapiKeyStore.cs` (file = "NTK1" ‖ version 1 ‖ DPAPI CurrentUser with the fixed entropy
"NetworkTester.identity.v1"), `Platform.Windows/Security/WindowsCertificateLoader.cs` (+ `Interop/NCryptNativeMethods.cs`,
`NCryptBuffer.cs`, `NCryptBufferDesc.cs`). Test fakes: `tests/NetworkTester.Engine.Tests/Support/Fakes/FakeKeyStore.cs`,
`FakeCertificateLoader.cs`, and the in-memory stores `FakeDeviceStore.cs`, `FakeActivityLog.cs` (PRP 08 reuses them).

Supporting records (`KeyLoadResult`, `FirewallStatus`, `RemovalReport`, `LocationCheckResult`,
`LocalAddress`, `PortRange`, `PowerEventArgs`) live beside their interface in `Engine/Platform/`, one file each.
PRP 05's (built): `enum LocationCheckKind { Ok, NotWritable, NetworkShare, ProgramFiles }`;
`record LocationCheckResult(LocationCheckKind Kind, string Text)` (`Text` = the user-facing reason, "" when Ok; `IsOk`,
`static Ok`); `record LocalAddress(string InterfaceName, IPAddress Address)`; `record PortRange(int Start, int End,
bool IsUdp)` (inclusive). Windows implementations: `Platform.Windows/Files/PortableLocationCheck.cs` (Program Files →
network → write probe `data\.write-test`; the pure order is `internal static Classify`),
`Platform.Windows/Network/LocalSystemInfo.cs` (`Dns.GetHostName()`, `netsh … show excludedportrange` parsed by
`internal static ParseExcludedRanges`, cached 60 s, `[]` + Warning on failure). Test fakes:
`tests/NetworkTester.Engine.Tests/Support/Fakes/FakePortableLocationCheck.cs`, `FakeLocalSystemInfo.cs`.

### 5.2 Store ports — `NetworkTester.Engine.Persistence` (interfaces owned by PRP 05, implemented in Storage by PRP 05)

```csharp
namespace NetworkTester.Engine.Persistence;

public interface IDeviceStore
{
    Task<LocalDevice?> GetLocalAsync(CancellationToken ct);
    Task SaveLocalAsync(LocalDevice device, CancellationToken ct);
    Task<IReadOnlyList<PeerDevice>> ListPeersAsync(bool includeRevoked, CancellationToken ct);
    Task<PeerDevice?> FindPeerAsync(DeviceId id, CancellationToken ct);
    Task<PeerDevice?> FindPeerByFingerprintAsync(Fingerprint fingerprint, CancellationToken ct);
    Task UpsertPeerAsync(PeerDevice peer, CancellationToken ct);
    Task DeletePeerAsync(DeviceId peerId, CancellationToken ct);                       // undo of an incomplete NEW pairing only (review fix, 30 Nov 2026)
    Task<LinkSettings> GetLinkSettingsAsync(DeviceId peerId, CancellationToken ct);   // defaults when absent
    Task SaveLinkSettingsAsync(LinkSettings settings, CancellationToken ct);
    Task RevokeAsync(DeviceId peerId, DateTimeOffset whenUtc, CancellationToken ct);  // pin removed + deny list
    Task<bool> IsDeniedAsync(Fingerprint fingerprint, CancellationToken ct);
}

public interface IRunStore
{
    Task CreateAsync(Run run, CancellationToken ct);                          // State = Running
    Task SaveAsync(Run run, CancellationToken ct);                            // phases, summary, outcome
    Task AppendChunkAsync(SampleChunk chunk, CancellationToken ct);           // honours IRawSampleGate
    Task<Run?> GetAsync(RunId id, CancellationToken ct);
    IAsyncEnumerable<SampleChunk> ReadChunksAsync(RunId id, SampleChunkKind kind, CancellationToken ct);
    Task<IReadOnlyList<RunListItem>> ListForPeerAsync(DeviceId peerId, DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken ct); // never Profile = Monitoring
    Task<int> MarkOrphansFailedAsync(Func<Run, string> reason, CancellationToken ct); // every Running row → Failed; skips Profile = Monitoring
    Task SaveNotesAsync(RunId id, string? label, string? notes, CancellationToken ct); // the only edit after the fact
}

public interface IRollupStore
{
    Task AppendAsync(MinuteRollup rollup, CancellationToken ct);   // PRP 14: an UPSERT on (PeerId, MinuteUtc) - a merged minute replaces its row (G5)
    Task<IReadOnlyList<MinuteRollup>> ListAsync(DeviceId peerId, DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken ct);
}

public interface IGapStore
{
    Task<long> OpenAsync(Gap gap, CancellationToken ct);
    Task CloseAsync(long gapId, DateTimeOffset endUtc, CancellationToken ct);
    Task<IReadOnlyList<Gap>> ListAsync(DeviceId? peerId, DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken ct);
}

public interface IActivityLog
{
    Task AppendAsync(ActivityEntry entry, CancellationToken ct);
    Task<IReadOnlyList<ActivityEntry>> QueryAsync(ActivityQuery query, CancellationToken ct);
}

public interface ISettingsStore
{
    Task<IReadOnlyDictionary<string, string>> GetAllAsync(CancellationToken ct);
    Task SetAsync(string key, string value, CancellationToken ct);
}

public interface IClockCheckStore                         // owner 12 (interface + Storage ClockCheckStore); 05 creates only the ClockChecks table
{
    Task AppendAsync(SntpMeasurement measurement, CancellationToken ct);
    Task<SntpMeasurement?> LatestAsync(CancellationToken ct);
}

public interface ITimelineNoteStore
{
    Task<long> AddAsync(TimelineNote note, CancellationToken ct);
    Task UpdateAsync(TimelineNote note, CancellationToken ct);     // one modal per concept: the note modal edits too (19)
    Task DeleteAsync(long noteId, CancellationToken ct);
    Task<IReadOnlyList<TimelineNote>> ListAsync(DeviceId peerId, DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken ct);
}

public interface IRawSampleGate { bool KeepRawSamples { get; } string? PausedReason { get; } }

public interface IStorageMaintenance
{
    Task<StorageUsage> GetUsageAsync(CancellationToken ct);  // bytes used, budget, free space, low-disk flag
    Task RunRetentionAsync(CancellationToken ct);            // FEATURES 2.5 retention; called hourly by Engine
}
```
`Gap` (PeerId?, Kind: `Outage | AppClosed | HostDown | LowDisk | LatencyRun | UnderLoad`, StartUtc, EndUtc?,
DeviceName), `TimelineNote`, `StorageUsage` live in `Engine/Persistence/`, one file each (PRP 05).
Built (PRP 05): `Gap(long Id, DeviceId? PeerId, GapKind Kind, DateTimeOffset StartUtc, DateTimeOffset? EndUtc,
string? DeviceName)` (Id 0 until stored); `TimelineNote(long Id, DeviceId PeerId, DateTimeOffset AtUtc,
DateTimeOffset? EndUtc, string Text, string CreatedBy)` with `const MaxTextLength = 500`; `StorageUsage(UsedBytes,
BudgetBytes, FreeBytes, FreeFloorBytes, IsLowDisk, PausedReason?, MeasuredUtc)`. Range semantics, every store:
`[from, to)`. `IGapStore.ListAsync` returns gaps OVERLAPPING the range; for a peer it returns that peer's gaps and
the device-wide ones (PeerId null: LowDisk, HostDown), for `null` only the device-wide ones. `IRollupStore.ListAsync`
is oldest first, `IActivityLog.QueryAsync` and `IRunStore.ListForPeerAsync` newest first. A missing id in
`SaveAsync`/`SaveNotesAsync`/`CloseAsync`/`UpdateAsync`/`DeleteAsync`/`RevokeAsync` throws `KeyNotFoundException`.

Settings keys (`SettingKeys`, `Engine/Persistence/SettingKeys.cs`, PRP 05): `Device.Name`,
`Device.AdvertisedAddress`, `Device.InterfaceAddress`, `Ports.Control`, `Ports.Data`, `Logging.MinLevel`,
`Logging.MaxRows`, `Limits.MaxThroughputMbps`, `Limits.MaxDurationPerDirectionSeconds`, `Limits.MaxStreams`,
`Limits.MaxProbeRatePps`, `Limits.MaxHeavyTestsPerHour`, `Storage.DiskBudgetBytes`, `Storage.FreeFloorBytes`,
`Clock.TimeServerOverride`, `Export.Folder`, `SelfTest.LastJson`, `SelfTest.LastAppVersion`, `SelfTest.LastOsBuild`.
Values are invariant-culture text; read once after the database opens into `EngineOptions` and validated
with `IValidateOptions<EngineOptions>` (PRP 08).

### 5.3 Engine services and seams

| Type | Namespace | File | Kind | Owner | Purpose |
| --- | --- | --- | --- | --- | --- |
| `IAppPaths`, `AppPaths` | `.Hosting` | `Hosting/` | interface, class | 05 | §2; `AppPaths(string appDirectory)` throws `ArgumentException` on blank/relative; `static FromBaseDirectory()` |
| `EngineOptions`, `EngineOptionsValidator` | `.Hosting` | `Hosting/` | record, `IValidateOptions` | 08 | Bootstrap settings from the Settings table |
| `IEngineHost`, `EngineHost` | `.Hosting` | `Hosting/` | interface, `IHostedService` | 08 | Start/stop the Responder, peer links, monitoring, retention |
| `ResponderStatus` | `.Hosting` | `Hosting/ResponderStatus.cs` | record | 08 | IsListening, Endpoint, SinceUtc, Failure (`PortInUse`/`ExcludedRange`/`AddressUnavailable`), FailedPort, SuggestedPort; `static NotStarted`, `Listening(...)`, `Failed(...)` |
| `ResponderFailure` | `.Hosting` | `Hosting/ResponderFailure.cs` | enum | 08 | `PortInUse, ExcludedRange, AddressUnavailable` (G1) |
| internal `PortAvailability`, `PortCheck` | `.Hosting` | `Hosting/` | class, enum | 08 (reused by 20) | `Check(IPAddress, port, alsoUdp)`, `SuggestFree(IPAddress, startAt, alsoUdp, avoid)` (walks up, skips excluded ranges, ≤ 200 tries, wraps to 49152), `Classify(SocketError, port, udp)`; an internal constructor takes the bind as a seam for tests |
| internal `EngineSettingsCache`, `EngineOptionsFactory`, `EngineOptionsChangeTokenSource`, `IEngineComponent`, `RetentionTimer` | `.Hosting` | `Hosting/` | internal | 08 | Settings table → `EngineOptions` (an `IOptionsFactory`, the record being init-only); `LoadAsync` at start and on `ApplySettingsAsync` signals the change token. **Read `IOptionsMonitor<EngineOptions>.CurrentValue` when starting, never in a constructor** (the values come from the database at engine start). `IEngineComponent` orders: (200 data ports: started by `EngineHost.Bind` with the control listener, not a component, 09), 300 peer links, 310 peer directory, 400 clock (12), 500 monitoring (14), 600 self-test (13: the due check after start), 900 retention |
| `IEngineHost` members | | | | 08 | `ResponderStatus Responder { get; }`, `event EventHandler? ResponderStatusChanged` (engine thread), `Task StartAsync(ct)` (idempotent), `Task StopAsync(EngineStopReason, ct)` (≤ 1 s for AppClosing), `Task ApplySettingsAsync(ct)` (reload, rebind, AddressAnnounce, recycle links) |
| `EngineStopReason` | `.Hosting` | `Hosting/EngineStopReason.cs` | enum | 08 | `AppClosing` |
| `EngineServiceCollectionExtensions` | `.Hosting` | `Hosting/EngineServiceCollectionExtensions.cs` | static class | 07 (first creator); extended by 08–14, 19, 20 | `AddNetworkTesterEngine(this IServiceCollection)`; each later PRP adds its registrations inside it |
| `WindowsPlatformServiceCollectionExtensions` | `NetworkTester.Platform.Windows` | `src/NetworkTester.Platform.Windows/WindowsPlatformServiceCollectionExtensions.cs` | static class | 05; extended by 07, 09–14, 20 | `AddNetworkTesterWindowsPlatform(this IServiceCollection)` registers every Windows port implementation |
| `IMonotonicClock` | `.Timing` | `Timing/IMonotonicClock.cs` | interface | 08 (interface) | `long NowNs()` only — nothing reads a frequency. 09 registers `TimeProviderMonotonicClock` with `AddSingleton`; the stand-in `Runs/EngineClock` is deleted. No `Stopwatch.` anywhere else in Engine (scan `Code_EngineNeverReadsStopwatchDirectly`; Hello's `stopwatchFrequency` is `TimeProvider.TimestampFrequency`) |
| `TimeProviderMonotonicClock` | `.Timing` | `Timing/TimeProviderMonotonicClock.cs` | sealed class | 09 | Nanosecond monotonic time over `TimeProvider.GetTimestamp()` from a process-local origin (construction); overflow-free conversion (G1) |
| `TokenBucket` | `.Timing` | `Timing/TokenBucket.cs` | sealed class | 09; used unchanged by 10 (one owner thread per bucket: the pacing or receive thread) | Unit-agnostic token bucket: P-12.2 per-session packet limit (09), throughput pacing (10). Built: `(IMonotonicClock, tokensPerSecond, depthTokens)`, starts full, `Available`, `TryTake`, `NanosUntilAvailable`; exact (sub-token remainders carry), one owner thread |
| `SendScheduler` | `.Timing` | `Timing/SendScheduler.cs` | sealed class | 09 | Fixed/Poisson slots, batching ≥ 500 pps (`BatchingFromPps`), drift record per packet (fixed 1 µs histogram up to 10 ms); `SpinWindowFor(rate)` = **min(1 ms, interval)** (Spike § 1, not 20 % of the interval) |
| `ScheduleDriftStats` | `.Timing` | `Timing/ScheduleDriftStats.cs` | readonly record struct | 09 | `(Sent, LateCount, DriftLimitNs, P99DriftNs, MaxDriftNs)`; late = drift > max(10 % of interval, 1 ms) (M-16) |
| `MeasurementModeScope` (+ nested public `Factory`) | `.Timing` | `Timing/MeasurementModeScope.cs` | sealed classes | 09 | Ref-counted per engine (`Factory` singleton), entered by `EchoProbeStream` (initiator) and `UdpEchoResponder.ServeAsync` (responder): first `Enter` sets GC `SustainedLowLatency`, the process throttling opt-out and keep-awake; last `Dispose` restores (G13); public because the runners' public constructors take it (gap C-G17) |
| internal `Xoshiro256`, `DedicatedThread` | `.Timing` | `Timing/` | internal | 09 (reused by 10, 14) | Fast per-thread PRNG (padding / payload); a named Highest-priority background thread as a `Task` |
| `ControlConnection` | `.Control` | `Control/ControlConnection.cs` | sealed class | 07; extended by 08 | `SslStream` + `FrameCodec`, seq numbers, Ping, idle timeout. 08 adds `DateTimeOffset? LastReceivedUtc` (any frame, Ping included) and the internal `PingReplyReceived` event (peer-link state) |
| `ControlListener` | `.Control` | `Control/ControlListener.cs` | sealed class | 07 | Accept on control port, TLS server, per-IP handshake backoff, 8-connection cap |
| `IControlDialer`, `ControlDialer` | `.Control` | `Control/` | interface, class | 07 | Dial a peer (re-resolve FQDN each connect), classify errors (P-11) |
| `DialFailure` | `.Control` | `Control/DialFailure.cs` | enum | 07 | `DnsFailed, NoRoute, Refused, TimedOut, TlsFailed, IdentityChanged, VersionMismatch, NotPaired, TooManyConnections` (`TooManyConnections` = the server answered Hello with `Error{Internal}` at the P-5 cap: still paired, not a drop) |
| `DialRequest` | `.Control` | `Control/DialRequest.cs` | record | 07 | `(string Host, int Port, string Purpose, DeviceId? ExpectedPeer, string DisplayName, string? BindAddress = null)`; `ExpectedPeer` required for every purpose but `pair`; `BindAddress` = the local device's interface address |
| `DialOutcome` | `.Control` | `Control/DialOutcome.cs` | record | 07 | `(ControlConnection? Connection, DialFailure? Failure, string? FailureText, string? RemoteErrorCode = null)`, `Succeeded`; `RemoteErrorCode` = the `Error.code` a server sent instead of `HelloAck` (e.g. `Internal` at the 8-connection cap) |
| `AuthenticatedConnectionEventArgs` | `.Control` | `Control/AuthenticatedConnectionEventArgs.cs` | `EventArgs` | 07 | `Peer, Purpose, LocalPort, AtUtc` — raised by `ControlListener.AuthenticatedConnectionAccepted` for pinned peers |
| internal `IControlConnectionHandler`, `ControlPurposes`, `LocalHelloFactory`, `LocalCapabilities`, `LocalOsFeatures` (09: `hires-timer`), `HandshakeThrottle`, `DialFailureMessages`, `AddressNormalizer`, `ConnectionRegistry`, `HostResolver`, `TlsOptions`, `ISocketConnector`/`SocketConnector` | `.Control` | `Control/` | internal | 07 | `ControlListener` and `ControlDialer` have **internal** constructors (they take these types) and are registered by factory in `AddNetworkTesterEngine`; a later handler of the same purpose replaces an earlier one |
| `DeviceIdentity`, `IdentityProvider` | `.Security` | `Security/` | record, class | 07 | Load or create identity; "This copy's identity belongs to another PC or user" |
| `PinnedCertificateValidator` | `.Security` | `Security/PinnedCertificateValidator.cs` | sealed class | 07 | Accept only pinned fingerprints (or any, inside an open pairing window). Built: `ReloadAsync` (pins = non-revoked peers, deny list = revoked peers' fingerprints, from `ListPeersAsync(includeRevoked: true)`), `Pin`, `Unpin(fp, deny)`, `AddPending`, `RemovePending`, `PairingWindowOpen`, `IsExpected` (pin or live pending pin), `IsDenied`; `Classify` is **internal** (it returns the internal `CertificateVerdict`) |
| `CPaceSession` | `.Security` | `Security/CPaceSession.cs` | sealed class | 07 | CPace per the Spike's chosen implementation (P-7) |
| `IPairingService`, `PairingService` | `.Pairing` | `Pairing/` | interface, class | 07 | Show a code / Enter a code. `PairingService` has an internal constructor (factory-registered); internal helpers `PairingWindow`, `PairingServerHandler`, `PairingClient`, `ReachabilityDialBackHandler`, `PairingTexts`, `PairingActivity` (the Paired / Revoked / IdentityChanged / RefusedConnections rows — PRP 08's revoke calls `PairingActivity.Revoked`), `PairingFrames`, `PairingWire` |
| `PairingCode`, `PairingWindowState`, `PairingOutcome`, `PairingFailure` | `.Pairing` | `Pairing/` | records/enums | 07 | See seam below. Nested case records: `PairingWindowState.Waiting(PairingCode Code)` (expiry at `Code.ExpiresUtc`), `.Contact`, `.WrongTry(FromAddress, TriesLeft)`, `.Paired(PairedPeer Peer)`, `.Expired`, `.Closed`; `PairingOutcome.Succeeded(PairedPeer Peer)`, `PairingOutcome.Failed(PairingFailure Failure, string Text, int? TriesLeft)`. `PairingCode.Normalise(string? typed)` (16): the ONE parser of a typed code — digits, spaces and dashes, exactly 8 digits, else null; `PairingClient` and the Pair modal both use it |
| `PairedPeer` | `.Pairing` | `Pairing/PairedPeer.cs` | record | 07 | Data only: `PeerDevice Peer, bool ViaNat` (DialDirections on `Peer`). Display text is PRP 16's `DisplayText.WhoCanStartTests` / `Fingerprint.ShortForm` |
| `RefusedConnectionAggregator` | `.Control` | `Control/RefusedConnectionAggregator.cs` | sealed class | 07 | Aggregates refused handshakes into the "Refused connections" Activity row (P-2); 19 only reads the rows |
| `SessionTable`, `ArmedSession` | `.Sessions` | `Sessions/` | classes | 08 | Data-port admission (P-12). Built: `SessionTable(TimeProvider, IOptionsMonitor<EngineOptions>)` with `TryGetArmed(in SessionToken, out)` (allocation-free), `HasArmedSessionFrom`, `NotifyTcpAdmitted`, `LightSessionCount`, `InboundContact`; internal `Create(ArmedSessionRequest, token, key)`, `Arm`, `Disarm`, `DisarmAll`, `TryGetArmedFrom(source, kind)` (09, TCP data port). `ArmedSession` is `IDisposable` (its `ProbeMac`s), has `LearnPort(SocketAddress)` (a later different port counts a NAT rebind), `Counters`, and internal `StreamMac` (09: a second `ProbeMac` for the TCP data port's hellos, the first belongs to the UDP receive thread) |
| `SessionCounters` | `.Sessions` | `Sessions/SessionCounters.cs` | sealed class | 08 | `DroppedBadMac`, `DroppedRateLimited`, `NatRebinds` read with `Volatile`; increment with `CountBadMac()`, `CountRateLimited()`, `CountNatRebind()` (Interlocked — not `++`) |
| `InboundContactEventArgs`, `ResponderSessionEventArgs` | `.Sessions` | `Sessions/` | `EventArgs` classes | 08 | `(Peer, PeerName, Transport "tcp-data"/"udp-data", LocalPort, AtUtc)`; `(Peer, RunId, Profile, Kind, IsHeavy)` — classes deriving `EventArgs`, not records (CA1711) |
| `HeavyLease` | `.Sessions` | `Sessions/HeavyLease.cs` | sealed class | 08 | One per device, shared by responder and initiator; expiry granted + 10 s; the holding run may re-acquire; device-ID order; internal `HeldBy`, `Acquired` event (tests), `Changed` event (taken or released: the peer links re-send `PeerStatus`) |
| `BusyInfo` | `.Sessions` | `Sessions/BusyInfo.cs` | record | 08 | UserName, FromDevice, UntilUtc (`PeerStatus.Busy`, `TestReject.busy`) |
| `ResponderSessionHost` | `.Sessions` | `Sessions/ResponderSessionHost.cs` | sealed class | 08 (14: monitoring segments on the peer link, see `IMonitoringService` row) | Handles TestRequest → grant → `ITestResponder.ServeAsync`, dead-man; `SessionStarted`/`SessionEnded`, `ServingHeavy`; internal `ServeConnectionAsync`, `HandleRequestAsync`, `StopAllAsync(ct)`, `EndSessionsOf(peer)`. A served heavy run keeps the lease until its connection ends (or it expires), not per test. The caps, the lease and the one-Latency-run rule are checked and taken in one step (one admission lock); a `TestRequest` for another phase disarms what an abandoned phase left pending (G4). Refusal details: `busy` "latencyRun" (P-9.5) / "light sessions" (P-9.4); every other sentence is `LimitPolicy.Grant`'s |
| `ITestRunner`, `ITestResponder`, `ITestSession`, `IResponderSession` | `.Runs` | `Runs/` | interfaces | 08 | Test plug-in shape (below) |
| `RunSample`, `TestRunnerOutput`, `ResponderReport` | `.Runs` | `Runs/` | records | 08; extended by 11 | Progress items and results; `TestRunnerOutput` is abstract: `ApplyTo(RunSummary, ResponderReport?)`, `FinalChunks`, `ContributeTo(BadgeInputs)` — the runner never awaits the peer's `Result` itself. 11 adds `ResponderReport.MtuSteps` (init, default empty): the raw tries of the reverse Find MTU search, in process only (never on the wire, so a merged peer report has none) |
| `LiveCounters` | `.Runs` | `Runs/LiveCounters.cs` | record | 08 | Sent, Received, Lost, Late, Duplicates, InFlight |
| `ILoadContext` | `.Runs` | `Runs/ILoadContext.cs` | interface | 08 (10 implements the internal `LoadContext` behaviour) | `TestDirection? CurrentLoad`, `MarkLoaded(TestDirection, long fromNs)`, `MarkIdle(long atNs)`, `IReadOnlyList<LoadedSpan> Spans` |
| `LoadedSpan` | `.Runs` | `Runs/LoadedSpan.cs` | readonly record struct | 08 | `(long FromNs, long ToNs, TestDirection Direction)` — the ONE loaded-span shape (snapshot, chunk codec, charts); view models convert ns to seconds from run start |
| `PhaseGrant` | `.Runs` | `Runs/PhaseGrant.cs` | record | 08 | Phase, Requested, Granted?, Reasons, Reject?, RejectText? |
| `RunSessionEventArgs` | `.Runs` | `Runs/RunSessionEventArgs.cs` | `EventArgs` class | 08 | Session, Peer, Profile, IsHeavy (a class deriving `EventArgs`, CA1711; so is `RunUpdatedEventArgs`) |
| `IRunCoordinator`, `RunCoordinator` | `.Runs` | `Runs/` | interface, class | 08; extended by 10 | Runs a `RunPlan` as a suite under one RunId, both ends recorded. 10 adds: internal `StartPlannedAsync(RunRequest, Func<RunPlan, RunPlan>, ct)` (tests only: shorter phases, §8 Q5), `Summary.UnderLoad` built in `RunSession` (idle = the Latency phase's summary, loaded = each `MeasureUnderLoad` echo by the direction its probes are tagged with, after load = the next plain echo), throughput outputs bound to the link speed and the responder's `tcpStreams`. 11 adds: internal static `MtuPerTryTimeout(double? idleP50Ms)` (max(300 ms, 3 × p50), 1 s without a Latency phase) and `ForRun(PathMtuSpec, idleP50Ms, AddressFamily)` (applied to every Find MTU spec before its `TestRequest`: the timeout, and the floor/ceiling of the connection's family); the Find MTU phase's `ValueText` = the smaller path MTU found ("1,400 B", `RunActivityText.MtuPhaseValue`); a run that granted a `PathMtuSpec` writes one `ActivityKind.FindMtu` row next to its Test row on BOTH devices (`RunActivityText.FindMtuRow`; the responder's from `ResponderRunRecorder`, which keeps what each direction found here in its copy's `Summary.Mtu` — `AddMtuAsync` — plus, for the reverse search it ran, that search's raw tries as its own `Mtu` chunk index 1 from `ResponderReport.MtuSteps`, while only the reverse result goes back in `Result.mtu`) |
| `IRunSession`, `RunSnapshot`, `RunUpdatedEventArgs`, `RunPreflight` | `.Runs` | `Runs/` | interface, records | 08 | Live view seam (below) |
| `IRunQueries`, `RunQueries` | `.Runs` | `Runs/` | interface, class | 08 | Stored run → the same `RunSnapshot` shape |
| `SampleChunkCodec` | `.Runs` | `Runs/SampleChunkCodec.cs` | static class | 08 | Binary + Brotli encoding of sample chunks (hourly); `EncodeHostMetrics(samples, kind)` writes the local or the peer kind and `DecodeHostMetrics` reads both (13: the samples' `PacingCpuPct` follow as a trailing section, format version still 1; a chunk without it reads as null); internal `DecodeIntervals`, `PeekKind`. Helpers (internal): `VarintWriter`/`VarintReader`, `HourlyChunkWriter<T>`, `IntervalsChunk` |
| `OrphanRunRecovery` | `.Runs` | `Runs/OrphanRunRecovery.cs` | sealed class | 08 | "Failed: app closed at hh:mm" (the run's start: the last time this copy knew it was running) / "Failed: PC restarted at hh:mm" (boot = now − uptime); `(IRunStore, IActivityLog, IDeviceStore, TimeProvider, ILogger, Func<TimeSpan>? uptime)` — `IDeviceStore` added for the Test row's device names |
| `UdpEchoRunner`, `UdpEchoResponder`, `UdpDataPort` | `.Runners.UdpEcho` | `Runners/UdpEcho/` | classes | 09 | UDP echo latency. Built: one UDP socket **per address family** on the data port (§8 Q6); `UdpDataPort(SessionTable, IUdpSocketOptions, IProcessTimingPolicy, IMonotonicClock, IOptionsMonitor<EngineOptions>, ILogger)` (each receive thread opts out of power throttling; an admitted datagram whose session's MACs were disposed under it is dropped and counted, never fatal to the thread), `Start`/`StopAsync`, internal `RegisterHandler(IUdpProbeHandler)` (one handler **per probe type**, not per token: probes can beat the responder's own Start), `SendReply(span, SocketAddress)` and (11) `SendProbe(span, SocketAddress)` → `SocketError` (the reverse MTU search needs `MessageSize`); (11) a probe whose type does not belong to its session's kind (Echo ↔ `UdpEcho`, Mtu/MtuAck ↔ `PathMtu`) is dropped and counted after the source-IP check; (11) an `MtuAck`'s echo MAC is verified in the data port before any port logic, and an ack is admitted only from the already learned port and never learns, rebinds or moves `HighestSeq` (it carries the responder's own seq); `UdpEchoRunner(IUdpSocketOptions, IPreciseWaiterFactory, IProcessTimingPolicy, MeasurementModeScope.Factory, TestTrafficMeter, TimeProvider, ILogger)` (`TestTrafficMeter` added by 10); `UdpEchoResponder(UdpDataPort, IMonotonicClock, SessionTable, MeasurementModeScope.Factory, ILogger)` is the Echo handler and holds the measurement mode while `ServeAsync` runs; it drops a session's state once the session is disarmed, served or not. The runner refuses a granted `Dscp` other than `EchoDscp` (0). Internals: `SocketAddressBytes`, `IDatagramChannel`/`SocketDatagramChannel` (11 adds `SetDontFragment(bool)`), `IUdpProbeHandler`, `EchoProbeWriter`, `EchoRecorder`, `EchoResponderState`, `EchoProbeStream` (the send/receive core PRP 14 reuses; threads "nt-echo-send"/"nt-echo-recv", data port "nt-data-udp4/6"), `UdpEchoRunnerOutput` |
| `TcpConnectRunner`, `TcpConnectResponder`, `TcpDataPort` | `.Runners.TcpConnect` | `Runners/TcpConnect/` | classes | 09 | Connect time; `TcpDataPort` is the shared TCP data listener reused by 10. Built: `TcpDataPort(SessionTable, IOptionsMonitor<EngineOptions>, ILogger)`, internal `TallyFor(ArmedSession)` (connect attempts per session, created by the first attempt or the responder), `RegisterStreamTarget(token, ITcpStreamSink)` (10: a valid throughput hello that arrives before its responder registered waits up to 2 s more for the sink; only for a `TcpThroughput` session), `Unregister(token)`; `TcpConnectRunner(ITcpSettingsInfo, TimeProvider, ILogger)` (thread "nt-connect"), `TcpConnectResponder(TcpDataPort, ILogger)`; each `TcpDataPort` listener accepts on a dedicated thread ("nt-data-tcp4"/"nt-data-tcp6"), never the thread pool. Internals: `StreamHello` (parse/verify; 10 adds the writer), `ITcpConnectSink`/`TcpConnectTally`, `ITcpStreamSink`, `ITcpConnector`/`SocketTcpConnector`, `TcpConnectResult`, `TcpConnectRunnerOutput` |
| `TcpThroughputRunner`, `TcpThroughputResponder`, `PayloadGenerator` | `.Runners.TcpThroughput` | `Runners/TcpThroughput/` | classes | 10 | Throughput, reverse mode, latency under load (reuses 09's `Timing/TokenBucket`). Built: `TcpThroughputRunner(ITcpInfoReader, ITcpSettingsInfo, IPreciseWaiterFactory, MeasurementModeScope.Factory, TestTrafficMeter, TimeProvider, ILogger)` (TimeProvider added: wall-clock labels of the stored chunk), `TcpThroughputResponder(TcpDataPort, ITcpInfoReader, ITcpSettingsInfo, IPreciseWaiterFactory, TestTrafficMeter, ILogger)` (ITcpSettingsInfo added: the reverse sender's congestion control), `PayloadGenerator(ulong seed)` + `static CreateRandom()`, `Fill(Span<byte>)`. Threads "nt-tput-send" / "nt-tput-recv" (one per direction, non-blocking sockets, round-robin). Internals: `ThroughputStream`, `ThroughputSender`, `ThroughputReceiver`, `ThroughputStreamCollector` (the responder's `ITcpStreamSink`), `IStreamSocketSetup`/`SocketStreamSetup` (window override then connect; tests spy on it), `TcpThroughputRunnerOutput` (`WithRunFacts(linkSpeedMbps, peerReport)` is called by the coordinator before `ApplyTo`), `TcpInfoProbe`. `StreamHello.Write(dest, token, index, purpose, ProbeMac)` added to PRP 09's internal type |
| `TestTrafficMeter`, `TestTrafficSnapshot` | `.HostMetrics` | `HostMetrics/` | sealed class, readonly record struct | 10 (gap C-G8; read by 13) | One per engine (singleton), cumulative test bytes this app moved: `AddIn(long)`, `AddOut(long)`, `Snapshot()`; `Snapshot.Since(earlier)`. Added to once a second (throughput sender/receiver, the echo runner's `EchoBatch` through the internal `UdpEcho/TrafficCountingProgress`), never per packet. `UdpEchoRunner`'s public constructor takes it (after `MeasurementModeScope.Factory`). Since 13 the bytes are as the card counts them: payload + the internal `HostMetrics/WireOverhead` header estimates (G6: Ethernet + IPv4 + UDP 42 B per datagram, Ethernet + IPv4 + TCP 54 B per 1,460 B segment). The echo responder does not add its echoes (deviation, PRP 13) |
| `PacingCpuMeter` | `.HostMetrics` | `HostMetrics/PacingCpuMeter.cs` | sealed class | 13 | `(IThreadCpuTime, IMonotonicClock)`; `ReportFromCurrentThread(threadName)` (the echo send loop and `ThroughputSender`, about once a second, allocation-free after a thread's first call); `CurrentPercentOfOneCore()` = the sum of the latest rate of every thread that reported within 2 s (non-consuming, so concurrent samplers see the same figure; threads silent 10 s are forgotten). `UdpEchoRunner`, `TcpThroughputRunner` and `TcpThroughputResponder` take it after `TestTrafficMeter` (internal `EchoProbeStream` and `ThroughputSender` too) |
| `InteractiveStateTracker` | `.HostMetrics` | `HostMetrics/InteractiveStateTracker.cs` | sealed class | 13 (gap C-G12) | `(IMonotonicClock)`; `ReportMinimised(bool)` (PRP 15's shell), `WasMinimisedOrLockedSince(sinceNs, out minimised, out locked)`, internal `PollLocked(locked, nowNs)` (each sampler tick; a lock gone at a poll is dated to the previous poll) |
| `PathMtuRunner`, `PathMtuResponder` | `.Runners.PathMtu` | `Runners/PathMtu/` | classes | 11 | Find MTU both directions. Built: `PathMtuRunner(IUdpSocketOptions, IPreciseWaiterFactory, TimeProvider, ILogger)` (no `IActivityLog`: the FindMtu Activity row is written once per run by the run recorders, see `RunActivityText`), thread "nt-mtu", its own connected socket (DF on; off only for the IPv4 non-DF 1,472 B fragment check, through `IDatagramChannel.SetDontFragment`); `PathMtuResponder(UdpDataPort, IPreciseWaiterFactory, IMonotonicClock, SessionTable, ILogger)` (no `IActivityLog`/`TimeProvider`, as the runner) is the data port's `Mtu` AND `MtuAck` handler (a private nested ack handler), acks every admitted `Mtu` probe in place on the receive thread, reverse search on thread "nt-mtu-rev" from the shared data port to the endpoint learned from the initiator's announce; its probes are MAC'd with the session's `StreamMac` (an MTU session has no TCP streams). Neither side sends an end message: the passive side (responder forward, initiator reverse) ends once quiet for longer than the active search can still last (`MtuSearchMirror`). Internals: `MtuSearch`, `MtuTryOutcome`, `MtuSearchMirror`, `MtuProber`, `IMtuTransport` + `ChannelMtuTransport` (initiator) / `DataPortMtuTransport` (responder reverse), `MtuProbeWriter`, `MtuAckWriter` (write + `TryRead`), `ReverseMtuAnswerer`, `MtuResponderState`, `PathMtuRunnerOutput` (`Mtu` chunk index 0 forward, 1 reverse; on the initiator's copy the reverse chunk is the sizes that ARRIVED there, all acked, never the search; a peer `Result.mtu` path MTU outside the granted floor..ceiling + overhead is ignored and those arrivals stand in), `MtuSummaryMerge` (fills one direction's half of `MtuSummary`) |
| `IPeerDirectory`, `PeerDirectory`, `PeerView`, `PeerStatus`, `Reachability` | `.Peers` | `Peers/` | interface, class, records, enum | 08 (14 adds reachability, 12 adds clock) | Devices table seam. `PeerDirectory` is also an internal `IEngineComponent` (310: refresh at start and every 10 s) with the internal `PeerRevoked` event the coordinator ends its runs on, and internal `RefreshAsync` |
| `LiveLinkSummary` | `.Peers` | `Peers/LiveLinkSummary.cs` | record | 08 (shape); 14 fills values | RttP50Ms, LossPercent, Lost, Sent, JitterMs, LastForwardMbps, LastReverseMbps, LastThroughputUtc, AsOfUtc, IsStale, MeasuredByDevice. Built (14): `PeerStatus.Live` from `LiveSummaryCalculator`, `IsStale` recomputed on every 1 s re-evaluation; `PeerStatus.LastHeardUtc` = newer of the last link frame and the last monitoring echo; `RunTestDisabledReason` from `RunTestDisabledText` ("DR-Site's app is closed", was "the other app is closed"). Read by 17's Devices rows (`Live` cells, `IsStale` greys them, `LastForward/ReverseMbps` + `LastThroughputUtc` the Last throughput cell) |
| `PeerLinkManager` | `.Peers` | `Peers/PeerLinkManager.cs` | sealed class | 08 | One long-lived control connection per dialable peer: Ping, AddressAnnounce, PeerStatus (at link-up and again whenever the heavy lease is taken or released), Bye. Internal: `FactsChanged`, `FactsOf(peer)` (last frame read live from the link), `RequestAsync`, `AnnounceAddressAsync`, `RecycleAsync`, `ReconcileAsync` (peer list → workers; every 30 s and on demand), `RemoveAsync`, `ServeInboundAsync`, `RedialScheduled` (tests). Helpers (internal): `PeerLinkFacts`, `PeerLinkFactsChangedEventArgs`, `ReachabilityRules`, `IPeerLinkMessageHandler`, `PeerLinkConnectionHandler`, `PeerActivityText`, `PeerDialRequest` |
| `IReachabilityService`, `ReachabilityInfo`, `ReachabilityService` | `.Peers` | `Peers/` | interface, record, class | 20 | "Reachable" and "Check reachability". Built: `ReachabilityInfo(Level, Text, CheckText?, LastContactUtc?, CanCheck, CannotCheckReason?)` + init `CheckLevel` (the check line's colour) and `IsChecking`; `ReachabilityService` has an internal constructor (ControlListener, SessionTable, PeerLinkManager, IPeerDirectory, IOptionsMonitor<EngineOptions>, TimeProvider, ILogger), is engine component 320 only so that it subscribes from the engine's start, keeps the last control (`AuthenticatedConnectionAccepted`) and data (`InboundContact`) contact in memory, and checks through the first non-revoked peer with `PeerToThis` whose link is up (`RequestAsync`, 20 s); internal static `Judge` and `ReachabilityText` word the results (plus "Branch-02 did not answer the check. Try again in a minute." when no report comes). The asked side is the internal `ReachabilityRequestHandler` (`IPeerLinkMessageHandler`, off the read loop, one per peer): it dials back `reachability` to the link's remote address, runs one `TcpConnectSpec(1, 100 ms, 3 s)` and one 3-probe `UdpEchoSpec` with the keyed runners over `ReachabilityCheckSession`, profile QuickCheck, and replies on the link; a TLS / identity dial failure sends no report. `ReachabilityDialBackHandler(IDeviceStore, ResponderSessionHost)` serves a PAIRED peer's reachability connection with `ServeConnectionAsync`; `ResponderSessionHost` treats that purpose like monitoring: connect and echo only, no run copy, registry, host samples or Activity row (`ServedRun.Recorded`) |
| `IMonitoringService`, `MonitoringService`, `LinkHistory` | `.Monitoring` | `Monitoring/` | interface, class, record | 14 | Continuous echo, rollups, outages, pause during Latency run. Built: `MonitoringService` has an INTERNAL constructor (it takes internal engine types: `PeerLinkManager`, `PeerDirectory`, `RunRegistry`, `ResponderSessionHost`, `LiveLinkBoard`, `MonitoringPeerLinkHandler`; registered by factory) and is itself engine component 500 (no separate `MonitoringComponent`); it reads the local device from `IDeviceStore` (no `IdentityProvider`). `LinkHistory.Totals.ByDirection` is always null in this version (PRP 14 Deviations). Since PRP 19 `Totals.LastForwardMbps` / `LastReverseMbps` are this device → peer / peer → this device whichever side started the run (the responder's copy is swapped). Internals (one file each, `Engine/Monitoring/`): `PairMonitor` (+ `PairMonitorContext`), `IMonitoringLink` / `PeerLinkMonitoringLink` (the peer-link seam, scripted in tests), `MonitoringSegmentPlanner`, `MonitoringTestSession`, `MinuteRollupBuilder`, `OutageDetector`, `GapRecorder`, `LiveSummaryCalculator`, `LinkHistoryBuilder`, `LiveLinkBoard` (monitoring writes, `PeerDirectory` reads: live summary + echo activity, so neither depends on the other), `MonitoringPseudoRun` (UUID v8 = SHA-256 of "NetworkTester-monitoring" ‖ peer id; SHA-1 fails CA5350), `MonitoringPeerLinkHandler` (+ `MinuteReceivedEventArgs`), `MonitoringGrantRule`, `MeteredPreTick`, `RunTestDisabledText`; `Peers/EchoActivity`. Engine-wide additions: `RunRegistry.Changed` (peer id; a run added or removed), `PeerLinkManager.IsDesignatedDialler` / `RemoteAddressOf` / `SendStatusAsync` / `TrySendAsync(…, RunId?, …)` / `RequestAsync(…, RunId?, replyTypes, …)`, `ResponderSessionHost.HandlePeerLinkFrameAsync`, `SessionTable.MonitoringSessionCount(peer)` (`LightSessionCount` excludes monitoring), `UdpEchoRunner.RunMonitoringAsync` (no measurement mode), `IResponderSession.SendResultAsync(ResultBody, ct)` (an early per-minute Result) |
| `IClockCheckService`, `ClockCheckService`, `SntpClient`, `ClockCheckDetails` | `.Clock` | `Clock/` | interface, classes, record | 12 | Clock section of Settings, Clock column. Built: `IClockCheckService` = `Current`, `Details`, `Changed` (the status kind, reason or bound to 0.1 ms changed, OR a new own check replaced the old one, OR the cross-check outcome changed), `TimeStepped` (engine-thread events), `CheckNowAsync`, `ReportPeerEvidence`, `ReportPeerOwnCheck`, `StatusForPeer`; `ClockCheckService` is ALSO engine component 400 (`StartAsync` runs `RunAsync`: a check at start, every 15 min, 5 s after a step, a 1 s step-detector loop; `StopAsync` within 1 s) and has internal `ObserveClock(wall, mono)`; `ClockCheckDetails(Status, Windows, OwnCheck?, OwnCheckFailureText?, TimeServer, TimeServerFromWindows, CrossCheck, CheckedUtc?)` + `static NotChecked`; `SntpClient(TimeProvider, IMonotonicClock)` implements internal `ISntpQuery` (internal `ServerPort` for tests; registered with `TryAdd`); `SntpQueryResult(Measurement?, FailureText?)` (exactly one set) + `Failed(text)`; `TimeStepEventArgs(TimeStep)`. Internals: `NtpTimestamp`, `ClockStatusMapper` (ClockStatus ↔ ClockStatusDto; a hostile own check is left out), `ClockOffsetSampleBuilder` (echo samples + both sides' anchors → `ClockOffsetSample`s, nearest anchor per side), `ClockAnchors.Now(clock, time)`. Wiring: `LocalHelloFactory` puts `Current` in HelloAck; `ControlDialer` reports a pinned peer's HelloAck own check under the stored name (`DialRequest.DisplayName`), never the wire's `DeviceName`; `PeerLinkManager` sends PeerStatus with the clock, again on `Changed` (≤ 1 per 10 s, debounced on monotonic `TimeProvider` timestamps, never the wall clock), and reports a received PeerStatus's own check; `PeerDirectory` shows `StatusForPeer` and refreshes on `Changed`; `ResponderSession` adds a `clockAnchor` to every Progress without one; `TestSession` keeps the peer's anchors and a local anchor per delivered Progress; `RunSession` stores time steps (badge input, `UdpEchoRunnerOutput.TimeStepsNs` → `LatencyRaw.TimeStepsNs`), reports echo evidence, saves `LocalClock` / `PeerClock`. `RunCoordinator` takes `IClockCheckService` (after `IMonotonicClock`) |
| `HostMetricsSampler` | `.HostMetrics` | `HostMetrics/HostMetricsSampler.cs` | sealed class | 13 | 1 s sampling during every run on both ends. `(IHostMetricsSource, PacingCpuMeter, InteractiveStateTracker, TimeProvider, IMonotonicClock, ILogger)`; `IAsyncDisposable Start(RunId, IPAddress peer, TestTrafficMeter, Func<ClockStatus> clock, Action<HostMetricsSample> onSample)`: `DescribeRouteTo` once on a pool thread, one priming read, then a `PeriodicTimer(1 s, TimeProvider)` (a first tick less than 0.5 s after the priming read — it fell due while the route was described — is skipped, G11); each sample gets `ClockText` (= `ClockStatus.DisplayText`) and `PacingCpuPct`; polls the session lock. Initiator: `RunSession` starts it after the dial (`RunCoordinator` takes `HostMetricsSampler`, `TestTrafficMeter`, `InteractiveStateTracker` after `IClockCheckService`). Responder: `ResponderSessionHost` (takes `HostMetricsSampler`, `TestTrafficMeter`, `IClockCheckService` after `LocalHelloFactory`) starts one per run at its first `TestRequest` and sends `Progress{second, host, clockAnchor}` each second; stops at `ResultAck`, `Stop`, dead-man or the connection's end and gives the copy its own series (`ResponderRunRecorder.AddHostAsync`: `HostMetricsLocal` chunks + `Summary.Host`; sampling stopped by a dead-man starts again at the run's next `TestRequest`, and each later hand-over of the longer series re-summarises it and rewrites the chunks from the first new second's hour, upserted by index); `Result.hostSummary` = its latest second. Internal helpers: `HostBadgeInputs` (host `BadgeInputs`/`FindingsInput` fields: series ex-pacing, minimised / locked, the self-test floor, `ResponderReceived`), `HostSampleValidation` (a peer's `Progress.host` is accepted only when plausible, at most one per 0.5 s), `WireOverhead`, `Runs/HostMetricsChunks` (hourly chunks, shared by both roles) |
| `ISelfTestService`, `SelfTestService`, `SelfTestResult`, `NicSpeed` | `.SelfTest` | `SelfTest/` | interface, class, records | 13 | Loopback self-test, instrument floor (M-21). `ISelfTestService`: `Last`, `IsRunning`, `Changed` (engine thread), `RunAsync(startedBy, ct)` (null when cancelled; `InvalidOperationException` while a run is active, a heavy lease is held or a self-test runs), `RunIfDueAsync(ct)`. `SelfTestService` ctor as PRP 13 § 5 but `IOptionsMonitor<EngineOptions>` (not `IOptions`: the options are loaded at engine start); also engine component 600 (loads `Last`, then after `SettleDelay` = 10 s runs when due, retrying every minute while busy). Internal: `LoopbackTestSession` / `LoopbackResponderSession` (in-process pair: `Channel<ProgressBody>` + result TCS), `SelfTestJsonContext` (STJ source-gen, camelCase, enum names), `IsSelfTarget`/`TargetFor` (G13, G16: `TargetFor` = 127.0.0.1 for no address or `0.0.0.0`, `::1` for `::`, else the bound address; `IsSelfTarget` refuses the unspecified addresses). `SelfTestResult(AtUtc, AppVersion, OsBuild, Target, LoopbackRttP99Ms, LoopbackJitterMeanMs, SchedulingErrorP99Ms, FloorMs, MaxTcpMbps, UdpPpsAchieved, UdpLost, PowerPlan, AutoTuningLevel, NicSpeeds, Level, Issues, PeerSessionsDuringTest)` |
| `IRunExporter`, `CsvRunExporter`, `SummaryTextBuilder` | `.Export` | `Export/` | interface, classes | 19 | CSV export and Copy summary. Built: `IRunExporter.ExportRunAsync(RunId, folder, ct)`, `ExportRangeAsync(DeviceId, from, to, folder, ct)`, `ExportActivityAsync(ActivityQuery, folder, ct)` → `ExportResult(FilePath, Rows, Note?)`; a missing / unwritable folder is `IOException` / `UnauthorizedAccessException`. `CsvRunExporter(IRunStore, IRollupStore, IGapStore, ITimelineNoteStore, IActivityLog, IDeviceStore, TimeProvider, ILogger)` (no `IRunQueries`: it reads chunks), const `RawSamplesRemovedNote` (G7). `CsvColumns.Run` / `Range` / `Activity` = `docs/export-csv.md` (append-only, a test compares them). `SummaryTextBuilder(IRunStore, IDeviceStore, TimeProvider)`: `ForRunAsync(RunId, ct)` and `ForRangeAsync(LinkHistory, runs, ct)` look up both sites' names and offsets, pure `static ForRun(Run, SummarySites)` and `ForRange(history, runs, sites, from, to)` write the text (CRLF lines). `SummarySites(LocalName, LocalUtcOffset, PeerName, PeerUtcOffset?, MeasuredFrom)`. Internal `CsvWriter` (UTF-8 no BOM, CRLF, RFC 4180, invariant, 64 KB buffer, `CreateNew` never overwrites: " (2)" …, a file not completed is deleted), `CsvFileNames` (G10). Both registered as singletons in `AddNetworkTesterEngine` |
| `GapLabels` | `.Monitoring` | `Monitoring/GapLabels.cs` | static class | 19 | `Text(Gap, now)`: the ONE wording of a history gap — "app closed at DR-Site", "measuring host down", "Latency run in progress", "Outage 3 min", "low disk: raw samples paused", "under load" (Link detail chart, range CSV, Copy summary) |
| `ILocalDeviceSettings`, `LocalDeviceSettings`, `LocalDeviceEdit`, `SaveOutcome`, `PortsSheet`, `PortsSheetLine` | `.Maintenance` | `Maintenance/` | interface, class, records | 20 | Settings > This device + Limits save (port checks). Built: the interface adds `AddressHint(edit)` (the amber FQDN hint), `ResponderErrors()` (the field message of the Responder's current failure, § 8 Q9) and `PortsSheetAsync(ct)` → `PortsSheet(Heading, Lines, Text)` (`PortsSheetLine(Label, Value, Detail)`; Text = CRLF lines for Copy); `LocalDeviceSettings` (IDisposable) has an internal constructor (ISettingsStore, IDeviceStore, ILocalSystemInfo, IEngineHost, IActivityLog, PortAvailability, IOptionsMonitor<EngineOptions>, IAppPaths, TimeProvider, Func<string?> domain) and does NOT call `IDeviceStore.SaveLocalAsync` itself: `ApplySettingsAsync` already updates the local row. Internal: `LocalDeviceValidator` (field rules; heavy tests per hour 0–6, the P-9.1 cap), `SettingsActivityText`, `PortsSheetBuilder`, `SavedValues` |
| `IRemoveFromPcService`, `RemoveFromPcService`, `RemoveFromPcResult` | `.Maintenance` | `Maintenance/` | interface, class, record | 20 | "Remove from this PC…". Built: `RemoveFromPcService(IAppPaths, IFirewallRuleReader, IFirewallRuleRemover, IFirewallInfo, IActivityLog, IDeviceStore, ILocalSystemInfo, TimeProvider, ILogger)`; counts first (no UAC when 0); internal `RemoveReportText` (§ 5 lines, plus "The app's temporary key in this user's key store is deleted when the app closes." before the final line, and "The rules could not be removed: …" when the removal could not run) |

#### Test plug-in shape (PRP 08; FEATURES 2.8)

```csharp
namespace NetworkTester.Engine.Runs;

public interface ITestRunner          // keyed DI: services.AddKeyedSingleton<ITestRunner, UdpEchoRunner>(TestKind.UdpEcho)
{
    TestKind Kind { get; }
    Task<TestRunnerOutput> RunAsync(TestSpec granted, ITestSession session, IProgress<RunSample> progress, CancellationToken ct);
}

public interface ITestResponder       // keyed DI by TestKind as well
{
    TestKind Kind { get; }
    Task<ResponderReport> ServeAsync(TestSpec granted, IResponderSession session, CancellationToken ct);
}

public interface ITestSession
{
    RunId RunId { get; }
    SessionToken Token { get; }
    ReadOnlyMemory<byte> MacKey { get; }
    IPAddress PeerAddress { get; }
    int PeerDataPort { get; }
    string LocalName { get; }
    string PeerName { get; }
    IMonotonicClock Clock { get; }
    ILoadContext Load { get; }                         // which direction is loading now (latency under load)
    Task<ProgressBody?> NextPeerProgressAsync(CancellationToken ct); // responder Progress frames for this test
    Task<ResponderReport> PeerResultAsync(CancellationToken ct);     // awaited by the COORDINATOR only (all chunks merged)
}
// Built (08): PeerDataPort was NetworkTesterDefaults.DataPort — the peer's data port is exchanged at pairing (PairIdentity)
// but not stored on PeerDevice, and HelloAck does not carry it. Closed by PRP 09: TestAccept carries the responder's
// `dataPort` (optional; absent = the default port), and the coordinator's TestSession uses it. Every test of a concurrent phase
// sees every Progress frame of that phase (Progress carries no test kind); Result frames are matched by `test`.

public interface IResponderSession
{
    RunId RunId { get; }
    ArmedSession Armed { get; }                        // token, key, source IP, granted, expiry
    IMonotonicClock Clock { get; }
    ValueTask SendProgressAsync(ProgressBody progress, CancellationToken ct);
}

public abstract record RunSample                     // what IProgress<RunSample> carries; ≤ 1 report per second per kind in steady
                                                     // state, never per packet (G18); a catch-up tick and the final flush after the
                                                     // threads may report every second still due at once
{
    public sealed record EchoSecond(SecondInterval Interval, LiveCounters Counters) : RunSample;
    public sealed record ThroughputSecond(ThroughputInterval Interval) : RunSample;
    public sealed record ConnectDone(ConnectAttempt Attempt) : RunSample;
    public sealed record MtuStep(MtuProbeResult Step) : RunSample;
    public sealed record HostSecond(HostMetricsSample Local, HostMetricsSample? Peer) : RunSample;
    public sealed record EchoBatch(EchoSample[] Samples) : RunSample;   // finalised probes, ≤ 1 per second
}
```
`ITestAnalyzer<TRaw, TSummary>` is Domain's (§3.2); runners return raw data in `TestRunnerOutput` and the
coordinator calls the analyzer — so every analyser is unit-testable without sockets.

#### View-model ↔ engine seam (PRP 08 defines; 15–20 consume)

```csharp
namespace NetworkTester.Engine.Runs;

public interface IRunCoordinator
{
    Task<RunPreflight> PreflightAsync(RunRequest request, CancellationToken ct); // peer state + granted values and why, no load
    Task<IRunSession> StartAsync(RunRequest request, CancellationToken ct);
    IReadOnlyList<IRunSession> ActiveRuns { get; }
    event EventHandler<RunSessionEventArgs>? RunStarted;
    event EventHandler<RunSessionEventArgs>? RunEnded;
}

public interface IRunSession
{
    RunId Id { get; }
    RunSnapshot Current { get; }                       // immutable snapshot, replaced at most once per second
    event EventHandler<RunUpdatedEventArgs>? Updated;  // raised on an ENGINE thread — view models marshal via IUiDispatcher
    Task StopAsync(string stoppedBy, CancellationToken ct); // ends within 1 s, keeps the partial result
    Task<Run> Completion { get; }
}

public sealed record RunSnapshot(
    RunId Id, ProfileKind Profile, string PairText, string SetupText, RunOutcome Outcome,
    DateTimeOffset StartedUtc, DeviceId PeerId, string PeerName, string LocalName, string? Label, string? Notes,
    RunRequest Request,                                // Run again, the chosen-rate line, the header — no second store read
    TimeSpan Elapsed, TimeSpan? EstimatedTotal, double ProgressFraction,
    IReadOnlyList<PhaseProgress> Phases, IReadOnlyList<Finding> Findings, string NotTestedLine,
    IReadOnlyList<SecondInterval> RttSeconds, IReadOnlyList<LoadedSpan> LoadedSpans,   // never a ValueTuple: WPF cannot bind its fields
    IReadOnlyList<ThroughputInterval> ThroughputSeconds, IReadOnlyList<HostMetricsSample> LocalHost,
    IReadOnlyList<HostMetricsSample> PeerHost, RunSummary Summary, bool IsLive);

public interface IRunQueries
{
    Task<RunSnapshot?> LoadSnapshotAsync(RunId id, CancellationToken ct); // stored run, IsLive = false — same view as live
    Task<IReadOnlyList<RunListItem>> ListForPeerAsync(DeviceId peerId, DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken ct);
}
```

```csharp
namespace NetworkTester.Engine.Pairing;
public interface IPairingService
{
    PairingWindowState Window { get; }                 // Off | Waiting(code, expiresUtc) | Contact(from) | WrongTry(from, triesLeft) | Paired(peer) | Expired | Closed
    event EventHandler? WindowChanged;                 // engine thread
    Task<PairingCode> OpenWindowAsync(CancellationToken ct);   // Show a code / New code
    Task CloseWindowAsync(CancellationToken ct);               // Stop pairing
    Task<PairingOutcome> PairAsync(string address, string code, CancellationToken ct); // Enter a code; failure carries PairingFailure + text
}

namespace NetworkTester.Engine.Peers;
public interface IPeerDirectory
{
    IReadOnlyList<PeerView> Peers { get; }             // non-revoked first, revoked greyed with date
    event EventHandler? Changed;
    Task SaveLinkSettingsAsync(LinkSettings settings, CancellationToken ct);
    Task UpdateAddressAsync(DeviceId peerId, string address, CancellationToken ct);
    Task RevokeAsync(DeviceId peerId, string revokedBy, CancellationToken ct); // kills open sessions at once
}
public sealed record PeerView(PeerDevice Peer, LinkSettings Link, PeerStatus Status);
public sealed record PeerStatus(Reachability Reachability, DateTimeOffset? LastHeardUtc, ClockStatus Clock,
    BusyInfo? Busy, LiveLinkSummary? Live, string? RunTestDisabledReason);
public enum Reachability { Unknown, Up, Degraded, Unreachable, NotRunning, Revoked }

namespace NetworkTester.Engine.Monitoring;
public interface IMonitoringService
{
    Task<LinkHistory> GetHistoryAsync(DeviceId peerId, DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken ct);
    bool IsPausedFor(DeviceId peerId, out string? reason);   // "Latency run in progress"
}
```

`IUiDispatcher` (App, PRP 15) is the only way an engine event reaches a bound property.

## 6. Storage (`src/NetworkTester.Storage`) — PRP 05

| Type | Namespace | File | Purpose |
| --- | --- | --- | --- |
| `NetworkTesterDbContext` | `NetworkTester.Storage` | `NetworkTesterDbContext.cs` | EF Core context; `UseSqlite("Data Source=<IAppPaths.DatabasePath>;Pooling=True")` |
| `DesignTimeDbContextFactory` | `NetworkTester.Storage` | `DesignTimeDbContextFactory.cs` | For `dotnet ef` only; the database path given after `--`, else `:memory:` — never a fixed path, never %TEMP% |
| `DatabaseInitializer` | `NetworkTester.Storage` | `DatabaseInitializer.cs` | `InitializeAsync(ct)`: creates `data\`, `MigrateAsync`, `PRAGMA journal_mode=WAL`; `static ConnectionString(IAppPaths)` (pooled, ReadWriteCreate, 30 s busy timeout); registered as a singleton |
| `SqlitePragmaInterceptor` (internal) | `NetworkTester.Storage` | `SqlitePragmaInterceptor.cs` | `synchronous=NORMAL; temp_store=MEMORY` on EVERY connection open (G3, G4) |
| `StorageJson` (internal) + `DeviceIdJsonConverter`, `RunIdJsonConverter`, `FingerprintJsonConverter`, `LogHistogramJsonConverter` (internal) | `NetworkTester.Storage` | `StorageJson.cs`, `<Name>JsonConverter.cs` | The ONE options object for the JSON columns (camelCase, nulls omitted, unknown members skipped, enums as names); a later record needing a converter adds it here |
| `StorageServiceCollectionExtensions` | `NetworkTester.Storage` | `StorageServiceCollectionExtensions.cs` | `AddNetworkTesterStorage(this IServiceCollection)` |
| `*Entity` (one per table below) | `.Entities` | `Entities/<Name>Entity.cs` | Persistence shapes; mapped to Domain records in the stores |
| `DeviceStore`, `RunStore`, `RollupStore`, `GapStore`, `ActivityLog`, `SettingsStore`, `TimelineNoteStore` | `.Stores` | `Stores/` | Implement §5.2 (05) |
| `ClockCheckStore` | `.Stores` | `Stores/ClockCheckStore.cs` | Implements `IClockCheckStore` — **owner 12** |
| `DbLoggerProvider`, `DbLogger`, `LogWriterQueue` (internal), `LogRow` (internal) | `.Logging` | `Logging/` | Capped Logs table via a bounded channel (never blocks a measurement thread). `DbLoggerProvider.MinLevel` (default Information) and `MaxRows` (default `NetworkTesterDefaults.LogMaxRows`) are settable (PRP 08 sets them from the settings); EF Core categories below Warning are off; the queue writes nothing until the database file exists |
| `RetentionService`, `DiskSpaceGuard`, `SampleRetentionClass` (internal) | `.Maintenance` | `Maintenance/` | Retention (FEATURES 2.5) = `IStorageMaintenance`; `DiskSpaceGuard` = `IRawSampleGate` with settable `BudgetBytes`/`FreeFloorBytes` (PRP 08 sets them from `Storage.*`), `RefreshAsync(ct)` → `StorageUsage`, `const LowDiskText`; per-packet kinds (Echo, Connect, Mtu, ResponderReport) vs per-second kinds |

### Tables (all created by PRP 05's `InitialCreate`; a later PRP that needs a column adds its own migration via `dotnet ef migrations add`)

| Table | Key | Main columns | Owner | Written by |
| --- | --- | --- | --- | --- |
| `Devices` | `Id` (TEXT Guid, UPPER) | IsLocal, Name, Hostname, AdvertisedAddress, LastResolvedAddress, InterfaceAddress, ControlPort, DataPort, FingerprintHex, CertificateDer, AppVersion, ProtocolVersion, PairedUtcTicks, PairedBy, DialDirections, ViaNat, AddressChangedUtcTicks, PreviousAddress, RevokedUtcTicks, UtcOffsetMinutes (INTEGER null; migration `AddPeerUtcOffset`, 19) | 05 | 07, 08, 19, 20 |
| `RevokedIdentities` | `FingerprintHex` | DeviceId, RevokedUtcTicks, Reason | 05 | 07 (revoke), 17 |
| `LinkSettings` | `PeerId` | LinkSpeedMbps, MonitoringEnabled, AllowThroughputFromPeer, Metered, MeteredReportedByWindows, LastLightProfile | 05 | 17, 18 |
| `Runs` | `Id` | PeerId, Profile, IsInitiator, SpecJson, GrantedJson, PlanJson, ProtocolVersion, State, OutcomeJson, StartedUtcTicks, EndedUtcTicks, StartedByUser, StartedByDevice, SummaryJson, BadgesJson, FindingsJson, ThresholdsJson, VerdictJson, PhasesJson, Label, Notes, summary columns (RttP50Us, LossPpm, JitterUs, ForwardMbps, ReverseMbps, TrustLevel), ClockJson (TEXT null: LocalClock, PeerClock, TimeSteps; migration `AddRunClock`, 12) | 05 | 08, 12 |
| `RunSamples` | `(RunId, Kind, ChunkIndex)` | StartUtcTicks, EndUtcTicks, Count, Payload (BLOB, Brotli) | 05 | 08–14 |
| `Rollups` | `(PeerId, MinuteUtcTicks)` | Sent, Received, LostForward, LostReverse, MinUs, Histogram (BLOB), JitterMeanUs, LongestGapMs, UnderLoad, Label, Resolution (`Minute`/`Hour`) | 05 | 14 |
| `Gaps` | `Id` | PeerId, Kind, StartUtcTicks, EndUtcTicks, DeviceName | 05 | 05 (LowDisk), 14 |
| `TimelineNotes` | `Id` | PeerId, AtUtcTicks, EndUtcTicks, Text, CreatedBy | 05 | 19 |
| `Activity` | `Id` | UtcTicks, Kind, EventText, DevicesText, StartedByText, GrantedText, VolumeBytes, OutcomeText, OutcomeTone, RunId, PeerId | 05 | 07, 08, 14, 17, 20 |
| `ClockChecks` | `Id` | AtUtcTicks, Server, OffsetUs, BoundUs | 05 | 12 |
| `Settings` | `Key` | Value | 05 | 08, 12, 19, 20 |
| `Logs` | `Id` | UtcTicks, Level, Category, EventId, Message, Exception | 05 | everything via `ILogger` |

Guids are stored as UPPER-case TEXT (EF Core SQLite default); any raw SQL must use upper case.

## 7. App (`src/NetworkTester.App`)

| Type | Namespace | File | Owner | Purpose |
| --- | --- | --- | --- | --- |
| `App` | `NetworkTester.App` | `App.xaml(.cs)` | 00 (15 completes) | Startup order (ui-conventions U-2), last-resort crash MessageBox. Built (15): internal `static HostApplicationBuilder CreateHostBuilder(IAppPaths, TimeProvider)` (empty host, `AddLogging`, registers the two instances `OnStartup` built, `AddNetworkTesterApp`); `OnStartup` adds `IUiDispatcher`, opens the database through `StartupServices` before `host.StartAsync()`; a UI-thread exception is logged and handled (no crash dialog, no Event Log entry) |
| `AppServiceCollectionExtensions` | `.Composition` | `Composition/AppServiceCollectionExtensions.cs` | 00 (each UI PRP adds) | Registers view models, views, Platform.Windows (via `AddNetworkTesterWindowsPlatform`), Storage, Engine. `IAppPaths` and `TimeProvider` are registered exactly once, in `App.OnStartup` (15), from the instances built before the host; extensions may only `TryAdd` |
| `StartupServices` | `.Composition` | `Composition/StartupServices.cs` | 15 | Pre-host factories for `App.OnStartup`: `CreateLocationCheck()` → `IPortableLocationCheck`, `InitializeDatabaseAsync(IServiceProvider, ct)` — so App.xaml.cs names no concrete Storage/Platform type. PRP 00's `DatabaseStartup` hosted service is gone |
| `SingleInstanceGuard` | `.Infrastructure` | `Infrastructure/SingleInstanceGuard.cs` | 15 | Named mutex + bring first window forward. `static Create()`, internal ctor(prefix) for tests, internal `State` (`SingleInstanceState`: Acquired / RunningHere / RunningForAnotherUser), `SignalFirstInstance()`, `ListenForActivation(Action)` (pool thread); internal `NativeMethods.AllowSetForegroundWindow` (`LibraryImport`, the App's only P/Invoke) |
| `IUiDispatcher`, `WpfUiDispatcher` | `.Infrastructure` | `Infrastructure/` | 15 | Marshal engine events to the UI thread |
| `StartupErrorWriter` | `.Infrastructure` | `Infrastructure/StartupErrorWriter.cs` | 15 | One line to `data\startup-error.txt` |
| `IAppExit` | `.Infrastructure` | `Infrastructure/IAppExit.cs` | 20 | `ExitWithoutPromptAsync(ct)`: Remove from this PC's Close. Implemented by `ShellViewModel` (stops the engine within the 2 s budget, raises `ExitRequested`; `MainWindow` then shuts down without the close prompt), registered as the same singleton |
| `IClipboardService`, `WpfClipboardService` | `.Infrastructure` | `Infrastructure/` | 16 | `Task<bool> SetTextAsync(text)`, `Task<bool> SetSensitiveTextAsync(text)` (adds `CanIncludeInClipboardHistory`, `CanUploadToCloudClipboard`, `ExcludeClipboardContentFromMonitorProcessing` as DWORD 0); false after 5 busy-clipboard tries 50 ms apart; `WpfClipboardService(IUiDispatcher, ILogger)` logs the HRESULT, never the text; used by 16, 19, 20 |
| `IFolderPicker`, `WpfFolderPicker`, `ExportFolder` | `.Infrastructure` | `Infrastructure/` | 19 | Choose export folder once. Built: `IFolderPicker.PickFolder(initialFolder)` (null = cancelled); `WpfFolderPicker` = `OpenFolderDialog` owned by the main window; `ExportFolder(IFolderPicker, ISettingsStore, IAppPaths).GetAsync(chooseAgain, ct)`: the saved `Export.Folder` while it exists, else asks (opened at the saved folder, or the app's own folder the first time, § 8 Q4) and saves |
| `ExportFeedback` + `Controls/ExportFeedbackView` | `.Infrastructure` / `.Controls` | `Infrastructure/ExportFeedback.cs`, `Controls/ExportFeedbackView.xaml` | 19 | One per screen (transient; Link detail, Activity, Run detail): `ExportAsync(Func<folder, ct, Task<ExportResult>>, ct)` (asks the folder via `ExportFolder`, runs the export on the pool, "Exporting…" while it runs), `CopyAsync(Func<ct, Task<string>>, ct)` (PRP 16's `IClipboardService.SetTextAsync`), `ChangeFolderCommand` (re-asks and repeats the last export), `Clear()`; the line: `Text`, `Level` (Green status line / Red error notice), `ShowsChangeFolder`, `IsExporting`, `ExportButtonText`. The view is the U-8 status line or error notice with "Change folder…" |
| `PeerReadinessToBrushConverter` | `.Theme.Converters` | `Theme/Converters/` | 18 | The Run test header line's colour from `PeerReadiness` (Ready `Brush.Ok`, BusyHeavy `Brush.Warn`, AppClosed `Brush.TextMuted`, Unavailable `Brush.Error`), on `TokenBrushConverter<TState>`, registered as `Converter.PeerReadinessToBrush` |
| `LevelToBrushConverter`, `ClockStatusKindToBrushConverter` | `.Theme.Converters` | `Theme/Converters/` | 17 | State colours for `Level` and `ClockStatusKind`. Built (17): both on `TokenBrushConverter<TState>`, registered as `Converter.LevelToBrush` / `Converter.ClockStatusKindToBrush`; Level Green/Amber/Red → `Brush.Ok`/`Warn`/`Error`, null → `Brush.Text` (the base gained a virtual `NullTokenKey`, null = unset as before); ClockStatusKind Synced/Unverified/OutOfSync/Unknown → `Brush.Ok`/`Warn`/`Error`/`TextDisabled` |
| `OutcomeToneToBrushConverter` | `.Theme.Converters` | `Theme/Converters/` | 19 | Activity outcome colour from Domain `OutcomeTone` (Normal `Brush.Text`, Muted `Brush.TextMuted`, Warn `Brush.Warn`, Error `Brush.Error`), on `TokenBrushConverter<TState>`, registered as `Converter.OutcomeToneToBrush`; Link detail's Runs table uses it too (Outcome plain / amber / red, from `RunListItem.OutcomeLevel`) |
| `MainWindow`, `ShellViewModel` | `.Shell` | `Shell/` | 00 creates, 15 replaces bodies | Title bar, tab strip, content, status strip, modal host. `MainWindow(ShellViewModel, InteractiveStateTracker, ILogger<MainWindow>)` (reports minimised for M-16); `ShellViewModel(..., Func<CloseAppViewModel>, TimeProvider, ILogger)`; internal `InitializeAsync(StartupOutcome, ct)`. Each screen PRP adds its view's `DataTemplate`, and an optional `DataTemplate` keyed `Toolbar.<ViewModelTypeName>` for its tab-strip actions, to `Shell/ViewTemplates.xaml` |
| `StatusStripViewModel` | `.Shell` | `Shell/StatusStripViewModel.cs` | 15 (17 fills `ClockText`, 18 `RunningRunText`/`RunningRunTarget`) | Responder line and dot, "This device: HQ", low-disk badge (polled every 10 s), "Settings › This device". Built (17): the constructor takes `IClockCheckService` last; `ClockText` (private set, never null) = `IClockCheckService.Current.StripText` ("Clock: synced ±0.8 ms", "Clock: not checked yet"), re-read on `Changed` through `IUiDispatcher`. Built (18): the constructor takes `IRunCoordinator` after `IClockCheckService`; `RunningRunText` / `RunningRunTarget` (private set) follow `RunStarted` / `RunEnded` and the shown session's `Updated` through `IUiDispatcher`: the most recently started active run, then the next one ("Latency · Branch-02 · 0:42:10 of 1:00:00", `RunDetail(id)`) |
| `INavigationService`, `NavigationService`, `NavTarget`, `BreadcrumbPart` | `.Navigation` | `Navigation/` | 15 | Tabs Devices / Activity / Settings(Section?) + LinkDetail(peer) + RunDetail(run); `NavTarget.OwningTab`; screens resolved as `GetKeyedService<ViewModelBase>(target.GetType())`, a `ModalViewModel` goes to `IDialogService`. `Current` is null before the first navigation. `BreadcrumbPart(Text, Target?)` (null target = current part). Modal targets: 17 adds `EditDevice(DeviceId PeerId)` and, so the Devices rows can name it, `RunTest(DeviceId PeerId, ProfileKind? Profile = null, RunRequest? Again = null)` in PRP 18's exact shape (18 registers its view model, keyed transient) |
| `IDialogService`, `DialogService`, `ModalViewModel`, `ModalViewModel<TResult>` | `.Dialogs` | `Dialogs/` | 15 | In-window centred modal overlay; one modal at a time. `ModalViewModel` (non-generic base): `Title`, `IsCloseBlocked`, `CancelCommand` (the ×), `Cancel()`, `event Closed`; `ModalViewModel<TResult>`: `Completion`, `CancelResult`, protected `Close(result)` (first answer wins). `ShowAsync` throws `InvalidOperationException` while a modal is open; a cancelled token cancels the modal |
| `ViewModelBase` | `.Shell` | `Shell/ViewModelBase.cs` | 15 | `ObservableObject` + `LoadAsync(target, ct)` / `Unload()` + `IsBusy`, `ErrorText`, `Breadcrumb`, protected `RunSafeAsync(work, failureText, ct)` and `Logger` |
| `Tokens.xaml`, `Controls.xaml`, `Typography.xaml` | `.Theme` | `Theme/` | 15 | Design tokens + IMPLICIT styles (ui-conventions U-4…U-6). Every colour is a `Color.*` AND a `Brush.*`; extra keys beyond U-4: `Brush.TextOnAccent`, `Brush.ButtonFaceHover`, `Brush.ButtonDisabledText`, `Brush.Danger.Border`, `Brush.Transparent`, `Font.Size.CodeInput`, `Font.LineHeight.Body`, `Size.Tab`, `Size.CaptionButton.Width`, `Size.ModalCloseButton`, `Size.Window.*`, `Padding.TableCell`/`Button`/`Notice`/`Input`/`Strip`/`Scrim`/`CloseAppBody`. Added by 16: `Font.Size.CodeAddress` (20), `Font.Size.Heading` (16), `Padding.Button.Large` (0 18), `Padding.Placeholder`, `Padding.CodeBox` (14 16), `Padding.EmptyState` (24); added by 17: `Font.LineHeight.Small` (18), `Size.Field.Address` (320), `Size.Field.LinkSpeed` (120), `Size.Field.Confirm` (260), `Padding.EditDeviceBody` (20 4 20 16); added by 18: `Size.Field.Number` (90), `Size.Field.Label` (150), `Size.Field.Unit` (104), `Size.RunDetail.MainMinWidth` (560), `Padding.RunTestBody` (20 4 20 16), `Padding.LoadBox` (12); the keyed `Button.LargePrimary` (U-5); the implicit `TextBox` shows its `Tag` as placeholder text while empty. Added by 19: `Font.Size.KpiLine` (15), `Size.Field.DateTime` (170), `Size.Chart.History` (200), `Size.Modal.CustomRange` (440), `Size.Modal.TimelineNote` (520) and the keyed `RadioButton.Segment` (U-5, the range picker). Added by 20: `Padding.SettingsCard` (12), `Size.Grid.Gap` (a `GridLength` 10: the card grid's gap), `Size.Modal.PortsSheet` (560). Converters registered as `Converter.BoolToVisibility(.Invert)`, `Converter.NullToVisibility(.Invert)`, `Converter.RunStateToBrush`, `Converter.PhaseStateToBrush`, `Converter.ReachabilityToBrush` (all `Theme/Converters/`, the three state ones on `TokenBrushConverter<TState>`, which looks the token up and exposes `TokenKey(state)`) |
| `StatusDot`, `InlineNotice` (+ `InlineNoticeKind`), `Sparkline`, `RttChart`, `ThroughputChart`, `KeyValueGrid`, `Card`, `ModalFrame`, `FieldState`, `SpacedText` | `.Controls` | `Controls/` | 15 (charts: 18) | Shared controls. Built (18): `RttChart` / `ThroughputChart` are `UserControl`s hosting a ScottPlot `WpfPlot` with a `Data` DP (`RttChartData` / `ThroughputChartData`, PRP 18 § 5 shapes), redrawn when it changes; the pure builders `RttChartDataBuilder.FromRun(RunSnapshot)` (x = seconds from the run start by each interval's `StartUtc`; under-load spans from the intervals' `UnderLoad` runs; band label `"min–max"`) and `ThroughputChartDataBuilder.FromRun(RunSnapshot, double? chosenRateMbps)` (reverse seconds follow the forward's last); 19 extends `RttChartData` (`Gaps` is `IReadOnlyList<RttChartGap(From, To, Label, IsOutage)>`, init `Notes` (`RttChartNote(At, To?, Text)`) and `AxisStartSeconds`; a NaN point is a hole) and adds the pure `HistoryChartDataBuilder.FromHistory(LinkHistory, notes, now)` (x = Unix seconds, band "p5–p95", gated minutes without band); the chart shades outages `Red.Background`, no-data gaps `Surface.Window` with their label, notes as dashed `TextMuted` lines; internal `ChartPlotStyle` (input off, tokens via `Color.*`, "m:ss" ticks). `ModalFrame` (`HeaderedContentControl`: `Footer`, `ShowCloseButton`, `CloseCommand`, `BodyPadding`; no header = the title sits in the body) is the U-7 shell every modal view uses; `FieldState.IsInvalid` (attached) turns a TextBox/ComboBox border red; `SpacedText` draws letter-spaced text (WPF has none) |
| `CloseAppViewModel` + view | `.Features.CloseApp` | `Features/CloseApp/` | 15 | "Close Network Tester?" modal |
| `DevicesViewModel` + view, `DeviceRowViewModel` | `.Features.Devices` | `Features/Devices/` | 16 (empty state) → 17 (table); 18 adds the toolbar "Run self-test" button | Devices tab. Built (18): the constructor takes `ISelfTestService` and `ILocalSystemInfo` after `TimeProvider`; `RunSelfTestCommand` starts `ISelfTestService.RunAsync(user)` and navigates to `Settings("self-test")` (a refusal shows "Could not run the self-test: …"); Run Quick check navigates to `RunTest(peer, ProfileKind.QuickCheck)`; `DeviceRowMapper.TimeOrDate` is internal (the Run test header reuses it). Built (17): the constructor takes `TimeProvider` after `IUiDispatcher`; `PeersPlaceholderText` is gone; `Rows` (`ObservableCollection<DeviceRowViewModel>`, diffed by peer id, in `IPeerDirectory.Peers` order), `HeadingText`, `CaptionText`, `FootnoteText`; one 1 s `ITimer` ticks the ages while the tab is shown (`LoadAsync` starts it, `Unload` stops it); rows navigate to `LinkDetail`, `RunTest`, `EditDevice` through `RunSafeAsync`. `DeviceRowViewModel` (public, internal ctor `(DeviceId, Func<NavTarget, Task>)`, internal `Apply(PeerView, RowContext, now)` / `Tick(now)`) exposes the cell texts and flags; internal pure `DeviceRowMapper` + one record per cell (`AddressCell`, `VersionCell`, `ReachableCell`, `LiveCells`, `ThroughputCell`, `ClockCell`) and `RowContext(LocalName, LocalVersion, LocalZone)` (the local version = the App assembly's informational version). Built (16): `DevicesViewModel(IPeerDirectory, IDeviceStore, IEngineHost, IDialogService, INavigationService, Func<PairDeviceViewModel>, IUiDispatcher, ILogger)`, `IDisposable`; `HasPeers`, `PeersPlaceholderText` ("Devices paired: 2", PRP 17 replaced it), `IsListening`, `ThisDeviceName`, `ThisDeviceRest`; commands `PairDevice`, `ShowCode`, `EnterCode`, `ChangeInSettings`; `OpenPairDeviceAsync(PairTab, ct)` (PRP 20 reuses; Run Quick check navigates to `NavTarget.Devices` until PRP 18 changes that one line). Built (20): the constructor takes `IFirewallInfo` after `ILocalSystemInfo`; `LoadAsync` reads it and `ThisDeviceRest` ends " · firewall: <ManagedBy>" (left out while unknown or unreadable) |
| `PairDeviceViewModel` + view, `PairTab`, `PairDeviceResult`, `PairShowState`, `PairEnterState` | `.Features.Pairing` | `Features/Pairing/` | 16 | Pair device modal (Show a code / Enter a code). `PairDeviceViewModel(IPairingService, IDeviceStore, IEngineHost, IClipboardService, IUiDispatcher, TimeProvider, ILogger)` (transient, `Func<>` registered beside it); `Task InitializeAsync(PairTab, ct)` (reads this device's name and ports; opens nothing); `PairDeviceResult(DeviceId? PairedPeer, bool RunQuickCheck)`. Shows only a window it opened; closing unpaired closes the window |
| `EditDeviceViewModel` + view | `.Features.EditDevice` | `Features/EditDevice/` | 17 | Edit <name> modal + inline Revoke. Built: `EditDeviceViewModel(IPeerDirectory, IDeviceStore, ILocalSystemInfo, TimeProvider, ILogger)` : `ModalViewModel<bool>` (true = saved or revoked), keyed transient for `NavTarget.EditDevice`; save and revoke failures use the base `ErrorText` ("Could not save: …"); the × is `CloseModalCommand` (refused while `IsCloseBlocked`); Esc with the Revoke panel open runs `KeepPeerCommand` through the view's `KeyBinding` (the panel sets `IsCloseBlocked`, so the shell's Esc does nothing); a revoked peer opens read-only ("Revoked 12 Nov", no Save, no Revoke…) |
| `RunTestViewModel` + view, `ProfileCardViewModel`, `PhaseLineViewModel`, `PeerReadiness`, `DurationUnitOption` | `.Features.RunTest` | `Features/RunTest/` | 18 | Run test modal. Built: `RunTestViewModel(IRunCoordinator, IRunQueries, IPeerDirectory, IDeviceStore, ILocalSystemInfo, INavigationService, IUiDispatcher, TimeProvider, ILogger)` : `ModalViewModel<RunId?>`, keyed transient for `NavTarget.RunTest`; texts from `RunTestValidator` / `LoadBoxBuilder` / `ProfilePlanner`; the header line from internal pure `RunTestHeader.For(RunTestHeaderInputs)` → `RunTestHeaderState`; preflight debounced 300 ms (`PreflightDebounce`) on `TimeProvider`; `CloseModalCommand` (× and Cancel, refused while starting) |
| `RunDetailViewModel` + view, `PhaseRowViewModel`, `FindingRowViewModel`, `StreamRowViewModel`, `HostMetricRowViewModel`, `HostMetricRows` | `.Features.RunDetail` | `Features/RunDetail/` | 18 | Run detail screen (live + stored). Built: `RunDetailViewModel(IRunCoordinator, IRunQueries, IRunStore, ILocalSystemInfo, INavigationService, IRunExporter, SummaryTextBuilder, ExportFeedback, IUiDispatcher, TimeProvider, ILogger)` (the three export parameters added by 19), keyed transient for `NavTarget.RunDetail`; `CopySummaryCommand` / `ExportCsvCommand` set by its constructor since PRP 19 (`SummaryTextBuilder.ForRunAsync` + `IRunExporter.ExportRunAsync` through `Feedback`; shown once the run has ended); toolbar template `Toolbar.RunDetailViewModel`; `HostMetricRows.Build(local, peer)` and `Decimate(values, 100)` (bucket max); internal `RunDetailText` (clock "1:18 of about 1:45" / "finished 09:14", the status strip's running-run text) |
| `LinkDetailViewModel` + view | `.Features.LinkDetail` | `Features/LinkDetail/` | 19 | Link detail + history + Runs table. Built: `LinkDetailViewModel(IMonitoringService, IRunQueries, ITimelineNoteStore, IPeerDirectory, IDeviceStore, IDialogService, INavigationService, Func<CustomRangeViewModel>, Func<TimelineNoteViewModel>, IRunExporter, SummaryTextBuilder, ExportFeedback, IUiDispatcher, TimeProvider, ILogger)`, keyed **transient** for `NavTarget.LinkDetail` (a detail screen, as Run detail); `RangeOptions` (`RangeOptionViewModel`: Text, Range, IsSelected), `Range` (`HistoryRange`), five `KpiCardViewModel`s (internal pure `LinkDetailKpis`), `Chart` (`HistoryChartDataBuilder.FromHistory`), `EmptyText`, `Runs` (`RunRowViewModel.From(RunListItem)`), `Notes` (`NoteRowViewModel`: the notes in range as links that open the note modal to edit), `Feedback`, `CanRunTest` / `RunTestDisabledReason`; a 60 s `ITimer` for relative ranges started by `LoadAsync`, stopped by `Unload`. Modals (keyed by type, `Func<>` beside them): `CustomRangeViewModel : ModalViewModel<HistoryWindow?>` (`Initialize(from, to)`), `TimelineNoteViewModel : ModalViewModel<bool>` (`Initialize(peerId, atUtc)` adds, `Initialize(TimelineNote)` edits with Delete… and its inline confirm); internal `LocalTimeField` ("yyyy-MM-dd HH:mm" local). Toolbar template `Toolbar.LinkDetailViewModel` |
| `ActivityViewModel` + view | `.Features.Activity` | `Features/Activity/` | 19 | Activity tab. Built: `ActivityViewModel(IActivityLog, IPeerDirectory, INavigationService, IRunExporter, ExportFeedback, IUiDispatcher, TimeProvider, ILogger)`, singleton; `DeviceOptions` / `KindOptions` / `WhenOptions` (`FilterOption<T>(Text, Value)`), `Device` / `Kind` / `When`, `Rows` (`ActivityRowViewModel.From(ActivityEntry)`: texts as stored, `VolumeExact`, "—" for missing, `Tone` copied), `LimitText` (2,000 rows), `EmptyText`, `Feedback`; refreshed on load, on a filter change, after an export and every 60 s while shown. Toolbar template `Toolbar.ActivityViewModel` |
| `SettingsViewModel` + section view models + view | `.Features.Settings` | `Features/Settings/` | 20 | Settings tab (This device, Pairing, Clock, Limits, Firewall, Self-test and storage, Remove). Built: `SettingsViewModel(ILocalDeviceSettings, IEngineHost, IPairingService, IClockCheckService, ISelfTestService, IStorageMaintenance, IReachabilityService, IFirewallInfo, IRemoveFromPcService, IAppExit, IDialogService, DevicesViewModel, Func<PortsSheetViewModel>, ILocalSystemInfo, IUiDispatcher, TimeProvider, ILogger)`, singleton, IDisposable; builds its sections (`ThisDeviceSectionViewModel`, `PairingSectionViewModel`, `ClockSectionViewModel`, `LimitsSectionViewModel`, `FirewallSectionViewModel`, `SelfTestStorageSectionViewModel` with `RemoveFromPcPanelViewModel`; internal constructors) and `InterfaceOption`; `SaveCommand`, `IsDirty`, `SaveHint`, `HasErrors`, `SaveAutomationName`; a 1 s ticker while shown. `PortsSheetViewModel : ModalViewModel<bool>` (transient, `Func<>` beside it, `InitializeAsync(ct)`). Views: `SettingsView` + one card `UserControl` each, `PortsSheetView`; toolbar `Toolbar.SettingsViewModel` (hint + Save). PRP 15's `PlaceholderScreenViewModel` and view are deleted (nothing used them) |

## 8. Spike outputs (PRP 01) consumed later

| Spike item | Consumer | If NOT proven |
| --- | --- | --- |
| SChannel accepts the DPAPI-decrypted key without persisting it (`ICertificateLoader`) | 07 | Fallback recorded in the report (e.g. ephemeral key container deleted on exit) — 07 must not start without a proven path |
| TLS 1.3 vs 1.2 negotiation per OS build | 07 | TLS 1.2 ECDHE+AES-GCM only |
| CPace library or implementation + test vectors | 07 | 07 is blocked; there is no non-PAKE fallback |
| Waitable timer + spin pacing error p99, GC, minimised/throttled | 09 | Record measured floor; badges use it |
| `WSARecvMsg` with `IP_RECVTTL`/`IP_HOPLIMIT`/`IP_RECVTOS` | 09 (fills TTL/TOS bytes or 0xFF) | Bytes stay 0xFF; feature string absent |
| `SIO_TCP_INFO` on the reverse-mode sender | 10 | Sender stats omitted, badge "TCP stats unavailable" |
| Language-independent Windows time status + SNTP | 12 | Windows view = Unknown → status never better than Unverified (built as proven on en-GB: registry Type + W32TimeQueryNTPProviderStatus; see PRP 12) |
| Security Center `FirewallProduct` + Server fallback; delete rules by program path via UAC; IT port rules vs first-listen prompt | 20, 21 | Report says what works per OS build |
| Running from local folder / USB; refusing Program Files / network share; before/after "writes nothing outside" | 05, 21 | — |

**Results (PRP 01, DevPC = Windows 11 26300 only; full numbers and per-row decisions in `docs/spike-report.md`):**
SChannel refuses every in-memory key → `ICertificateLoader` uses a named Microsoft Software KSP key (one key file in
`%APPDATA%\Microsoft\Crypto\Keys` while running, deleted on release, at next start and by `Remove.cmd`; accepted by the
user 29 Nov 2026, PRP 01 §8 Q1).
TLS 1.3 proven on Win 11, TLS 1.2 picks ECDHE + AES-GCM. CPace = **BouncyCastle.Cryptography 2.6.2** (MIT) X25519 +
Elligator2 over `X25519Field`, **draft-irtf-cfrg-cpace-21**, every vector passes; tags per draft § 10.4. Pacing: the
high-resolution timer wakes 0.3–0.4 ms late, so 0.2 ms p99 needs spin = min(1 ms, interval) plus the throttling
opt-out. `WSARecvMsg` TTL/TOS and `SIO_TCP_INFO` v1 proven on loopback. Windows time status from the registry +
`W32TimeQueryNTPProviderStatus` + Time-Service event ids; SNTP works. Firewall detection proven on a client build;
the prompt, rule removal, Server builds, other OS builds, USB/shares/OneDrive are **not run yet** (commands in the report).
