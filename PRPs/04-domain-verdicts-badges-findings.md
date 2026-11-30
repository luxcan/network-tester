---
id: 04-domain-verdicts-badges-findings
title: Domain verdicts, trust badges and findings
status: done
depends_on: [03-domain-statistics]
milestone: mvp
confidence: 7/10
---

# PRP 04 — Domain verdicts, trust badges and findings

## 1. Goal

Implement `measurement.md` M-15 to M-18 (`contracts.md` § 3.3) as pure, table-driven Domain code: the
provisional built-in "Calls" threshold set with a stored `Version`, the Calls verdict that names the first failing
metric (and goes amber when something cannot be judged), every MVP trust badge of FEATURES 2.3.7 with its level and
text, every MVP finding of the FEATURES 2.4 Findings table with its exact wording — final and live ("so far") — and
the fixed coverage sentence and "Not tested" line per profile. `Run` gains its typed `Badges`, `Findings`,
`ThresholdsUsed` and `Verdict`. When this PRP is done every sentence the RunDetail, LinkDetail and Main mockups show
for verdicts, trust and findings comes out of a Domain function under a test that pins it word for word.

**Definition of done**
- [x] Every type in `contracts.md` § 3.3 owned by PRP 04 exists at its listed path (minus `Level` and
      `BufferbloatGrade`, moved to 02 / 03), plus the additions in § 5 — and `contracts.md` is updated.
- [x] `Run` (PRP 02) has `Badges`, `Findings`, `ThresholdsUsed`, `Verdict`.
- [x] `CallsVerdictEvaluator` reproduces every M-15 text (pass, five fails, not judged) under test.
- [x] `TrustBadgeEvaluator` has one triggering and one non-triggering test per MVP badge (M-16 table), including
      both amber and red thresholds where M-16 has two.
- [x] `FindingsEngine` produces every RunDetail-mockup finding exactly (running and completed, all three profiles
      the mockup shows) and every MVP row of the FEATURES 2.4 table, and nothing for a test the profile did not run.
      (Commission completed adds the M-14 overhead line; see *Deviations* D5.)
- [x] Findings always end with the profile's "Not tested" line (M-18). (`FindingsEngine` never emits it; the caller
      appends `CoverageLine.NotTested`, as § 5 specifies.)
- [x] Domain still references nothing; the three validation commands pass.

## 2. Why

- The review's main finding (`docs/reviews/latency-test-review.md` § 1): "the verdict can say 'Healthy' on a link
  with 0 % loss and call-breaking jitter or gaps, and it never says what it did not test." M3 (Calls verdict naming the
  failing metric) and M4 (coverage line) are implemented and pinned here.
- FEATURES 2.3.7: "Badges are computed and stored at test time; recomputing later loses the context." These are the
  pure evaluators the engine calls at test time (PRPs 08–13); the stored results are what history shows (U-1 Run
  detail "same whether live or stored").
- FEATURES 2.4 *Findings on a run*: "A pure Domain check over the run's stored statistics, trust badges and host
  metrics. Each finding names the number that triggered it, and uses only tests the profile already ran."
- Unblocks: 08 (stores `Run.Badges/Findings`, `RunSnapshot.Findings`, `NotTestedLine`), 13 (fills `BadgeInputs`),
  14 (trust text on Devices rows), 18 (Findings column), 19 (Runs table Trust column, Copy summary).

## 3. Scope

**In scope** (all `src/NetworkTester.Domain/`)
- `Verdicts/`: `CallsThresholds`, `CallsMetric` (addition), `CallsVerdict`, `CallsVerdictEvaluator`.
- `Badges/`: `BadgeKind`, `BadgeSide` (addition), `TrustBadge`, `BadgeInputs`, `TrustBadgeEvaluator`.
- `Runs/PhaseSpan` (addition) — a measuring phase's wall-clock span, used by badges and findings.
- `Findings/`: `FindingCode`, `Finding`, `FindingsInput`, `FindingsEngine`, `CoverageLine`.
- **MODIFY** `Runs/Run.cs` (PRP 02): add `Badges`, `Findings`, `ThresholdsUsed`, `Verdict`.

**Explicitly out of scope** (owner in brackets)
- `Level` (now PRP 02) and `BufferbloatGrade` (now PRP 03) — consumed, not created.
- Collecting host metrics, the pacing-thread exemption inside `BusiestCorePct`, NIC facts, adapter type, the
  self-test floor — **PRP 13**. Schedule-drift counts — **PRP 09** (`SendScheduler`). Time-step detection — **PRP 12**.
  Responder busy/cpuShort flags — **PRP 08**. Minimised/locked tracking — **PRP 13** (via `IPowerEventsSource` from 14).
- Calling the evaluators at test time, exchanging `BadgeDto`s, storing — **PRPs 08–13**.
- Rendering dots/colours — **PRP 18** (findings), **17** (Devices trust), **19** (Runs table, Copy summary).
- Phase 2: threshold profiles (Data, Custom, VoIP-grade certification), middlebox / VM / power-plan badges,
  "Policed at about X", periodic loss patterns.

## 4. Context

### Design references
| What | Where |
| --- | --- |
| Verdict rules and texts | `PRPs/ai_docs/measurement.md` M-15; FEATURES 2.1 *Link speed and monitoring* Defaults (the Calls set) |
| Badge table | `measurement.md` M-16; FEATURES 2.3.7 (table + pitfalls "Impossible numbers are refused or shown red") |
| Findings catalogue | `measurement.md` M-17; FEATURES 2.4 *Findings on a run* table + Defaults |
| Coverage line | `measurement.md` M-18; FEATURES 2.3.1 *User sees* last sentence; review M4 |
| Findings as rendered | `design/mockups/RunDetail.dc.html` `renderVals()`: `findings` (running vs completed per profile), `notTested` |
| Trust text in tables | `design/mockups/LinkDetail.dc.html` Runs table Trust column ("All green", "Sender CPU-bound (one core 97 %)"); `Main.dc.html` |
| Bufferbloat, MTU, throughput rules | `measurement.md` M-13, M-13.1, M-14 |
| Display formats | `ui-conventions.md` U-12 (via `DisplayText`), U-9 (finding dot colours) |

### Existing code to read first
| File | Why |
| --- | --- |
| `PRPs/ai_docs/contracts.md` | Read first. |
| `src/NetworkTester.Domain/Latency/*.cs`, `Throughput/*.cs`, `Mtu/*.cs` (PRP 03) | Every input number (`LatencySummary`, `DirectionalDelaySummary`, `LoadedLatencySummary`, `ThroughputSummary`, `MtuSummary`, `ConnectTimeSummary`, `PercentileValue.TooFewSamples`). |
| `src/NetworkTester.Domain/Formatting/DisplayText.cs` (PRP 02) | `MsShort`, `PercentShort`, `CountOf`, `Direction`, `Duration`, `LinkSpeed`, `Mbps`, `TimeOfDay`, `TimeOfDaySeconds`, `Bytes`. Add a method there rather than format inline. |
| `src/NetworkTester.Domain/NetworkTesterDefaults.cs` (PRP 02) | `Calls*` constants, data-port default, overheads. |
| `src/NetworkTester.Domain/Runs/Run.cs`, `RunOutcome.cs`, `PhaseProgress.cs` (PRP 02) | What you extend; outcome kinds for `StoppedAppClosed`. |
| `src/NetworkTester.Domain/HostMetrics/HostMetricsSample.cs` (PRP 02) | Per-second deltas; `BusiestCorePct` already excludes the pacing thread. |

