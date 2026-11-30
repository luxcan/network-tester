namespace NetworkTester.Protocol.Messages;

/// <summary>The server's answer to <c>Hello</c> (protocol.md P-4.1).</summary>
public sealed record HelloAckBody(
    int ChosenVersion,
    string AppVersion,
    Guid DeviceId,
    string DeviceName,
    string Hostname,
    byte[] Nonce,
    long StopwatchFrequency,
    string OsBuild,
    IReadOnlyList<string> OsFeatures,
    IReadOnlyList<string> Capabilities,
    string ObservedSourceAddress,
    ClockStatusDto Clock,
    int? UtcOffsetMinutes = null);
