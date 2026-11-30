namespace NetworkTester.Protocol.Messages;

/// <summary>
/// The first frame of every control connection (protocol.md P-4.1). <see cref="UtcOffsetMinutes"/> is the sender's
/// local offset from UTC, for "each site's local time" in Copy summary (PRP 19).
/// </summary>
public sealed record HelloBody(
    int MinVersion,
    int MaxVersion,
    string AppVersion,
    Guid DeviceId,
    string DeviceName,
    string Hostname,
    HelloPurpose Purpose,
    byte[] Nonce,
    long StopwatchFrequency,
    string OsBuild,
    IReadOnlyList<string> OsFeatures,
    IReadOnlyList<string> Capabilities,
    string UserName,
    string AdvertisedAddress,
    int ControlPort,
    int DataPort,
    int? UtcOffsetMinutes = null);