### Library / API notes
- BCL only. Table-driven tests with xUnit `[Theory]` + `[MemberData]` returning `TheoryData<…>`.
- All text through `DisplayText` and `string.Create(CultureInfo.InvariantCulture, …)` (PRP 02 G1).

### Known gotchas

| # | What bites | Fix |
| --- | --- | --- |
| G1 | **Sources disagree on number formatting inside sentences**: M-16 writes "one core 98 %" but FEATURES "98%"; "Limited by local NIC (1 Gbps)" vs U-12 "1 Gbit/s"; "Schedule drift: 4% sent late"; M-15 "loss 1.4 %" (1 decimal) vs U-12 loss "0.42 %" (2 decimals); "PDV 72 ms" vs U-12 "1 decimal". | One rule, stated once: **unit and spacing follow U-12** ("98 %", "1 Gbit/s", "4 % sent late"); **precision follows the example sentence** via `DisplayText.MsShort` (0.#) and `DisplayText.PercentShort` (0.##). Recorded in § 8 Q1 — flag it to the user, do not silently pick per sentence. |
| G2 | **Findings end with a period in the mockup** ("…no gap over 20 ms.") while FEATURES/M-15 example texts have none. | `CallsVerdict.Text` has **no** final period (Copy summary, M-15 examples); every `Finding.Text` ends with exactly one "." (RunDetail mockup). `FindingsEngine` appends it once (`EnsurePeriod`). |
| G3 | **The mockup merges two FEATURES rows** into one finding: "Throughput reached the chosen 400 Mbit/s both ways, all 4 streams even: no bad link member." | When both `ThroughputReachedRate` and `StreamsEven` are green, emit ONE finding (code `ThroughputReachedRate`) with the merged text; otherwise emit them separately. |
| G4 | **Live "so far" levels**: M-17/FEATURES say provisional = amber, but the RunDetail mockup paints "Idle latency is good for calls so far." and the live MTU line green. | A verdict whose **phase has finished** keeps its own level (green when good) and uses the live wording; a verdict whose phase is **still running** (latency under load while a load phase runs) is amber "…so far; final verdict when the load ends." This satisfies both: nothing still accumulating is green. § 8 Q2. |
| G5 | **Verdicts must never be recomputed with later thresholds** (FEATURES 2.1). | `CallsVerdictEvaluator` takes the `CallsThresholds` explicitly; `Run.ThresholdsUsed` stores the set (with `Version`); nothing reads `CallsThresholds.Provisional` except the engine at test time. |
| G6 | **Wall-clock times in finding text** ("Loss burst 09:14:20-09:14:23", "rose 40 ms at 09:14") are rendered once and stored. | `FindingsInput.TimeZone` is the computing device's local zone; times format with `DisplayText.TimeOfDaySeconds` / `TimeOfDay`. A viewer in another zone sees the stored text (documented; Copy summary adds UTC itself, PRP 19). |
| G7 | **A badge on the wrong side.** Host metrics arrive per side; a CPU-bound peer must be named ("Branch-02 was the limit…"), never "this PC". | Every badge carries `BadgeSide`; texts are composed with `LocalName`/`PeerName` from the input, never "this device" for the peer (FEATURES 2.1 "Labels always use the peer's name"). |
| G8 | **Red badge ⇒ "not a measure of the link"** must be consistent everywhere (FEATURES 2.3.7). | `TrustBadge.MarksNotAMeasureOfTheLink` is `Level == Red`, computed, not set. `TrustBadgeEvaluator.TrustText` uses it. |
| G9 | **Percent of a zero NIC speed.** A virtual NIC can report 0 bps; dividing yields ∞/NaN and a red "NIC limit". | Skip NIC-based rules when `NicSpeedBps <= 0`. |
| G10 | **Enum ordering is data.** `FindingCode`/`BadgeKind` values are stored in `BadgesJson`/`FindingsJson` (PRP 05). Reordering members later rewrites history. | Assign explicit values (`CallsVerdict = 1, …`); append only. A test pins the numeric values. |

## 5. Implementation blueprint

### Contract additions (update `contracts.md` § 3.3 first)
| Addition | Why |
| --- | --- |
| `CallsMetric` enum (`Verdicts/CallsMetric.cs`: `Loss, Gap, RttP95, Pdv, ForwardJitter, ReverseJitter`) | `CallsVerdict.FailingMetric` needs a type. |
| `CallsVerdict` gains `Level`, `Failures`, `NotJudged` | Amber "not judged" (M-15) and "all failures kept for Copy summary". |
| `BadgeSide` enum (`Badges/BadgeSide.cs`: `Run, Local, Peer`) | Contract writes "Side (`Local`/`Peer`)" without a type; run-wide badges (too few samples, time step) need `Run`. |
| `BadgeKind` members `TcpStatsUnavailable`, `ImpossibleNumbers` | `contracts.md` § 8 ("Sender stats omitted, badge 'TCP stats unavailable'") and M-1 / FEATURES 2.3.7 pitfalls ("refused or shown red"). |
| `PhaseSpan` record (`Runs/PhaseSpan.cs`) | CPU-bound and other-traffic rules need "during <direction>" and which seconds were measuring. |
| `TrustBadgeEvaluator.TrustText(IReadOnlyList<TrustBadge>)` | "All green" / worst badge text for the Runs table and Devices rows (LinkDetail mockup). |
| `Run.Verdict` | The verdict (with all failures) stored with the run. |
| `FindingsInput.CompletedPhases`, `CurrentPhase`, `TimeZone`, `DataPort` | Live findings and wall-clock wording. |

### Data model / contracts
```csharp
// Verdicts/CallsThresholds.cs — M-15; built from NetworkTesterDefaults.Calls*
public sealed record CallsThresholds(int Version, string Name, bool IsProvisional, double MaxLossPercent,
    double MaxGapMs, double MaxRttP95Ms, double MaxPdvMs, double MaxDirectionalJitterMs)
{
    public static CallsThresholds Provisional { get; }   // (1, "Calls", true, 1.0, 200, 300, 50, 30)
}

// Verdicts/CallsMetric.cs
public enum CallsMetric { Loss = 1, Gap = 2, RttP95 = 3, Pdv = 4, ForwardJitter = 5, ReverseJitter = 6 }

// Verdicts/CallsVerdict.cs
public sealed record CallsVerdict(bool IsGood, Level Level, CallsMetric? FailingMetric, string Text,
    IReadOnlyList<string> Failures, IReadOnlyList<string> NotJudged);

// Verdicts/CallsVerdictEvaluator.cs
public static class CallsVerdictEvaluator
{
    public static CallsVerdict Evaluate(LatencySummary latency, CallsThresholds thresholds, ProfileKind profile,
        string localName, string peerName);
}

// Badges/BadgeKind.cs — explicit values, append only (G10)
public enum BadgeKind
{
    CpuBound = 1, LocalNicLimit = 2, AdapterType = 3, ScheduleDrift = 4, TooFewSamples = 5, ResponderBusy = 6,
    HostReceiveDrops = 7, NearInstrumentFloor = 8, AboveLinkSpeed = 9, EcmpLag = 10, TimeStep = 11,
    MinimisedOrLocked = 12, TcpStatsUnavailable = 13, ImpossibleNumbers = 14,
}

// Badges/BadgeSide.cs
public enum BadgeSide { Run, Local, Peer }

// Badges/TrustBadge.cs
public sealed record TrustBadge(BadgeKind Kind, Level Level, string Text, BadgeSide Side)
{
    public bool MarksNotAMeasureOfTheLink => Level == Level.Red;
}

// Runs/PhaseSpan.cs
public sealed record PhaseSpan(PhaseKind Kind, string ShortName, DateTimeOffset StartUtc, DateTimeOffset EndUtc,
    TestDirection? LoadDirection, int TestRateMbps);    // LoadDirection set for throughput phases; rate 0 for latency phases

// Badges/BadgeInputs.cs — everything TrustBadgeEvaluator reads; all from test time
public sealed record BadgeInputs
{
    public required string LocalName { get; init; }
    public required string PeerName { get; init; }
    public required bool LocalIsInitiator { get; init; }
    public required ProfileKind Profile { get; init; }
    public required RunSummary Summary { get; init; }
    public required IReadOnlyList<PhaseSpan> MeasuringSpans { get; init; }     // Connecting and Saving excluded
    public IReadOnlyList<HostMetricsSample> LocalHost { get; init; } = [];
    public IReadOnlyList<HostMetricsSample> PeerHost { get; init; } = [];
    public long PacketsScheduled { get; init; }                                 // echo packets with an intended send time
    public long PacketsSentLate { get; init; }                                  // later than max(10 % interval, 1 ms) (PRP 09)
    public double? InstrumentFloorMs { get; init; }                             // self-test floor (PRP 13)
    public int? LinkSpeedMbps { get; init; }
    public bool ResponderReportedBusy { get; init; }                            // Progress responder.busy || cpuShort
    public long? ResponderReceived { get; init; }                               // responder's received count
    public long? InitiatorSent { get; init; }
    public bool SenderStatsMissing { get; init; }                               // throughput ran, no SIO_TCP_INFO stats for a direction
    public bool TimeStepDuringRun { get; init; }
    public bool WindowWasMinimised { get; init; }
    public bool SessionWasLocked { get; init; }
}

// Badges/TrustBadgeEvaluator.cs — M-16
public static class TrustBadgeEvaluator
{
    public const double CpuAmberPct = 85, CpuRedPct = 95;
    public static readonly TimeSpan CpuMinDuration = TimeSpan.FromSeconds(3);
    public const double NicLimitFraction = 0.94;
    public const double DriftAmberFraction = 0.01, DriftRedFraction = 0.10;
    public const double FloorMultiplier = 2.0;
    public static IReadOnlyList<TrustBadge> Evaluate(BadgeInputs inputs);       // ordered Red, Amber, Green; stable within a level
    public static (string Text, Level Level) TrustText(IReadOnlyList<TrustBadge> badges); // "All green" | first badge of the worst level
}

// Findings/FindingCode.cs — one per M-17 code, explicit values, append only (G10)
public enum FindingCode
{
    CallsVerdict = 1, LossBurst = 2, LossDirection = 3, DirectionalDelayRise = 4, LevelShift = 5, SteadyHour = 6,
    LargePacketsLost = 7, PathMtu = 8, Bufferbloat = 9, ThroughputReachedRate = 10, WindowLimited = 11,
    StreamsEven = 12, EcmpSuspect = 13, AboveContract = 14, HostLimit = 15, OtherTraffic = 16, AdapterInPath = 17,
    Unreachable = 18, NotRunning = 19, StoppedAppClosed = 20, ConnectFailures = 21, SynRetransmitted = 22, BadgeEcho = 23,
}

// Findings/Finding.cs
public sealed record Finding(FindingCode Code, Level Level, string Text);

// Findings/FindingsInput.cs
public sealed record FindingsInput
{
    public required ProfileKind Profile { get; init; }
    public required string LocalName { get; init; }
    public required string PeerName { get; init; }
    public required RunSummary Summary { get; init; }                           // summaries so far (null members = not run yet)
    public required IReadOnlyList<TrustBadge> Badges { get; init; }
    public required IReadOnlyList<PhaseSpan> MeasuringSpans { get; init; }
    public required IReadOnlyList<PhaseKind> CompletedPhases { get; init; }
    public PhaseKind? CurrentPhase { get; init; }
    public required RunOutcome Outcome { get; init; }
    public required CallsThresholds Thresholds { get; init; }
    public IReadOnlyList<HostMetricsSample> LocalHost { get; init; } = [];
    public IReadOnlyList<HostMetricsSample> PeerHost { get; init; } = [];
    public int? LinkSpeedMbps { get; init; }
    public required int DataPort { get; init; }
    public required TimeZoneInfo TimeZone { get; init; }
    public bool PeerNotRunning { get; init; }                                   // control dial got TCP refused (P-11) — engine maps DialFailure.Refused
    public bool IsFinal { get; init; }
}

// Findings/FindingsEngine.cs — M-17
public static class FindingsEngine
{
    public const int MaxBurstFindings = 3;
    public static IReadOnlyList<Finding> Evaluate(FindingsInput input);         // ordered as § Rules; never includes the Not-tested line
}

// Findings/CoverageLine.cs — M-18
public static class CoverageLine
{
    public static string? ResultLine(ProfileKind profile, int dataPort, TimeSpan duration, DateTimeOffset startUtc, TimeZoneInfo zone); // null for Throughput
    public static string NotTested(ProfileKind profile);
}

// Runs/Run.cs (MODIFY) — add below Summary:
//   public IReadOnlyList<TrustBadge> Badges { get; init; } = [];
//   public IReadOnlyList<Finding> Findings { get; init; } = [];
//   public CallsThresholds? ThresholdsUsed { get; init; }
//   public CallsVerdict? Verdict { get; init; }
```

### Rules — Calls verdict (M-15), word for word
Inputs: `latency.Small` (stats), `latency.SmallLoss`, `latency.Directional`. L/P = names; forward = L → P.
Checks **in this order**; each is *judged* (pass/fail) or *not judged*:

| # | Metric | Not judged when | Fails when | Failure text |
| --- | --- | --- | --- | --- |
| 1 | Loss | `SmallLoss.LossPercent` null | ≥ `MaxLossPercent` | "Not good for calls: loss `PercentShort(x)`, limit `PercentShort(1)`" → "loss 1.4 %, limit 1 %" |
| 2 | Gap | never (0 when no loss) | `LongestGapMs` > `MaxGapMs` | "Not good for calls: gap `MsShort(x)`, limit 200" → "gap 340 ms, limit 200" |
| 3 | RTT p95 | `P95Ms.TooFewSamples` / no value | ≥ `MaxRttP95Ms` | "Not good for calls: RTT p95 `MsShort(x)`, limit 300" |
| 4 | PDV | `PdvMs.TooFewSamples` / no value | ≥ `MaxPdvMs` | "Not good for calls: PDV `MsShort(x)`, limit 50" |
| 5 | Forward jitter | `Directional` null or `ForwardJitterMs` null | ≥ limit | "Not good for calls: L → P jitter `MsShort(x)`, limit 30" |
| 6 | Reverse jitter | same, reverse | ≥ limit | "Not good for calls: P → L jitter `MsShort(x)`, limit 30" |

Not-judged phrases: "Loss not judged: no samples", "RTT p95 not judged: too few samples", "PDV not judged: too few
samples", "Per-direction jitter not judged: no responder timestamps" (one phrase for 5 and 6).
- Any failure → `IsGood = false`, `Level = Red`, `FailingMetric` = the first, `Text` = the first failure text,
  `Failures` = all failure texts in order.
- No failure, nothing not judged → `Green`, `IsGood = true`. Text: when loss is 0 **and** profile is QuickCheck or
  Latency → "Good for calls: `MsShort(p50)` median, no loss"; otherwise "Good for calls when idle: p95 `MsShort(p95)`,
  `CountOf(lost + late, denominator)` lost, no gap over `MsShort(gap)`"; when loss is 0 in Commission link → "Good for
  calls when idle: p95 14.1 ms, no loss" (§ 8 Q3).
- No failure but something not judged → `Amber`, `IsGood = false`, `Text` = pass text + " · " + the not-judged phrases
  joined with " · ".
- `latency.NoEchoes` → `Red`, `IsGood = false`, `FailingMetric = Loss`, Text "Not good for calls: no echoes" (the
  Unreachable finding carries the real explanation).

### Rules — trust badges (M-16), word for word
Measuring seconds = host samples whose `UtcTicks` fall in a `MeasuringSpans` span. "Sender side" of a throughput span:
forward → the initiator, reverse → the responder.

| Badge | Trigger | Level | Text | Side |
| --- | --- | --- | --- | --- |
| CpuBound | per side, ≥ 3 consecutive measuring seconds with `BusiestCorePct ≥ 85`; peak = max in that stretch | Amber; Red when peak ≥ 95 | in a throughput span where that side sends: "Sender CPU-bound (one core 98 %)"; where it receives: "Receiver CPU-bound (one core 98 %)"; otherwise "`<device>` CPU-bound (one core 98 %)" | Local/Peer |
| LocalNicLimit | a throughput direction's goodput ≥ 94 % of the smaller `NicSpeedBps` of the two sides (> 0) | Red | local NIC: "Limited by local NIC (1 Gbit/s)"; peer NIC: "Limited by `P`'s NIC (1 Gbit/s)" | side of the smaller NIC |
| AdapterType | any sample with `Connection == WiFi` / `VpnAdapterInPath` | Amber | "Wi-Fi in path" / "Client VPN adapter in path" (one badge per kind per side) | Local/Peer |
| ScheduleDrift | `PacketsSentLate / PacketsScheduled > 1 %` | Amber; Red > 10 % | "Schedule drift: `Percent(x)` sent late" → "Schedule drift: 4 % sent late" | Local |
| TooFewSamples | a percentile the result shows is `TooFewSamples`: latency `Small.P99Ms`, `Small.P95Ms`, `PdvMs` (and `Connect.P95Ms` is **excluded** — M-12 says show min/p50/max) | Amber | "Too few samples for p99" (p95 when p95 is short; one badge, the lowest percentile named) | Run |
| ResponderBusy | `ResponderReportedBusy` | Amber | "Responder busy" | Peer (if local is initiator) |
| HostReceiveDrops | any measuring sample `UdpReceiveDrops > 0` on a side, or `ResponderReceived > InitiatorSent` | Amber | "Host receive drops" | that side / Peer |
| NearInstrumentFloor | `Latency.Jitter.MeanMs ≤ 2 × InstrumentFloorMs` (both known) | Amber | "Near instrument floor" | Local |
| AboveLinkSpeed | a direction's goodput > `LinkSpeedMbps` (set) | Amber; Red when also > the smaller NIC speed | "Above contract: burst allowance or compression" | Run |
| EcmpLag | a direction's `StreamRatio > 2` or `AnyStreamEmpty` | Amber | "Possible ECMP/LAG hashing onto a bad member" | Run |
| TimeStep | `TimeStepDuringRun` | Red | "Clock stepped during the run" | Run |
| MinimisedOrLocked | minimised and/or locked | Green | "Window was minimised during the run" / "System was locked during the run" / both → "Window was minimised / system was locked during the run" | Local |
| TcpStatsUnavailable | `SenderStatsMissing` | Amber | "TCP stats unavailable" | Run |
| ImpossibleNumbers | `Latency.DiscardedSamples > 0`, or goodput > 1.05 × the larger NIC speed | Red | "Impossible numbers: `n` samples discarded" / "Impossible numbers: throughput above both network cards" | Run |

`TrustText`: no badge or only Green → ("All green", Green); else the first badge (evaluation order) of the worst level
→ (its Text, its Level). LinkDetail example: "Sender CPU-bound (one core 97 %)".

### Rules — findings (M-17), word for word, in output order
Only for tests the profile ran (`Summary` member non-null). Every text gets one final "." (G2).
`L`, `P` = names; `Dir(x)` = `DisplayText.Direction`; forward = `Dir(L, P)`.

1. **Unreachable / NotRunning / StoppedAppClosed** (all profiles), first because they explain everything else:
   - `PeerNotRunning` → Red "Network Tester is not running there".
   - `Latency.ReturnPathBlocked` → Red "Probes reached `P` but no echo came back: the return path is blocked" (§ 8 Q4).
   - `Latency.NoEchoes` → Red "Responder unreachable on UDP `DataPort` (firewall?)". When either fires, skip every other
     latency finding (they would be "100 % loss" in disguise, M-5).
   - `Outcome` = `StoppedAppClosed(d)` → Amber "Stopped: app closed at `d`".
2. **CallsVerdict** (QC, L, CL), from `CallsVerdictEvaluator` with `Thresholds`:
   - final → verdict level, `Text` = verdict text.
   - live, Latency phase done, good → Green "Idle latency is good for calls so far"; not good → the verdict's
     level and text + " so far"; Latency phase still current → no CallsVerdict finding yet.
3. **LossBurst** (QC, L, CL): each `SmallLoss.Bursts` entry, up to `MaxBurstFindings`, Red
   "Loss burst `TimeOfDaySeconds(start)`-`TimeOfDaySeconds(end)`, `Duration(gap)`" → "Loss burst 09:14:20-09:14:23, 3 s";
   more → one Amber "`n` more loss bursts (see the chart)".
4. **LossDirection** (QC, L, CL): bitmap available, lost ≥ 1, all attributed loss one way → Amber
   "Lost on `Dir` only: `CountOf(lost that way, denominator)`" → "Lost on Branch-02 → HQ only: 12 of 3,000".
5. **DirectionalDelayRise** (QC, L, CL): the larger of the two `LargestRiseMs` (non-null) → Amber
   "`Dir` delay rose `MsShort(rise)` at `TimeOfDay(at)`, `otherDir` steady" when the other direction's rise is null or
   < ¼ of it; otherwise "…, `otherDir` rose `MsShort(otherRise)`" (§ 8 Q5).
6. **LevelShift / SteadyHour** (L, CL when `LevelShiftEvaluated`): `LevelShift` → Amber "RTT stepped from
   `MsShort(from)` to `MsShort(to)` at `TimeOfDay(at)` and stayed: the path probably changed (failover or reroute)";
   none, `Duration ≥ 1 h`, no burst → Green "Steady for the whole hour: no step in RTT, no loss burst".
7. **LargePacketsLost** (QC, L): `MtuHint` → Amber; `LargeSendFailures > 0` → "Large packets refused by this PC: local
   PMTU cache says `LocalPmtuCacheBytes`. Run Find MTU (part of Commission link)" (§ 8 Q4, Q9); else "Large packets lost,
   small fine: MTU or fragmentation likely. Run Find MTU (part of Commission link)" (§ 8 Q9).
8. **PathMtu** (CL), `Summary.Mtu`:
   - final, `BothPassLargeProbe` → Green "Large packets pass both ways (path MTU `Bytes(n)`): no tunnel fragmentation
     problem" (n = `SmallerPathMtu`, "1,400 B"); live → Green "Large packets pass both ways (path MTU 1,400 B)".
   - `SmallerPathMtu < 1500` → also Green "Path MTU `n` (`IPv4`), about `OverheadGuessBytes` B tunnel overhead likely"
     (n without thousands separator, M-14 literal: "Path MTU 1400 (IPv4), about 100 B tunnel overhead likely").
   - a direction below the large-probe size → Red "Large packets fail `Dir` (path MTU `Bytes(n)`): TCP may work while
     large UDP/VPN frames fail" (§ 8 Q4).
9. **Bufferbloat** (CL), `Summary.UnderLoad`:
   - live, a throughput phase current or not both done → Amber "Latency under load is +`MsShort(maxIncreaseSoFar)` so
     far; final verdict when the load ends" → "Latency under load is +6 ms so far; final verdict when the load ends".
   - final, both grades Good → Green "Latency rises only `MsShort(maxIncrease)` under load: no bufferbloat".
   - final, per direction graded Fair (Amber) / Poor (Red): "+`MsShort(inc)` while loading `Dir` (`Grade`): bufferbloat
     in that direction" → "+180 ms while loading HQ → Branch-02 (Poor): bufferbloat in that direction".
   - per direction with loaded loss > 0 → Amber "`CountOf(lost, denom)` probes lost while loading `Dir`: likely tail drop".
10. **ThroughputReachedRate / WindowLimited / StreamsEven / EcmpSuspect / AboveContract** (T, CL), `Summary.Throughput`,
    final only:
    - both `ReachedRate` and both stream-even (ratio ≤ 2, none empty) → ONE Green "Throughput reached the chosen
      `Mbps(rate)` both ways, all `n` streams even: no bad link member" (G3).
    - else separately: both reached → Green "Throughput reached the chosen 400 Mbit/s both ways"; a direction
      `WindowLimited` → Amber "Window-limited: `Dir` reached `Mbps(goodput)` of `Mbps(rate)`"; not reached and not window-
      limited → Amber "Throughput reached `MbpsPair(fwd, rev)` of the chosen `Mbps(rate)`" (§ 8 Q4); streams even both ways →
      Green "All `n` streams even: no bad link member"; uneven → Amber "Possible ECMP/LAG hashing onto a bad member".
    - `AboveLinkSpeed` badge present → its level, "Above contract: burst allowance or compression".
11. **HostLimit** (all), from badges + host samples over measuring seconds:
    - a CpuBound badge Red → Red "`device` was the limit: one core at `Percent(peak)` during `span.ShortName`, so this is
      not a measure of the link" → "Branch-02 was the limit: one core at 98 % during Branch-02 → HQ, so this is not a
      measure of the link"; Amber → Amber with the same sentence ending "…, so treat this result with care" (§ 8 Q4).
    - `LocalNicLimit` badge → Red, the badge text ("Limited by local NIC (1 Gbit/s)").
    - `HostReceiveDrops` badge → Amber "`device` dropped received UDP packets during the run".
    - none of those, and on both sides every measuring second has busiest core < 50 %, card load
      (max(In, Out) / NicSpeed) < 50 %, zero drops, errors and discards → Green "Neither PC was the limit: busiest core
      under 50 %, network card under 50 %, no drops".
    - otherwise nothing.
12. **OtherTraffic** (all): per side and measuring span, mean `OtherTrafficBps` ≥ max(10 % of the span's test rate,
    10 Mbit/s) → Amber "`device` also carried `Mbps(x)` of other traffic during `span.ShortName`" → "HQ also carried 120
    Mbit/s of other traffic during HQ → Branch-02".
13. **AdapterInPath** (all): each AdapterType badge → Amber, its text + " at `device`" → "Wi-Fi in path at Branch-02".
14. **ConnectFailures / SynRetransmitted** (QC, L, CL), `Summary.Connect`: failures > 0 → Amber (Red when all failed)
    "TCP handshake failures `f`/`N` (`kinds`)" with kinds in the order refused, timed out, reset, joined ", " →
    "TCP handshake failures 2/10 (timed out)"; `SynRetransmitted > 0` → Amber "SYN retransmitted on `n` of `N` connects".
15. **BadgeEcho** (all): each ScheduleDrift, NearInstrumentFloor, TooFewSamples badge → its level and text.

Live (`IsFinal = false`): items 2, 8, 9 use their live wording; items 3–7 and 10–15 appear only for summaries whose
phase is in `CompletedPhases`.

### Rules — coverage line (M-18), word for word
- `ResultLine` for QuickCheck/Latency: "Idle link, 72 B and 1,300 B best-effort packets (DSCP 0, UDP `port`),
  `Duration(d)` at `TimeOfDay(start)`. Not tested: load (run Commission link), QoS classes, other times of day (see
  monitoring)." CommissionLink: same with "Not tested: QoS classes, other times of day (see monitoring)." Throughput: null.
  The sizes come from `NetworkTesterDefaults` (`Bytes` without " B" duplication: "72 B", "1,300 B").
- `NotTested`: QuickCheck, Latency → "Not tested: load (run Commission link), QoS classes, other times of day (see
  monitoring)."; Throughput, CommissionLink → "Not tested: QoS classes, other times of day (see monitoring)."
  Monitoring/SelfTest → `ArgumentOutOfRangeException`.

