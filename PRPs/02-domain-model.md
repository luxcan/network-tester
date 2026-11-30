---
id: 02-domain-model
title: Domain model — devices, specs, profiles, limits, display text
status: done
depends_on: [00-foundation-scaffold]
milestone: mvp
confidence: 8/10
---

# PRP 02 — Domain model — devices, specs, profiles, limits, display text

## 1. Goal

Fill `src/NetworkTester.Domain` with the pure, BCL-only types of `contracts.md` § 3.1: the one defaults location
(`NetworkTesterDefaults`), device identity records, the responder's limit policy, the `$kind` test-spec hierarchy,
the four user profiles with their phase lists, the ONE Run test validator shared by the UI and the engine, the
load box, the run/sample/host-metric/clock/activity records, and `Formatting.DisplayText` — the only place any
number, duration, size or time is turned into user text (`ui-conventions.md` U-12). When this PRP is done a
reader can open `tests/NetworkTester.Domain.Tests` and see every TestModal wording, every validator range, every
phase list and every display format pinned by a named test, and the Domain project still references no project
and no package.

**Definition of done**
- [x] Every type in `contracts.md` § 3.1 owned by PRP 02 exists at its listed path (one public type per file,
      namespace = folder), plus the additions in § 5 *Contract additions* — and `contracts.md` is updated with
      those additions in the same piece of work (CLAUDE.md *Working with PRPs*).
- [x] `src/NetworkTester.Domain/NetworkTester.Domain.csproj` still has **no** `PackageReference` and **no**
      `ProjectReference`; PRP 00's `ArchitectureTests` stay green.
- [x] No literal default (port, rate, duration, size, cap, threshold, retention) appears outside
      `NetworkTesterDefaults.cs` in `src/` — `DefaultsTests.NoNumericDefaultLiteral_OutsideDefaults` proves it for
      Domain.
- [x] `RunTestValidator` reproduces every message, footer hint and state of `design/mockups/TestModal.dc.html`
      (`renderVals()`), tested case by case.
- [x] `ProfilePlanner.Plan` produces the four phase lists word for word (TestModal mockup + FEATURES 2.4), with
      the right `TestSpec`s, `IsHeavy` and estimated total.
- [x] `LimitPolicy.Grant` clamps per protocol.md P-9 and classifies heavy with max(1 % of link, 256 kbit/s).
- [x] `DisplayText` covers every row of U-12 and is culture-proof (tests run under `de-DE`).
- [x] `dotnet build NetworkTester.sln -warnaserror`, `dotnet format NetworkTester.sln --verify-no-changes`,
      `dotnet test NetworkTester.sln -c Release` all pass.

## 2. Why

- Every later PRP speaks these types: Protocol serialises `TestSpec` (06), Storage maps `Run`/`PeerDevice`
  (05), the engine grants with `LimitPolicy` (08) and plans with `ProfilePlanner` (08), the runners read
  `UdpEchoSpec`/`TcpThroughputSpec` (09–11), the UI binds `RunTestValidation`/`LoadBox` (18) and formats through
  `DisplayText` (15–20). Getting names and shapes right once here is what lets 03–21 run in one pass.
- FEATURES 2.3 intro: "The UI and the Responder use the same validator." This PRP is where that single
  validator lives — the TestModal's ranges and messages and the responder's clamps cannot drift apart.
- FEATURES 2.1 *Defaults*: "All of these sit in one defaults location … Nothing is hardcoded in code."
  `NetworkTesterDefaults` is that location.
- Unblocks: 03 (statistics read `EchoSample`, `ThroughputInterval`, `MtuProbeResult`), 05, 06, 08, 18.

## 3. Scope

**In scope**
- `NetworkTesterDefaults` (all defaults of FEATURES 2.1–2.7, measurement.md, protocol.md P-5/P-9/P-13).
- `Devices/`: `DeviceId`, `Fingerprint`, `DialDirections`, `LocalDevice`, `PeerDevice`, `LinkSettings`.
- `Limits/`: `DeviceLimits`, `GrantContext` (addition), `GrantDecision`, `TestRejectReason`, `LimitPolicy`.
- `Specs/`: `TestKind`, `TestSpec`, `UdpEchoSpec`, `ProbeSchedule`, `TcpConnectSpec`, `TcpThroughputSpec`,
  `PathMtuSpec`, `IpVersion` (addition), `TestDirection`.
- `Profiles/`: `ProfileKind`, `PhaseKind`, `RunRequest`, `PhasePlan`, `RunPlan`, `ProfilePlanner`,
  `DurationUnit` (addition), `RunTestInput`, `RunTestValidation`, `RunTestValidator`, `LoadBox`, `LoadBoxBuilder`.
- `Runs/`: `ReportedUser`, `RunId`, `RunState`, `RunOutcome`, `PhaseState`, `PhaseProgress`, `Run` (shell),
  `RunSummary` (empty shell), `RunListItem`, `SampleChunkKind`, `SampleChunk`.
- `Samples/`: `EchoSample`, `SizeClass`, `EchoStatus`, `ConnectAttempt`, `ConnectOutcome`, `ThroughputInterval`,
  `StreamTcpStats`, `MtuProbeResult`.
- `HostMetrics/`: `HostMetricsSample`, `ConnectionKind`. `Clock/`: `ClockStatusKind`, `ClockStatus` (shell).
- `Activity/`: `ActivityKind`, `OutcomeTone` (addition), `ActivityEntry`, `ActivityQuery`. `Validation/ValidationMessage`.
- `Badges/Level` — **moved here from PRP 04** (see § 5 *Contract additions*): `RunListItem.TrustLevel` and
  `ClockStatus.Level` need it before PRP 04 exists.
- `Formatting/DisplayText`.
- Tests for all of the above in `tests/NetworkTester.Domain.Tests`.

**Explicitly out of scope** (owner in brackets)
- Percentiles, histograms, loss/jitter/throughput/MTU analysers and every `*Summary` type, `BufferbloatGrade`
  — **PRP 03**. `RunSummary`'s properties (`Latency`, `Connect`, `Throughput`, `UnderLoad`, `Mtu`) — **PRP 03**;
  `Host` — **PRP 13**.
- `CallsThresholds`, `CallsVerdict`, badges, findings, `CoverageLine`; `Run.Badges`, `Run.Findings`,
  `Run.ThresholdsUsed`, `Run.Verdict` — **PRP 04**.
- Clock evaluators, `WindowsTimeStatus`, the clock fields of `ClockStatus` beyond Kind/Bound/Reason — **PRP 12**.
- Heavy-tests-per-hour **counting** and the heavy lease itself (state) — **PRP 08** (`HeavyLease`,
  `ResponderSessionHost`); this PRP only takes the count in `GrantContext` and decides.
- The probe size bounds as wire rules (`ProbeLimits`) — **PRP 06**, which must alias the constants defined here.
- JSON source-generation context and enum-as-string options — **PRP 06**. This PRP only puts the
  `[JsonPolymorphic]`/`[JsonDerivedType]` attributes on `TestSpec`.
- Profile card names/descriptions/durations, field state (red border), clearing the tick on change —
  **PRP 18** (view model); this PRP supplies the texts it composes from.
- Run test's "granted value and why" line source (`IRunCoordinator.PreflightAsync`) — **PRP 08**; the sentence
  itself is produced here by `LimitPolicy.Grant`.
- `SettingKeys` and reading overrides from the Settings table — **PRP 05 / PRP 08** (`EngineOptions`).

## 4. Context

### Design references
| What | Where |
| --- | --- |
| Type registry (names, files, fields) | `PRPs/ai_docs/contracts.md` § 3.1, § 5.2 (`SettingKeys`), § 5.3 (`RunSnapshot` uses `PhaseProgress`, `RunOutcome`) |
| Display formats | `PRPs/ai_docs/ui-conventions.md` U-12, U-8 (field-error look), U-11 (strings live in VMs/Domain) |
| Run test rules and wording | `docs/FEATURES.md` 2.4 *Run a test*, 2.7.2, 2.7.3, 2.7.4 |
| TestModal exact texts and state rules | `design/mockups/TestModal.dc.html` lines 125–end (`renderVals()`): `defs` phase lists, `fmt()`, `durText`, `rateBad`, `tDurBad`, `warnText`, `ackText`, `footHint` |
| Run detail phase names | `design/mockups/RunDetail.dc.html` `renderVals()` (`phases` arrays: throughput phases shortened to "HQ → Branch-02") |
| Outcome wording | `design/mockups/LinkDetail.dc.html` Runs table, `Activity.dc.html` (Outcome column), FEATURES 2.4 *Long Latency runs* |
| Caps, heavy rule, refusals | `PRPs/ai_docs/protocol.md` P-9, P-4.1 (`TestRequest`/`TestAccept`/`TestReject`), P-13 |
| Probe/MTU size bounds, rates | `PRPs/ai_docs/measurement.md` M-1, M-9, M-13, M-13.1, M-14, M-22; FEATURES 2.3.1, 2.3.8, 2.7.6 |

### Existing code to read first
| File | Why |
| --- | --- |
| `CLAUDE.md` | Locked decisions, conventions, placeholders (`HQ`, `Branch-02`, `a.lee`). |
| `PRPs/ai_docs/contracts.md` | Read first. § 3.1 is this PRP's checklist. |
| `src/NetworkTester.Domain/NetworkTester.Domain.csproj`, `AssemblyMarker.cs` (PRP 00) | The project exists; keep it reference-free. |
| `Directory.Build.props`, `.editorconfig` (PRP 00) | Nullable, warnings as errors, `AnalysisLevel`, naming rules (`_camelCase`, `s_camelCase`). |
| `tests/NetworkTester.Domain.Tests/*.csproj` (PRP 00) | xUnit 2.9.3 + FluentAssertions 7.2.2 already referenced; CA1707 suppressed in tests. |
| `tests/NetworkTester.App.Tests/ArchitectureTests.cs` (PRP 00) | Confirm its "Domain references nothing" rule allows the shared-framework assemblies `System.Text.Json`, `System.Security.Cryptography` (both ship in `Microsoft.NETCore.App`, no package). |
| PRP 22 `PRPs/22-testing-strategy.md` § naming | `Method_Condition_Expectation`, `-c Release`, no wall-clock tests here. |

### Library / API notes (BCL only — no packages)
- `System.Text.Json.Serialization.JsonPolymorphicAttribute` / `JsonDerivedTypeAttribute` (in the shared framework):
  `[JsonPolymorphic(TypeDiscriminatorPropertyName = "$kind")]` on `TestSpec`, one `[JsonDerivedType(typeof(X), "udpEcho")]`
  per spec. Discriminators exactly `udpEcho`, `tcpConnect`, `tcpThroughput`, `pathMtu` (protocol.md P-4.1).
- `System.Security.Cryptography.SHA256.HashData(ReadOnlySpan<byte>)` for `Fingerprint.FromCertificateDer`.
- `Guid.TryWriteBytes(Span<byte>, bool bigEndian, out int)` (.NET 8+) for the RFC 4122 byte order used by
  `DeviceId.CompareTo`.
- `System.Globalization.CultureInfo.InvariantCulture`, `string.Create(IFormatProvider, ref DefaultInterpolatedStringHandler)`.
- `Convert.ToHexString` (upper case) for fingerprints.
- `MemoryExtensions.SequenceEqual`, `HashCode.AddBytes` for array-valued equality.

### Known gotchas

