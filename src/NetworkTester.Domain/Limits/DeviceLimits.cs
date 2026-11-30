namespace NetworkTester.Domain.Limits;

/// <summary>
/// What this device allows its peers (FEATURES 2.7.2, protocol.md P-9). <see cref="MaxThroughputMbps"/> null
/// follows the link speed set in Edit device. Every value is checked against the absolute caps of P-9.1, on a
/// <c>with</c> expression too, so no grant can exceed them.
/// </summary>
public sealed record DeviceLimits(
    int? MaxThroughputMbps,
    TimeSpan MaxDurationPerDirection,
    int MaxStreams,
    int MaxProbeRatePps,
    int MaxHeavyTestsPerHour,
    TimeSpan MaxLightLatencyDuration,
    TimeSpan MaxHeavyLatencyDuration)
{
    private readonly int? _maxThroughputMbps = RequireBlankOrPositive(MaxThroughputMbps, nameof(MaxThroughputMbps));
    private readonly TimeSpan _maxDurationPerDirection = RequirePerDirection(MaxDurationPerDirection, nameof(MaxDurationPerDirection));
    private readonly int _maxStreams = RequireStreams(MaxStreams, nameof(MaxStreams));
    private readonly int _maxProbeRatePps = RequireProbeRate(MaxProbeRatePps, nameof(MaxProbeRatePps));
    private readonly int _maxHeavyTestsPerHour = RequireHeavyPerHour(MaxHeavyTestsPerHour, nameof(MaxHeavyTestsPerHour));
    private readonly TimeSpan _maxLightLatencyDuration = RequireLatency(
        MaxLightLatencyDuration, NetworkTesterDefaults.MaxLightLatencyDuration, nameof(MaxLightLatencyDuration));
    private readonly TimeSpan _maxHeavyLatencyDuration = RequireLatency(
        MaxHeavyLatencyDuration, NetworkTesterDefaults.MaxHeavyLatencyDuration, nameof(MaxHeavyLatencyDuration));

    public static DeviceLimits Default { get; } = new(
        MaxThroughputMbps: null,
        NetworkTesterDefaults.ThroughputMaxDurationPerDirection,
        NetworkTesterDefaults.ThroughputStreams,
        NetworkTesterDefaults.EchoMaxRatePps,
        NetworkTesterDefaults.MaxHeavyTestsPerHour,
        NetworkTesterDefaults.MaxLightLatencyDuration,
        NetworkTesterDefaults.MaxHeavyLatencyDuration);

    /// <summary>Blank (follow the link speed) or a positive whole number of Mbit/s.</summary>
    public int? MaxThroughputMbps
    {
        get => _maxThroughputMbps;
        init => _maxThroughputMbps = RequireBlankOrPositive(value, nameof(MaxThroughputMbps));
    }

    /// <summary>5 seconds to 1 hour, the Run test range.</summary>
    public TimeSpan MaxDurationPerDirection
    {
        get => _maxDurationPerDirection;
        init => _maxDurationPerDirection = RequirePerDirection(value, nameof(MaxDurationPerDirection));
    }

    /// <summary>1 to the expert cap of 16.</summary>
    public int MaxStreams
    {
        get => _maxStreams;
        init => _maxStreams = RequireStreams(value, nameof(MaxStreams));
    }

    /// <summary>1 to 1,000 probes per second.</summary>
    public int MaxProbeRatePps
    {
        get => _maxProbeRatePps;
        init => _maxProbeRatePps = RequireProbeRate(value, nameof(MaxProbeRatePps));
    }

    /// <summary>0 (no heavy tests) to 6.</summary>
    public int MaxHeavyTestsPerHour
    {
        get => _maxHeavyTestsPerHour;
        init => _maxHeavyTestsPerHour = RequireHeavyPerHour(value, nameof(MaxHeavyTestsPerHour));
    }

    /// <summary>Above zero, at most 24 hours.</summary>
    public TimeSpan MaxLightLatencyDuration
    {
        get => _maxLightLatencyDuration;
        init => _maxLightLatencyDuration = RequireLatency(
            value, NetworkTesterDefaults.MaxLightLatencyDuration, nameof(MaxLightLatencyDuration));
    }

    /// <summary>Above zero, at most 1 hour.</summary>
    public TimeSpan MaxHeavyLatencyDuration
    {
        get => _maxHeavyLatencyDuration;
        init => _maxHeavyLatencyDuration = RequireLatency(
            value, NetworkTesterDefaults.MaxHeavyLatencyDuration, nameof(MaxHeavyLatencyDuration));
    }

    private static int? RequireBlankOrPositive(int? value, string name) => value is null or > 0
        ? value
        : throw new ArgumentOutOfRangeException(name, value, "A throughput limit is positive or blank.");

    private static TimeSpan RequirePerDirection(TimeSpan value, string name) =>
        value >= NetworkTesterDefaults.ThroughputMinDurationPerDirection
        && value <= NetworkTesterDefaults.ThroughputMaxDurationPerDirection
            ? value
            : throw new ArgumentOutOfRangeException(name, value, $"The limit must be {NetworkTesterDefaults.ThroughputMinDurationPerDirection} to {NetworkTesterDefaults.ThroughputMaxDurationPerDirection}.");

    private static int RequireStreams(int value, string name) => value is >= 1 and <= NetworkTesterDefaults.ThroughputMaxStreamsExpert
        ? value
        : throw new ArgumentOutOfRangeException(name, value, $"The stream limit must be 1 to {NetworkTesterDefaults.ThroughputMaxStreamsExpert}.");

    private static int RequireProbeRate(int value, string name) => value is >= 1 and <= NetworkTesterDefaults.EchoMaxRatePps
        ? value
        : throw new ArgumentOutOfRangeException(name, value, $"The probe rate limit must be 1 to {NetworkTesterDefaults.EchoMaxRatePps}.");

    private static int RequireHeavyPerHour(int value, string name) => value is >= 0 and <= NetworkTesterDefaults.MaxHeavyTestsPerHour
        ? value
        : throw new ArgumentOutOfRangeException(name, value, $"The heavy tests per hour limit must be 0 to {NetworkTesterDefaults.MaxHeavyTestsPerHour}.");

    private static TimeSpan RequireLatency(TimeSpan value, TimeSpan highest, string name) =>
        value > TimeSpan.Zero && value <= highest
            ? value
            : throw new ArgumentOutOfRangeException(name, value, "A latency limit is above zero and within the product cap.");
}