### Task list — in order
1. **MODIFY** `PRPs/ai_docs/contracts.md` § 3.3 — apply *Contract additions*; note `Level` → 02, `BufferbloatGrade` → 03.
   Record under *Deviations*.
2. **CREATE** `Verdicts/CallsThresholds.cs`, `CallsMetric.cs`, `CallsVerdict.cs`, `CallsVerdictEvaluator.cs`.
3. **CREATE** `Runs/PhaseSpan.cs`; `Badges/BadgeKind.cs`, `BadgeSide.cs`, `TrustBadge.cs`, `BadgeInputs.cs`,
   `TrustBadgeEvaluator.cs`.
4. **CREATE** `Findings/FindingCode.cs`, `Finding.cs`, `FindingsInput.cs`, `CoverageLine.cs`, `FindingsEngine.cs`
   (one `private static` method per numbered rule; `Evaluate` calls them in order — keeps each rule small and testable).
5. **MODIFY** `Runs/Run.cs` — add the four init properties after `Summary`.
6. **MODIFY** `Formatting/DisplayText.cs` only if a needed format is missing (search first; § 5 of PRP 02 already lists
   `MsShort`, `PercentShort`, `TimeOfDaySeconds`, `Bytes`).
7. **CREATE** `tests/NetworkTester.Domain.Tests/Support/Summaries.cs` — `internal` builders for `LatencySummary`,
   `ThroughputSummary`, `MtuSummary`, `LoadedLatencySummary`, host-sample series (`HostSeries.Steady(cpu: 18, busiest: 31)
   .WithSpike(…)`), so tests read as the mockup scenario they reproduce.
