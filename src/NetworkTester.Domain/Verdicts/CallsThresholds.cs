namespace NetworkTester.Domain.Verdicts;

/// <summary>
/// A Calls threshold set (M-15). The set used is stored with each run (<c>Run.ThresholdsUsed</c>) so a later change
/// never rewrites history; only the engine reads <see cref="Provisional"/>, at test time.
/// </summary>
public sealed record CallsThresholds(
    int Version,
    string Name,
    bool IsProvisional,
    double MaxLossPercent,
    double MaxGapMs,
    double MaxRttP95Ms,
    double MaxPdvMs,
    double MaxDirectionalJitterMs)
{
    /// <summary>The provisional built-in "Calls" set (FEATURES 2.1 Defaults).</summary>
    public static CallsThresholds Provisional { get; } = new(
        NetworkTesterDefaults.CallsThresholdsVersion,
        "Calls",
        IsProvisional: true,
        NetworkTesterDefaults.CallsMaxLossPercent,
        NetworkTesterDefaults.CallsMaxGapMs,
        NetworkTesterDefaults.CallsMaxRttP95Ms,
        NetworkTesterDefaults.CallsMaxPdvMs,
        NetworkTesterDefaults.CallsMaxDirectionalJitterMs);
}
