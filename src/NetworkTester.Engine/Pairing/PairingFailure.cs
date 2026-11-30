namespace NetworkTester.Engine.Pairing;

/// <summary>Why Enter a code failed; each has its own text (protocol.md P-11, PRP 07 § 8 Q4, Q8).</summary>
public enum PairingFailure
{
    InvalidInput,
    DnsFailed,
    NoRoute,
    Refused,
    TimedOut,
    NotPairing,
    WrongCode,
    Busy,
    VersionMismatch,
    IdentityMismatch,
    TlsFailed,
    Cancelled,
}
