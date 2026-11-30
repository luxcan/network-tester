namespace NetworkTester.Storage.Entities;

/// <summary>A row of <c>RevokedIdentities</c>: the deny list, kept forever.</summary>
public sealed class RevokedIdentityEntity
{
    public string FingerprintHex { get; set; } = string.Empty;

    public Guid DeviceId { get; set; }

    public long RevokedUtcTicks { get; set; }

    public string? Reason { get; set; }
}
