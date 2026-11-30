using NetworkTester.Domain.Badges;

namespace NetworkTester.Domain.Verdicts;

/// <summary>
/// The Calls verdict of a run (M-15). <see cref="Text"/> has no final period (Copy summary); it is the first failure
/// when anything failed. <see cref="Failures"/> keeps every failure text in check order; <see cref="NotJudged"/> the
/// metrics that could not be judged (any makes the verdict amber, never green).
/// </summary>
public sealed record CallsVerdict(
    bool IsGood,
    Level Level,
    CallsMetric? FailingMetric,
    string Text,
    IReadOnlyList<string> Failures,
    IReadOnlyList<string> NotJudged);
