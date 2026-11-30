---
id: 03-domain-statistics
title: Domain statistics — latency, loss, jitter, throughput, MTU
status: done
depends_on: [02-domain-model]
milestone: mvp
confidence: 8/10
---

# PRP 03 — Domain statistics — latency, loss, jitter, throughput, MTU

## 1. Goal

Implement `measurement.md` M-1 to M-14 and the rollup maths of M-11/M-22 as pure Domain code
(`contracts.md` § 3.2): nearest-rank percentiles with minimum-sample gating, the mergeable log-bucket histogram,
RFC 1982 sequence arithmetic, the loss/late/duplicate/reorder/in-flight/episode/gap/direction analysis, the RFC 3550
RTT jitter headline (mean J + worst second), PDV and IPDV, the lower-envelope per-direction delay analysis, the
whole latency summary per size class, level-shift detection, 1 s interval records and minute rollups, TCP connect
time, TCP throughput (receiver goodput after omit, p10/p90, streams, window-limited), latency under load with its
bufferbloat grade, and path MTU. No sockets, no I/O, no clocks: every analyser takes raw arrays and returns
immutable summaries. When this PRP is done `RunSummary` carries the typed summaries and every edge case FEATURES
2.8 *Testability* names is a hand-built-array test.

**Definition of done**
- [x] Every type in `contracts.md` § 3.2 exists at its listed path, plus the additions in § 5 *Contract additions*
      (and `contracts.md` updated in the same piece of work).
- [x] `RunSummary` (PRP 02 shell) has `Latency`, `Connect`, `Throughput`, `UnderLoad`, `Mtu` init properties.
- [x] Every worked example in `measurement.md` (M-2.1 ranks, M-6 jitter 0.241 / 0.4185 ms, M-13 1.0 GB volume
      from PRP 02, M-14 1,372 → "Path MTU 1400") is a test that passes.
- [x] The review M2 test (spike in the last second) passes: worst second shows the spike, the mean does not.
- [x] Edge-case tests for: all lost, zero samples, seq wrap, duplicate first packet, reorder, late, in flight at
      stop, no echoes at all, return path blocked.
- [x] No `double` rank arithmetic error: p95 of 1,000 values is x₉₅₀ exactly (test).
- [x] Domain still references nothing; the three validation commands pass.

## 2. Why

- FEATURES 2.3.6: "The same definitions everywhere." Live charts, stored runs, monitoring rollups, Copy summary
  and CSV all read these numbers; one implementation, unit-tested without sockets, is what makes "values stored
  with the run are never recomputed" (CLAUDE.md *Measurement*) trustworthy.
- `contracts.md` § 5.3: "runners return raw data in `TestRunnerOutput` and the coordinator calls the analyzer — so
  every analyser is unit-testable without sockets." PRPs 09–14 depend on these signatures.
- Review must-fixes: M1 (size classes, headline from small probes only, MTU hint) and M2 (jitter headline) are
  implemented and tested here (`docs/reviews/latency-test-review.md` § 3).
- Unblocks: 04 (verdicts/badges/findings read these summaries), 09, 10, 11, 12 (PeerOffsetEstimator reuses
  `Percentiles`), 14 (minute rollups, hourly p95 from merged histograms), 18/19 (charts).

## 3. Scope

**In scope** (all `src/NetworkTester.Domain/`)
- `Statistics/`: `ITestAnalyzer<TRaw, TSummary>`, `Percentiles`, `PercentileValue`, `LogHistogram`, `SequenceArithmetic`.
- `Latency/`: `LossAnalyzer`, `LossSummary`, `LossEpisode` (addition), `RttJitterEstimator`, `JitterSummary`,
  `DirectionalDelayAnalyzer`, `DirectionalDelaySummary`, `LatencyRaw`, `LatencySummary`, `RttStats`,
  `LatencyAnalyzer`, `LevelShiftDetector`, `LevelShift` (addition), `SecondInterval`, `IntervalAggregator`,
  `MinuteRollup`, `ConnectTimeAnalyzer`, `ConnectTimeSummary`.
- `Throughput/`: `ThroughputAnalyzer`, `ThroughputDirectionRaw` (addition), `ThroughputSummary`,
  `DirectionThroughput`, `LoadedLatencySummary`.
- `Verdicts/BufferbloatGrade` — **moved here from PRP 04** (`LoadedLatencySummary` carries the grade, M-13.1).
- `Mtu/`: `MtuAnalyzer`, `MtuSummary`.
- **MODIFY** `Runs/RunSummary.cs` (PRP 02): add the five summary properties.

**Explicitly out of scope** (owner in brackets)
- Calls verdict, its thresholds and texts; trust badges; findings wording; `CoverageLine` — **PRP 04**. This PRP
  computes the *inputs* (e.g. `LatencySummary.MtuHint`, `LossSummary.Episodes`, `DirectionalDelaySummary` rises)
  but writes no sentences.
- Clock offset maths (`PeerOffsetEstimator`), `TimeStepDetector` — **PRP 12**. This PRP only *consumes* time-step
  positions (`LatencyRaw.TimeStepsNs`) to split the M-8 fit.
- Host-metric summaries (`HostMetricsSummary`, `RunSummary.Host`) — **PRP 13**.
- Producing raw data (runners, bitmaps, receive-time decoding) — **PRPs 09–11**; sample-chunk encoding — **PRP 08**;
  storing rollups — **PRP 05 / 14**.
- Loss confidence bound (review S2), "too late for a call" count (S3), per-flow ports (S7) — **not MVP** (review
  *Should*, not adopted into FEATURES); the raw data keeps them possible later.
- Phase 2: UDP fixed-rate stats, one-way delay, periodic-pattern detection.

## 4. Context

### Design references
| What | Where |
| --- | --- |
| Normative maths, worked examples | `PRPs/ai_docs/measurement.md` M-1 … M-14, M-11, M-22 (every rule here cites its M-id) |
| Type registry | `PRPs/ai_docs/contracts.md` § 3.2 (types), § 5.3 (`ITestAnalyzer`, `RunSample.EchoSecond(SecondInterval…)`, `RunSnapshot.RttSeconds`) |
| Responder result shape (bitmap, receive times) | `PRPs/ai_docs/protocol.md` P-4.1 `Result` (`receivedBitmap` LSB-first, `firstSeq`, `receiveTimesNs`) |
| Product definitions | `docs/FEATURES.md` 2.3.1, 2.3.2, 2.3.3, 2.3.4, 2.3.6 (definitions table), 2.3.8, 2.3.12, 2.4 *Continuous latency monitoring* |
| Review must-fixes | `docs/reviews/latency-test-review.md` § 3 M1, M2; § 4 last bullet |
| What the charts show (so the interval shape fits) | `design/mockups/RunDetail.dc.html` (RTT p50 line, min–max band, lost ticks, under-load span; stats row "12.4 / 14.1 / 18.9 ms", "1 of 2,900 · 20 ms", "0.9 / 2.4 ms", "0 of 290 lost"), `LinkDetail.dc.html` (p50 per minute, p5–p95 band, "Delay spread", "Delay variation by direction") |

### Existing code to read first
| File | Why |
| --- | --- |
| `PRPs/ai_docs/contracts.md` | Read first. |
| `src/NetworkTester.Domain/Samples/*.cs` (PRP 02) | `EchoSample` (sentinel-backed optionals, `NetworkRttNs`, `RawRttNs`), `ConnectAttempt`, `ThroughputInterval`, `StreamTcpStats`, `MtuProbeResult` (incl. `NoDf`). |
| `src/NetworkTester.Domain/NetworkTesterDefaults.cs` (PRP 02) | Late threshold, omit, MTU floors/ceilings, overheads — never re-type them. |
| `src/NetworkTester.Domain/Formatting/DisplayText.cs` (PRP 02) | Not used for maths; summaries hold numbers, not text. |
| `src/NetworkTester.Domain/Runs/RunSummary.cs` (PRP 02) | The shell you extend. |
| `PRPs/09-timing-udp-echo-connect.md` §§ 5, 8 | How the runner builds `LatencyRaw` (and its memory note for 24 h runs). |

