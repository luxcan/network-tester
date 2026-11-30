namespace NetworkTester.Protocol.Messages;

/// <summary>Who holds the heavy lease and until when (protocol.md P-9.3).</summary>
public sealed record BusyInfoDto(string UserName, string FromDevice, DateTimeOffset UntilUtc);
