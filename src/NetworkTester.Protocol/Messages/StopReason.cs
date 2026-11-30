namespace NetworkTester.Protocol.Messages;

/// <summary><c>Stop.reason</c> (protocol.md P-4.1).</summary>
public enum StopReason
{
    User,
    AppClosing,
    Error,
    DeadMan,
}
