using System.Text.Json.Serialization;

namespace NetworkTester.Domain.Specs;

/// <summary>UDP echo latency test. <see cref="LargeEvery"/> 0 sends small probes only (monitoring, loaded echo).</summary>
public sealed record UdpEchoSpec(
    int RatePps,
    int SmallPayloadBytes,
    int LargePayloadBytes,
    int LargeEvery,
    TimeSpan Duration,
    int WarmupProbes,
    TimeSpan LateThreshold,
    ProbeSchedule Schedule,
    int Dscp,
    bool MeasureUnderLoad) : TestSpec
{
    [JsonIgnore]
    public override TestKind Kind => TestKind.UdpEcho;

    /// <summary>The default echo (FEATURES 2.3.1): small and large probes at the default rate.</summary>
    public static UdpEchoSpec Default(TimeSpan duration) => new(
        NetworkTesterDefaults.EchoRatePps,
        NetworkTesterDefaults.EchoSmallPayloadBytes,
        NetworkTesterDefaults.EchoLargePayloadBytes,
        NetworkTesterDefaults.EchoLargeEvery,
        RequirePositive(duration),
        NetworkTesterDefaults.EchoWarmupProbes,
        NetworkTesterDefaults.EchoLateThreshold,
        ProbeSchedule.Fixed,
        NetworkTesterDefaults.EchoDscp,
        MeasureUnderLoad: false);

    /// <summary>The echo that runs beside a throughput direction (M-13.1): small probes only, lower rate.</summary>
    public static UdpEchoSpec UnderLoad(TimeSpan duration) => new(
        NetworkTesterDefaults.LoadedEchoRatePps,
        NetworkTesterDefaults.EchoSmallPayloadBytes,
        NetworkTesterDefaults.EchoLargePayloadBytes,
        LargeEvery: 0,
        RequirePositive(duration),
        NetworkTesterDefaults.EchoWarmupProbes,
        NetworkTesterDefaults.EchoLateThreshold,
        ProbeSchedule.Fixed,
        NetworkTesterDefaults.EchoDscp,
        MeasureUnderLoad: true);

    private static TimeSpan RequirePositive(TimeSpan duration)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(duration, TimeSpan.Zero);
        return duration;
    }
}
