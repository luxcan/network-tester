using NetworkTester.Domain.Profiles;

namespace NetworkTester.Storage.Entities;

/// <summary>A row of <c>LinkSettings</c>: this device's settings for the link to one peer.</summary>
public sealed class LinkSettingsEntity
{
    public Guid PeerId { get; set; }

    public int? LinkSpeedMbps { get; set; }

    public bool MonitoringEnabled { get; set; }

    public bool AllowThroughputFromPeer { get; set; }

    public bool Metered { get; set; }

    public bool MeteredReportedByWindows { get; set; }

    public ProfileKind? LastLightProfile { get; set; }
}
