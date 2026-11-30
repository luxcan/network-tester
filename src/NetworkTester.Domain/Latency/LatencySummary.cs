using System.Diagnostics.CodeAnalysis;

namespace NetworkTester.Domain.Latency;

/// <summary>
/// The whole latency result of a run (M-1 … M-10). Headline RTT, jitter and PDV come from small probes only (M-9);
/// <see cref="Large"/> and <see cref="LargeLoss"/> are null when no large probe was sent. <see cref="HistogramBytes"/>
/// holds the small network RTTs in µs. PRP 04 words <see cref="NoEchoes"/>, <see cref="ReturnPathBlocked"/> and
/// <see cref="MtuHint"/>; this record holds numbers only.
/// </summary>
public sealed record LatencySummary(
    RttStats Small,
    RttStats? Large,
    LossSummary SmallLoss,
    LossSummary? LargeLoss,
    JitterSummary Jitter,
    DirectionalDelaySummary? Directional,
    [property: SuppressMessage("Performance", "CA1819:Properties should not return arrays", Justification = "Serialised histogram bytes stored with the run (PRP 03 G13).")]
    byte[] HistogramBytes,
    int WarmupSent,
    int WarmupLost,
    int DiscardedSamples,
    int LargeSendFailures,
    int? LocalPmtuCacheBytes,
    bool NoEchoes,
    bool ReturnPathBlocked,
    bool MtuHint,
    bool LevelShiftEvaluated,
    LevelShift? LevelShift,
    DateTimeOffset FirstSendUtc,
    TimeSpan Duration);
