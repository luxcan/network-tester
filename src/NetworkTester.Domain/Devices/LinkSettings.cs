using NetworkTester.Domain.Formatting;
using NetworkTester.Domain.Profiles;

namespace NetworkTester.Domain.Devices;

/// <summary>This device's settings for the link to one peer (Edit device, FEATURES 2.1 Defaults).</summary>
public sealed record LinkSettings(
    DeviceId PeerId,
    int? LinkSpeedMbps,
    bool MonitoringEnabled,
    bool AllowThroughputFromPeer,
    bool Metered,
    bool MeteredReportedByWindows,
    ProfileKind? LastLightProfile)
{
    private readonly int? _linkSpeedMbps = RequireBlankOrPositive(LinkSpeedMbps, nameof(LinkSpeedMbps));

    /// <summary>Blank or a positive whole number of Mbit/s, checked on a <c>with</c> expression too.</summary>
    public int? LinkSpeedMbps
    {
        get => _linkSpeedMbps;
        init => _linkSpeedMbps = RequireBlankOrPositive(value, nameof(LinkSpeedMbps));
    }

    /// <summary>Blank speed, monitoring on, throughput allowed, not metered.</summary>
    public static LinkSettings DefaultFor(DeviceId peerId) => new(
        peerId,
        LinkSpeedMbps: null,
        MonitoringEnabled: true,
        AllowThroughputFromPeer: true,
        Metered: false,
        MeteredReportedByWindows: false,
        LastLightProfile: null);

    /// <summary>The link speed, or the blank-link cap ("Left blank, tests are capped at 100 Mbit/s").</summary>
    public int EffectiveLinkSpeedMbps => LinkSpeedMbps ?? NetworkTesterDefaults.BlankLinkSpeedCapMbps;

    /// <summary>Half the effective link speed, rounded half-up, at least the minimum rate.</summary>
    public int DefaultRateMbps => Math.Max(
        NetworkTesterDefaults.ThroughputMinRateMbps,
        (int)Rounding.HalfUp(EffectiveLinkSpeedMbps / 2.0));

    private static int? RequireBlankOrPositive(int? speedMbps, string name) => speedMbps is null or > 0
        ? speedMbps
        : throw new ArgumentOutOfRangeException(name, speedMbps, "A link speed is positive or blank.");
}
