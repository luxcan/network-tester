using NetworkTester.Domain.Runs;

namespace NetworkTester.App.Features.RunDetail;

/// <summary>One Phases row (U-9 ring or fill by <paramref name="State"/>): <c>PhaseProgress.DisplayName</c> and <c>ValueText</c> verbatim.</summary>
public sealed record PhaseRowViewModel(string Name, string ValueText, PhaseState State)
{
    public bool IsCurrent => State == PhaseState.Current;

    /// <summary>Done, stopped and failed are filled dots; current, waiting and not run are rings.</summary>
    public bool IsRing => State is PhaseState.Current or PhaseState.Waiting or PhaseState.NotRun;

    public bool IsMuted => State is PhaseState.Waiting or PhaseState.NotRun;
}
