namespace NetworkTester.Engine.Control;

/// <summary>The distinct layers a dial can fail at (protocol.md P-11); texts in <c>DialFailureMessages</c>.</summary>
public enum DialFailure
{
    DnsFailed,
    NoRoute,
    Refused,
    TimedOut,
    TlsFailed,
    IdentityChanged,
    VersionMismatch,
    NotPaired,

    /// <summary>The server answered Hello with <c>Error{Internal, "too many connections"}</c> (the P-5 cap): still paired.</summary>
    TooManyConnections,
}
