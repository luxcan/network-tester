using System.Diagnostics.CodeAnalysis;

namespace NetworkTester.Storage.Entities;

/// <summary>A row of <c>Devices</c>: this PC (<see cref="IsLocal"/>) or a paired peer.</summary>
public sealed class DeviceEntity
{
    public Guid Id { get; set; }

    public bool IsLocal { get; set; }

    public string Name { get; set; } = string.Empty;

    public string Hostname { get; set; } = string.Empty;

    public string AdvertisedAddress { get; set; } = string.Empty;

    public string? LastResolvedAddress { get; set; }

    public string? InterfaceAddress { get; set; }

    public int? ControlPort { get; set; }

    public int? DataPort { get; set; }

    /// <summary>64 upper-case hex characters; null for the local row.</summary>
    public string? FingerprintHex { get; set; }

    /// <summary>The pinned certificate; null when revoked or not yet known.</summary>
    [SuppressMessage("Performance", "CA1819:Properties should not return arrays", Justification = "A BLOB column.")]
    public byte[]? CertificateDer { get; set; }

    public string? AppVersion { get; set; }

    public int? ProtocolVersion { get; set; }

    public long? PairedUtcTicks { get; set; }

    public string? PairedBy { get; set; }

    public int DialDirections { get; set; }

    public bool ViaNat { get; set; }

    public long? AddressChangedUtcTicks { get; set; }

    public string? PreviousAddress { get; set; }

    public long? RevokedUtcTicks { get; set; }

    /// <summary>The peer's last reported offset from UTC in minutes (Hello / HelloAck, PRP 19); null = not known.</summary>
    public int? UtcOffsetMinutes { get; set; }
}
