namespace NetworkTester.Protocol.Messages;

/// <summary>End the test or run now (protocol.md P-4.1). <see cref="By"/> is the user who pressed Stop, if any.</summary>
public sealed record StopBody(StopReason Reason, string AtDevice, string? By = null);
