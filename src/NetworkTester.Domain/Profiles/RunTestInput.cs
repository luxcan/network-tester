using System.Globalization;
using NetworkTester.Domain.Devices;

namespace NetworkTester.Domain.Profiles;

/// <summary>The Run test modal's raw fields, exactly as typed.</summary>
public sealed record RunTestInput(
    ProfileKind Profile,
    string LatencyText,
    DurationUnit LatencyUnit,
    string RateText,
    string DurationPerDirectionText,
    DurationUnit DurationPerDirectionUnit,
    bool Acknowledged)
{
    /// <summary>
    /// The modal as it opens: the last light profile (else Quick check), the default latency in minutes, half the
    /// link speed, the default seconds each way, not ticked.
    /// </summary>
    public static RunTestInput Default(LinkSettings link)
    {
        ArgumentNullException.ThrowIfNull(link);
        var profile = link.LastLightProfile is { } last && ProfilePlanner.IsUserProfile(last) && !RunTestValidator.UsesLoad(last) ? last : ProfileKind.QuickCheck;
        return new(
            profile,
            NetworkTesterDefaults.LatencyDefaultDuration.TotalMinutes.ToString(CultureInfo.InvariantCulture),
            DurationUnit.Minutes,
            link.DefaultRateMbps.ToString(CultureInfo.InvariantCulture),
            NetworkTesterDefaults.ThroughputDefaultDurationPerDirection.TotalSeconds.ToString(CultureInfo.InvariantCulture),
            DurationUnit.Seconds,
            Acknowledged: false);
    }
}
