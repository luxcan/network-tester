using NetworkTester.Domain.Badges;

namespace NetworkTester.Engine.Peers;

/// <summary>
/// The "Reachable" row (<see cref="Text"/> in <see cref="Level"/>'s colour: "Yes · Branch-02 reached ports 47200–47201 at
/// 09:31"), the last "Check reachability" result (<see cref="CheckText"/> in <see cref="CheckLevel"/>'s colour, null before
/// the first check), whether a check can run now and why not.
/// </summary>
public sealed record ReachabilityInfo(
    Level Level,
    string Text,
    string? CheckText,
    DateTimeOffset? LastContactUtc,
    bool CanCheck,
    string? CannotCheckReason)
{
    public Level CheckLevel { get; init; } = Level.Green;

    public bool IsChecking { get; init; }
}
