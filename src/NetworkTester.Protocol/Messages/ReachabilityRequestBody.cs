namespace NetworkTester.Protocol.Messages;

/// <summary>"Connect back to my ports and tell me what you saw" (protocol.md P-4.1).</summary>
public sealed record ReachabilityRequestBody(int ControlPort, int DataPort);