| # | What bites | Fix |
| --- | --- | --- |
| G1 | **Interpolated strings use the current culture.** `$"{ms:0.0} ms"` prints "12,4 ms" on a German PC; CA1305 does not catch interpolation. | Every format in Domain goes through `string.Create(CultureInfo.InvariantCulture, $"…")` or `x.ToString("…", CultureInfo.InvariantCulture)`. `DisplayTextTests` set `CultureInfo.CurrentCulture = new("de-DE")` (and restore it) to prove it. |
| G2 | **Banker's rounding.** `Math.Round(2.5) == 2` in .NET, but the mockups use JS `Math.round` (2.5 → 3). `ToString("F1")` rounds the exact binary value, so 0.05 → "0.1" but 0.15 → "0.1". | Round explicitly first: `Math.Round(v, d, MidpointRounding.AwayFromZero)`, then format. Values here are never negative except signed IPDV (PRP 03), where away-from-zero is still what JS shows for display. Pin 2.5 → "3", 12.45 → "12.5" (decimal-exact inputs) in tests. |
| G3 | **A `record struct` holding a `byte[]` compares the array by reference.** Two `Fingerprint`s of the same certificate are "not equal"; `default(Fingerprint)` holds `null`. | `Fingerprint` declares `public bool Equals(Fingerprint other)` (SequenceEqual) and `GetHashCode` (`HashCode.AddBytes`) — a record struct may supply its own `Equals(T)`; supplying it without `GetHashCode` is CS8851. Guard `default` with `IsEmpty`. |
| G4 | **Records with `IReadOnlyList<…>` members compare lists by reference.** `plan1 == plan2` is false for identical plans. | Tests use FluentAssertions `BeEquivalentTo(…, o => o.WithStrictOrdering())`, never `Be`/`==` on records with collections. Do not override record equality for this. |
| G5 | **`Guid.CompareTo` is not string order** (it compares the first `int` field as stored, little-endian on the wire of `ToByteArray()`). Two devices — and the Later Linux host — must agree on "lower DeviceId" for lease order and the designated initiator (P-9.2, M-22). | `DeviceId.CompareTo` compares the **big-endian (RFC 4122)** 16 bytes, which equals ordinal order of the upper-case "D" string. Test it against `string.CompareOrdinal`. |
| G6 | **STJ polymorphism serialises the abstract `Kind` as a second property** (`"kind": 0`) next to `$kind`. | `[JsonIgnore]` on `TestSpec.Kind` and on each override. Golden-frame shape is PRP 06's; this keeps it clean. |
| G7 | **STJ requires `$kind` first when reading** unless the options set `AllowOutOfOrderMetadataProperties = true` (.NET 9+). A hostile or hand-written frame with `$kind` later fails. | Not this PRP's to set — PRP 06 sets it on the context; recorded here so nobody "fixes" `TestSpec` instead. |
| G8 | **`TimeSpan` has two encodings.** On the **wire** it is int64 nanoseconds through PRP 06's `TimeSpanNanosecondsJsonConverter` (protocol.md P-3); in **storage JSON** (PRP 05 `StorageJson.Options`) it is STJ's default constant format `"00:00:30"`. `Timeout.InfiniteTimeSpan` would write `"-00:00:00.0010000"` / a negative ns value. | Domain puts no `TimeSpan` converter on spec properties (the encoding belongs to the serialiser options, not the record). No spec uses infinite durations: monitoring sessions are granted ≤ 24 h and re-armed by PRP 14. `LimitPolicy` rejects a non-positive duration. |
| G9 | **Nullable fields in a struct double its size.** `EchoSample` with four `long?` is ~88 B; a 24 h Latency run (4.32 M probes, FEATURES 2.4) would hold ~380 MB. | `EchoSample` stores the optional nanosecond values as `long` "value + 1" (0 = absent) behind `long?` properties and its enums as `byte` (§ 5). ≈ 48 B/probe ≈ 207 MB at 24 h. PRP 09 may keep its own compact parallel arrays and build `EchoSample`s at the end. |
| G10 | **Float parsing of typed fields.** `double.Parse("1,5")` under `de-DE` gives 1.5, under invariant throws; the mockup replaces `,` with `.` then `parseFloat`. `parseFloat("12abc") == 12` in JS. | Parse with `NumberStyles.AllowLeadingWhite | AllowTrailingWhite | AllowDecimalPoint` and invariant culture after replacing `,` with `.`. Trailing garbage is **invalid** (stricter than `parseFloat`, deliberately — § 8 Q3). Reject NaN/∞. |
| G11 | **Rank arithmetic in doubles** is PRP 03's problem, but `LoadBox` percent is ours: `401 / 800 * 100 = 50.125`. The mockup rounds the percent first (`over = pct > 50` with `pct = round(…)`), so 401 of 800 reads amber. | Red when `rate * 2 > linkSpeed` (exactly above half), percent text rounded for display. Deliberate deviation from the mockup's rounding, recorded in § 8 Q5. |
| G12 | **CA1716 / CA1720 / CA1711 / CA1819** may fire under `latest-recommended` (keyword-like names, type names in identifiers, array-returning properties `SampleChunk.Payload`). | Names in § 5 were chosen to avoid CA1716/CA1720/CA1711. If CA1819 fires on `SampleChunk.Payload` (contract says `byte[]`), switch it to `ReadOnlyMemory<byte>`, update `contracts.md`, record a Deviation — never `NoWarn` it. |

```
# NOT problems — so do not defend against them:
#   - System.Text.Json / System.Security.Cryptography attributes and APIs need no PackageReference on net10.0;
#     Domain still "references nothing" (no project, no package).
#   - Positional records deserialise through their primary constructor with the source generator (PRP 06).
```

## 5. Implementation blueprint

