using NetworkTester.Domain.Devices;
using NetworkTester.Domain.Formatting;
using NetworkTester.Domain.Limits;
using NetworkTester.Domain.Specs;

namespace NetworkTester.Domain.Profiles;

/// <summary>
/// Turns a user profile into its phase list, word for word from FEATURES 2.4 and the TestModal mockup.
/// Monitoring and the self-test build their own specs (PRPs 14 / 13).
/// </summary>
public static class ProfilePlanner
{
    private const int Directions = 2;

    public static RunPlan Plan(RunRequest request, string localName, string peerName, LinkSettings link)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentException.ThrowIfNullOrWhiteSpace(localName);
        ArgumentException.ThrowIfNullOrWhiteSpace(peerName);
        ArgumentNullException.ThrowIfNull(link);

        var errors = RunTestValidator.Validate(request, link);
        if (errors.Count > 0)
        {
            throw new ArgumentException(errors[0].Text, nameof(request));
        }

        var latency = request.LatencyDuration ?? NetworkTesterDefaults.LatencyDefaultDuration;
        var perDirection = request.DurationPerDirection ?? NetworkTesterDefaults.ThroughputDefaultDurationPerDirection;
        var rate = request.RateMbps ?? link.DefaultRateMbps;

        IReadOnlyList<PhasePlan> phases = request.Profile switch
        {
            ProfileKind.QuickCheck =>
                [Connecting(), ConnectTime(), Latency(NetworkTesterDefaults.QuickCheckDuration), Saving()],
            ProfileKind.Latency =>
                [Connecting(), ConnectTime(), Latency(latency), Saving()],
            ProfileKind.Throughput =>
            [
                Connecting(),
                Throughput(PhaseKind.ThroughputForward, TestDirection.InitiatorToResponder, localName, peerName, rate, perDirection, withLatency: false),
                Throughput(PhaseKind.ThroughputReverse, TestDirection.ResponderToInitiator, peerName, localName, rate, perDirection, withLatency: false),
                Saving(),
            ],
            ProfileKind.CommissionLink =>
            [
                Connecting(),
                ConnectTime(),
                Latency(latency),
                FindMtu(),
                Throughput(PhaseKind.ThroughputForward, TestDirection.InitiatorToResponder, localName, peerName, rate, perDirection, withLatency: true),
                Throughput(PhaseKind.ThroughputReverse, TestDirection.ResponderToInitiator, peerName, localName, rate, perDirection, withLatency: true),
                LatencyAfterLoad(),
                Saving(),
            ],
            _ => throw NotAUserProfile(request.Profile),
        };

        var heavy = phases.SelectMany(phase => phase.Specs).Any(spec => LimitPolicy.IsHeavy(spec, link));
        return new RunPlan(
            request.Profile,
            phases,
            EstimateTotal(request.Profile, latency, perDirection),
            TotalIsApproximate: request.Profile is ProfileKind.QuickCheck or ProfileKind.CommissionLink,
            heavy);
    }

    /// <summary>
    /// The TestModal's total: Quick check 30 s; Latency its duration; Throughput 2 x (warm-up + each way);
    /// Commission link latency + both directions + latency after load + a fixed allowance for the rest.
    /// </summary>
    public static TimeSpan EstimateTotal(ProfileKind profile, TimeSpan latencyDuration, TimeSpan durationPerDirection)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(latencyDuration, TimeSpan.Zero);
        ArgumentOutOfRangeException.ThrowIfLessThan(durationPerDirection, TimeSpan.Zero);
        var load = (durationPerDirection + NetworkTesterDefaults.ThroughputOmit) * Directions;
        return profile switch
        {
            ProfileKind.QuickCheck => NetworkTesterDefaults.QuickCheckDuration,
            ProfileKind.Latency => latencyDuration,
            ProfileKind.Throughput => load,
            ProfileKind.CommissionLink => latencyDuration + load
                + NetworkTesterDefaults.LatencyAfterLoadDuration + NetworkTesterDefaults.CommissionExtraEstimate,
            _ => throw NotAUserProfile(profile),
        };
    }

    /// <summary>The four profiles a person starts from Run test.</summary>
    public static bool IsUserProfile(ProfileKind profile) =>
        profile is ProfileKind.QuickCheck or ProfileKind.Latency or ProfileKind.Throughput or ProfileKind.CommissionLink;

    private static ArgumentOutOfRangeException NotAUserProfile(ProfileKind profile) =>
        new(nameof(profile), profile, "Only Quick check, Latency, Throughput and Commission link are planned here.");

    private static PhasePlan Connecting() => Simple(PhaseKind.Connecting, "Connecting");

    private static PhasePlan Saving() => Simple(PhaseKind.Saving, "Saving");

    private static PhasePlan Simple(PhaseKind kind, string name) => new(kind, name, name, string.Empty, [], Concurrent: false);

    private static PhasePlan ConnectTime() => new(
        PhaseKind.ConnectTime,
        "Connect time",
        "Connect time",
        $"{DisplayText.Count(NetworkTesterDefaults.ConnectAttempts)} tries",
        [TcpConnectSpec.Default(NetworkTesterDefaults.DefaultInitialRto)],
        Concurrent: false);

    private static PhasePlan Latency(TimeSpan duration) => new(
        PhaseKind.Latency,
        "Latency",
        "Latency",
        $"{DisplayText.Duration(duration)} at {DisplayText.Count(NetworkTesterDefaults.EchoRatePps)} pps · small + large packets",
        [UdpEchoSpec.Default(duration)],
        Concurrent: false);

    private static PhasePlan FindMtu() => new(
        PhaseKind.FindMtu,
        "Find MTU",
        "Find MTU",
        "both directions",
        [
            PathMtuSpec.Default(TestDirection.InitiatorToResponder, IpVersion.IPv4, idleRtt: null),
            PathMtuSpec.Default(TestDirection.ResponderToInitiator, IpVersion.IPv4, idleRtt: null),
        ],
        Concurrent: false);

    private static PhasePlan Throughput(
        PhaseKind kind, TestDirection direction, string from, string to, int rateMbps, TimeSpan perDirection, bool withLatency)
    {
        var path = DisplayText.Direction(from, to);
        var warmUp = $"{DisplayText.Duration(NetworkTesterDefaults.ThroughputOmit)} warm-up + {DisplayText.Duration(perDirection)}";
        var throughput = new TcpThroughputSpec(
            direction,
            rateMbps,
            perDirection,
            NetworkTesterDefaults.ThroughputOmit,
            NetworkTesterDefaults.ThroughputStreams,
            NetworkTesterDefaults.ThroughputWriteBytes,
            WindowOverrideBytes: null);

        return withLatency
            ? new(kind, $"Throughput {path} (with latency)", path, warmUp,
                [throughput, UdpEchoSpec.UnderLoad(NetworkTesterDefaults.ThroughputOmit + perDirection)], Concurrent: true)
            : new(kind, $"Throughput {path}", path,
                $"{warmUp}, {DisplayText.Count(NetworkTesterDefaults.ThroughputStreams)} streams", [throughput], Concurrent: false);
    }

    private static PhasePlan LatencyAfterLoad() => new(
        PhaseKind.LatencyAfterLoad,
        "Latency after load",
        "Latency after load",
        DisplayText.Duration(NetworkTesterDefaults.LatencyAfterLoadDuration),
        [UdpEchoSpec.UnderLoad(NetworkTesterDefaults.LatencyAfterLoadDuration) with { MeasureUnderLoad = false }],
        Concurrent: false);
}
