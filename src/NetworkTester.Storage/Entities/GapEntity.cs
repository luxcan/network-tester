using NetworkTester.Engine.Persistence;

namespace NetworkTester.Storage.Entities;

/// <summary>A row of <c>Gaps</c>; <see cref="PeerId"/> null for device-wide gaps (LowDisk, HostDown).</summary>
public sealed class GapEntity
{
    public long Id { get; set; }

    public Guid? PeerId { get; set; }

    public GapKind Kind { get; set; }

    public long StartUtcTicks { get; set; }

    public long? EndUtcTicks { get; set; }

    public string? DeviceName { get; set; }
}
