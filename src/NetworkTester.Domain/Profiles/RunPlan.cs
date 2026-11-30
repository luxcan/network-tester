namespace NetworkTester.Domain.Profiles;

/// <summary>The phases of a run and its estimated length ("of about 1:45" when <see cref="TotalIsApproximate"/>).</summary>
public sealed record RunPlan(
    ProfileKind Profile,
    IReadOnlyList<PhasePlan> Phases,
    TimeSpan EstimatedTotal,
    bool TotalIsApproximate,
    bool IsHeavy);
