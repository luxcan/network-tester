using System.Text.Json.Serialization;

namespace NetworkTester.Domain.Specs;

/// <summary>One direction of a path MTU search (M-14). Floor and ceiling are UDP payload bytes.</summary>
public sealed record PathMtuSpec(
    TestDirection Direction,
    IpVersion AddressFamily,
    int FloorBytes,
    int CeilingBytes,
    int TriesPerSize,
    TimeSpan PerTryTimeout) : TestSpec
{
    [JsonIgnore]
    public override TestKind Kind => TestKind.PathMtu;

    /// <summary>The default search for a family; per-try timeout = max(300 ms, 3 x idle RTT).</summary>
    public static PathMtuSpec Default(TestDirection direction, IpVersion family, TimeSpan? idleRtt)
    {
        var timeout = NetworkTesterDefaults.MtuMinPerTryTimeout;
        if (idleRtt is { } rtt)
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(rtt, TimeSpan.Zero, nameof(idleRtt));
            var scaled = rtt * NetworkTesterDefaults.MtuPerTryRttMultiplier;
            timeout = scaled > timeout ? scaled : timeout;
        }

        return family switch
        {
            IpVersion.IPv4 => new(direction, family, NetworkTesterDefaults.MtuFloorPayloadIPv4,
                NetworkTesterDefaults.MtuCeilingPayloadIPv4, NetworkTesterDefaults.MtuTriesPerSize, timeout),
            IpVersion.IPv6 => new(direction, family, NetworkTesterDefaults.MtuFloorPayloadIPv6,
                NetworkTesterDefaults.MtuCeilingPayloadIPv6, NetworkTesterDefaults.MtuTriesPerSize, timeout),
            _ => throw new ArgumentOutOfRangeException(nameof(family), family, "Unknown address family."),
        };
    }
}
