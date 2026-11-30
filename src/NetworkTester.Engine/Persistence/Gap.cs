using NetworkTester.Domain.Devices;

namespace NetworkTester.Engine.Persistence;

/// <summary>A span with no (or labelled) monitoring data; PeerId null for device-wide gaps; Id 0 until stored.</summary>
public sealed record Gap(
    long Id,
    DeviceId? PeerId,
    GapKind Kind,
    DateTimeOffset StartUtc,
    DateTimeOffset? EndUtc,
    string? DeviceName);