### Library / API notes (BCL only)
- `MemoryExtensions.Sort(Span<double>)` — in-place, no allocation beyond the copy you sort.
- `Math.Ceiling` on **decimal** for nearest rank (G1). `BitOperations.Log2(ulong)` for histogram buckets.
- `System.Buffers.Binary` not needed: LEB128 varints are hand-written (7 bits per byte, MSB = continue).
- No LINQ on the per-sample paths of long runs (allocation and speed): plain loops over spans. LINQ is fine on
  per-minute/per-window lists.

### Known gotchas

| # | What bites | Fix |
| --- | --- | --- |
| G1 | **Floating rank error.** `Math.Ceiling(0.95 * 1000)` can yield 951 if `0.95 * 1000` evaluates to 950.0000000000001; p99.9 is worse. | `rank = (int)Math.Ceiling((decimal)p * n / 100m)`, clamped to [1, n]. Test p95 of 1..1000 = 950, p99 = 990, p50 of 20 = 10th, p99.9 of 10,000 = 9,990th. |
| G2 | **Sequence wrap.** `seq` starts random; `seq < highest` with plain `<` is wrong across 0xFFFFFFFF → 0. | Always `SequenceArithmetic.IsLess(a, b) == (int)(b - a) > 0`; index = `seq - firstSeq` (uint subtraction). Test a run starting at 0xFFFFFFF0. |
| G3 | **ns precision in doubles.** Forward transit `R − t1` mixes two machines' monotonic clocks: values can be ~10¹⁴–10¹⁶ ns (different uptimes). A double holds ~15.9 digits; 10¹⁶ ns loses ~2 ns, and least-squares on raw values loses far more. | Subtract a base first: `t = t1 − t1₀` and `f = (R − t1) − f₀` as `long`, then convert to double ms. Same for every regression. |
| G4 | **The final J is not the headline** (M-6). A naïve `JitterSummary.Ms = j` reads the last 0.3 s. | Headline = mean of J over all updates + worst second; the M2 test guards it. |
| G5 | **Percentiles are never averaged** (CLAUDE.md). An hourly p95 from minute p95s is wrong. | Hourly/30-day percentiles only via `LogHistogram.Merge`; `IntervalAggregator.MergeToHour` merges histograms, takes min of mins, sums counts. |
| G6 | **Per-second intervals at 50 pps** have ~45 small probes — a "p99" is meaningless (M-11). | `SecondInterval` carries min / p50 / max, not p99. |
| G7 | **Duplicates and late echoes must not touch RTT stats** (M-4); the first copy wins. | `LatencyRaw.Duplicates` lists the extra copies only; `EchoSample.Status == Late` is excluded from `RttStats` and from jitter, counted in loss. |
| G8 | **"No echoes" is not 100 % loss** (M-5). | `LatencySummary.NoEchoes` when zero non-warm-up echoes arrived; `ReturnPathBlocked` when the responder bitmap shows everything received. PRP 04 words both; `LossSummary` still counts. |
| G9 | **Warm-up** (first 5 by seq) is excluded from every statistic, including loss denominators and episodes, but reported separately (M-1). | Analysers skip `IsWarmup`; `LatencySummary.WarmupSent/WarmupLost`. |
| G10 | **LogHistogram dense array is 23,552 buckets × 8 B = 188 KB.** Allocating one per minute per pair over 30 days of queries thrashes the GC. | Allocate counts lazily on first `Record`/`Merge`; `FromBytes` fills only non-empty buckets; queries merge into ONE accumulator. |
| G11 | **Throughput headline is not the mean of the per-second values** (M-13): the last second is partial. | Use `ThroughputDirectionRaw.BytesAfterOmit / SpanAfterOmitNs`, which the receiver measures on its own clock (PRP 10). p10/p90 use only complete non-omit seconds. |
| G12 | **Records holding arrays/lists are compared by reference.** | Tests use `BeEquivalentTo`; `LatencySummary.HistogramBytes` compared with `Equal` on the array. |
| G13 | **JSON storage of summaries** (PRP 05 writes `SummaryJson`): `LogHistogram` (a class with a private array) does not serialise sensibly; `ReadOnlyMemory<T>` does not either. | Summaries hold `byte[] HistogramBytes` (from `ToBytes`), never a `LogHistogram`; only raw inputs (`LatencyRaw`) use `ReadOnlyMemory<T>`. Summaries use only records, primitives, `PercentileValue`, `IReadOnlyList<T>`, enums, `DateTimeOffset`. |
| G15 | **`System.Text.Json` throws on `NaN`/`±Infinity`** unless `JsonNumberHandling.AllowNamedFloatingPointLiterals` is set; a summary holding ∞ (e.g. a stream ratio with an empty stream) makes `SummaryJson` fail at save time. | No summary field may hold NaN/∞: use null plus an explicit flag. `RunSummaryTests.JsonRoundTrip_AllSummaries` includes the empty-stream case. |
| G14 | **Memory at 24 h** (4.32 M probes × 48 B `EchoSample` ≈ 207 MB, plus a sorted `double[]` copy ≈ 35 MB per size class). | Accept for MVP (desktop PC, once at the end of a long run). Sort one class at a time and drop the copy before the next. Recorded for PRP 09 § 8 Q7. |

## 5. Implementation blueprint

### Contract additions (update `contracts.md` § 3.2 / § 3.3 first)
| Addition | Why |
| --- | --- |
| `BufferbloatGrade` moves from PRP 04 to PRP 03 (`Verdicts/BufferbloatGrade.cs`) | `LoadedLatencySummary` (03) carries "grade" per M-13.1; 03 runs before 04. |
| `LossEpisode` record (`Latency/LossEpisode.cs`) | `LossSummary.Bursts` needs a type (start/end UTC, probes, gap, direction). |
| `LevelShift` record (`Latency/LevelShift.cs`) | `LevelShiftDetector` needs a result type (from/to ms, at UTC). |
| `ThroughputDirectionRaw` record (`Throughput/ThroughputDirectionRaw.cs`) | The headline needs receiver-measured bytes and span after omit (G11), sender stats and the chosen rate. |
| `LatencyRaw` fields `FirstSeq`, `Duplicates`, `LateThresholdNs`, `TimeStepsNs`, `LocalPmtuCacheBytes`; loaded spans derived from `EchoSample.LoadDirection` instead of a list | Duplicates/reordering, the M-8 split, the "local PMTU cache says X" text need them. |
| Field names `RttStats.MinMs/P50Ms/AvgMs/P95Ms/P99Ms/MaxMs/PdvMs` | Consistent unit suffixes (contract wrote `P50, Avg, P95, P99`). |
| `JitterSummary.IpdvP1Ms/IpdvP99Ms` as `PercentileValue` | p99 needs 1,000 samples (M-3). |
| `DirectionalDelaySummary` flat Forward*/Reverse* members | Avoids a per-direction type. |

### Data model / contracts
```csharp
// Statistics/ITestAnalyzer.cs
public interface ITestAnalyzer<in TRaw, out TSummary> { TSummary Analyze(TRaw raw); }

// Statistics/PercentileValue.cs
public readonly record struct PercentileValue(double? Value, bool TooFewSamples)
{
    public static PercentileValue Of(double value) => new(value, false);
    public static PercentileValue TooFew { get; } = new(null, true);
    public static PercentileValue None { get; } = new(null, false);   // no samples at all
}

// Statistics/Percentiles.cs — M-2.1, M-3
public static class Percentiles
{
    public static int MinSamplesFor(double p);                 // q = max(p, 100 - p): q <= 90 -> 1; <= 95 -> 100; <= 99 -> 1,000; else 10,000
    public static double NearestRank(ReadOnlySpan<double> sorted, double p);  // throws on empty or p outside (0, 100]
    public static PercentileValue Gated(ReadOnlySpan<double> sorted, double p); // None if empty, TooFew below MinSamplesFor
}

// Statistics/LogHistogram.cs — M-2.2
public sealed class LogHistogram
{
    public const long MinValueUs = 1;
    public const long MaxValueUs = 3_600_000_000;
    public const int BucketCount = 23_552;                     // 2,048 exact + 21 x 1,024
    public long TotalCount { get; }
    public void Record(long valueUs);                          // clamped to [1, 3.6e9]
    public void Record(long valueUs, long count);
    public void Merge(LogHistogram other);
    public double? ValueAtPercentile(double p);                // nearest rank over cumulative counts; bucket midpoint; null if empty
    public PercentileValue GatedValueAtPercentile(double p);   // Percentiles.MinSamplesFor applied to TotalCount
    public byte[] ToBytes();                                   // LEB128: nonEmptyCount, then (index, count) ascending
    public static LogHistogram FromBytes(ReadOnlySpan<byte> bytes); // FormatException on bad index/order/zero count/trailing bytes
    public static int BucketIndex(long valueUs);               // public for tests
    public static double BucketMidpointUs(int index);
}

// Statistics/SequenceArithmetic.cs — M-4 (RFC 1982, 32-bit)
public static class SequenceArithmetic
{
    public static bool IsLess(uint a, uint b) => (int)(b - a) > 0;
    public static bool IsGreater(uint a, uint b) => IsLess(b, a);
    public static uint IndexOf(uint seq, uint firstSeq) => seq - firstSeq;
    public static uint Max(uint a, uint b) => IsLess(a, b) ? b : a;
}
```

