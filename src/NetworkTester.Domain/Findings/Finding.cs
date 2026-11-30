using NetworkTester.Domain.Badges;

namespace NetworkTester.Domain.Findings;

/// <summary>One finding on a run (M-17); <see cref="Text"/> ends with exactly one period.</summary>
public sealed record Finding(FindingCode Code, Level Level, string Text);
