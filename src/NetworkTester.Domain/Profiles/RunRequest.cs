using NetworkTester.Domain.Devices;
using NetworkTester.Domain.Runs;

namespace NetworkTester.Domain.Profiles;

/// <summary>A typed request to run a user profile against a peer; a null value means the profile default.</summary>
public sealed record RunRequest(
    DeviceId PeerId,
    ProfileKind Profile,
    TimeSpan? LatencyDuration,
    int? RateMbps,
    TimeSpan? DurationPerDirection,
    ReportedUser StartedBy);
