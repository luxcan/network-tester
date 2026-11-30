namespace NetworkTester.Domain.Profiles;

/// <summary>The amber / red load box of the Run test modal (TestModal mockup, FEATURES 2.4 / 2.7.4).</summary>
public sealed record LoadBox(
    int RateMbps,
    int Percent,
    bool IsRed,
    string RateNote,
    string RateText,
    string LoadLine1,
    string LoadLine2,
    string VolumeText,
    string WarningText,
    string? LongLoadText,
    string? MeteredText,
    string TickText,
    TimeSpan LoadDuration);