```csharp
// Latency/LatencyRaw.cs — built by the runner (PRP 09) after Result
public sealed record LatencyRaw(
    ReadOnlyMemory<EchoSample> Samples,      // one per SENT seq, send order, Samples[0].Seq == FirstSeq; incl. warm-up
    uint FirstSeq,
    ReadOnlyMemory<byte> ReceivedBitmap,     // responder's, bit i (LSB-first) = FirstSeq + i received; empty = unavailable
    IReadOnlyList<uint> Duplicates,          // seqs of EXTRA copies (first copy is the sample), one entry per extra copy
    DateTimeOffset StartUtc,                 // wall label of Samples[0].SendNs
    long IntervalNs,                         // nominal send interval (20 ms at 50 pps)
    long LateThresholdNs,
    IReadOnlyList<long> TimeStepsNs,         // initiator monotonic ns of detected clock steps (PRP 12), split M-8
    int? LocalPmtuCacheBytes);               // from the OS when a large probe got WSAEMSGSIZE (PRP 09), else null

// Latency/LossEpisode.cs
public sealed record LossEpisode(DateTimeOffset StartUtc, DateTimeOffset EndUtc, int Probes, double GapMs, TestDirection? Direction);

// Latency/LossSummary.cs — one size class
public sealed record LossSummary(long Sent, long Received, long Lost, long Late, long Duplicates, long Reordered,
    long MaxReorderExtent, long InFlightAtStop, int Episodes, int LongestBurstProbes, double LongestGapMs,
    long? LostForward, long? LostReverse, IReadOnlyList<LossEpisode> Bursts)
{
    public long Denominator => Sent - InFlightAtStop;          // Sent already excludes warm-up
    public double? LossPercent { get; }                        // (Lost + Late) / Denominator x 100; null if Denominator == 0
    public double? ReorderedPercent { get; }                   // Reordered / Received x 100
}

// Latency/LossAnalyzer.cs — M-4, M-5
public static class LossAnalyzer
{
    public static LossSummary Analyze(LatencyRaw raw, SizeClass sizeClass);
}

// Latency/JitterSummary.cs
public sealed record JitterSummary(double? MeanMs, double? WorstSecondMs, double? MeanAbsIpdvMs,
    PercentileValue IpdvP1Ms, PercentileValue IpdvP99Ms, int Pairs);

// Latency/RttJitterEstimator.cs — M-6 (also used per direction by M-8 and live by PRP 09)
public static class RttJitterEstimator
{
    public static double Step(double j, double previousMs, double currentMs) => j + (Math.Abs(currentMs - previousMs) - j) / 16.0;
    // values in send order; sendNs same length; originNs = second 0
    public static JitterSummary Compute(ReadOnlySpan<long> sendNs, ReadOnlySpan<double> valuesMs, long originNs);
    public static double[] Series(ReadOnlySpan<double> valuesMs);  // J after each value; Series[0] = 0
}

// Latency/DirectionalDelaySummary.cs — M-8 (all ms; Variation >= 0)
public sealed record DirectionalDelaySummary(
    double? ForwardJitterMs, PercentileValue ForwardVariationP50Ms, PercentileValue ForwardVariationP95Ms,
    double? ForwardLargestRiseMs, DateTimeOffset? ForwardLargestRiseAtUtc,
    double? ReverseJitterMs, PercentileValue ReverseVariationP50Ms, PercentileValue ReverseVariationP95Ms,
    double? ReverseLargestRiseMs, DateTimeOffset? ReverseLargestRiseAtUtc,
    int Segments);                                            // 1 + time steps that split the fit

// Latency/DirectionalDelayAnalyzer.cs
public static class DirectionalDelayAnalyzer
{
    public const double RiseReportMs = 20;                    // M-8 provisional
    public static DirectionalDelaySummary? Analyze(LatencyRaw raw);  // small, received, non-late, non-warm-up probes with R; null if none have R
}

// Latency/RttStats.cs
public sealed record RttStats(double? MinMs, double? P50Ms, double? AvgMs, PercentileValue P95Ms, PercentileValue P99Ms,
    double? MaxMs, PercentileValue PdvMs, int Count, double? RawAvgMs);

// Latency/LevelShift.cs, LevelShiftDetector.cs — M-10
public sealed record LevelShift(double FromMs, double ToMs, DateTimeOffset AtUtc);
public static class LevelShiftDetector
{
    public static readonly TimeSpan MinRunLength = TimeSpan.FromMinutes(10);
    // perMinuteMinMs[i] = small-probe min RTT of minute i, null when the minute had no small echo
    public static LevelShift? Detect(IReadOnlyList<double?> perMinuteMinMs, DateTimeOffset startUtc);
}

// Latency/LatencySummary.cs
public sealed record LatencySummary(
    RttStats Small, RttStats? Large, LossSummary SmallLoss, LossSummary? LargeLoss,
    JitterSummary Jitter, DirectionalDelaySummary? Directional, byte[] HistogramBytes,
    int WarmupSent, int WarmupLost, int DiscardedSamples, int LargeSendFailures, int? LocalPmtuCacheBytes,
    bool NoEchoes, bool ReturnPathBlocked, bool MtuHint,
    bool LevelShiftEvaluated, LevelShift? LevelShift, DateTimeOffset FirstSendUtc, TimeSpan Duration);

// Latency/LatencyAnalyzer.cs
public sealed class LatencyAnalyzer : ITestAnalyzer<LatencyRaw, LatencySummary> { public LatencySummary Analyze(LatencyRaw raw); }

// Latency/SecondInterval.cs — M-11 on-demand per-second record (small probes for RTT; all classes for counts)
public sealed record SecondInterval(int Second, DateTimeOffset StartUtc, int Sent, int Received, int Lost,
    double? MinMs, double? P50Ms, double? MaxMs, double? JitterEndMs, double? JitterWorstMs, TestDirection? UnderLoad);

// Latency/MinuteRollup.cs — M-11/M-22; Resolution decides minute vs hour row (Rollups.Resolution, PRP 05)
public sealed record MinuteRollup(DeviceId PeerId, DateTimeOffset MinuteUtc, int Sent, int Received,
    int? LostForward, int? LostReverse, long? MinUs, byte[] HistogramBytes, long? JitterMeanUs,
    int LongestGapMs, bool UnderLoad, string? Label, bool IsHourly);

// Latency/IntervalAggregator.cs
public static class IntervalAggregator
{
    public static IReadOnlyList<SecondInterval> PerSecond(LatencyRaw raw);          // stored runs, charts
    public static SecondInterval Second(int second, DateTimeOffset startUtc, ReadOnlySpan<EchoSample> sentInSecond,
        double? jitterEndMs, double? jitterWorstMs);                                 // live (PRP 09 keeps J with RttJitterEstimator.Step)
    public static IReadOnlyList<double?> PerMinuteMinMs(LatencyRaw raw);            // LevelShiftDetector input
    public static MinuteRollup Minute(DeviceId peerId, DateTimeOffset minuteUtc, ReadOnlySpan<EchoSample> sentInMinute,
        int? lostForward, int? lostReverse, bool underLoad, string? label);         // monitoring (PRP 14)
    public static MinuteRollup MergeToHour(IReadOnlyList<MinuteRollup> minutes);   // G5: merge histograms, never average percentiles
}

// Latency/ConnectTimeSummary.cs, ConnectTimeAnalyzer.cs — M-12
public sealed record ConnectTimeSummary(int Attempts, int Completed, double? MinMs, double? P50Ms, PercentileValue P95Ms,
    double? MaxMs, int Refused, int TimedOut, int Reset, int SynRetransmitted)
{
    public int Failures => Refused + TimedOut + Reset;
}
public static class ConnectTimeAnalyzer
{
    public static bool IsSynRetransmitted(long durationNs, TimeSpan initialRto);   // duration >= InitialRto; the runner sets ConnectAttempt.SynRetransmitted with it
    public static ConnectTimeSummary Analyze(ReadOnlySpan<ConnectAttempt> attempts); // stats over Connected && !SynRetransmitted
}
```