### Contract additions (update `contracts.md` § 3.1 first, same piece of work)
| Addition | Why |
| --- | --- |
| `Level` moves from PRP 04 to PRP 02 (`Badges/Level.cs`, enum `Green, Amber, Red`) | `RunListItem.TrustLevel`/`OutcomeLevel` (02) need it; 04 consumes it. |
| `GrantContext` record (`Limits/GrantContext.cs`) and `LimitPolicy.Grant(TestSpec, DeviceLimits, LinkSettings, GrantContext)` | The contract signature cannot write the display reasons ("Branch-02 allows at most 600 Mbit/s…", P-4.1 `grantReasons`) without the responder's name, cannot refuse "Allow throughput tests from HQ" by name, and cannot apply "6 heavy tests per hour" (P-9.1/P-9.3) without the count. `GrantContext(ResponderName, RequesterName, HeavyLeaseFree, HeavyTestsInLastHour)` replaces the `bool heavyLeaseFree` parameter. |
| `LimitPolicy.IsHeavy(TestSpec, LinkSettings)` and `LimitPolicy.EchoBitsPerSecond(UdpEchoSpec)` | Planner (`RunPlan.IsHeavy`), lease logic (08) and the validator need the same rule. |
| `IpVersion` enum (`Specs/IpVersion.cs`: `IPv4, IPv6`, members carry `[JsonStringEnumMemberName("ipv4")]` / `("ipv6")`) | The contract says "`IPv4`/`IPv6` enum" for `PathMtuSpec.AddressFamily` without naming it; camelCase would otherwise write "iPv4" (PRP 06 G4, golden `TestRequest_PathMtu`). |
| `OutcomeTone` enum (`Activity/OutcomeTone.cs`: `Normal, Muted, Warn, Error`); `ActivityEntry.OutcomeTone` (was `OutcomeLevel`) | The Activity mockup colours outcomes plain / grey (app closed) / amber (stopped) / red (refused, failed); `Level` has no plain or muted value. One Domain type, written by 07, 08, 14, 17, 20 and read by 19 — no App-side enum. |
| `DurationUnit` enum (`Profiles/DurationUnit.cs`: `Seconds, Minutes, Hours`) | `RunTestInput` carries "units" (the mockup's drop-downs). |
| `PhasePlan.ShortName`, `PhasePlan.Concurrent` | Run detail shows throughput phases by direction only ("HQ → Branch-02"); Find MTU's two directions run one after the other while throughput + echo run together — the contract's "more than one spec = concurrent" cannot express both. |
| `RunPlan.TotalIsApproximate` | "1:18 of **about** 1:45" (Commission link) vs "0:09 of 0:24" (Throughput) in RunDetail mockup. |
| `RunOutcome.HeaderText` | Run detail header reads "Stopped by a.lee · partial"; tables read "Stopped by a.lee at 0:14 · partial". |
| `ClockStatus.ShortText` | Devices table Clock column "±1.1 ms" / "Unverified" (Main mockup). |
| `MtuProbeResult.NoDf` | The one non-DF 1,472 B fragment probe (M-14) must be told apart from the DF search probes. |
| `ProfilePlanner.EstimateTotal(...)` | The footer "Total about …" and `RunPlan.EstimatedTotal` share one formula. |
| `RunTestValidator.Validate(RunRequest, LinkSettings)` overload + range helpers | The engine-side half of "one validator" (FEATURES 2.3). |

### Data model / contracts
All files under `src/NetworkTester.Domain/`. `namespace` = `NetworkTester.Domain.<Folder>`. Records are
`sealed` unless the contract says abstract. Every public member gets argument validation where it is a boundary
(`ArgumentNullException.ThrowIfNull`, `ArgumentOutOfRangeException.ThrowIfNegative…`).

```csharp
// NetworkTesterDefaults.cs — namespace NetworkTester.Domain. The ONE defaults location (FEATURES 2.1 Defaults).
// Flat members (no nested types: CA1034). const where possible, static readonly TimeSpan otherwise.
public static class NetworkTesterDefaults
{
    // Ports (FEATURES 2.1)
    public const int ControlPort = 47200;
    public const int DataPort = 47201;                         // one TCP and one UDP port, same number

    // UDP echo (FEATURES 2.3.1, M-1, M-9)
    public const int EchoRatePps = 50;
    public const int EchoSmallPayloadBytes = 72;               // = probe header size (P-8)
    public const int EchoLargePayloadBytes = 1300;
    public const int EchoLargeEvery = 10;
    public const int EchoMinPayloadBytes = 72;
    public const int EchoMaxPayloadBytesIPv4 = 1472;
    public const int EchoMaxPayloadBytesIPv6 = 1452;
    public const int EchoWarmupProbes = 5;
    public static readonly TimeSpan EchoLateThreshold = TimeSpan.FromSeconds(3);
    public const int EchoMaxRatePps = 1000;
    public const int EchoReceiveBufferBytes = 4 * 1024 * 1024;
    public const int EchoDscp = 0;
    public const int UdpIPv4OverheadBytes = 28;                // 8 UDP + 20 IPv4 (on-wire size)
    public const int UdpIPv6OverheadBytes = 48;
    public static readonly TimeSpan QuickCheckDuration = TimeSpan.FromSeconds(30);

    // Latency profile (FEATURES 2.4)
    public static readonly TimeSpan LatencyDefaultDuration = TimeSpan.FromMinutes(1);
    public static readonly TimeSpan LatencyMinDuration = TimeSpan.FromMinutes(1);
    public static readonly TimeSpan LatencyMaxDuration = TimeSpan.FromHours(24);

    // TCP connect (FEATURES 2.3.2, M-12)
    public const int ConnectAttempts = 10;
    public static readonly TimeSpan ConnectInterval = TimeSpan.FromMilliseconds(500);
    public static readonly TimeSpan DefaultInitialRto = TimeSpan.FromSeconds(3);   // until ITcpSettingsInfo reads Windows (PRP 09)
    // Timeout = InitialRto x 3 + 1 s
    public const int ConnectTimeoutRtoMultiplier = 3;
    public static readonly TimeSpan ConnectTimeoutExtra = TimeSpan.FromSeconds(1);

    // TCP throughput (FEATURES 2.3.3, 2.4, 2.7.2)
    public const int BlankLinkSpeedCapMbps = 100;              // "Left blank, tests are capped at 100 Mbit/s"
    public const int ThroughputMinRateMbps = 1;
    public static readonly TimeSpan ThroughputDefaultDurationPerDirection = TimeSpan.FromSeconds(10);
    public static readonly TimeSpan ThroughputMinDurationPerDirection = TimeSpan.FromSeconds(5);
    public static readonly TimeSpan ThroughputMaxDurationPerDirection = TimeSpan.FromHours(1);
    public static readonly TimeSpan ThroughputOmit = TimeSpan.FromSeconds(2);
    public const int ThroughputStreams = 4;
    public const int ThroughputMaxStreamsExpert = 16;
    public const int ThroughputWriteBytes = 128 * 1024;
    public const int LoadWarningPercent = 50;                  // red above half
    public static readonly TimeSpan LongLoadThreshold = TimeSpan.FromMinutes(5);

    // Latency under load (FEATURES 2.3.4, M-13.1)
    public const int LoadedEchoRatePps = 20;
    public static readonly TimeSpan LatencyAfterLoadDuration = TimeSpan.FromSeconds(5);

    // Path MTU (FEATURES 2.3.8, M-14)
    public const int MtuFloorPayloadIPv4 = 548;
    public const int MtuFloorPayloadIPv6 = 1232;
    public const int MtuCeilingPayloadIPv4 = 1472;
    public const int MtuCeilingPayloadIPv6 = 1452;
    public const int MtuMaxProbeBytesIPv4 = 8972;              // admission bound (FEATURES 2.7.6)
    public const int MtuMaxProbeBytesIPv6 = 8952;
    public const int MtuTriesPerSize = 3;
    public static readonly TimeSpan MtuMinPerTryTimeout = TimeSpan.FromMilliseconds(300);
    public const int MtuPerTryRttMultiplier = 3;
    public const int StandardMtuBytes = 1500;                 // "about <1500 - MTU> B tunnel overhead" (M-14)

    // Responder limits (FEATURES 2.7.2, 2.7.3, P-9)
    public const int MaxHeavyTestsPerHour = 6;
    public const int MaxLightLatencySessions = 8;
    public static readonly TimeSpan MaxLightLatencyDuration = TimeSpan.FromHours(24);
    public static readonly TimeSpan MaxHeavyLatencyDuration = TimeSpan.FromHours(1);
    public const int HeavyFloorBitsPerSecond = 256_000;
    public const double HeavyLinkFraction = 0.01;
    public static readonly TimeSpan HeavyLeaseExtra = TimeSpan.FromSeconds(10);
    public static readonly TimeSpan DeadManExtra = TimeSpan.FromSeconds(5);
    public static readonly TimeSpan SessionExpiryExtra = TimeSpan.FromSeconds(10);

    // Control channel and peers (FEATURES 2.2, 2.7.1, P-5, P-13)
    public static readonly TimeSpan HandshakeTimeout = TimeSpan.FromSeconds(5);
    public static readonly TimeSpan ControlIdleTimeout = TimeSpan.FromSeconds(30);
    public static readonly TimeSpan PingInterval = TimeSpan.FromSeconds(10);
    public static readonly TimeSpan HeartbeatInterval = TimeSpan.FromSeconds(30);
    public static readonly TimeSpan DegradedAfter = TimeSpan.FromSeconds(60);
    public static readonly TimeSpan UnreachableAfter = TimeSpan.FromMinutes(2);
    public const int MaxControlConnections = 8;
    public const int HandshakeFailuresPerMinute = 5;
    public static readonly TimeSpan CloseFlushTimeout = TimeSpan.FromSeconds(1);
    public static readonly TimeSpan StopWithin = TimeSpan.FromSeconds(1);
    public static readonly TimeSpan PeerLinkRedialMin = TimeSpan.FromSeconds(5);
    public static readonly TimeSpan PeerLinkRedialMax = TimeSpan.FromSeconds(60);

    // Pairing (FEATURES 2.1)
    public const int PairingCodeDigits = 8;
    public static readonly TimeSpan PairingCodeLifetime = TimeSpan.FromMinutes(10);
    public const int PairingMaxWrongTries = 5;

    // Monitoring (FEATURES 2.4, M-22)
    public const int MonitoringRatePps = 10;
    public const int MonitoringMeteredRatePps = 1;
    public static readonly TimeSpan OutageMinDuration = TimeSpan.FromSeconds(3);

    // Clock (FEATURES 2.3.11, M-19)
    public static readonly TimeSpan ClockCheckInterval = TimeSpan.FromMinutes(15);
    public static readonly TimeSpan ClockMaxSyncAge = TimeSpan.FromHours(2);
    public const double ClockMaxOffsetMs = 10;
    public static readonly TimeSpan TimeStepThreshold = TimeSpan.FromMilliseconds(200);
    public static readonly TimeSpan TimeStepWindow = TimeSpan.FromSeconds(60);

    // Self-test (FEATURES 2.8, M-21)
    public static readonly TimeSpan SelfTestEchoDuration = TimeSpan.FromSeconds(10);
    public const int SelfTestEchoRatePps = 1000;
    public static readonly TimeSpan SelfTestThroughputDuration = TimeSpan.FromSeconds(5);
    public const int SelfTestThroughputStreams = 4;
    public const int ScheduleBatchingFromPps = 500;

    // Calls thresholds (FEATURES 2.1 Defaults, M-15) — CallsThresholds.Provisional (PRP 04) is built from these
    public const int CallsThresholdsVersion = 1;
    public const double CallsMaxLossPercent = 1.0;             // loss < 1 %
    public const double CallsMaxGapMs = 200;                   // gap <= 200 ms
    public const double CallsMaxRttP95Ms = 300;                // p95 < 300 ms
    public const double CallsMaxPdvMs = 50;                    // PDV < 50 ms
    public const double CallsMaxDirectionalJitterMs = 30;      // each way < 30 ms

    // Storage and retention (FEATURES 2.5, 2.7.9, 2.8)
    public const long DiskBudgetBytes = 5L * 1000 * 1000 * 1000;
    public const long FreeFloorBytes = 2L * 1000 * 1000 * 1000;
    public static readonly TimeSpan RawSampleRetention = TimeSpan.FromDays(30);
    public static readonly TimeSpan MinuteRollupRetention = TimeSpan.FromDays(30);
    public static readonly TimeSpan HourlyRollupRetention = TimeSpan.FromDays(730);
    public static readonly TimeSpan ActivityRetention = TimeSpan.FromDays(180);
    public const int LogMaxRows = 100_000;                     // § 8 Q1
    public static readonly TimeSpan RefusedConnectionsAggregation = TimeSpan.FromMinutes(5);
}
```

```csharp
// Badges/Level.cs (moved from PRP 04)
public enum Level { Green, Amber, Red }

// Devices/DeviceId.cs
public readonly record struct DeviceId(Guid Value) : IComparable<DeviceId>
{
    public static DeviceId New() => new(Guid.NewGuid());
    public static DeviceId Parse(string text);                 // Guid.Parse, invariant; throws FormatException
    public int CompareTo(DeviceId other);                      // big-endian RFC 4122 bytes, ordinal (G5)
    public override string ToString();                         // Value.ToString("D").ToUpperInvariant() (matches stored TEXT)
    // + operators < > <= >= delegating to CompareTo (CA1036)
}

// Devices/Fingerprint.cs
public readonly record struct Fingerprint
{
    public const int Length = 32;
    private readonly byte[]? _bytes;
    public Fingerprint(ReadOnlySpan<byte> sha256);             // length must be 32
    public static Fingerprint FromCertificateDer(ReadOnlySpan<byte> certificateDer); // SHA256.HashData
    public static Fingerprint FromHex(string hex);             // 64 hex chars, case-insensitive
    public bool IsEmpty => _bytes is null;
    public ReadOnlySpan<byte> Bytes => _bytes;
    public string ToHex();                                     // 64 upper hex (Devices.FingerprintHex column)
    public string ShortForm { get; }                           // first 6 bytes, upper hex, groups of 4: "9C11-07D2-A4E8"
    public bool Equals(Fingerprint other);                     // SequenceEqual (G3)
    public override int GetHashCode();                         // HashCode.AddBytes
    public override string ToString() => ShortForm;
}

// Devices/DialDirections.cs
[Flags] public enum DialDirections { None = 0, ThisToPeer = 1, PeerToThis = 2, Both = ThisToPeer | PeerToThis }

// Devices/LocalDevice.cs
public sealed record LocalDevice(DeviceId Id, string Name, string Hostname, string AdvertisedAddress,
    string? InterfaceAddress, int ControlPort, int DataPort);

// Devices/PeerDevice.cs
public sealed record PeerDevice(DeviceId Id, string Name, string Hostname, string AdvertisedAddress,
    string? LastResolvedAddress, Fingerprint Fingerprint, string AppVersion, int ProtocolVersion,
    DateTimeOffset PairedUtc, string PairedBy, DialDirections DialDirections, bool ViaNat,
    DateTimeOffset? AddressChangedUtc, string? PreviousAddress, DateTimeOffset? RevokedUtc)
{
    public bool IsRevoked => RevokedUtc is not null;
}

// Devices/LinkSettings.cs
public sealed record LinkSettings(DeviceId PeerId, int? LinkSpeedMbps, bool MonitoringEnabled,
    bool AllowThroughputFromPeer, bool Metered, bool MeteredReportedByWindows, ProfileKind? LastLightProfile)
{
    public static LinkSettings DefaultFor(DeviceId peerId);    // null, true, true, false, false, null (FEATURES 2.1 Defaults)
    public int EffectiveLinkSpeedMbps => LinkSpeedMbps ?? NetworkTesterDefaults.BlankLinkSpeedCapMbps;
    public int DefaultRateMbps { get; }                        // max(1, round-half-up(Effective / 2)); blank -> 50
}
```

```csharp
// Limits/DeviceLimits.cs
public sealed record DeviceLimits(int? MaxThroughputMbps, TimeSpan MaxDurationPerDirection, int MaxStreams,
    int MaxProbeRatePps, int MaxHeavyTestsPerHour, TimeSpan MaxLightLatencyDuration, TimeSpan MaxHeavyLatencyDuration)
{
    public static DeviceLimits Default { get; }                // null, 1 h, 4, 1000, 6, 24 h, 1 h
}

// Limits/GrantContext.cs (addition)
public sealed record GrantContext(string ResponderName, string RequesterName, bool HeavyLeaseFree, int HeavyTestsInLastHour);

// Limits/TestRejectReason.cs
public enum TestRejectReason { Busy, LimitExceeded, OutsideWindow, Disabled, UnknownKind, NotAllowed }

// Limits/GrantDecision.cs
public sealed record GrantDecision(TestSpec? Granted, IReadOnlyList<string> Reasons, TestRejectReason? Reject, bool IsHeavy)
{
    public bool IsGranted => Reject is null;
    public static GrantDecision Accept(TestSpec granted, IReadOnlyList<string> reasons, bool heavy);
    public static GrantDecision Refuse(TestRejectReason reason, string detail, bool heavy); // Reasons = [detail]
}

// Limits/LimitPolicy.cs — pure clamp, run on the RESPONDER (P-9.1) and in preflight
public static class LimitPolicy
{
    public static GrantDecision Grant(TestSpec requested, DeviceLimits limits, LinkSettings link, GrantContext context);
    public static bool IsHeavy(TestSpec spec, LinkSettings link);
    public static long EchoBitsPerSecond(UdpEchoSpec spec);    // per direction, on-wire (payload + 28), large every Nth
    public static long HeavyThresholdBitsPerSecond(LinkSettings link); // max(1 % x Effective x 1e6, 256,000)
}
```

```csharp
// Specs/TestKind.cs, ProbeSchedule.cs, TestDirection.cs, IpVersion.cs
public enum TestKind { UdpEcho, TcpConnect, TcpThroughput, PathMtu }
public enum ProbeSchedule { Fixed, Poisson }
public enum TestDirection { InitiatorToResponder, ResponderToInitiator }
public enum IpVersion { [JsonStringEnumMemberName("ipv4")] IPv4, [JsonStringEnumMemberName("ipv6")] IPv6 }  // wire names (PRP 06 G4)

// Specs/TestSpec.cs
[JsonPolymorphic(TypeDiscriminatorPropertyName = "$kind")]
[JsonDerivedType(typeof(UdpEchoSpec), "udpEcho")]
[JsonDerivedType(typeof(TcpConnectSpec), "tcpConnect")]
[JsonDerivedType(typeof(TcpThroughputSpec), "tcpThroughput")]
[JsonDerivedType(typeof(PathMtuSpec), "pathMtu")]
public abstract record TestSpec
{
    [JsonIgnore] public abstract TestKind Kind { get; }
}

// Specs/UdpEchoSpec.cs — LargeEvery 0 = small probes only (monitoring, loaded echo)
public sealed record UdpEchoSpec(int RatePps, int SmallPayloadBytes, int LargePayloadBytes, int LargeEvery,
    TimeSpan Duration, int WarmupProbes, TimeSpan LateThreshold, ProbeSchedule Schedule, int Dscp, bool MeasureUnderLoad) : TestSpec
{
    [JsonIgnore] public override TestKind Kind => TestKind.UdpEcho;
    public static UdpEchoSpec Default(TimeSpan duration);      // 50 pps, 72, 1300, 10, duration, 5, 3 s, Fixed, 0, false
    public static UdpEchoSpec UnderLoad(TimeSpan duration);    // 20 pps, 72, 1300, 0, duration, 5, 3 s, Fixed, 0, true
}

// Specs/TcpConnectSpec.cs
public sealed record TcpConnectSpec(int Attempts, TimeSpan Interval, TimeSpan Timeout) : TestSpec
{
    [JsonIgnore] public override TestKind Kind => TestKind.TcpConnect;
    public static TcpConnectSpec Default(TimeSpan initialRto); // 10, 500 ms, rto x 3 + 1 s
}

// Specs/TcpThroughputSpec.cs
public sealed record TcpThroughputSpec(TestDirection Direction, int RateMbps, TimeSpan DurationPerDirection,
    TimeSpan Omit, int Streams, int WriteBytes, int? WindowOverrideBytes) : TestSpec
{
    [JsonIgnore] public override TestKind Kind => TestKind.TcpThroughput;
}

// Specs/PathMtuSpec.cs
public sealed record PathMtuSpec(TestDirection Direction, IpVersion AddressFamily, int FloorBytes, int CeilingBytes,
    int TriesPerSize, TimeSpan PerTryTimeout) : TestSpec
{
    [JsonIgnore] public override TestKind Kind => TestKind.PathMtu;
    public static PathMtuSpec Default(TestDirection direction, IpVersion family, TimeSpan? idleRtt); // max(300 ms, 3 x RTT)
}
```

```csharp
// Profiles/ProfileKind.cs, PhaseKind.cs, DurationUnit.cs
public enum ProfileKind { QuickCheck, Latency, Throughput, CommissionLink, Monitoring, SelfTest }
public enum PhaseKind { Connecting, ConnectTime, Latency, FindMtu, ThroughputForward, ThroughputReverse, LatencyAfterLoad, Saving }
public enum DurationUnit { Seconds, Minutes, Hours }

// Profiles/RunRequest.cs — typed values; null = profile default
public sealed record RunRequest(DeviceId PeerId, ProfileKind Profile, TimeSpan? LatencyDuration, int? RateMbps,
    TimeSpan? DurationPerDirection, ReportedUser StartedBy);

// Profiles/PhasePlan.cs
public sealed record PhasePlan(PhaseKind Kind, string DisplayName, string ShortName, string Detail,
    IReadOnlyList<TestSpec> Specs, bool Concurrent);

// Profiles/RunPlan.cs
public sealed record RunPlan(ProfileKind Profile, IReadOnlyList<PhasePlan> Phases, TimeSpan EstimatedTotal,
    bool TotalIsApproximate, bool IsHeavy);

// Profiles/ProfilePlanner.cs
public static class ProfilePlanner
{
    public static RunPlan Plan(RunRequest request, string localName, string peerName, LinkSettings link);
    public static TimeSpan EstimateTotal(ProfileKind profile, TimeSpan latencyDuration, TimeSpan durationPerDirection);
    public static bool IsUserProfile(ProfileKind profile);     // QC, Latency, Throughput, CommissionLink
}

// Profiles/RunTestInput.cs — the modal's raw fields
public sealed record RunTestInput(ProfileKind Profile, string LatencyText, DurationUnit LatencyUnit,
    string RateText, string DurationPerDirectionText, DurationUnit DurationPerDirectionUnit, bool Acknowledged);
// RunTestInput.Default(LinkSettings link): QuickCheck (or link.LastLightProfile), "1"/Minutes, DefaultRateMbps, "10"/Seconds, false

// Profiles/RunTestValidation.cs
public sealed record RunTestValidation(IReadOnlyList<ValidationMessage> Errors, bool CanStart, string FooterHint,
    TimeSpan? LatencyDuration, int? RateMbps, TimeSpan? DurationPerDirection, LoadBox? LoadBox)
{
    public string? ErrorFor(string field);                     // the message under that field, or null
}

// Profiles/RunTestValidator.cs — the ONE validator (FEATURES 2.3)
public static class RunTestValidator
{
    public const string LatencyField = "Latency";
    public const string RateField = "Rate";
    public const string DurationPerDirectionField = "DurationPerDirection";
    public const string HeavyBusyReason = "the device is busy with a heavy test";

    // UI: startOffReason = null when the peer can run this profile, else the phrase after "Start is off: "
    public static RunTestValidation Validate(RunTestInput input, LinkSettings link, string localName,
        string peerName, string? startOffReason);
    // Engine: the same ranges and the same messages for a typed RunRequest (coordinator, before Plan)
    public static IReadOnlyList<ValidationMessage> Validate(RunRequest request, LinkSettings link);

    public static bool IsLatencyDurationValid(TimeSpan duration);           // 1 min..24 h
    public static bool IsDurationPerDirectionValid(TimeSpan duration);      // 5 s..1 h
    public static bool IsRateValid(int rateMbps, LinkSettings link);        // 1..EffectiveLinkSpeedMbps
    public static string RateRangeMessage(LinkSettings link);
}

// Profiles/LoadBox.cs
public sealed record LoadBox(int RateMbps, int Percent, bool IsRed, string RateNote, string RateText,
    string LoadLine1, string LoadLine2, string VolumeText, string WarningText, string? LongLoadText,
    string? MeteredText, string TickText, TimeSpan LoadDuration);

// Profiles/LoadBoxBuilder.cs
public static class LoadBoxBuilder
{
    public static LoadBox Build(int rateMbps, TimeSpan durationPerDirection, LinkSettings link, string localName, string peerName);
    public static string RateNote(int? rateMbps, LinkSettings link);        // beside the Rate field, also when invalid
    public static long VolumeBytes(int rateMbps, TimeSpan durationPerDirection); // rate x 2 x duration / 8 (M-13)
}
```

```csharp
// Runs/ReportedUser.cs
public sealed record ReportedUser(string UserName, string DeviceName)
{
    public string OnText => …;                                 // "a.lee on HQ"
    public string ReportedByText => …;                         // "a.lee (reported by HQ)"
}

// Runs/RunId.cs
public readonly record struct RunId(Guid Value) { public static RunId New(); public static RunId Parse(string s); public override string ToString(); }

// Runs/RunState.cs, PhaseState.cs
public enum RunState { Pending, Running, Completed, Stopped, Failed }
public enum PhaseState { Waiting, Current, Done, Stopped, NotRun, Failed }

// Runs/RunOutcome.cs
public sealed record RunOutcome(RunState State, string? Reason, string? StoppedBy, TimeSpan? StoppedAtElapsed, bool IsPartial)
{
    public static RunOutcome Pending { get; }
    public static RunOutcome Running { get; }
    public static RunOutcome Completed { get; }
    public static RunOutcome StoppedByUser(string userName, TimeSpan atElapsed);   // partial
    public static RunOutcome StoppedAppClosed(string deviceName);                  // partial (FEATURES 2.4)
    public static RunOutcome Failed(string reason);                                // "app closed at 09:14", "PC restarted at 09:14", "app closed at Branch-02"
    public string DisplayText { get; }                         // tables, Activity, Copy summary
    public string HeaderText { get; }                          // Run detail header
    public Level Level { get; }                                // Running -> Green? no: see table below
}

// Runs/PhaseProgress.cs
public sealed record PhaseProgress(PhaseKind Kind, string DisplayName, PhaseState State, string ValueText)
{
    public static IReadOnlyList<PhaseProgress> FromPlan(RunPlan plan);   // all Waiting, ShortName, ""
}

// Runs/Run.cs — non-positional so 04/13 add init members without breaking callers
public sealed record Run
{
    public required RunId Id { get; init; }
    public required DeviceId PeerId { get; init; }
    public required ProfileKind Profile { get; init; }
    public required RunPlan Plan { get; init; }
    public required IReadOnlyList<TestSpec> Granted { get; init; }
    public required int ProtocolVersion { get; init; }
    public required DateTimeOffset StartedUtc { get; init; }
    public DateTimeOffset? EndedUtc { get; init; }
    public required ReportedUser StartedBy { get; init; }
    public required RunOutcome Outcome { get; init; }
    public required IReadOnlyList<PhaseProgress> Phases { get; init; }
    public RunSummary Summary { get; init; } = RunSummary.Empty;
    public string? Label { get; init; }
    public string? Notes { get; init; }
    public required bool IsInitiator { get; init; }
    // PRP 04 adds: Badges, Findings, ThresholdsUsed, Verdict. PRP 13 adds nothing here (host data lives in chunks + Summary.Host).
}

// Runs/RunSummary.cs — shell; PRP 03 adds Latency/Connect/Throughput/UnderLoad/Mtu, PRP 13 adds Host
public sealed record RunSummary { public static RunSummary Empty { get; } = new(); }

// Runs/RunListItem.cs
public sealed record RunListItem(RunId RunId, DateTimeOffset StartedUtc, ProfileKind Profile, string ProfileText,
    string SummaryText, string TrustText, Level TrustLevel, string StartedByText, string OutcomeText, Level OutcomeLevel);

// Runs/SampleChunkKind.cs, SampleChunk.cs
public enum SampleChunkKind { Echo, Connect, ThroughputIntervals, ThroughputStreams, Mtu, HostMetricsLocal, HostMetricsPeer, ResponderReport, Intervals1s }
public sealed record SampleChunk(RunId RunId, SampleChunkKind Kind, int ChunkIndex, DateTimeOffset StartUtc,
    DateTimeOffset EndUtc, int Count, byte[] Payload);        // Payload opaque (PRP 08 codec); see G12
```

```csharp
// Samples/SizeClass.cs, EchoStatus.cs, ConnectOutcome.cs
public enum SizeClass : byte { Small, Large }
public enum EchoStatus : byte { Received, Lost, Late, InFlightAtStop, SendFailedMessageSize }
public enum ConnectOutcome { Connected, Refused, TimedOut, Reset }

// Samples/EchoSample.cs — one per SENT seq, in send order (G9: compact storage)
public readonly record struct EchoSample
{
    public EchoSample(uint seq, SizeClass sizeClass, int payloadBytes, long sendNs, long? receiveNs, long? turnaroundNs,
        long? responderReceiveNs, EchoStatus status, bool isWarmup, TestDirection? loadDirection);
    public uint Seq { get; }
    public SizeClass SizeClass { get; }
    public int PayloadBytes { get; }
    public long SendNs { get; }                                // initiator monotonic ns (t1)
    public long? ReceiveNs { get; }                            // t4; stored as value + 1, 0 = null
    public long? TurnaroundNs { get; }                         // responder t3 - t2
    public long? ResponderReceiveNs { get; }                   // responder monotonic receive ns (R), from Result
    public EchoStatus Status { get; }
    public bool IsWarmup { get; }
    public TestDirection? LoadDirection { get; }               // set while a throughput direction loads the link
    public long? NetworkRttNs { get; }                         // (t4 - t1) - turnaround, null unless Received/Late with both
    public long? RawRttNs { get; }                             // t4 - t1
}

// Samples/ConnectAttempt.cs
public readonly record struct ConnectAttempt(int Index, long? DurationNs, ConnectOutcome Outcome, bool SynRetransmitted);

// Samples/ThroughputInterval.cs — receiver side, one per second per direction
public readonly record struct ThroughputInterval(TestDirection Direction, int Second, long ReceivedBytes, bool IsOmit,
    IReadOnlyList<long> StreamBytes);                          // contract says long[]: IReadOnlyList<long> avoids CA1819; equality caveat G4

// Samples/StreamTcpStats.cs — sender side (SIO_TCP_INFO)
public sealed record StreamTcpStats(int Stream, long RttUs, long RetransmittedBytes, long BytesSent, long CwndBytes, string CongestionControl);

// Samples/MtuProbeResult.cs
public readonly record struct MtuProbeResult(TestDirection Direction, int SizeBytes, int Try, bool Acked,
    bool LocalMessageSize, bool IcmpSeen, bool NoDf);
```

```csharp
// HostMetrics/ConnectionKind.cs
public enum ConnectionKind { Wired, WiFi, Vpn, Unknown }

// HostMetrics/HostMetricsSample.cs — one per second per device; counters are DELTAS over that second
public sealed record HostMetricsSample(long UtcTicks, double CpuTotalPct, double BusiestCorePct, double OwnCpuPct,
    string NicName, long NicSpeedBps, bool? FullDuplex, long InBps, long OutBps, long OtherTrafficBps,
    long NicErrors, long NicDiscards, long UdpReceiveDrops, double TcpRetransmitPct, ConnectionKind Connection,
    int? WifiSignalPct, bool VpnAdapterInPath, string ClockText);
// BusiestCorePct EXCLUDES the tool's own pacing thread (PRP 13 computes it that way; FEATURES 2.3.7 CPU-bound).

// Clock/ClockStatusKind.cs, ClockStatus.cs
public enum ClockStatusKind { Synced, Unverified, OutOfSync, Unknown }
public sealed record ClockStatus(ClockStatusKind Kind, double? BoundMs, string? Reason)
{
    public static ClockStatus Unknown { get; }
    public string DisplayText { get; }                         // "Synced ±1.2 ms" | "Unverified" | "Out of sync" | "Unknown"
    public string ShortText { get; }                           // "±1.2 ms" | "Unverified" | "Out of sync" | "—"
    public Level Level { get; }                                // Green | Amber | Red | Amber
}

// Activity/ActivityKind.cs, OutcomeTone.cs, ActivityEntry.cs, ActivityQuery.cs — exactly as contracts.md § 3.1
public enum ActivityKind { Test, AppClosed, RefusedConnections, LimitsChanged, Paired, Revoked, IdentityChanged, AddressChanged, SettingsChanged, FindMtu, SelfTest, RemoveFromPc }
public enum OutcomeTone { Normal, Muted, Warn, Error }        // Activity mockup: plain, grey (app closed), amber (stopped), red (refused/failed)
public sealed record ActivityEntry(long Id, DateTimeOffset Utc, ActivityKind Kind, string EventText, string DevicesText,
    string StartedByText, string GrantedText, long? VolumeBytes, string OutcomeText, OutcomeTone OutcomeTone, RunId? RunId, DeviceId? PeerId);
public sealed record ActivityQuery(DeviceId? PeerId, ActivityKind? Kind, DateTimeOffset FromUtc, DateTimeOffset ToUtc, int Limit);

// Validation/ValidationMessage.cs
public sealed record ValidationMessage(string Field, string Text);
```

```csharp
// Formatting/DisplayText.cs — every U-12 format; invariant culture; "," thousands
public static class DisplayText
{
    public const string Dash = "—";
    public const string TooFewSamples = "too few samples";

    public static string Ms(double ms);                        // "12.4 ms"
    public static string MsShort(double ms);                   // "72 ms", "14.1 ms" (0.# — verdict/finding sentences)
    public static string MsSeries(params ReadOnlySpan<double> ms);   // "12.4 / 14.1 / 18.9 ms", "0.9 / 2.4 ms"
    public static string Mbps(double mbps);                    // "399 Mbit/s"
    public static string MbpsPair(double a, double b);         // "482 / 471 Mbit/s"
    public static string LinkSpeed(long bitsPerSecond);        // "1 Gbit/s", "2.5 Gbit/s", "100 Mbit/s"
    public static string Percent(double percent, int decimals = 0);  // "50 %", "0.01 %" (decimals 2)
    public static string PercentShort(double percent);         // "1.4 %", "0.42 %", "1 %" (0.##)
    public static string LossPercent(long lost, long denominator);   // "0.42 %" (2 decimals); denominator 0 -> Dash
    public static string Count(long n);                        // "2,900"
    public static string CountOf(long n, long total);          // "1 of 2,900"
    public static string Bytes(long bytes);                    // "1,400 B"
    public static string Duration(TimeSpan d);                 // mockup fmt(): "10 s", "1 min 5 s", "5 min", "1 h", "1 h 30 min"
    public static string Elapsed(TimeSpan t, bool longForm);   // "1:18" | "0:42:10"
    public static string Clock(TimeSpan elapsed, TimeSpan? total, bool approximate); // "1:18 of about 1:45", "0:42:10 of 1:00:00"
    public static string Volume(long bytes);                   // "about 1.0 GB", "about 250 MB" (M-13)
    public static string VolumeExact(long bytes);              // "1.0 GB", "0.1 MB" (Activity column)
    public static string WallTime(DateTimeOffset utc, DateTimeOffset nowUtc, TimeZoneInfo zone);       // "Today 09:12", "Yesterday 17:40", "12 Nov", "12 Nov 2025"
    public static string WallTimeInline(DateTimeOffset utc, DateTimeOffset nowUtc, TimeZoneInfo zone); // "today 09:12" (breadcrumb)
    public static string WallTimeRecent(DateTimeOffset utc, DateTimeOffset nowUtc, TimeZoneInfo zone); // "today 09:12", "yesterday", "3 days ago", "12 Nov"
    public static string TimeOfDay(DateTimeOffset utc, TimeZoneInfo zone);                            // "09:12"
    public static string TimeOfDaySeconds(DateTimeOffset utc, TimeZoneInfo zone);                     // "09:14:20"
    public static string Age(TimeSpan age);                    // "4 s ago", "2 min ago", "3 h ago", "1 day ago", "3 days ago"
    public static string Span(TimeSpan span);                  // "60 s", "2 min", "3 h", "3 days" (how long a state has lasted)
    public static string RelativeTime(string state, TimeSpan age);   // "Up · 4 s ago"
    public static string Pair(string a, string b);             // "HQ ↔ Branch-02" (U+2194)
    public static string Direction(string from, string to);    // "HQ → Branch-02" (U+2192)
    public static string PairingCode(string eightDigits);      // "4829 1375"
    public static string PortRange(int first, int last);       // "47200–47201" (U+2013); equal -> "47200"
}
```

### Rules to implement (word for word)

**Durations — `DisplayText.Duration`** (mockup `fmt()`): `s` = total seconds rounded half-up to an integer.
`s ≥ 3600`: `m = round((s mod 3600) / 60)`; `m == 0` → "`h` h"; `m == 60` → "`h+1` h"; else "`h` h `m` min".
`60 ≤ s < 3600`: `s mod 60 == 0` → "`s/60` min" else "`⌊s/60⌋` min `s mod 60` s". Else "`s` s". (The mockup's
"1 h 0 min" edge for 3,601–3,629 s is not reproduced — § 8 Q6.)

**Elapsed / Clock:** `longForm` when the total (or, without a total, the elapsed) is ≥ 1 h: "h:mm:ss", else
"m:ss". Both sides of "of" use the **same** form, chosen by the total: "0:42:10 of 1:00:00" (U-12),
"1:18 of about 1:45", "0:09 of 0:24". `approximate` inserts "about ". No total → elapsed alone.

**Volume:** MB = bytes / 10⁶. ≥ 10,000 MB → "about N GB" (0 decimals); ≥ 1,000 MB → "about N.N GB";
else "about N MB" (integer, half-up). `VolumeExact` drops "about " and shows MB with 1 decimal below 10 MB.

**Wall time** (U-12): local date of `utc` in `zone` vs local date of `nowUtc`: same → "Today HH:mm"; one day before
→ "Yesterday HH:mm"; same year → "d MMM"; else "d MMM yyyy" (invariant month names). `WallTimeRecent` (Main mockup's
Last throughput): same day → "today HH:mm", yesterday → "yesterday", 2–6 days → "N days ago", else as `WallTime`.

**Age:** < 60 s "N s ago"; < 60 min "N min ago"; < 24 h "N h ago"; else "N day(s) ago" (floor). `Span` uses the
same thresholds without " ago" ("60 s" at exactly 60 s is "1 min" — the Main mockup's "Degraded · 60 s" is
produced by `Span(59.x s)`; PRP 17 passes the measured span).

**Run outcome text** (FEATURES 2.4, LinkDetail/Activity/RunDetail mockups):
| Outcome | `DisplayText` | `HeaderText` | `Level` |
| --- | --- | --- | --- |
| Pending | "Pending" | "Pending" | Amber |
| Running | "Running" | "Running" | Green (UI paints Running blue from `RunState`, U-9) |
| Completed | "Completed" | "Completed" | Green |
| `StoppedByUser("a.lee", 0:14)` | "Stopped by a.lee at 0:14 · partial" | "Stopped by a.lee · partial" | Amber |
| `StoppedAppClosed("Branch-02")` | "Stopped: app closed at Branch-02 · partial" | same | Amber |
| `Failed("app closed at Branch-02")` | "Failed: app closed at Branch-02" | same | Red |
| `Failed("PC restarted at 09:14")` | "Failed: PC restarted at 09:14" | same | Red |

**Clock status text:** Synced → "Synced ±1.2 ms" (`BoundMs` with 1 decimal; ± U+00B1), short "±1.2 ms";
Unverified → "Unverified"; OutOfSync → "Out of sync"; Unknown → "Unknown" / short "—".

**Profiles — `ProfilePlanner.Plan`** (L = local name, P = peer name; lat = `request.LatencyDuration ?? 1 min`,
d = `request.DurationPerDirection ?? 10 s`, r = `request.RateMbps ?? link.DefaultRateMbps`;
`durText` = `DisplayText.Duration(lat)`, `dText` = `DisplayText.Duration(d)`):

| Profile | # | Kind | DisplayName | ShortName | Detail | Specs (Concurrent) |
| --- | --- | --- | --- | --- | --- | --- |
| Quick check | 1 | Connecting | "Connecting" | same | "" | — |
| | 2 | ConnectTime | "Connect time" | same | "10 tries" | `TcpConnectSpec.Default(DefaultInitialRto)` |
| | 3 | Latency | "Latency" | same | "30 s at 50 pps · small + large packets" | `UdpEchoSpec.Default(30 s)` |
| | 4 | Saving | "Saving" | same | "" | — |
| Latency | 1–4 | as Quick check | | | Latency detail: "`durText` at 50 pps · small + large packets" | `UdpEchoSpec.Default(lat)` |
| Throughput | 1 | Connecting | "Connecting" | | "" | — |
| | 2 | ThroughputForward | "Throughput L → P" | "L → P" | "2 s warm-up + `dText`, 4 streams" | `TcpThroughputSpec(InitiatorToResponder, r, d, 2 s, 4, 128 KiB, null)` |
| | 3 | ThroughputReverse | "Throughput P → L" | "P → L" | "2 s warm-up + `dText`, 4 streams" | same, `ResponderToInitiator` |
| | 4 | Saving | "Saving" | | "" | — |
| Commission link | 1 | Connecting | "Connecting" | | "" | — |
| | 2 | ConnectTime | "Connect time" | | "10 tries" | as QC |
| | 3 | Latency | "Latency" | | "`durText` at 50 pps · small + large packets" | `UdpEchoSpec.Default(lat)` |
| | 4 | FindMtu | "Find MTU" | | "both directions" | `PathMtuSpec.Default(Fwd, IPv4, null)`, `PathMtuSpec.Default(Rev, IPv4, null)` (**Concurrent = false**) |
| | 5 | ThroughputForward | "Throughput L → P (with latency)" | "L → P" | "2 s warm-up + `dText`" | throughput Fwd + `UdpEchoSpec.UnderLoad(2 s + d)` (**Concurrent = true**) |
| | 6 | ThroughputReverse | "Throughput P → L (with latency)" | "P → L" | "2 s warm-up + `dText`" | throughput Rev + echo under load (true) |
| | 7 | LatencyAfterLoad | "Latency after load" | | "5 s" | `UdpEchoSpec.UnderLoad(5 s) with { MeasureUnderLoad = false }` |
| | 8 | Saving | "Saving" | | "" | — |

Address family IPv4 is a planner placeholder; PRP 11 replaces it from the resolved peer address before the
`TestRequest`. The 50 / 20 pps and "10 tries" come from `NetworkTesterDefaults`, formatted, not literal strings.

`EstimateTotal` (TestModal `current.total`): QC → 30 s; Latency → lat; Throughput → 2 × d + 4 s;
Commission → lat + 2 × d + 4 s + 5 s + 15 s. `TotalIsApproximate`: QC true, Latency false, Throughput false,
Commission true (§ 8 Q7). `IsHeavy` = any spec `LimitPolicy.IsHeavy`. `Monitoring` / `SelfTest` → throw
`ArgumentOutOfRangeException` (PRPs 14 / 13 build their own specs from the defaults).

**`RunTestValidator.Validate(RunTestInput, …)`** — mirrors `renderVals()`:
1. Parse (G10). Latency minutes = value × (60 if Hours); valid iff 1 ≤ minutes ≤ 1,440; `LatencyDuration` =
   `TimeSpan.FromMinutes(round-half-up(minutes))`. Checked only for Latency and Commission link.
   Message: **"Enter 1 minute to 24 hours."** (field `Latency`).
2. Rate (Throughput, Commission link): valid iff 1 ≤ value ≤ `link.EffectiveLinkSpeedMbps`; `RateMbps` =
   round-half-up. Message: **"Enter 1 to 800 Mbit/s (the link speed set in Edit device)."** with the link speed;
   when the link speed is blank: **"Enter 1 to 100 Mbit/s (no link speed set in Edit device)."** (§ 8 Q4).
3. Duration per direction (Throughput, Commission link): seconds = value × (1 / 60 / 3,600); valid iff
   5 ≤ seconds ≤ 3,600; rounded half-up. Message **"Enter 5 seconds to 1 hour."**
4. `LoadBox` = `LoadBoxBuilder.Build(rate, d, …)` for heavy profiles when the rate is valid (d falls back to 10 s
   when invalid, as the mockup does); else null.
5. `CanStart` = `startOffReason is null` ∧ no error ∧ (not heavy ∨ `Acknowledged`).
6. `FooterHint`, first match wins:
   `startOffReason` set → "Start is off: `reason`";
   heavy ∧ (rate or duration-per-direction invalid) → "Fix the rate or duration above to start";
   latency duration invalid (any profile) → the same "Fix the rate or duration above to start" (one footer text
   for every invalid field, no new wording; § 8 Q2);
   heavy ∧ ¬`Acknowledged` → "Tick the confirmation above to start";
   else "Total about `Duration(EstimateTotal(...))` · Stop ends it within 1 s and keeps what was measured".
   Heavy profiles while the peer is busy: the caller passes `HeavyBusyReason` → "Start is off: the device is busy
   with a heavy test". App closed: the caller passes "the other app is closed".

**`LoadBoxBuilder.Build`** (TestModal mockup, FEATURES 2.4 / 2.7.4), L/P names, link = `EffectiveLinkSpeedMbps`,
`pct = round-half-up(rate × 100 / link)`, `IsRed = rate × 2 > link`, `load = 2 × d`:
- `RateNote` (beside the field): valid → "`pct` % of the `link` Mbit/s link speed" + (IsRed ? " · above half" : "");
  invalid → "link speed `link` Mbit/s"; blank link → "`pct` % of the 100 Mbit/s cap (no link speed set)" /
  "cap 100 Mbit/s (no link speed set)" (§ 8 Q4).
- `RateText` "400 Mbit/s (50 %)". `LoadLine1` "`dText` L → P,". `LoadLine2` "then `dText` P → L".
  `VolumeText` = `DisplayText.Volume(VolumeBytes)`.
- Amber `WarningText`: "Users on this link may notice it while it runs. Half of the link or less leaves room for them."
- Red `WarningText`: "Above half of the link. `rate` of `link` Mbit/s leaves little room for real users: calls and
  applications on this link will likely slow down or drop for about `Duration(load)`. Use a quiet time."
- `LongLoadText` when d > 5 min: "Long load: P can refuse a duration above its own limit, and Stop ends it at any time."
- `MeteredText` when `link.Metered`: "P is a metered link: about 1.0 GB counts against its data allowance." (§ 8 Q8).
- Amber `TickText`: "I understand this loads the production link for about `Duration(load)`".
  Red: "I understand this uses `pct` % of the production link and will affect users for about `Duration(load)`".

**`LimitPolicy.Grant`** (P-9; `R` = `context.ResponderName`, `I` = `context.RequesterName`; reasons are full
sentences ending with "."; § 8 Q9 for wording other than the rate sentence):
- Null spec → `ArgumentNullException`. Structurally invalid (non-positive rate/duration/attempts/streams, payload
  outside 72..1472, MTU bounds outside 548..8972 / 1232..8952, floor > ceiling, `LargeEvery` < 0, `Dscp` outside
  0..63, NaN) → `Refuse(LimitExceeded, "The request is outside what Network Tester accepts.")`.
- `UdpEchoSpec`: `RatePps` ≤ `MaxProbeRatePps` ("R allows at most 500 probes per second, so the test sends that.");
  `LargePayloadBytes` ≤ 1472; heavy = `EchoBitsPerSecond > HeavyThresholdBitsPerSecond`; duration ≤
  (heavy ? `MaxHeavyLatencyDuration` : `MaxLightLatencyDuration`) ("R allows latency runs of at most 1 h, so the run
  lasts that."). Heavy ∧ ¬`HeavyLeaseFree` → `Refuse(Busy, …)`; heavy ∧ count ≥ `MaxHeavyTestsPerHour` →
  `Refuse(LimitExceeded, "R allows at most 6 heavy tests per hour; try again later.")`.
- `TcpConnectSpec`: attempts ≤ 10, interval ≥ 100 ms, timeout ≤ 60 s; always light.
- `TcpThroughputSpec`: ¬`link.AllowThroughputFromPeer` → `Refuse(NotAllowed, "R does not allow throughput tests from I.")`;
  always heavy → lease and per-hour checks as above; rate cap = min(`EffectiveLinkSpeedMbps`, `MaxThroughputMbps ?? ∞`)
  → **"R allows at most 600 Mbit/s, so the test runs at that."**; duration ≤ min(1 h, `MaxDurationPerDirection`) →
  "R allows at most 30 min each way, so each direction runs for that."; streams ≤ `MaxStreams` → "R allows at most
  4 streams, so the test uses that."; omit, write size, window override kept when structurally valid.
- `PathMtuSpec`: tries ≤ 3, per-try timeout ≤ 10 s; light.
- Granted = `requested with { … clamped … }`; nothing clamped → `Reasons` empty. Never raises a value.

`EchoBitsPerSecond` = `RatePps × avgOnWireBytes × 8`, `avgOnWire = (Small × (N−1) + Large) / N + 28` when
`LargeEvery = N > 0`, else `Small + 28`. Check: 50 pps, 72/1300/10 → 89,120 bit/s (light; "under 100 kbit/s",
FEATURES 2.3.1); "Large" 1,400 B at 50 pps → 571,200 bit/s (heavy on a 10 Mbit/s link, light on a 100 Mbit/s one,
FEATURES 2.3.1 Pitfalls); monitoring 10 pps × 100 B → 8,000 bit/s.

### Task list — in order
1. **MODIFY** `PRPs/ai_docs/contracts.md` § 3.1 / § 3.3 — apply every row of *Contract additions* (move `Level` to
   02; replace `LimitPolicy.Grant`'s last parameter with `GrantContext`; add `GrantContext`, `IpVersion`,
   `DurationUnit`, the new members). Record it under *Deviations* below.
2. **CREATE** `src/NetworkTester.Domain/NetworkTesterDefaults.cs`.
3. **CREATE** `Badges/Level.cs`; `Validation/ValidationMessage.cs`.
4. **CREATE** `Devices/DeviceId.cs`, `Fingerprint.cs`, `DialDirections.cs`, `LocalDevice.cs`, `PeerDevice.cs`,
   `LinkSettings.cs` (needs `Profiles/ProfileKind.cs` — create that enum first).
5. **CREATE** `Specs/TestKind.cs`, `ProbeSchedule.cs`, `TestDirection.cs`, `IpVersion.cs`, `TestSpec.cs`,
   `UdpEchoSpec.cs`, `TcpConnectSpec.cs`, `TcpThroughputSpec.cs`, `PathMtuSpec.cs`.
6. **CREATE** `Formatting/DisplayText.cs` (everything later formats through it).
7. **CREATE** `Limits/DeviceLimits.cs`, `GrantContext.cs`, `TestRejectReason.cs`, `GrantDecision.cs`, `LimitPolicy.cs`.
8. **CREATE** `Runs/ReportedUser.cs`, `RunId.cs`, `RunState.cs`, `PhaseState.cs`, `RunOutcome.cs`.
9. **CREATE** `Profiles/PhaseKind.cs`, `DurationUnit.cs`, `RunRequest.cs`, `PhasePlan.cs`, `RunPlan.cs`,
   `ProfilePlanner.cs`, `LoadBox.cs`, `LoadBoxBuilder.cs`, `RunTestInput.cs`, `RunTestValidation.cs`,
   `RunTestValidator.cs`.
10. **CREATE** `Runs/PhaseProgress.cs`, `RunSummary.cs`, `Run.cs`, `RunListItem.cs`, `SampleChunkKind.cs`, `SampleChunk.cs`.
11. **CREATE** `Samples/*.cs` (8 files), `HostMetrics/ConnectionKind.cs`, `HostMetricsSample.cs`,
    `Clock/ClockStatusKind.cs`, `ClockStatus.cs`, `Activity/ActivityKind.cs`, `OutcomeTone.cs`, `ActivityEntry.cs`,
    `ActivityQuery.cs`.
12. **CREATE** the tests in § 6 under `tests/NetworkTester.Domain.Tests/<Folder>/<Type>Tests.cs`.
13. Run `dotnet format NetworkTester.sln` once in fix mode (CRLF, no BOM), then the three validation commands.

### Pseudocode for the non-obvious parts
```csharp
// DeviceId.CompareTo — big-endian bytes == ordinal order of the canonical string (G5)
public int CompareTo(DeviceId other)
{
    Span<byte> a = stackalloc byte[16], b = stackalloc byte[16];
    Value.TryWriteBytes(a, bigEndian: true, out _);
    other.Value.TryWriteBytes(b, bigEndian: true, out _);
    return a.SequenceCompareTo(b);
}

// EchoSample optional ns: value + 1, 0 == null (G9). Constructor guards: values must be >= 0 when present.
private readonly long _receiveNsPlusOne;
public long? ReceiveNs => _receiveNsPlusOne == 0 ? null : _receiveNsPlusOne - 1;

// Half-up rounding used everywhere a mockup uses Math.round (G2)
internal static double RoundHalfUp(double v, int digits = 0) => Math.Round(v, digits, MidpointRounding.AwayFromZero);
// lives as an internal helper in Formatting (internal static class Rounding) — not a public type

// Typed-field parse (G10)
internal static bool TryParseNumber(string? text, out double value)
{
    value = 0;
    if (string.IsNullOrWhiteSpace(text)) return false;
    var normalised = text.Trim().Replace(',', '.');
    return double.TryParse(normalised, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out value)
        && double.IsFinite(value);
}
```

### Integration points
| Concern | Change |
| --- | --- |
| DI | none — Domain is static/pure; nothing to register |
| Protocol (PRP 06) | `ProtocolJsonContext` includes `TestSpec` and the four specs; `ProbeLimits` constants alias `NetworkTesterDefaults.Echo*`/`Mtu*` |
| Storage (PRP 05) | `PeerDevice.Fingerprint.ToHex()` ↔ `Devices.FingerprintHex`; `DeviceId.ToString()` upper case ↔ TEXT Guid; enums stored as int or text consistently |
| Engine (PRP 08) | `LimitPolicy.Grant` in `ResponderSessionHost`; `ProfilePlanner.Plan` in `RunCoordinator`; `RunTestValidator.Validate(RunRequest, …)` before planning; `EngineOptions` reads overrides of the `NetworkTesterDefaults` values from `SettingKeys` |
| UI (PRP 18) | `RunTestValidator.Validate(RunTestInput, …)` on every field change; binds `RunTestValidation`/`LoadBox`; clears `Acknowledged` when rate, duration-per-direction or profile changes |

## 6. Validation loop

### Level 1 — build & style
```bash
dotnet build NetworkTester.sln -warnaserror
dotnet format NetworkTester.sln --verify-no-changes
```

### Level 2 — unit tests (`tests/NetworkTester.Domain.Tests`, PRP 22 conventions)
| Test | Asserts |
| --- | --- |
| `DefaultsTests.Ports_AreControl47200_Data47201` | constants match FEATURES 2.1 |
| `DefaultsTests.NoNumericDefaultLiteral_OutsideDefaults` | text-scan of `src/NetworkTester.Domain/**/*.cs` except `NetworkTesterDefaults.cs`: none of 47200, 47201, 1300, 1472, 1452, 548, 1232, 8972, 8952, 256000 appears as a literal |
| `DeviceIdTests.CompareTo_MatchesOrdinalOrderOfUpperCaseString` | 1,000 random pairs: sign(CompareTo) == sign(CompareOrdinal(ToString)) |
| `DeviceIdTests.ToString_IsUpperCaseD` | "D" format, upper |
| `FingerprintTests.ShortForm_FirstSixBytesGroupsOfFour` | bytes 9C 11 07 D2 A4 E8 … → "9C11-07D2-A4E8" |
| `FingerprintTests.Equals_SameBytesDifferentArrays_AreEqual` | value equality + equal hash codes (G3) |
| `FingerprintTests.FromCertificateDer_IsSha256OfDer` | known DER bytes → known hash hex |
| `FingerprintTests.FromHex_WrongLength_Throws` | 63 chars → `FormatException` |
| `LinkSettingsTests.DefaultFor_MatchesFeatureDefaults` | blank speed, monitoring on, throughput allowed, not metered |
| `LinkSettingsTests.DefaultRate_Blank_Is50_800_Is400_25_Is13_1_Is1` | half-up, min 1 |
| `LimitPolicyTests.EchoBitsPerSecond_QuickCheckDefault_Is89120` | M-9 / 2.3.1 arithmetic |
| `LimitPolicyTests.IsHeavy_DefaultLatency_IsLight_OnBlankLink` | 89 kbit/s < 1 Mbit/s |
| `LimitPolicyTests.IsHeavy_Large1400At50pps_HeavyOn10Mbps_LightOn100Mbps` | 571 kbit/s vs 256 kbit/s / 1 Mbit/s |
| `LimitPolicyTests.HeavyThreshold_Is256kOrOnePercent_WhicheverHigher` | 10 Mbit/s → 256,000; 800 Mbit/s → 8,000,000 |
| `LimitPolicyTests.Grant_ThroughputAboveLink_ClampsWithReasonSentence` | 800 req, link 600 → granted 600, reason "Branch-02 allows at most 600 Mbit/s, so the test runs at that." |
| `LimitPolicyTests.Grant_ThroughputBlankLink_ClampsTo100` | |
| `LimitPolicyTests.Grant_DeviceLimitLowerThanLink_UsesDeviceLimit` | `MaxThroughputMbps` 200, link 800 |
| `LimitPolicyTests.Grant_DurationAboveDeviceLimit_Clamps` | 1 h req, limit 30 min |
| `LimitPolicyTests.Grant_StreamsAboveLimit_Clamps` | 16 → 4 |
| `LimitPolicyTests.Grant_ThroughputNotAllowed_RefusesNotAllowedNamingRequester` | "Branch-02 does not allow throughput tests from HQ." |
| `LimitPolicyTests.Grant_HeavyLeaseTaken_RefusesBusy` | |
| `LimitPolicyTests.Grant_SixHeavyTestsThisHour_RefusesLimitExceeded` | |
| `LimitPolicyTests.Grant_LightEchoLeaseTaken_StillGranted` | light runs in parallel (P-9.4) |
| `LimitPolicyTests.Grant_LightLatency25h_ClampsTo24h` / `Grant_HeavyLatency2h_ClampsTo1h` | |
| `LimitPolicyTests.Grant_NegativeDuration_RefusesLimitExceeded` | hostile wire input |
| `LimitPolicyTests.Grant_EchoPayload1473_Refuses` / `Grant_MtuCeiling9000_Refuses` | admission bounds 2.7.6 |
| `LimitPolicyTests.Grant_NothingClamped_ReasonsEmpty_NeverRaises` | property: granted ≤ requested field by field |
| `ProfilePlannerTests.Plan_QuickCheck_PhaseListWordForWord` | names, details, kinds, specs, not heavy, total 30 s, approximate |
| `ProfilePlannerTests.Plan_Latency90Minutes_DetailReads1h30min` | "1 h 30 min at 50 pps · small + large packets", total 1:30:00 exact |
| `ProfilePlannerTests.Plan_Throughput_PhaseListWordForWord` | "Throughput HQ → Branch-02", "2 s warm-up + 10 s, 4 streams", ShortName "HQ → Branch-02", heavy, total 24 s |
| `ProfilePlannerTests.Plan_CommissionLink_PhaseListWordForWord` | 8 phases exactly as the table; FindMtu Concurrent false with 2 PathMtu specs; throughput phases Concurrent true with TcpThroughput + UdpEcho(20 pps, LargeEvery 0, MeasureUnderLoad) |
| `ProfilePlannerTests.EstimateTotal_CommissionDefaults_Is1min44s` | 60 + 24 + 5 + 15 = 104 s → footer "about 1 min 44 s" |
| `ProfilePlannerTests.Plan_Monitoring_Throws` | |
| `RunTestValidatorTests.Latency_0Point5Minutes_ShowsEnter1MinuteTo24Hours` | message text, CanStart false |
| `RunTestValidatorTests.Latency_24Hours_Valid_25Hours_Invalid` | boundaries 1 min / 1,440 min inclusive |
| `RunTestValidatorTests.Latency_1Comma5Hours_Is90Minutes` | comma decimal (G10) |
| `RunTestValidatorTests.Latency_TrailingLetters_Invalid` | "12abc" |
| `RunTestValidatorTests.Rate_801OnLink800_ShowsEnter1To800` | exact message with trailing "." |
| `RunTestValidatorTests.Rate_BlankLink_101Invalid_100Valid_DefaultIs50` | |
| `RunTestValidatorTests.DurationPerDirection_4s_Invalid_5s_Valid_1h_Valid_61min_Invalid` | "Enter 5 seconds to 1 hour." |
| `RunTestValidatorTests.Heavy_NotTicked_FooterSaysTick` | "Tick the confirmation above to start" |
| `RunTestValidatorTests.Heavy_BadRate_FooterSaysFix_EvenWhenNotTicked` | precedence |
| `RunTestValidatorTests.Blocked_AppClosed_FooterStartIsOff` | "Start is off: the other app is closed" |
| `RunTestValidatorTests.Latency_BadDuration_FooterSaysFixRateOrDuration` | one footer for every invalid field (§ 8 Q2) |
| `RunTestValidatorTests.Light_Valid_FooterTotalAbout` | "Total about 30 s · Stop ends it within 1 s and keeps what was measured" |
| `RunTestValidatorTests.QuickCheck_IgnoresBadRateText` | rate not validated for light profiles |
| `RunTestValidatorTests.ValidateRequest_SameMessagesAsInput` | `Validate(RunRequest)` returns the same texts for the same out-of-range values |
| `LoadBoxBuilderTests.Amber_400Of800_TextsWordForWord` | RateText "400 Mbit/s (50 %)", note "50 % of the 800 Mbit/s link speed", lines "10 s HQ → Branch-02," / "then 10 s Branch-02 → HQ", "about 1.0 GB", amber warning, tick "…for about 20 s" |
| `LoadBoxBuilderTests.Red_600Of800_TextsWordForWord` | note "75 % … · above half", red warning "Above half of the link. 600 of 800 Mbit/s …about 20 s. Use a quiet time.", tick "I understand this uses 75 % of the production link and will affect users for about 20 s" |
| `LoadBoxBuilderTests.Red_401Of800_IsRed_PercentText50` | G11 |
| `LoadBoxBuilderTests.LongLoad_6MinutesPerDirection_AddsLine_5Minutes_DoesNot` | > 5 min only |
| `LoadBoxBuilderTests.Metered_AddsMeteredLine` | |
| `LoadBoxBuilderTests.VolumeBytes_400MbpsFor10sEachWay_Is1000MB` | |
| `RunOutcomeTests.Texts_EveryRowOfTable` | `[Theory]` over the outcome table, DisplayText + HeaderText + Level |
| `ReportedUserTests.OnText_And_ReportedByText` | "a.lee on HQ", "a.lee (reported by HQ)" |
| `PhaseProgressTests.FromPlan_UsesShortNames_AllWaiting` | Commission → "HQ → Branch-02" |
| `EchoSampleTests.Default_HasNoReceiveTime` / `RoundTrip_ZeroReceiveNs_IsNotNull` | sentinel (G9) |
| `EchoSampleTests.NetworkRtt_IsRawMinusTurnaround` | M-1 |
| `ClockStatusTests.DisplayAndShortText_EveryKind` | "Synced ±1.2 ms"/"±1.2 ms", "Unverified", "Out of sync", "Unknown"/"—" |
| `TestSpecTests.Attributes_DiscriminatorsAreProtocolNames` | reflection: `$kind`, `udpEcho`, `tcpConnect`, `tcpThroughput`, `pathMtu` |
| `TestSpecTests.SerializeDeserialize_RoundTripsEveryKind` | plain `JsonSerializer` (reflection) round-trip, `$kind` present, no `kind` property (G6); golden frames stay PRP 06's |
| `DisplayTextTests.Ms_OneDecimal_HalfUp` | 12.45 → "12.5 ms" (G2) |
| `DisplayTextTests.MsShort_IntegerHasNoDecimals` | 72 → "72 ms", 14.1 → "14.1 ms" |
| `DisplayTextTests.MsSeries_ThreeValues` | "12.4 / 14.1 / 18.9 ms" |
| `DisplayTextTests.LossPercent_TwoDecimals_AndZeroDenominatorIsDash` | 3/600 → "0.50 %"; 0/0 → "—" |
| `DisplayTextTests.CountOf_ThousandsSeparator` | "1 of 2,900" |
| `DisplayTextTests.Mbps_And_LinkSpeed` | 399.4 → "399 Mbit/s"; 1e9 → "1 Gbit/s"; 2.5e9 → "2.5 Gbit/s"; 1e8 → "100 Mbit/s" |
| `DisplayTextTests.Duration_MockupFmtCases` | 10 s, 65 s "1 min 5 s", 300 s "5 min", 3600 "1 h", 5400 "1 h 30 min", 7170 → "2 h" (59.5 min rounds to next hour) |
| `DisplayTextTests.Clock_ShortAndLongForms` | "1:18 of about 1:45", "0:09 of 0:24", "0:42:10 of 1:00:00", "24:10" alone |
| `DisplayTextTests.Volume_MockupCases` | 1,000 MB "about 1.0 GB", 250 MB "about 250 MB", 12,000 MB "about 12 GB" |
| `DisplayTextTests.WallTime_TodayYesterdayThisYearOlder` | with a fixed zone and `now`: "Today 09:12", "Yesterday 17:40", "12 Nov", "12 Nov 2025" |
| `DisplayTextTests.WallTime_AcrossMidnightInViewerZone` | UTC date ≠ local date handled |
| `DisplayTextTests.Age_And_Span_Thresholds` | 4 s "4 s ago", 120 s "2 min ago", 3 days "3 days ago"; Span 2 min "2 min" |
| `DisplayTextTests.RelativeTime_UpFourSecondsAgo` | "Up · 4 s ago" |
| `DisplayTextTests.PairAndDirection_UseArrowCodePoints` | U+2194 / U+2192 |
| `DisplayTextTests.PairingCode_And_PortRange` | "4829 1375"; "47200–47201" (U+2013) |
| `DisplayTextTests.AllFormats_UnderGermanCulture_Unchanged` | sets `de-DE`, re-runs a representative set (G1) |

```bash
dotnet test tests/NetworkTester.Domain.Tests/NetworkTester.Domain.Tests.csproj -c Release
dotnet test NetworkTester.sln -c Release
```

### Level 3 — run it
No UI exists yet. Manual checks:
- [x] Open `design/mockups/TestModal.dc.html` in a browser and set Rate 600, Each direction 6 minutes: every text
      the mockup shows equals the corresponding `LoadBoxBuilderTests`/`RunTestValidatorTests` expectation
      (including the long-load line).
- [x] `ArchitectureTests` (App.Tests) still pass: Domain has no project/package reference.
- [x] `grep -rn "DateTime.Now\|CurrentCulture" src/NetworkTester.Domain` → nothing (tests may set CurrentCulture).

## 7. Anti-patterns

- ❌ Don't write a number, port, rate, size or duration literal anywhere but `NetworkTesterDefaults` — and don't
  re-type a default in a test; reference the constant (except where the test pins the documented value itself).
- ❌ Don't compose user text with `$"…"` without `CultureInfo.InvariantCulture`, and don't format a number in a
  view: every format is a `DisplayText` method (add one here rather than inline it elsewhere).
- ❌ Don't add a second validator (e.g. a view-model range check or a responder-side `if (rate > …)`): the UI calls
  `RunTestValidator`, the responder calls `LimitPolicy` which calls the same range helpers.
- ❌ Don't let `LimitPolicy` raise any value or "fix" a hostile spec silently beyond the documented clamps.
- ❌ Don't add Engine, Protocol or package references to Domain (no `Microsoft.Extensions.*`, no `TimeProvider` use in
  Domain beyond accepting `DateTimeOffset now` parameters).
- ❌ Don't use `DateTime`/`DateTime.Now`; every wall-clock input is a `DateTimeOffset` parameter plus a `TimeZoneInfo`.
- ❌ Don't compare records holding collections with `==` in tests.
- ❌ Don't use upload/download words anywhere; directions are always `DisplayText.Direction(L, P)`.
- ❌ Don't put real site names in tests: `HQ`, `Branch-02`, `DR-Site`, `a.lee`, `r.singh` only.

## 8. Open questions

| # | Question | Blocking? | Default if unanswered |
| --- | --- | --- | --- |
| 1 | Logs table cap (FEATURES 2.8 says "capped" without a number) | no | `LogMaxRows = 100,000` (PRP 05 may tune; one constant) |
| 2 | Footer when only the Latency duration is invalid — the mockup keeps "Total about 1 min …" while Start is off | no | Reuse the FEATURES string "Fix the rate or duration above to start" for every invalid field (no new wording, and Start being off needs a reason in the footer); flag to the user as a mockup difference |
| 3 | `parseFloat` accepts "12abc"; should we? | no | No: invalid, the field shows its range message |
| 4 | Rate message and note when the link speed is blank (not in any mockup) | no | "Enter 1 to 100 Mbit/s (no link speed set in Edit device)." / "50 % of the 100 Mbit/s cap (no link speed set)" |
| 5 | Mockup rounds the percent before testing "above half" (401 of 800 = amber) | no | Exact rule `rate × 2 > link` → red; text still shows the rounded "50 %" |
| 6 | Mockup `fmt()` prints "1 h 0 min" for 3,601–3,629 s | no | Print "1 h"; "2 h" when the minutes round to 60 |
| 7 | Which totals are "about" | no | QC and Commission link approximate; Latency and Throughput exact (RunDetail mockup) |
| 8 | Stronger warning on a metered peer (FEATURES 2.7.4 gives no wording) | no | Extra line "P is a metered link: about 1.0 GB counts against its data allowance." |
| 9 | Grant reason sentences other than the rate one (FEATURES gives only "Branch-02 allows at most 600 Mbit/s, so the test runs at that.") | no | The sentences in § 5 *LimitPolicy.Grant*, same pattern |
| 10 | Hard cap on TCP connect attempts/timeout (no FEATURES number) | no | attempts ≤ 10, interval ≥ 100 ms, timeout ≤ 60 s |
| 11 | Structurally invalid spec has no dedicated reject reason in P-9 | no | `LimitExceeded` + "The request is outside what Network Tester accepts."; propose `invalidSpec` to protocol.md |

## Deviations

_Filled in while building: every contract change made in task 1, every place the code differs from this PRP, and
why._

1. **Contract changes (task 1, `contracts.md` § 3.1).** Most § 5 *Contract additions* (`Level` moved to 02,
   `GrantContext` + the new `Grant` signature, `IpVersion`, `OutcomeTone`, `PhasePlan.ShortName`/`Concurrent`) were
   already in `contracts.md`. Added in this piece of work: `DurationUnit` row; `RunPlan.TotalIsApproximate`;
   `ProfilePlanner.EstimateTotal`/`IsUserProfile`; the full `RunTestInput`/`RunTestValidation`/`RunTestValidator`
   members (both `Validate` overloads, range helpers, field-name and reason constants); `RunOutcome.HeaderText`/`Level`;
   `ClockStatus.Unknown`/`ShortText`/`Level`; `MtuProbeResult.NoDf`; `GrantDecision.IsHeavy`/`IsGranted`/`Accept`/
   `Refuse`; `LimitPolicy.HeavyThresholdBitsPerSecond`; `LinkSettings.DefaultFor`/`EffectiveLinkSpeedMbps`/
   `DefaultRateMbps`; the extra `DisplayText` members; the new defaults below.
2. **`ThroughputInterval.StreamBytes` is `IReadOnlyList<long>`, not `long[]`** (as § 5 already said; CA1819).
   `contracts.md` updated. `SampleChunk.Payload` stays `byte[]`: CA1819 did not fire on the positional record, so
   G12's fallback was not needed.
3. **New constants in `NetworkTesterDefaults`** (no literal may live elsewhere): `MaxConnectAttempts` (10),
   `MinConnectInterval` (100 ms), `MaxConnectTimeout` (60 s), `MaxMtuTriesPerSize` (3), `MaxMtuPerTryTimeout` (10 s)
   — the § 8 Q10 / § 5 *PathMtuSpec* caps; `MaxDscp` (63, structural bound); `CommissionExtraEstimate` (15 s, the
   Commission link estimate's fixed part).
4. **`RunTestValidator.AppClosedReason`** ("the other app is closed") added beside `HeavyBusyReason`, so PRP 18 does
   not type the wording in a view model.
5. **One clamp raises a number:** `TcpConnectSpec.Interval` below 100 ms is raised to 100 ms (a longer interval makes
   the test lighter). "Never raises a value" holds for every load-bearing field (rate, duration, streams, attempts,
   timeout, tries); the property test checks the throughput fields field by field.
6. **Grant sentences other than the rate one** (§ 8 Q9 default, same pattern): "R allows at most N probes per second,
   so the test sends that.", "R allows latency runs of at most 24 h, so the run lasts that.", "R is busy with another
   heavy test; try again when it ends." (Busy), "R allows at most 6 heavy tests per hour; try again later.", "R does
   not allow throughput tests from I.", "R allows at most 30 min each way, so each direction runs for that.", "R allows
   at most 4 streams, so the test uses that.", "R allows at most 10 connect tries, so the test makes that many.", "R
   allows one connect try every 100 ms at most, so the tries are that far apart.", "R allows a connect timeout of at
   most 1 min, so the test waits that long.", "R allows at most 3 tries per size, so the test makes that many.", "R
   allows at most 10 s per try, so the test waits that long.", unknown kind "R does not know this kind of test."
   (`UnknownKind`). Structurally invalid specs: `LimitExceeded` + "The request is outside what Network Tester
   accepts." (§ 8 Q11; proposing `invalidSpec` to protocol.md is left to PRP 06).
7. **`ProfilePlanner.Plan` validates first:** it runs `RunTestValidator.Validate(RunRequest, …)` and throws
   `ArgumentException` with the first message, so an out-of-range request can never be planned.
8. **`DisplayText.Age`/`Span` show a negative span as "0 s"** (a wall-clock step between devices can produce one)
   instead of throwing; every other formatter throws on negative or non-finite input.
9. **`EchoSample` fields are declared widest first** so the struct is 48 bytes (`EchoSampleTests.Size_IsAtMost48Bytes`).
10. **Level 3, mockup check:** done without a browser — `renderVals()` of `TestModal.dc.html` was run under Node with a
    stub `DCLogic` for Rate 600 / 6 min, 400 / 10 s (ticked and not), Quick check and Latency 1,5 h. Every load-box,
    warning, tick and footer text equals the `LoadBoxBuilderTests` / `RunTestValidatorTests` expectations
    (`MockupCase_Rate600EachDirection6Minutes_MatchesTestModalTexts` pins the 600 / 6 min set). Mockup quirk seen:
    its phase list is mapped before the Commission/Throughput branch rewrites it, and the Commission default still
    reads "60 s at 50 pps"; the planner follows the mockup's computed `durText` ("1 min at 50 pps"), as § 5 says.
11. **Open-question defaults applied as written:** Q1 (100,000 log rows), Q2 (one "Fix the rate or duration above to
    start" footer for an invalid latency too — differs from the mockup, which keeps the total), Q3 ("12abc" invalid),
    Q4 (blank-link rate wording), Q5 (401 of 800 is red, reads "50 %"), Q6 ("1 h" for 3,601–3,629 s), Q7 (QC and
    Commission approximate), Q8 (metered line), Q10, Q11.
12. **Review fixes (admission bounds and boundary validation).** `LimitPolicy` now refuses (`LimitExceeded`, "The
    request is outside what Network Tester accepts.") a throughput spec below the Run test range of 5 s per direction
    (the same `NetworkTesterDefaults` bounds `RunTestValidator.IsDurationPerDirectionValid` uses; clamping up would
    raise a value), an omit that is negative or not shorter than 5 s, a write above `ThroughputMaxWriteBytes` (1 MiB)
    or a window override above `ThroughputMaxWindowOverrideBytes` (16 MiB, the "normal" auto-tuning ceiling of
    FEATURES 2.3.3), and a connect interval above `MaxConnectInterval` (10 s). These are refusals, not clamps, because
    a shorter interval or a larger omit would make the test heavier or longer. New constants: `MaxConnectInterval`,
    `ThroughputMaxWriteBytes`, `ThroughputMaxWindowOverrideBytes` (values are defaults chosen here; flag for the
    product owner). `EchoBitsPerSecond` computes in `Int128` and saturates at `long.MaxValue`, so an absurd unclamped
    echo reads heavy. `DeviceLimits`, `GrantContext` and `LinkSettings.LinkSpeedMbps` validate through field-backed
    `init` accessors, so a `with` expression cannot bypass the check; `DeviceLimits` enforces the P-9.1 absolute
    caps (streams ≤ 16, probe rate ≤ 1,000, per direction 5 s–1 h, heavy per hour 0–6, latency ≤ 24 h / 1 h).
    `RunTestInput.Default` opens on the stored profile only when it is light (Quick check or Latency).
    `DisplayText.LinkSpeed`/`Volume*` choose the unit from the rounded figure ("1 Gbit/s", not "1000 Mbit/s";
    "1.0 GB", not "1,000 MB"). `TypedNumber` reads a single "," as the decimal point, so "1,000" is 1 (mockup
    behaviour), now pinned by `RunTestValidatorTests.Rate_CommaIsTheDecimalPoint_So1Comma000Is1`.
13. **§ 6 `RunTestValidatorTests.Latency_24Hours_Valid_25Hours_Invalid` is split** into the two theories
    `Latency_24Hours_Valid` (1 min and 1,440 min inclusive) and `Latency_25Hours_Invalid` (1,441 min, 25 h), so each
    boundary case reports on its own.
14. **Changed by PRP 06 (task 8).** `TcpThroughputSpec.WindowOverrideBytes` carries
    `[property: JsonIgnore(Condition = JsonIgnoreCondition.Never)]`: the wire serialiser omits nulls but requires every
    constructor member without a default, so this nullable member is always written (`"windowOverrideBytes": null`).
    The `$kind` attributes and `IpVersion` names were already right; nothing else changed. Storage JSON (STJ
    defaults) already wrote the null, so stored specs are unchanged.