8. **CREATE** the tests in § 6; `dotnet format` fix once; the three validation commands.

### Integration points
| Concern | Change |
| --- | --- |
| Engine (08) | At each phase end and at run end: `TrustBadgeEvaluator.Evaluate`, `CallsVerdictEvaluator.Evaluate`, `FindingsEngine.Evaluate`, `CoverageLine.NotTested` → `RunSnapshot.Findings`/`NotTestedLine`; stores `Run.Badges/Findings/ThresholdsUsed/Verdict` |
| Storage (05) | `BadgesJson`, `FindingsJson`, `ThresholdsJson` columns; `TrustLevel` summary column = `TrustText(...).Level` |
| Protocol (06) | `BadgeDto.kind` = `BadgeKind` name in camelCase; level lower-case |
| UI (17/18/19) | dot colour from `Level`; Runs table Trust from `TrustText`; Copy summary uses `Verdict.Failures` |

## 6. Validation loop

### Level 1 — build & style
```bash
dotnet build NetworkTester.sln -warnaserror
dotnet format NetworkTester.sln --verify-no-changes
```

### Level 2 — unit tests (`tests/NetworkTester.Domain.Tests/<Folder>/<Type>Tests.cs`)
| Test | Asserts |
| --- | --- |
| `CallsThresholdsTests.Provisional_MatchesFeatures` | 1 %, 200, 300, 50, 30, Version 1, provisional |
| `CallsVerdictEvaluatorTests.Pass_WithOneLoss_TextWordForWord` | "Good for calls when idle: p95 14.1 ms, 1 of 2,900 lost, no gap over 20 ms" |
| `CallsVerdictEvaluatorTests.Pass_ZeroLoss_QuickCheck_MedianText` | "Good for calls: 4.1 ms median, no loss" |
| `CallsVerdictEvaluatorTests.Fail_EachMetric_TextWordForWord` | `[Theory]`: loss 1.4 → "…loss 1.4 %, limit 1 %"; gap 340 → "…gap 340 ms, limit 200"; p95 320; PDV 72; "Branch-02 → HQ jitter 34 ms, limit 30" |
| `CallsVerdictEvaluatorTests.Fail_SeveralMetrics_NamesFirstInOrder_KeepsAll` | loss + PDV fail → FailingMetric Loss, Failures has both in order |
| `CallsVerdictEvaluatorTests.Boundaries` | loss exactly 1 % fails; gap exactly 200 passes; p95 exactly 300 fails; PDV exactly 50 fails; jitter exactly 30 fails |
| `CallsVerdictEvaluatorTests.PdvTooFewSamples_AmberNeverGreen` | "… · PDV not judged: too few samples", Level Amber |
| `CallsVerdictEvaluatorTests.NoResponderTimes_JitterNotJudged_Amber` | |
| `CallsVerdictEvaluatorTests.JudgesPerDirectionJitter_NotRttJitter` | RTT jitter 40 ms, per-direction 10 ms → good (M-15) |
| `CallsVerdictEvaluatorTests.NoEchoes_Red` | |
| `CallsVerdictEvaluatorTests.Text_HasNoFinalPeriod` | G2 |
| `TrustBadgeEvaluatorTests.CpuBound_ThreeSecondsAt88_Amber_SenderText` | throughput forward span, local initiator → "Sender CPU-bound (one core 88 %)" |
| `TrustBadgeEvaluatorTests.CpuBound_PeakAt97_Red` | |
| `TrustBadgeEvaluatorTests.CpuBound_TwoSecondsOnly_NoBadge` / `CpuBound_OutsideMeasuringSpan_NoBadge` | |
| `TrustBadgeEvaluatorTests.CpuBound_PeerDuringLatency_NamesPeer` | "Branch-02 CPU-bound (one core 90 %)" |
| `TrustBadgeEvaluatorTests.NicLimit_GoodputAt95PercentOf1Gbps_Red` | "Limited by local NIC (1 Gbit/s)" |
| `TrustBadgeEvaluatorTests.NicLimit_ZeroNicSpeed_Skipped` | G9 |
| `TrustBadgeEvaluatorTests.Adapter_WiFiAndVpn_TwoAmberBadges` | |
| `TrustBadgeEvaluatorTests.Drift_4Percent_Amber_11Percent_Red_HalfPercent_None` | "Schedule drift: 4 % sent late" |
| `TrustBadgeEvaluatorTests.TooFewSamples_P99_Amber` / `ConnectP95_DoesNotTrigger` | |
| `TrustBadgeEvaluatorTests.ResponderBusy_Amber` | |
| `TrustBadgeEvaluatorTests.HostReceiveDrops_FromSamples_AndFromResponderCountAboveSent` | |
| `TrustBadgeEvaluatorTests.NearFloor_JitterWithinTwiceFloor_Amber` | floor 0.05, jitter 0.09 |
| `TrustBadgeEvaluatorTests.AboveLinkSpeed_Amber_AboveNic_Red` | |
| `TrustBadgeEvaluatorTests.Ecmp_Ratio2Point5_Amber_Ratio2_None_EmptyStream_Amber` | |
| `TrustBadgeEvaluatorTests.TimeStep_Red_MarksNotAMeasure` | G8 |
| `TrustBadgeEvaluatorTests.MinimisedAndLocked_GreenCombinedText` | |
| `TrustBadgeEvaluatorTests.ImpossibleNumbers_DiscardedSamples_Red` | |
| `TrustBadgeEvaluatorTests.Order_RedThenAmberThenGreen` | |
| `TrustBadgeEvaluatorTests.TrustText_NoBadges_AllGreen_WorstFirst` | "All green"; LinkDetail example "Sender CPU-bound (one core 97 %)" |
| `FindingsEngineTests.RunDetailMockup_CommissionRunning_ThreeFindingsWordForWord` | "Idle latency is good for calls so far." (Green), "Large packets pass both ways (path MTU 1,400 B)." (Green), "Latency under load is +6 ms so far; final verdict when the load ends." (Amber) |
| `FindingsEngineTests.RunDetailMockup_CommissionCompleted_WordForWord` | the five completed lines of the mockup in order |
| `FindingsEngineTests.RunDetailMockup_LatencyCompleted_WordForWord` | calls line, "Steady for the whole hour: no step in RTT, no loss burst.", host line |
| `FindingsEngineTests.RunDetailMockup_ThroughputCompleted_WordForWord` | merged throughput line (G3), host line |
| `FindingsEngineTests.EveryText_EndsWithOnePeriod` | over all scenarios |
| `FindingsEngineTests.OnlyTestsTheProfileRan` | Throughput profile: no CallsVerdict, no PathMtu, no LargePacketsLost |
| `FindingsEngineTests.NoEchoes_UnreachableOnly_NoHundredPercentLoss` | "Responder unreachable on UDP 47201 (firewall?)." and no loss findings |
| `FindingsEngineTests.ReturnPathBlocked_Wording` | |
| `FindingsEngineTests.PeerNotRunning_Wording` | "Network Tester is not running there." |
| `FindingsEngineTests.StoppedAppClosed_Wording` | "Stopped: app closed at Branch-02." |
| `FindingsEngineTests.LossBurst_WallClockInZone` | fixed zone: "Loss burst 09:14:20-09:14:23, 3 s." |
| `FindingsEngineTests.FourBursts_ThreeListedPlusMore` | |
| `FindingsEngineTests.LossDirection_ReverseOnly` | "Lost on Branch-02 → HQ only: 12 of 3,000." |
| `FindingsEngineTests.DirectionalRise_OtherSteady` | "Branch-02 → HQ delay rose 40 ms at 09:14, HQ → Branch-02 steady." |
| `FindingsEngineTests.LevelShift_Wording` | "RTT stepped from 12 ms to 19 ms at 09:31 and stayed: the path probably changed (failover or reroute)." |
| `FindingsEngineTests.LargePacketsLost_QuickCheck_Wording` / `NotInCommissionLink` | Quick check text "Large packets lost, small fine: MTU or fragmentation likely. Run Find MTU (part of Commission link)." (§ 8 Q9) |
| `FindingsEngineTests.PathMtu1400_OverheadLine` | "Path MTU 1400 (IPv4), about 100 B tunnel overhead likely." |
| `FindingsEngineTests.PathMtuFailsLargeProbe_Red` | |
| `FindingsEngineTests.Bufferbloat_PoorForward_Wording` | "+180 ms while loading HQ → Branch-02 (Poor): bufferbloat in that direction." Red |
| `FindingsEngineTests.Bufferbloat_LossUnderLoad_TailDrop` | |
| `FindingsEngineTests.HostLimit_PeerCpuRed_Wording` | "Branch-02 was the limit: one core at 98 % during Branch-02 → HQ, so this is not a measure of the link." |
| `FindingsEngineTests.HostLimit_Neither_RequiresAllUnder50AndNoDrops` / `HostLimit_Core60_NoFinding` | |
| `FindingsEngineTests.OtherTraffic_120Mbps_Wording` | "HQ also carried 120 Mbit/s of other traffic during HQ → Branch-02." |
| `FindingsEngineTests.ConnectFailures_TimedOut_Wording` | "TCP handshake failures 2/10 (timed out)." |
| `FindingsEngineTests.BadgeEcho_RestatesDriftFloorTooFew` | |
| `FindingsEngineTests.Live_PhaseNotCompleted_NoFinding` | |
| `CoverageLineTests.QuickCheck_ResultLine_WordForWord` | "Idle link, 72 B and 1,300 B best-effort packets (DSCP 0, UDP 47201), 30 s at 09:12. Not tested: load (run Commission link), QoS classes, other times of day (see monitoring)." |
| `CoverageLineTests.Commission_LeavesOutLoad` / `Throughput_NoResultLine` | |
| `CoverageLineTests.NotTested_PerProfile` | RunDetail mockup `notTested` for Latency and Commission/Throughput |
| `EnumValueTests.FindingCodeAndBadgeKind_ValuesPinned` | G10 |
| `RunTests.JsonRoundTrip_WithBadgesFindingsVerdict` | reflection STJ round-trip, `BeEquivalentTo` |

