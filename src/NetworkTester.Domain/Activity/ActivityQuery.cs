using NetworkTester.Domain.Devices;

namespace NetworkTester.Domain.Activity;

/// <summary>A filter over the Activity log.</summary>
public sealed record ActivityQuery(DeviceId? PeerId, ActivityKind? Kind, DateTimeOffset FromUtc, DateTimeOffset ToUtc, int Limit);
