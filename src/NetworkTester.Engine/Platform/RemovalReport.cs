namespace NetworkTester.Engine.Platform;

/// <summary>
/// What a removal did, built from the rule counts before and after (never from netsh's exit code or output, PRP 20 G4).
/// <see cref="Cancelled"/>: the administrator approval was refused, nothing was removed. <see cref="Error"/>: the removal
/// could not run at all (the reason, for the log and the report).
/// </summary>
public sealed record RemovalReport(
    int FoundBefore,
    int RemainingAfter,
    IReadOnlyList<string> RemainingNames,
    bool Cancelled,
    bool NeededElevation,
    string? Error)
{
    public static RemovalReport NothingFound { get; } = new(0, 0, [], false, false, null);

    public int Removed => Math.Max(0, FoundBefore - RemainingAfter);
}
