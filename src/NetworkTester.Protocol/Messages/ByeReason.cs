namespace NetworkTester.Protocol.Messages;

/// <summary><c>Bye.reason</c> (protocol.md P-4.1).</summary>
public enum ByeReason
{
    AppClosing,
    Revoked,
    Idle,
    Done,
}
