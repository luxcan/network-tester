namespace NetworkTester.Protocol;

/// <summary>
/// <c>Error.code</c> strings (protocol.md P-10). <see cref="BadFrame"/> is never sent — the connection is closed
/// instead (P-3); it is listed for logs only.
/// </summary>
public static class ErrorCodes
{
    public const string UnsupportedType = "UnsupportedType";
    public const string UnsupportedVersion = "UnsupportedVersion";
    public const string BadMessage = "BadMessage";
    public const string BadFrame = "BadFrame";
    public const string PairingClosed = "PairingClosed";
    public const string PairingExpired = "PairingExpired";
    public const string PairingBusy = "PairingBusy";
    public const string WrongCode = "WrongCode";
    public const string IdentityMismatch = "IdentityMismatch";
    public const string RunUnknown = "RunUnknown";
    public const string NotArmed = "NotArmed";
    public const string Internal = "Internal";
}
