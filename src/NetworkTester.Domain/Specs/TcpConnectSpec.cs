using System.Text.Json.Serialization;

namespace NetworkTester.Domain.Specs;

/// <summary>TCP connect-time test (M-12).</summary>
public sealed record TcpConnectSpec(int Attempts, TimeSpan Interval, TimeSpan Timeout) : TestSpec
{
    [JsonIgnore]
    public override TestKind Kind => TestKind.TcpConnect;

    /// <summary>Default tries and interval; timeout = initial RTO x 3 + 1 s.</summary>
    public static TcpConnectSpec Default(TimeSpan initialRto)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(initialRto, TimeSpan.Zero);
        return new(
            NetworkTesterDefaults.ConnectAttempts,
            NetworkTesterDefaults.ConnectInterval,
            (initialRto * NetworkTesterDefaults.ConnectTimeoutRtoMultiplier) + NetworkTesterDefaults.ConnectTimeoutExtra);
    }
}
