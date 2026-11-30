using NetworkTester.Domain.Specs;

namespace NetworkTester.Domain.Limits;

/// <summary>
/// The responder's answer to a requested spec: the granted (possibly clamped) spec and the display sentences
/// saying what was clamped and why, or the refusal and its one sentence.
/// </summary>
public sealed record GrantDecision(TestSpec? Granted, IReadOnlyList<string> Reasons, TestRejectReason? Reject, bool IsHeavy)
{
    public bool IsGranted => Reject is null;

    public static GrantDecision Accept(TestSpec granted, IReadOnlyList<string> reasons, bool heavy)
    {
        ArgumentNullException.ThrowIfNull(granted);
        ArgumentNullException.ThrowIfNull(reasons);
        return new(granted, reasons, Reject: null, heavy);
    }

    public static GrantDecision Refuse(TestRejectReason reason, string detail, bool heavy)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(detail);
        return new(Granted: null, [detail], reason, heavy);
    }
}
