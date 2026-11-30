namespace NetworkTester.Protocol.Messages;

/// <summary>Orderly close with a reason (protocol.md P-4.1).</summary>
public sealed record ByeBody(ByeReason Reason);
