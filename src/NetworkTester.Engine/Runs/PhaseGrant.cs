using NetworkTester.Domain.Limits;
using NetworkTester.Domain.Profiles;
using NetworkTester.Domain.Specs;

namespace NetworkTester.Engine.Runs;

/// <summary>One spec of a phase as the responder would grant it: the (possibly clamped) spec and why, or the refusal and its text.</summary>
public sealed record PhaseGrant(
    PhaseKind Phase,
    TestSpec Requested,
    TestSpec? Granted,
    IReadOnlyList<string> Reasons,
    TestRejectReason? Reject,
    string? RejectText);