```bash
dotnet test tests/NetworkTester.Domain.Tests/NetworkTester.Domain.Tests.csproj -c Release
dotnet test NetworkTester.sln -c Release
```

### Level 3 — run it
No UI. Manual checks:
- [x] Open `design/mockups/RunDetail.dc.html` (props: Commission link / Latency / Throughput × Running / Completed) and
      compare each findings list and "Not tested" line with the `RunDetailMockup_*` test expectations — identical, including
      dot colours (except § 8 Q2, which is green in both). Compared against the mockup's `renderVals()` source text; the
      only difference is the extra M-14 overhead line in Commission completed (D5).
- [x] Open `LinkDetail.dc.html`: the Trust column values ("All green", "Sender CPU-bound (one core 97 %)") are what
      `TrustText` returns for those scenarios (`TrustText_LinkDetailScenario_SenderCpuBound`). Text identical; the mockup
      paints the 97 % badge amber, M-16 makes ≥ 95 % red (D6).
- [x] `grep -rn "\"Not good for calls" src/` → only `CallsVerdictEvaluator.cs`.

## 7. Anti-patterns

- ❌ Don't judge per-direction jitter limits on RTT jitter (it sums both legs, M-15).
- ❌ Don't show green when anything could not be judged.
- ❌ Don't word a finding for a test the profile did not run; point to the test instead ("Run Find MTU (part of Commission link)").
- ❌ Don't say "100 % loss" or "this device" for the peer; don't use upload/download.
- ❌ Don't read `CallsThresholds.Provisional` from anywhere but the engine at test time; history uses `Run.ThresholdsUsed`.
- ❌ Don't format numbers inline; use `DisplayText` (and add a method there if one is missing).
- ❌ Don't reorder or renumber `FindingCode`/`BadgeKind` members.
- ❌ Don't recompute badges or findings when a stored run is opened (that is PRP 08's `IRunQueries`, which reads them).

