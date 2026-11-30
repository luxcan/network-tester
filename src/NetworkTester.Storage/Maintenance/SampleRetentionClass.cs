using NetworkTester.Domain.Runs;

namespace NetworkTester.Storage.Maintenance;

/// <summary>
/// Which chunk kinds are per-packet raw samples (kept 30 days, paused by the disk gate) and which are per-second
/// records (kept 2 years like the hourly rollups): PRP 05 § 8 Q2. A new kind fails here until it is classified.
/// </summary>
internal static class SampleRetentionClass
{
    public static IReadOnlyList<SampleChunkKind> PerPacketRawKinds { get; } =
        [.. Enum.GetValues<SampleChunkKind>().Where(IsPerPacketRaw)];

    public static IReadOnlyList<SampleChunkKind> PerSecondKinds { get; } =
        [.. Enum.GetValues<SampleChunkKind>().Where(kind => !IsPerPacketRaw(kind))];

    public static bool IsPerPacketRaw(SampleChunkKind kind) => kind switch
    {
        SampleChunkKind.Echo or SampleChunkKind.Connect or SampleChunkKind.Mtu or SampleChunkKind.ResponderReport => true,
        SampleChunkKind.Intervals1s or SampleChunkKind.ThroughputIntervals or SampleChunkKind.ThroughputStreams
            or SampleChunkKind.HostMetricsLocal or SampleChunkKind.HostMetricsPeer => false,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown sample chunk kind."),
    };
}
