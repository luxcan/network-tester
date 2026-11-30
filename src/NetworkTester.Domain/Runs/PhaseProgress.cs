using NetworkTester.Domain.Profiles;

namespace NetworkTester.Domain.Runs;

/// <summary>One row of the Run detail phase list.</summary>
public sealed record PhaseProgress(PhaseKind Kind, string DisplayName, PhaseState State, string ValueText)
{
    /// <summary>Every phase of the plan, waiting, under its short name ("HQ → Branch-02").</summary>
    public static IReadOnlyList<PhaseProgress> FromPlan(RunPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        return [.. plan.Phases.Select(phase => new PhaseProgress(phase.Kind, phase.ShortName, PhaseState.Waiting, string.Empty))];
    }
}
