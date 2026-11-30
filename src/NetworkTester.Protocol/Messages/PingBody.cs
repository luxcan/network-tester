namespace NetworkTester.Protocol.Messages;

/// <summary>Liveness; answered with <c>Ping{reply: true}</c> (protocol.md P-4.1).</summary>
public sealed record PingBody(bool Reply);
