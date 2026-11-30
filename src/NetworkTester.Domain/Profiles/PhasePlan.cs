using NetworkTester.Domain.Specs;

namespace NetworkTester.Domain.Profiles;

/// <summary>
/// One phase of a run. <see cref="Concurrent"/> true: one start begins every spec (throughput + echo); false:
/// the specs run one after the other (Find MTU's two directions). <see cref="ShortName"/> is the Run detail label.
/// </summary>
public sealed record PhasePlan(
    PhaseKind Kind,
    string DisplayName,
    string ShortName,
    string Detail,
    IReadOnlyList<TestSpec> Specs,
    bool Concurrent);