```csharp
// Throughput/ThroughputDirectionRaw.cs
public sealed record ThroughputDirectionRaw(TestDirection Direction, int RateMbps, TimeSpan GrantedDuration,
    IReadOnlyList<ThroughputInterval> Intervals,            // receiver side, incl. omit seconds (IsOmit)
    long BytesAfterOmit, long SpanAfterOmitNs,              // receiver clock: omit boundary -> last byte or granted end
    IReadOnlyList<StreamTcpStats> SenderStats,              // empty when SIO_TCP_INFO unavailable
    string AutoTuningLevel);                                // ITcpSettingsInfo on the receiver

// Throughput/DirectionThroughput.cs
public sealed record DirectionThroughput(TestDirection Direction, double GoodputMbps, double? P10Mbps, double? P90Mbps,
    IReadOnlyList<double> StreamMbps, IReadOnlyList<StreamTcpStats> StreamStats, double? RetransmitPct,
    double? SmoothedRttMs, string? CongestionControl, double? PercentOfLinkSpeed, double? StreamRatio,
    int RateMbps, bool ReachedRate, bool WindowLimited, bool AnyStreamEmpty);

// Throughput/ThroughputSummary.cs
public sealed record ThroughputSummary(DirectionThroughput? Forward, DirectionThroughput? Reverse);

// Throughput/ThroughputAnalyzer.cs — M-13
public static class ThroughputAnalyzer
{
    public const double ReachedRateFraction = 0.95;           // M-17 ThroughputReachedRate
    public const double WindowLimitedFraction = 0.9;
    public const double EcmpRatio = 2.0;
    public static ThroughputSummary Analyze(ThroughputDirectionRaw? forward, ThroughputDirectionRaw? reverse, int? linkSpeedMbps);
    public static DirectionThroughput AnalyzeDirection(ThroughputDirectionRaw raw, int? linkSpeedMbps);
    public static int SuggestStreams(int rateMbps, double rttMs, string autoTuningLevel, int cap);
}

// Verdicts/BufferbloatGrade.cs (moved from 04)
public enum BufferbloatGrade { Good, Fair, Poor }

// Throughput/LoadedLatencySummary.cs — M-13.1
public sealed record LoadedLatencySummary(double? IdleP50Ms, PercentileValue IdleP95Ms,
    double? ForwardLoadedP50Ms, PercentileValue ForwardLoadedP95Ms, double? ForwardIncreaseMs, BufferbloatGrade? ForwardGrade, LossSummary? ForwardLoss,
    double? ReverseLoadedP50Ms, PercentileValue ReverseLoadedP95Ms, double? ReverseIncreaseMs, BufferbloatGrade? ReverseGrade, LossSummary? ReverseLoss,
    double? AfterLoadP50Ms, int Dscp)
{
    public const double FairFromMs = 30, PoorAboveMs = 200;
    public static BufferbloatGrade Grade(double increaseMs); // < 30 Good; 30..200 Fair; > 200 Poor
    public static LoadedLatencySummary Compute(LatencySummary idle, LatencyRaw? loadedForward, LatencyRaw? loadedReverse, LatencySummary? afterLoad);
}

// Mtu/MtuSummary.cs, MtuAnalyzer.cs — M-14
public sealed record MtuSummary(IpVersion Family, int? ForwardPathMtu, int? ReversePathMtu,
    int? ForwardLargestPayload, int? ReverseLargestPayload, int? LocalPmtuCacheBytes,
    bool? FragmentsPass, bool? IcmpReturnedForward, bool? IcmpReturnedReverse)
{
    public int? SmallerPathMtu { get; }                       // min of the two when both known
    public int? OverheadGuessBytes { get; }                   // 1500 - SmallerPathMtu when < 1500
    public bool BothPassLargeProbe { get; }                   // both >= EchoLargePayloadBytes + overhead (1,328 on IPv4)
}
public static class MtuAnalyzer
{
    public static MtuSummary Analyze(IReadOnlyList<MtuProbeResult> results, IpVersion family, int? osReportedPmtuBytes);
}

// Runs/RunSummary.cs (MODIFY, PRP 02's shell)
public sealed record RunSummary
{
    public static RunSummary Empty { get; } = new();
    public LatencySummary? Latency { get; init; }
    public ConnectTimeSummary? Connect { get; init; }
    public ThroughputSummary? Throughput { get; init; }
    public LoadedLatencySummary? UnderLoad { get; init; }
    public MtuSummary? Mtu { get; init; }
    // PRP 13 adds: HostMetricsSummary? Host
}
```

### Rules — exact definitions (cite the M-id in an XML comment on each method)

**Percentiles (M-2.1, M-3).** `rank = ⌈p × N / 100⌉` in decimal, clamped [1, N]; value = sorted[rank − 1].
`MinSamplesFor`: by q = max(p, 100 − p): q ≤ 90 → 1; ≤ 95 → 100; ≤ 99 → 1,000; ≤ 99.9 → 10,000 (p5/p95 band
on link detail gated like p95). `Gated` returns `None` for N = 0, `TooFew` for N < min.

