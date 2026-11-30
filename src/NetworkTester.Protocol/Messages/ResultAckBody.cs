namespace NetworkTester.Protocol.Messages;

/// <summary>The initiator saved the run; the responder saves its copy with the same outcome (protocol.md P-4.1).</summary>
public sealed record ResultAckBody(OutcomeDto Outcome);
