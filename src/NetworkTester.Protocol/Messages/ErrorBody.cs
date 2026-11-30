namespace NetworkTester.Protocol.Messages;

/// <summary>An error frame (protocol.md P-10); <see cref="Code"/> is one of <see cref="ErrorCodes"/>.</summary>
public sealed record ErrorBody(string Code, string? Detail = null, int? TriesLeft = null);