**LogHistogram (M-2.2).** `v` clamped. `v < 2048` → index v (index 0 unused because v ≥ 1). Otherwise
`m = Log2(v) − 10` (≥ 1), `sub = v >> m` (1024..2047), index = `2048 + (m − 1) × 1024 + (sub − 1024)`.
Lower bound of index i ≥ 2048: `m = (i − 2048) / 1024 + 1`, `sub = (i − 2048) % 1024 + 1024`, lower = `sub << m`,
width = `1 << m`. Reported value = lower + width / 2 (exact buckets: v + 0.5, per M-2.2 "lower bound + half its
width"). Percentile: walk cumulative counts to rank `⌈p × total / 100⌉`. `ToBytes` → `[varint nonEmpty]` then
`[varint index][varint count]` ascending; empty histogram → single byte 0x00.

**Loss (M-4, M-5).** Consider samples of the requested `SizeClass`, not warm-up.
- `Sent` = count; `InFlightAtStop` = status InFlightAtStop; `Late` = status Late; `Lost` = status Lost;
  `Received` = status Received; `SendFailedMessageSize` counts neither lost nor sent-to-network: exclude from `Sent`
  and count in `LatencySummary.LargeSendFailures` (M-9: "a finding, not loss").
- `Duplicates` = entries of `raw.Duplicates` whose sample is this class and not warm-up.
- Reordering: received samples of the class sorted by `ReceiveNs` (stable, ties by index); walking them, an echo with
  `IsLess(seq, highestSoFar)` is reordered, extent = `highestSoFar − seq` (uint); count + max extent.
- Direction (bitmap present): for each Lost sample, bit (seq − FirstSeq) clear → forward lost; set → reverse lost.
  Late and in-flight are not attributed. Bitmap absent → `LostForward/LostReverse` null.
- Episodes: walk the class's samples in index order, skipping in-flight; a maximal run of Lost/Late samples is an
  episode. `Probes` = run length; gap = `SendNs(next received sample of the class after the run) − SendNs(first lost)`;
  if the run reaches the end, gap = `SendNs(last lost) − SendNs(first lost) + IntervalNs × LargeEvery-aware step`
  (use the class's own nominal spacing: the median of successive SendNs differences of that class). Direction = Forward
  when every probe is forward-lost, Reverse when every one is reverse-lost, else null. `Bursts` = episodes with gap ≥ 1 s,
  start = `StartUtc + (SendNs(first) − SendNs₀)`, end = start + gap.
- Worked check: 2,900 small probes at 20 ms, one lost → `Lost 1`, `Episodes 1`, `LongestGapMs 20` (M-5).

**Jitter (M-6).** Values = small, Received, non-warm-up network RTTs (ms) in send order (duplicates are already
excluded by construction; late excluded by status). `Series`: J₀ = 0, Jᵢ = Step(Jᵢ₋₁, vᵢ₋₁, vᵢ). Mean = average of
J₁…J_{n−1} (n − 1 values; M-6 example: 3 values for 4 RTTs). Worst second = max over seconds
`⌊(sendNsᵢ − originNs) / 1e9⌋` of the largest Jᵢ whose sample falls in that second. Mean |IPDV| over the same pairs;
signed IPDV `vᵢ − vᵢ₋₁` sorted, p1/p99 gated. n < 2 → all null, `Pairs = 0`.

**PDV (M-7).** `Small.PdvMs = Gated(p99) − Min` — TooFew below 1,000 small samples.

**Directional (M-8).** Per probe (small, Received, non-warm-up, has `ResponderReceiveNs` and `TurnaroundNs`):
`fᵢ = R − t1`, `rᵢ = t4 − (R + turnaround)` (long), rebased (G3). Segments split at each `TimeStepsNs` value (a step
at time s belongs to the later segment). Per segment and direction: 10 s windows by t1; each window's minimum
(point = that sample's t, value); least squares through the minima (single window → slope 0); then
`shift = max(0, max_w(line(t_w) − min_w))`, `line −= shift`; `vᵢ = max(0, transitᵢ − line(tᵢ))`. Jitter per direction
= mean J of `RttJitterEstimator` over successive transits (offset cancels). Variation p50/p95 gated over all vᵢ.
Rise: bins = 1 minute (10 s when the run is < 2 min); per bin median v; baseline = lowest median; rise = median −
baseline; largest rise and the bin's start UTC; reported (non-null) only when ≥ `RiseReportMs`. (The "other direction
steady when < ¼" sentence is PRP 04's.)

**Latency summary (M-1, M-9).** Discard Received small/large samples whose `NetworkRttNs < 0`; count them in
`DiscardedSamples` (feeds the "impossible numbers" badge, PRP 04). `Small` and `Large` `RttStats` from the class's
Received network RTTs (ms, sorted once per class): min, p50 (ungated), avg, p95/p99 gated, max, PDV, count, raw avg of
`RawRttNs`. `Large`/`LargeLoss` null when no large probe was sent. `HistogramBytes` = small network RTTs in µs.
`WarmupSent`/`WarmupLost` over `IsWarmup`. `NoEchoes` = zero non-warm-up Received or Late of either class.
`ReturnPathBlocked` = `NoEchoes` ∧ bitmap present ∧ every non-warm-up sent seq bit set. `MtuHint` (M-9) =
`LargeSendFailures > 0` ∨ (large loss % ≥ 2 ∧ large lost ≥ 3 ∧ small loss % < 0.5).
`LevelShiftEvaluated` = `Duration ≥ 10 min`; then `LevelShift = Detect(PerMinuteMinMs(raw), FirstSendUtc)`.
`Duration` = last SendNs − first SendNs.

**Level shift (M-10).** Needs ≥ 10 minutes. Baseline = median of minutes 0–4 (all non-null, else no detection).
For m = 5 …: if all of minutes m..m+4 are non-null and each differs from baseline by > 20 % in the same direction →
`LevelShift(baseline, median(m..m+4), startUtc + m min)`; return the first. None → null.

**Intervals (M-11).** Second index by SendNs from `Samples[0].SendNs`. Counts over non-warm-up, non-in-flight samples
of both classes (Late counts as lost; `SendFailedMessageSize` excluded); RTT min/p50/max over small Received.
`JitterEndMs`/`JitterWorstMs` from the small-probe J series. `UnderLoad` = the `LoadDirection` of any sample in the
second. `Minute`: Sent/Received over the minute's samples (monitoring sends small only), `MinUs`, histogram in µs,
`JitterMeanUs` = mean J within the minute (J continues from the minute's own first pair), `LongestGapMs` from
`LossAnalyzer`'s episode rule applied to the minute. `MergeToHour`: sums, min of mins, merged histogram, jitter mean
weighted by received, max gap, `UnderLoad` = any, `Label` = first non-null, `IsHourly = true`, `MinuteUtc` = hour start.

**Connect time (M-12).** Stats over `Connected ∧ ¬SynRetransmitted` durations (ms): min, p50, p95 gated (10 attempts
→ TooFew), max. Failures counted by outcome. `SynRetransmitted` = flagged count (still `Completed`).

**Throughput (M-13).** Goodput = `BytesAfterOmit × 8 / SpanAfterOmitNs × 1e3` Mbit/s (bits/ns × 1e3 = Mbit/s).
p10/p90 over Mbit/s of non-omit intervals except a final partial second (the last interval whose `Second` equals
`⌈omit + granted⌉ − 1` is dropped when `SpanAfterOmitNs` ends inside it). Per-stream Mbit/s = stream bytes after omit
× 8 / span. `StreamRatio` = max/min stream bytes after omit; when a stream received nothing after omit, `StreamRatio` = null
and `AnyStreamEmpty` = true (PRP 04 treats either > 2 or `AnyStreamEmpty` as ECMP; never store ∞ — G15). Retransmit % = Σ retransmitted / Σ sent × 100 (null without
stats); smoothed RTT = median of stream `RttUs`/1000; congestion control = the most common string.
`PercentOfLinkSpeed` = goodput / link × 100 when link set. `ReachedRate` = goodput ≥ 0.95 × rate. `WindowLimited` =
(goodput < 0.9 × rate ∧ more than half of streams have `streamMbps ≥ 0.9 × cwnd × 8 / RTT`) ∨ auto-tuning
`disabled`/`restricted` (case-insensitive) ∧ goodput < 0.9 × rate. `SuggestStreams` = clamp(⌈(rate_bps / 8) × RTT_s / W⌉,
1, cap), W = 16 MiB for `normal`, else 4 MiB.

**Under load (M-13.1).** Idle = `idle.Small` p50/p95 (the Latency phase). Loaded per direction = `LatencyAnalyzer`
over the loaded raw with samples whose SendNs falls in the omit seconds removed (first `Omit` of the direction:
`LoadDirection` set ∧ SendNs < first loaded SendNs + 2 s), small probes. Increase = loaded p50 − idle p50; grade by
`Grade`. Loss = the loaded `SmallLoss`. `AfterLoadP50Ms` = afterLoad?.Small.P50Ms. `Dscp` = 0 (the queue measured:
"best effort (DSCP 0)" text is PRP 04's).

**MTU (M-14).** Per direction (ignore `NoDf` probes): a size passes when any try is `Acked`. Largest passing payload →
path MTU = payload + 28 (IPv4) / + 48 (IPv6); none passes → null. ICMP returned (per direction) = some lost size is
followed (later try order) by a `LocalMessageSize` result at or below it; else, when any size failed, false
(blackholed); when nothing failed, null. `LocalPmtuCacheBytes` = `osReportedPmtuBytes` ?? (smallest locally refused
payload − 1 + overhead) when any `LocalMessageSize`. `FragmentsPass` from the `NoDf` probe(s): any acked → true, sent
but none acked → false, none sent → null. Check: forward largest 1,372 → `ForwardPathMtu` 1,400, overhead guess 100.

### Task list — in order
1. **MODIFY** `PRPs/ai_docs/contracts.md` — apply *Contract additions* (move `BufferbloatGrade` to 03, add
   `LossEpisode`, `LevelShift`, `ThroughputDirectionRaw`, field names). Record under *Deviations*.
2. **CREATE** `Statistics/ITestAnalyzer.cs`, `PercentileValue.cs`, `Percentiles.cs`, `SequenceArithmetic.cs`, `LogHistogram.cs`.
3. **CREATE** `Latency/LatencyRaw.cs`, `LossEpisode.cs`, `LossSummary.cs`, `LossAnalyzer.cs`.
4. **CREATE** `Latency/JitterSummary.cs`, `RttJitterEstimator.cs`.
5. **CREATE** `Latency/DirectionalDelaySummary.cs`, `DirectionalDelayAnalyzer.cs`.
6. **CREATE** `Latency/RttStats.cs`, `LevelShift.cs`, `LevelShiftDetector.cs`, `SecondInterval.cs`, `MinuteRollup.cs`,
   `IntervalAggregator.cs`, `LatencySummary.cs`, `LatencyAnalyzer.cs`.
7. **CREATE** `Latency/ConnectTimeSummary.cs`, `ConnectTimeAnalyzer.cs`.
8. **CREATE** `Verdicts/BufferbloatGrade.cs`; `Throughput/ThroughputDirectionRaw.cs`, `DirectionThroughput.cs`,
   `ThroughputSummary.cs`, `ThroughputAnalyzer.cs`, `LoadedLatencySummary.cs`.
9. **CREATE** `Mtu/MtuSummary.cs`, `MtuAnalyzer.cs`.
10. **MODIFY** `Runs/RunSummary.cs` — add the five init properties (find `public static RunSummary Empty`, add below).
11. **CREATE** `tests/NetworkTester.Domain.Tests/Support/EchoSamples.cs` — an `internal` builder: `Steady(int count,
    double rttMs, long intervalNs = 20_000_000, uint firstSeq = 1000)`, `.Lose(params int[] indexes)`, `.Late(...)`,
    `.InFlight(...)`, `.Large(every: 10)`, `.Warmup(5)`, `.WithResponderTimes(offsetNs, driftPpm)`, `.Build()` →
    `LatencyRaw`. All tests below use it; it never touches a clock.
12. **CREATE** the tests in § 6. Run `dotnet format` fix once, then the three validation commands.

### Pseudocode for the non-obvious parts
```csharp
// Lower-envelope fit for one segment and direction (M-8); t and x are rebased doubles in ms (G3)
static (double Slope, double Intercept) LowerEnvelope(ReadOnlySpan<double> t, ReadOnlySpan<double> x, double windowMs = 10_000)
{
    var minima = new List<(double T, double X)>();
    // walk windows [k*windowMs, (k+1)*windowMs) over t (t is ascending); keep the argmin point of each non-empty window
    ...
    if (minima.Count == 1) return (0, minima[0].X);
    var (slope, intercept) = LeastSquares(minima);
    var shift = 0.0;
    foreach (var (wt, wx) in minima) shift = Math.Max(shift, slope * wt + intercept - wx);
    return (slope, intercept - shift);
}
// v_i = Math.Max(0, x[i] - (slope * t[i] + intercept))

// Worst-second jitter (M-6)
var j = 0.0; var worst = 0.0; var currentSecond = -1L; var secondMax = 0.0; var sum = 0.0;
for (var i = 1; i < values.Length; i++)
{
    j = Step(j, values[i - 1], values[i]); sum += j;
    var s = (sendNs[i] - originNs) / 1_000_000_000L;
    if (s != currentSecond) { worst = Math.Max(worst, secondMax); secondMax = 0; currentSecond = s; }
    secondMax = Math.Max(secondMax, j);
}
worst = Math.Max(worst, secondMax);
var mean = sum / (values.Length - 1);
```

### Integration points
| Concern | Change |
| --- | --- |
| DI | none (`LatencyAnalyzer` is new-ed by PRP 08's coordinator or registered by it as `ITestAnalyzer<LatencyRaw, LatencySummary>` singleton — 08 decides) |
| Runners (09–11) | build `LatencyRaw` / `ConnectAttempt[]` / `ThroughputDirectionRaw` / `MtuProbeResult` lists; call `ConnectTimeAnalyzer.IsSynRetransmitted`; live seconds via `IntervalAggregator.Second` + `RttJitterEstimator.Step` |
| Monitoring (14) | `IntervalAggregator.Minute` each minute, `MergeToHour` at retention time, `LogHistogram.FromBytes` + `Merge` for history percentiles |
| Storage (05) | `RunSummary` serialised as JSON (G13); `MinuteRollup.HistogramBytes` ↔ `Rollups.Histogram` BLOB; `IsHourly` ↔ `Resolution` |
| Verdicts (04) | reads `LatencySummary`, `DirectionalDelaySummary`, `LoadedLatencySummary`, `ThroughputSummary`, `MtuSummary`, `ConnectTimeSummary` |

## 6. Validation loop

### Level 1 — build & style
```bash
dotnet build NetworkTester.sln -warnaserror
dotnet format NetworkTester.sln --verify-no-changes
```

### Level 2 — unit tests (`tests/NetworkTester.Domain.Tests/<Folder>/<Type>Tests.cs`; no Timing trait — nothing here touches a clock)
| Test | Asserts |
| --- | --- |
| `PercentilesTests.NearestRank_1000Values_P95IsX950_P99IsX990_P50IsX500` | M-2.1 worked example (G1) |
| `PercentilesTests.NearestRank_EvenCount_P50IsLowerMiddle` | N = 20 → x₁₀ |
| `PercentilesTests.NearestRank_P999Of10000_IsX9990` | decimal rank |
| `PercentilesTests.Gated_99Samples_P95TooFew_100Samples_P95Valued` | M-3 |
| `PercentilesTests.Gated_Empty_IsNone` | not TooFew |
| `PercentilesTests.MinSamplesFor_TableOfM3` | 50 → 1, 95 → 100, 99 → 1,000, 99.9 → 10,000, 5 → 100 |
| `LogHistogramTests.BucketIndex_ExactBelow2048_AndContinuousAbove` | 2047 → 2047, 2048 → 2048, 4095 → 3071, 4096 → 3072 |
| `LogHistogramTests.ValueAtPercentile_WithinPointOnePercent` | 100k random values 1 µs..10 s: every p in {50, 95, 99} within 0.1 % of exact nearest rank |
| `LogHistogramTests.Merge_EqualsRecordingAll` | merge of 60 minute histograms == one histogram of all values (byte-identical `ToBytes`) |
| `LogHistogramTests.HourlyP95_FromMergedMinutes_NotAverageOfMinuteP95s` | constructed case where they differ (G5) |
| `LogHistogramTests.ToBytes_GoldenBytes` | {1×3, 2048×1} → exact byte array |
| `LogHistogramTests.FromBytes_TruncatedOrDescending_ThrowsFormatException` | hostile bytes |
| `LogHistogramTests.Record_ClampsZeroAndHuge` | 0 → 1 µs, 10¹⁰ → max bucket |
| `SequenceArithmeticTests.IsLess_AcrossWrap` | 0xFFFFFFFF < 0x00000001 |
| `SequenceArithmeticTests.IndexOf_AcrossWrap` | firstSeq 0xFFFFFFF0, seq 0x5 → 21 |
| `LossAnalyzerTests.AllLost_LossIs100Percent_OneEpisode` | LossPercent 100, `NoEchoes` set by `LatencyAnalyzer` (separate test) |
| `LossAnalyzerTests.ZeroSamples_DenominatorZero_LossNull` | |
| `LossAnalyzerTests.OneLostOf2900At20ms_GapIs20ms` | M-5 example |
| `LossAnalyzerTests.WarmupLoss_ExcludedFromLossAndEpisodes` | 5 warm-up, 1 lost among them |
| `LossAnalyzerTests.Late_CountsAsLossNotReceived` | |
| `LossAnalyzerTests.InFlightAtStop_ExcludedFromDenominator` | 100 sent, 3 in flight, 1 lost → 1 of 97 |
| `LossAnalyzerTests.DuplicateFirstPacket_CountedOnce_NotInRtt` | `Duplicates` 1; RTT count unchanged |
| `LossAnalyzerTests.Reorder_CountAndMaxExtent` | arrival order 1,2,5,3,4,6 → 2 reordered, extent 2 |
| `LossAnalyzerTests.SeqWrap_NoFalseReorder` | run starting at 0xFFFFFFF0 in order → 0 reordered |
| `LossAnalyzerTests.Bitmap_SplitsForwardAndReverse` | lost with bit clear → forward; bit set → reverse |
| `LossAnalyzerTests.Episode_AllForward_HasForwardDirection` / `MixedEpisode_DirectionNull` | |
| `LossAnalyzerTests.ThreeSecondOutage_IsBurstWithWallClockTimes` | 150 consecutive lost at 20 ms → burst ≥ 1 s, start/end from `StartUtc` |
| `LossAnalyzerTests.LargeClass_CountedSeparately` | every 10th large; large losses not in small summary |
| `RttJitterEstimatorTests.WorkedExample_10_12_11_15` | Series 0, 0.125, 0.1797, 0.4185; mean 0.241; worst 0.4185 (M-6) |
| `RttJitterEstimatorTests.SpikeInLastSecondOnly_WorstShowsIt_MeanDoesNot` | 60 s at 50 pps steady 10 ms ± 0.05, last second alternating 10/40 ms: worst ≥ 5 ms, mean ≤ 1 ms (review M2) |
| `RttJitterEstimatorTests.FinalJIsNotTheHeadline` | a run ending in a spike: `MeanMs` ≠ final J |
| `RttJitterEstimatorTests.OneValue_AllNull` | |
| `RttJitterEstimatorTests.IpdvP99_Below1000Pairs_TooFew` | |
| `DirectionalDelayAnalyzerTests.ConstantOffsetAndDrift_VariationNearZero` | offset 10¹⁴ ns, drift 50 ppm, constant delay → p95 variation < 0.01 ms (G3) |
| `DirectionalDelayAnalyzerTests.ReverseRise40msAtMinute3_ForwardSteady` | rise ≈ 40 ms at minute 3's UTC, forward rise < 20 → null |
| `DirectionalDelayAnalyzerTests.TimeStep_SplitsFit_NoFalseRise` | a 500 ms step in R at minute 2 with `TimeStepsNs` set → no rise ≥ 20 ms; `Segments` 2 |
| `DirectionalDelayAnalyzerTests.NoResponderTimes_ReturnsNull` | |
| `DirectionalDelayAnalyzerTests.ShortRun_UsesTenSecondBins` | 60 s run |
| `LatencyAnalyzerTests.HeadlineUsesSmallProbesOnly` | large probes +5 ms serialisation do not change `Small.P50Ms`/PDV/jitter (M-9) |
| `LatencyAnalyzerTests.QuickCheckDefaults_P99AndPdvValued` | 1,500 probes, every 10th large, 5 warm-up → ≥ 1,000 small → P99 and PDV not TooFew (M-3 / review S1) |
| `LatencyAnalyzerTests.NegativeNetworkRtt_DiscardedAndCounted` | |
| `LatencyAnalyzerTests.NoEchoesAtAll_NoEchoesTrue_NotJust100PercentLoss` | |
| `LatencyAnalyzerTests.ResponderGotAll_InitiatorNothing_ReturnPathBlocked` | |
| `LatencyAnalyzerTests.MtuHint_LargeLost3Of30_SmallFine` / `MtuHint_SendFailedMessageSize` / `NoMtuHint_WhenSmallAlsoLossy` | M-9 rule |
| `LatencyAnalyzerTests.Warmup_ReportedSeparately` | "5 probes, 1 lost" numbers |
| `LatencyAnalyzerTests.ShortRun_LevelShiftNotEvaluated` | 1 min → false |
| `LevelShiftDetectorTests.StepFrom12To19AtMinute31_Reported` | 60 minutes: 12 ms for 31 min, then 19 ms → from 12, to 19, at minute 31 |
| `LevelShiftDetectorTests.TwentyPercentNotHeldFiveMinutes_NoStep` | 4-minute excursion → null |
| `LevelShiftDetectorTests.MissingMinute_BreaksWindow` | |
| `IntervalAggregatorTests.PerSecond_MinP50MaxNotP99` | 50 pps second |
| `IntervalAggregatorTests.PerSecond_LostTickCountsLate` | |
| `IntervalAggregatorTests.PerSecond_UnderLoadFlagFromLoadDirection` | |
| `IntervalAggregatorTests.Second_LiveEqualsBatch` | live `Second(...)` with J from `Step` == `PerSecond` for each second |
| `IntervalAggregatorTests.Minute_SplitsLostForwardReverse_KeepsHistogram` | review S9 |
| `IntervalAggregatorTests.MergeToHour_MergesHistogram_MinOfMins_SumCounts` | G5 |
| `ConnectTimeAnalyzerTests.TenAttempts_P95TooFew_MinP50MaxValued` | M-12 |
| `ConnectTimeAnalyzerTests.SynRetransmitted_ExcludedFromStats_StillCompleted` | 3.1 s attempt with RTO 3 s |
| `ConnectTimeAnalyzerTests.FailuresCountedByKind` | 1 refused, 1 timed out |
| `ThroughputAnalyzerTests.Goodput_IsBytesAfterOmitOverSpan_NotMeanOfSeconds` | partial last second (G11) |
| `ThroughputAnalyzerTests.P10P90_ExcludeOmitAndPartialSecond` | |
| `ThroughputAnalyzerTests.StreamRatio_FastestOverSlowest` | 4 streams 100/100/100/40 → 2.5 |
| `ThroughputAnalyzerTests.ReachedRate_At95Percent` | 380 of 400 → true; 379 → false |
| `ThroughputAnalyzerTests.WindowLimited_CwndOverRttMatchesGoodput` | cwnd 256 KiB, RTT 40 ms → ~52 Mbit/s cap per stream |
| `ThroughputAnalyzerTests.WindowLimited_AutoTuningDisabled` | |
| `ThroughputAnalyzerTests.NoSenderStats_RetransmitAndRttNull` | |
| `ThroughputAnalyzerTests.PercentOfLinkSpeed_OnlyWhenLinkSet` | |
| `ThroughputAnalyzerTests.SuggestStreams_BdpFormula` | 400 Mbit/s, 40 ms, normal → 1; 4 MiB window → 1 … and a 1 Gbit/s 200 ms case → clamps at cap |
| `LoadedLatencySummaryTests.Grade_Boundaries` | 29.9 Good, 30 Fair, 200 Fair, 200.1 Poor |
| `LoadedLatencySummaryTests.Compute_IncreasePerDirection_OmitExcluded` | idle 12.4, loaded 18.6 → +6.2; omit-second samples at 300 ms do not count |
| `MtuAnalyzerTests.Largest1372_PathMtu1400_Overhead100` | M-14 example |
| `MtuAnalyzerTests.IPv6_Adds48` | |
| `MtuAnalyzerTests.LocalMessageSizeAfterLoss_IcmpReturned` / `LossWithoutLocalError_Blackholed` | |
| `MtuAnalyzerTests.AsymmetricDirections` | forward 1,400, reverse 1,500 → smaller 1,400 |
| `MtuAnalyzerTests.FloorFails_PathMtuNull` | |
| `MtuAnalyzerTests.NoDfProbe_SetsFragmentsPass` | |
| `MtuAnalyzerTests.BothPassLargeProbe_At1328` | 1,328 → true; 1,327 → false |
| `RunSummaryTests.JsonRoundTrip_AllSummaries` | `System.Text.Json` (reflection) round-trip of a fully populated `RunSummary`; `BeEquivalentTo` (G13) |

```bash
dotnet test tests/NetworkTester.Domain.Tests/NetworkTester.Domain.Tests.csproj -c Release
dotnet test NetworkTester.sln -c Release
```

### Level 3 — run it
No UI. Manual checks:
- [x] Run `LatencyAnalyzerTests` and `RttJitterEstimatorTests` with `--logger "console;verbosity=detailed"` and read the
      M2 test's printed mean / worst values: the worst second is several ms, the mean is near the steady value.
- [x] Time `LatencyAnalyzer.Analyze` over a synthetic 1 h, 50 pps run (180,000 samples) in a throwaway test run
      locally (not committed): it finishes well under a second in Release.
- [x] `ArchitectureTests` still green (Domain references nothing).

## 7. Anti-patterns

- ❌ Don't interpolate percentiles, average percentiles, or compute an hourly p95 from minute p95s.
- ❌ Don't feed large probes, warm-up, duplicates, late echoes or discarded samples into the headline RTT, jitter or PDV.
- ❌ Don't report the final J as "jitter".
- ❌ Don't compare sequence numbers with `<`/`>`; use `SequenceArithmetic`.
- ❌ Don't regress on raw nanosecond values in `double`; rebase first.
- ❌ Don't write user sentences here ("Not good for calls…", "Loss burst…") — numbers only; PRP 04 owns wording.
- ❌ Don't read a clock (`DateTime`, `Stopwatch`, `TimeProvider`) in an analyser; time comes in the raw data.
- ❌ Don't store a `LogHistogram` object in a summary; store its bytes.
- ❌ Don't re-type 3 s, 2 s omit, 548/1232, 1472/1452, 28/48 — read `NetworkTesterDefaults`.

## 8. Open questions

| # | Question | Blocking? | Default if unanswered |
| --- | --- | --- | --- |
| 1 | Minimum samples for p5/p10/p90 (M-3 only lists the upper tail) | no | Symmetric: p5 like p95; p10/p90 ungated |
| 2 | Episodes and gaps for the small class when a large probe sits between two small ones | no | Per class: consecutive small probes by index; gap measured to the next received probe of the same class |
| 3 | Exact buckets report "v + 0.5 µs" (literal M-2.2 rule) | no | Follow M-2.2 literally; 0.5 µs is far below display precision (0.1 ms) |
| 4 | Which per-direction jitter statistic the Calls verdict judges (M-8 / M-15) | no | Mean J over successive transits (same definition as the RTT headline) |
| 5 | Report more than the first level shift in a run | no | First only (MVP); the raw data keeps the rest |
| 6 | Loss confidence bound (review S2) and "too late for a call" (S3) | no | Not MVP; not computed |
| 7 | Stream ratio when a stream received nothing after omit | no | `StreamRatio` null + `AnyStreamEmpty` → ECMP badge (PRP 04) |

## Deviations

Built 2026-11-28 in one pass; all three validation commands pass (Domain.Tests 316 passed after the fixer pass).

1. **Contract additions applied** (`contracts.md` § 3.2, task 1): rows added for `LossEpisode`, `LevelShift`,
   `ThroughputDirectionRaw`; rows rewritten with the final members of `LossSummary`, `JitterSummary` (`IpdvP1Ms` /
   `IpdvP99Ms` as `PercentileValue`, `Pairs`), `DirectionalDelaySummary` (flat Forward*/Reverse*), `LatencyRaw`,
   `LatencySummary`, `RttStats` (`MinMs/P50Ms/AvgMs/P95Ms/P99Ms/MaxMs/PdvMs`), `SecondInterval`, `MinuteRollup`,
   `ConnectTimeSummary`, `DirectionThroughput`, `LoadedLatencySummary`, `MtuSummary`. `BufferbloatGrade` was already
   listed under 03.
2. **`MinuteRollup.IsHourly` vs PRP 05's `Resolution`.** contracts.md said 05 adds `RollupResolution Resolution`;
   this PRP's signature has `bool IsHourly` (set by `MergeToHour`). Kept `IsHourly` and noted in the contract row that
   05 maps or replaces it with `Resolution`. `RollupResolution` was not created (owner 05).
3. **Internal helpers (C-2, not contracts):** `Latency/EpisodeScan` (episode result shared by `LossAnalyzer` and
   `IntervalAggregator.Minute`), `Latency/HeadlineEcho` (which echoes feed RTT statistics: small/large class,
   received, not warm-up, network RTT >= 0), `Latency/Nanoseconds` (ns -> ms / TimeSpan / wall label),
   `Percentiles.Rank` (decimal nearest rank shared with `LogHistogram`), `RttJitterEstimator.Mean` / `SecondOf`,
   `LossAnalyzer.Counts` / `ReceivedByResponder` / `ScanEpisodes`. Extra public constants:
   `ThroughputAnalyzer.NormalAutoTuningWindowBytes` (16 MiB) / `LimitedAutoTuningWindowBytes` (4 MiB),
   `MtuAnalyzer.OverheadBytes(IpVersion)`.
4. **`LatencySummary.NoEchoes`** is true only when at least one non-warm-up probe went onto the network; a run with
   zero samples is not "unreachable" (test `ZeroSamples_NoEchoesFalse`).
5. **Negative network RTT** samples are also excluded from jitter, the histogram, per-second records and the M-8
   analysis (one `HeadlineEcho` rule), not only from `RttStats`.
6. **Per-direction jitter (M-8)** is the M-6 mean J over successive raw transits fᵢ / rᵢ (rebased, so differences
   are exact); the pair that spans a clock time step is skipped and J carries over, so a step injects no false jump
   (fixer, after review: an earlier build ran it over the clamped variations vᵢ). `measurement.md` M-8 now states
   the skipped pair (test `TimeStep_PerDirectionJitterSkipsThePairAcrossTheStep`).
7. **Directional time base:** t, the 10 s windows and the rise bins are measured from `Samples[0].SendNs` (the run
   origin), so a rise's UTC is `StartUtc + bin start`. `Segments` counts the non-empty segments.
8. **Episodes at the very end** add the class's median send spacing; `IntervalAggregator.Minute` passes a fallback
   spacing of 0 (a minute with fewer than two small probes has no spacing to measure).
9. **`MergeToHour`** keeps `LostForward`/`LostReverse` null when any minute lacks it, and throws when minutes of
   different peers or hours are mixed.
10. **Throughput:** "final partial second" is dropped by the rule "a non-omit second counts only when it ends at or
    before omit boundary + `SpanAfterOmitNs`" (omit boundary = end of the last `IsOmit` second). `ReachedRate` and the
    0.9 comparisons use a 1e-12 relative tolerance so 380 of 400 is not lost to binary rounding of 0.95. Window-limited
    counts streams by `StreamTcpStats.Stream` index; congestion-control ties go to the ordinal-first name.
11. **Under load:** each loaded raw is analysed over its probes tagged with that direction's `LoadDirection`, minus
    those sent in the first `NetworkTesterDefaults.ThroughputOmit` of the load; the slice gets its own `FirstSeq`,
    shifted bitmap, duplicates and `StartUtc`.
12. **MTU:** "a size failed" (for ICMP returned / blackholed) means a try lost on the network (not acknowledged and not
    refused locally); `LocalPmtuCacheBytes` from local refusals uses the forward direction only (this device's sends).
13. **CA1819:** `byte[] HistogramBytes` on `LatencySummary` / `MinuteRollup` carries a CA1819 suppression with
    the G13 reason.
14. **Level 3:** M2 test printed "mean J 0.445 ms, worst second 28.734 ms"; a throwaway (deleted, not committed) test
    timed `LatencyAnalyzer.Analyze` over 180,000 samples (1 h at 50 pps, responder times, bitmap) at about 101 ms in
    Release; `ArchitectureTests` green. Nothing needed a second PC.
15. **Open questions:** all §8 defaults taken (Q1 p5 gated like p95, p10/p90 ungated; Q2 per-class episodes; Q3 v + 0.5;
    Q4 mean J; Q5 first shift only; Q6 not computed; Q7 `StreamRatio` null + `AnyStreamEmpty`).
16. **Review fixes (fixer pass):** `LogHistogram.MergeBytes` added (contract row updated) so `MergeToHour` decodes each
    minute straight into one accumulator (G10); the run histogram now rounds RTT to µs with the same integer
    `Nanoseconds.ToMicroseconds` as a monitoring minute (test `Histogram_SameMicrosecondsAsAMonitoringMinute`);
    `ReadVarint` rejects a 10th byte that overflows 64 bits; `SuggestStreams` rejects a NaN or infinite RTT;
    `Minute` names the negative argument; M-ids added to the public methods' XML comments.