## 8. Open questions

| # | Question | Blocking? | Default if unanswered |
| --- | --- | --- | --- |
| 1 | Number formatting inside sentences where sources disagree (G1) | no | Units/spacing from U-12 ("98 %", "1 Gbit/s"), precision from the example sentence (`MsShort`, `PercentShort`); flag to the user |
| 2 | Live "so far" level: amber (M-17) vs green (mockup) | no | G4 rule: finished phase keeps its own level with live wording; a still-running verdict is amber |
| 3 | Commission link pass text when loss is 0 (no example) | no | "Good for calls when idle: p95 14.1 ms, no loss" |
| 4 | Wording not given by any source: return path blocked, local PMTU refusal, MTU fail direction, throughput not reached, amber CPU limit, host receive drops, tail-drop loss, Fair bufferbloat, "n more loss bursts" | no | The sentences in § 5 *Rules — findings*; each is marked here so the user can reword once |
| 5 | Directional rise when both directions rose | no | "…, `otherDir` rose `x` ms" |
| 6 | "Steady for the whole hour" for runs longer than an hour | no | Keep the literal FEATURES text |
| 7 | CPU-bound text: "Sender" vs device name | no | "Sender"/"Receiver" during throughput directions, device name during latency phases |
| 8 | Peer NIC limit wording | no | "Limited by Branch-02's NIC (1 Gbit/s)" |
| 9 | "Run Find MTU" points to an action no MVP screen offers on its own: the TestModal mockup has Find MTU only inside Commission link (heavy), PRP 11 § 3 rules out a standalone Find MTU, while FEATURES 2.3.8 says the user sees "Find MTU per pair". | no | Keep the FEATURES text and append " (part of Commission link)": "… Run Find MTU (part of Commission link)." A light standalone profile is deferred (PRP 11 § 8 Q5). Flag it to the user. |

