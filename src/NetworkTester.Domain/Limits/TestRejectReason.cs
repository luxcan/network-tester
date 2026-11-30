namespace NetworkTester.Domain.Limits;

/// <summary>Why a responder refused a test (protocol.md P-9).</summary>
public enum TestRejectReason
{
    Busy,
    LimitExceeded,
    OutsideWindow,
    Disabled,
    UnknownKind,
    NotAllowed,
}
