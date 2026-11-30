namespace NetworkTester.Domain.Badges;

/// <summary>One trust badge, computed at test time and stored with the run (M-16).</summary>
public sealed record TrustBadge(BadgeKind Kind, Level Level, string Text, BadgeSide Side)
{
    /// <summary>A red badge marks the result "not a measure of the link" (FEATURES 2.3.7).</summary>
    public bool MarksNotAMeasureOfTheLink => Level == Level.Red;
}