## Deviations

Built 2026-11-28. `contracts.md` § 3.3 rewritten with every addition below; § 3.1 `DisplayText` row gains `NumberShort`.

| # | Deviation | Why |
| --- | --- | --- |
| D1 | `CallsVerdictEvaluator.Evaluate(..., string initiatorName, string responderName)` instead of `localName, peerName`. `FindingsInput` gains `LocalIsInitiator` (default `true`). | Forward is initiator → responder. A device that computes findings as the responder would otherwise name every direction backwards. |
| D2 | `DisplayText.NumberShort(double)` added ("200", "1.5"). | M-15 limits are bare numbers ("limit 200"); no existing method gave a unitless, trimmed number. Percent limits keep `PercentShort` ("limit 1 %"). |
| D3 | Internal helpers `Badges/HostSampleScan` and `Badges/CpuStretch`. Public extras: `PhaseSpan.Contains(ticks)`, `TrustBadgeEvaluator.ImpossibleNicFraction` (1.05), `EcmpStreamRatio` (2), `AllGreen`, `CallsVerdictEvaluator.NoEchoesText`, `FindingsEngine` threshold constants (`HostQuietPct` 50, `OtherTrafficRateFraction`, `OtherTrafficFloorMbps`, `SteadyRiseFraction`). | The badge and the HostLimit finding restating it must agree on the same seconds, so both use one scan. A sample is in a span when `StartUtc ≤ UtcTicks ≤ EndUtc` (recorded in contracts). |
| D4 | Live findings: the CPU / NIC / drop HostLimit lines, AdapterInPath and BadgeEcho show live (from the badges passed in); OtherTraffic shows for finished spans only; "Neither PC was the limit" is **final only**. Bufferbloat once both load phases have finished uses the final wording. PathMtu overhead line is final only. | § 5 says items 10–15 appear "only for summaries whose phase is in CompletedPhases", but 11–13 and 15 have no summary. The running mockup shows no host line, and "Neither PC" is a whole-run claim. |
| D5 | Commission completed has **six** findings, not the mockup's five: "Path MTU 1400 (IPv4), about 100 B tunnel overhead likely." follows the MTU pass line. | M-14 / § 5 rule 8 ("SmallerPathMtu < 1500 → also Green") outranks the mockup, which uses path MTU 1,400 and omits it. The test asserts the mockup's five lines in order plus this one. **Flag to the user**: drop the overhead line when both directions pass, or update the mockup. |
| D6 | LinkDetail paints "Sender CPU-bound (one core 97 %)" amber; `TrustText` returns it **Red** (M-16: red ≥ 95 %). | M-16 outranks the mockup. **Flag to the user.** |
| D7 | § 6 lists `Bufferbloat_PoorForward_Wording` as "+180 ms … (Poor)", but M-13.1 grades 180 ms **Fair** (30–200). The test uses +240 ms → "(Poor)" Red and +180 ms → "(Fair)" Amber. | The grade comes from the stored `LoadedLatencySummary.Grade`; the PRP's example contradicts M-13.1. |
| D8 | "n more loss bursts" is singular for one: "1 more loss burst (see the chart)." | Grammar; § 8 Q4 says the wording is ours to choose. |
| D9 | Wording for cases § 5 does not cover: single-direction throughput adds " on HQ → Branch-02"; a NIC limit badge on the peer reads "Limited by Branch-02's NIC (100 Mbit/s)" (§ 8 Q8); "Too few samples for PDV" when only PDV is short; a large-send refusal without a cache value omits the ": local PMTU cache says …" clause; a failed MTU direction with no path MTU omits "(path MTU …)"; a CallsVerdict pass text leaves out a part it has no value for (p95 not judged), the not-judged phrase says why; a live not-good verdict is the verdict text + " so far". | No source gives these; added to § 8 Q4's list for one rewording pass. |
| D10 | `StoppedAppClosed` is detected as `RunState.Stopped` with a reason and no `StoppedBy` (only `RunOutcome.StoppedAppClosed` produces that). Text = "Stopped: " + reason. | `RunOutcome` has no structured "app closed" member; adding one would change PRP 02's type for one reader. |
| D11 | The Adapter badge also fires on `Connection == Vpn` (not only `VpnAdapterInPath`). ScheduleDrift uses `PercentShort` ("4 %", "1.5 %"). | M-16 names VPN adapters; G1 precision rule. |
| D12 | Test builders live in `tests/.../Support/Summaries.cs` and `Support/HostSeries.cs` (two files: one type per file). Builder names `LatencyResult`, `MtuResult`, `ThroughputResult` avoid a clash with the test sub-namespaces `Latency`, `Mtu`, `Throughput`. | C-3; CS0118. |
| D13 | Review fix: on a final run that did not complete (stopped or failed), PathMtu and Bufferbloat count only the phases in `CompletedPhases`. "No bufferbloat" needs both directions graded Good; otherwise only the finished, graded directions that are not Good are worded. | A run stopped during the reverse load said "no bufferbloat" from the forward grade alone, and a direction Find MTU never probed (null path MTU) read as "Large packets fail …". |
| D14 | Review fix: `FindingsInput.CurrentPhase` and `FindingsInput.LinkSpeedMbps` removed (contracts § 3.3 updated). | The engine never read them: live findings gate on `CompletedPhases`, and AboveContract restates the badge, which reads `BadgeInputs.LinkSpeedMbps`. |
| D15 | Review fix: OtherTraffic keeps "mean ≥ max(10 % of the test rate, 10 Mbit/s)" as § 5 rule 12 says; measurement.md M-17 reworded to match (it read "≥ 10 % … or ≥ 10 Mbit/s"). | A literal "or" fires on every latency span, whose test rate is 0. |
| D16 | Review fix: a CPU-bound stretch breaks where two samples in the span are more than 1.5 s apart. | M-16 asks for ≥ 3 consecutive seconds; busy samples far apart are not. |
| D17 | Review fix: `TrustBadgeEvaluator.Evaluate` throws `ArgumentOutOfRangeException` when `PacketsSentLate > PacketsScheduled` or `LinkSpeedMbps ≤ 0`; "throughput above both network cards" needs both cards' speeds known. | Impossible input became "150 % sent late" or an "Above contract" badge on every run; the both-cards text named a card nobody measured (the NIC-limit badge still covers the known card). |

§ 8 defaults applied as written: Q1 (units from U-12, precision `MsShort` / `PercentShort`, CPU `Percent` 0 decimals), Q2 (G4), Q3, Q4, Q5, Q6, Q7, Q8, Q9 — **flag Q1 and Q9 to the user**, as § 8 asks.
