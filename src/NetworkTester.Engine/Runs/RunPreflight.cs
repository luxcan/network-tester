using NetworkTester.Domain.Profiles;
using NetworkTester.Engine.Control;
using NetworkTester.Engine.Sessions;

namespace NetworkTester.Engine.Runs;

/// <summary>
/// What the Run test modal shows before Start: the plan, each phase's grant (or refusal) and why, who is busy on either
/// end, why the peer cannot be reached, a missing capability, and whether Start can be pressed.
/// </summary>
public sealed record RunPreflight(
    RunPlan Plan,
    IReadOnlyList<PhaseGrant> Grants,
    BusyInfo? PeerBusy,
    BusyInfo? LocalBusy,
    DialFailure? Failure,
    string? FailureText,
    string? MissingCapabilityText,
    bool CanStart);
