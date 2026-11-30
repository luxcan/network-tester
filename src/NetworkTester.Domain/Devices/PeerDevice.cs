namespace NetworkTester.Domain.Devices;

/// <summary>A paired device, pinned by its certificate fingerprint.</summary>
public sealed record PeerDevice(
    DeviceId Id,
    string Name,
    string Hostname,
    string AdvertisedAddress,
    string? LastResolvedAddress,
    Fingerprint Fingerprint,
    string AppVersion,
    int ProtocolVersion,
    DateTimeOffset PairedUtc,
    string PairedBy,
    DialDirections DialDirections,
    bool ViaNat,
    DateTimeOffset? AddressChangedUtc,
    string? PreviousAddress,
    DateTimeOffset? RevokedUtc)
{
    public bool IsRevoked => RevokedUtc is not null;

    /// <summary>
    /// The peer's offset from UTC in minutes as it last reported it (Hello / HelloAck, protocol.md P-4.1); null = not known
    /// yet. Copy summary shows each site's local time with it (PRP 19).
    /// </summary>
    public int? UtcOffsetMinutes { get; init; }
}
