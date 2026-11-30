using NetworkTester.Domain.Devices;
using NetworkTester.Domain.Formatting;
using NetworkTester.Domain.Specs;

namespace NetworkTester.Domain.Limits;

/// <summary>
/// The responder's pure clamp (protocol.md P-9.1), also run in preflight. Lowers what exceeds this device's
/// limits and says so in one sentence per clamp; refuses what it must; never makes a test heavier.
/// </summary>
public static class LimitPolicy
{
    private const string OutsideWhatIsAccepted = "The request is outside what Network Tester accepts.";
    private const int BitsPerByte = 8;
    private const double BitsPerMegabit = 1e6;

    public static GrantDecision Grant(TestSpec requested, DeviceLimits limits, LinkSettings link, GrantContext context)
    {
        ArgumentNullException.ThrowIfNull(requested);
        ArgumentNullException.ThrowIfNull(limits);
        ArgumentNullException.ThrowIfNull(link);
        ArgumentNullException.ThrowIfNull(context);

        if (!IsStructurallyValid(requested))
        {
            return GrantDecision.Refuse(TestRejectReason.LimitExceeded, OutsideWhatIsAccepted, heavy: false);
        }

        return requested switch
        {
            UdpEchoSpec echo => GrantEcho(echo, limits, link, context),
            TcpConnectSpec connect => GrantConnect(connect, context),
            TcpThroughputSpec throughput => GrantThroughput(throughput, limits, link, context),
            PathMtuSpec mtu => GrantMtu(mtu, context),
            _ => GrantDecision.Refuse(
                TestRejectReason.UnknownKind, $"{context.ResponderName} does not know this kind of test.", heavy: false),
        };
    }

    /// <summary>Throughput is always heavy; an echo is heavy above <see cref="HeavyThresholdBitsPerSecond"/>.</summary>
    public static bool IsHeavy(TestSpec spec, LinkSettings link)
    {
        ArgumentNullException.ThrowIfNull(spec);
        ArgumentNullException.ThrowIfNull(link);
        return spec switch
        {
            UdpEchoSpec echo => EchoBitsPerSecond(echo) > HeavyThresholdBitsPerSecond(link),
            TcpThroughputSpec => true,
            TcpConnectSpec or PathMtuSpec => false,
            _ => throw new ArgumentOutOfRangeException(nameof(spec), spec.GetType().Name, "Unknown test kind."),
        };
    }

    /// <summary>
    /// On-wire bits per second in one direction: rate x average (payload + UDP/IPv4 overhead) x 8, with one large
    /// probe every <c>LargeEvery</c>-th (M-9). Rounded half-up to whole bits; saturates at <see cref="long.MaxValue"/>
    /// so an absurd unclamped spec still reads as heavy.
    /// </summary>
    public static long EchoBitsPerSecond(UdpEchoSpec spec)
    {
        ArgumentNullException.ThrowIfNull(spec);
        Int128 every = spec.LargeEvery > 0 ? spec.LargeEvery : 1;
        var bytesPerCycle = spec.LargeEvery > 0
            ? ((Int128)spec.SmallPayloadBytes * (every - 1)) + spec.LargePayloadBytes
            : spec.SmallPayloadBytes;
        var wireBytesPerCycle = bytesPerCycle + (NetworkTesterDefaults.UdpIPv4OverheadBytes * every);
        var bitsPerCycleSecond = (Int128)spec.RatePps * BitsPerByte * wireBytesPerCycle;
        var bitsPerSecond = (bitsPerCycleSecond + (every / 2)) / every;
        return bitsPerSecond > long.MaxValue ? long.MaxValue : (long)bitsPerSecond;
    }

    /// <summary>max(1 % of the effective link speed, 256 kbit/s).</summary>
    public static long HeavyThresholdBitsPerSecond(LinkSettings link)
    {
        ArgumentNullException.ThrowIfNull(link);
        var fraction = (long)Rounding.HalfUp(
            NetworkTesterDefaults.HeavyLinkFraction * link.EffectiveLinkSpeedMbps * BitsPerMegabit);
        return Math.Max(fraction, NetworkTesterDefaults.HeavyFloorBitsPerSecond);
    }

    private static GrantDecision GrantEcho(UdpEchoSpec echo, DeviceLimits limits, LinkSettings link, GrantContext context)
    {
        var responder = context.ResponderName;
        var reasons = new List<string>();
        var granted = echo;

        if (granted.RatePps > limits.MaxProbeRatePps)
        {
            granted = granted with { RatePps = limits.MaxProbeRatePps };
            reasons.Add($"{responder} allows at most {DisplayText.Count(limits.MaxProbeRatePps)} probes per second, so the test sends that.");
        }

        var heavy = IsHeavy(granted, link);
        if (heavy && HeavyRefusal(limits, context) is { } refusal)
        {
            return refusal;
        }

        var maxDuration = heavy ? limits.MaxHeavyLatencyDuration : limits.MaxLightLatencyDuration;
        if (granted.Duration > maxDuration)
        {
            granted = granted with { Duration = maxDuration };
            reasons.Add($"{responder} allows latency runs of at most {DisplayText.Duration(maxDuration)}, so the run lasts that.");
        }

        return GrantDecision.Accept(granted, reasons, heavy);
    }

    private static GrantDecision GrantConnect(TcpConnectSpec connect, GrantContext context)
    {
        var responder = context.ResponderName;
        var reasons = new List<string>();
        var granted = connect;

        if (granted.Attempts > NetworkTesterDefaults.MaxConnectAttempts)
        {
            granted = granted with { Attempts = NetworkTesterDefaults.MaxConnectAttempts };
            reasons.Add($"{responder} allows at most {DisplayText.Count(NetworkTesterDefaults.MaxConnectAttempts)} connect tries, so the test makes that many.");
        }

        // A longer interval makes the test lighter, so this is the one clamp that raises a number.
        if (granted.Interval < NetworkTesterDefaults.MinConnectInterval)
        {
            granted = granted with { Interval = NetworkTesterDefaults.MinConnectInterval };
            reasons.Add($"{responder} allows one connect try every {DisplayText.MsShort(NetworkTesterDefaults.MinConnectInterval.TotalMilliseconds)} at most, so the tries are that far apart.");
        }

        if (granted.Timeout > NetworkTesterDefaults.MaxConnectTimeout)
        {
            granted = granted with { Timeout = NetworkTesterDefaults.MaxConnectTimeout };
            reasons.Add($"{responder} allows a connect timeout of at most {DisplayText.Duration(NetworkTesterDefaults.MaxConnectTimeout)}, so the test waits that long.");
        }

        return GrantDecision.Accept(granted, reasons, heavy: false);
    }

    private static GrantDecision GrantThroughput(
        TcpThroughputSpec throughput, DeviceLimits limits, LinkSettings link, GrantContext context)
    {
        var responder = context.ResponderName;
        if (!link.AllowThroughputFromPeer)
        {
            return GrantDecision.Refuse(
                TestRejectReason.NotAllowed,
                $"{responder} does not allow throughput tests from {context.RequesterName}.",
                heavy: true);
        }

        if (HeavyRefusal(limits, context) is { } refusal)
        {
            return refusal;
        }

        var reasons = new List<string>();
        var granted = throughput;

        var rateCap = Math.Min(link.EffectiveLinkSpeedMbps, limits.MaxThroughputMbps ?? int.MaxValue);
        if (granted.RateMbps > rateCap)
        {
            granted = granted with { RateMbps = rateCap };
            reasons.Add($"{responder} allows at most {DisplayText.Mbps(rateCap)}, so the test runs at that.");
        }

        var durationCap = NetworkTesterDefaults.ThroughputMaxDurationPerDirection < limits.MaxDurationPerDirection
            ? NetworkTesterDefaults.ThroughputMaxDurationPerDirection
            : limits.MaxDurationPerDirection;
        if (granted.DurationPerDirection > durationCap)
        {
            granted = granted with { DurationPerDirection = durationCap };
            reasons.Add($"{responder} allows at most {DisplayText.Duration(durationCap)} each way, so each direction runs for that.");
        }

        if (granted.Streams > limits.MaxStreams)
        {
            granted = granted with { Streams = limits.MaxStreams };
            reasons.Add($"{responder} allows at most {DisplayText.Count(limits.MaxStreams)} streams, so the test uses that.");
        }

        return GrantDecision.Accept(granted, reasons, heavy: true);
    }

    private static GrantDecision GrantMtu(PathMtuSpec mtu, GrantContext context)
    {
        var responder = context.ResponderName;
        var reasons = new List<string>();
        var granted = mtu;

        if (granted.TriesPerSize > NetworkTesterDefaults.MaxMtuTriesPerSize)
        {
            granted = granted with { TriesPerSize = NetworkTesterDefaults.MaxMtuTriesPerSize };
            reasons.Add($"{responder} allows at most {DisplayText.Count(NetworkTesterDefaults.MaxMtuTriesPerSize)} tries per size, so the test makes that many.");
        }

        if (granted.PerTryTimeout > NetworkTesterDefaults.MaxMtuPerTryTimeout)
        {
            granted = granted with { PerTryTimeout = NetworkTesterDefaults.MaxMtuPerTryTimeout };
            reasons.Add($"{responder} allows at most {DisplayText.Duration(NetworkTesterDefaults.MaxMtuPerTryTimeout)} per try, so the test waits that long.");
        }

        return GrantDecision.Accept(granted, reasons, heavy: false);
    }

    private static GrantDecision? HeavyRefusal(DeviceLimits limits, GrantContext context)
    {
        if (!context.HeavyLeaseFree)
        {
            return GrantDecision.Refuse(
                TestRejectReason.Busy,
                $"{context.ResponderName} is busy with another heavy test; try again when it ends.",
                heavy: true);
        }

        if (context.HeavyTestsInLastHour >= limits.MaxHeavyTestsPerHour)
        {
            return GrantDecision.Refuse(
                TestRejectReason.LimitExceeded,
                $"{context.ResponderName} allows at most {DisplayText.Count(limits.MaxHeavyTestsPerHour)} heavy tests per hour; try again later.",
                heavy: true);
        }

        return null;
    }

    /// <summary>Admission bounds (FEATURES 2.7.6): a spec outside them is hostile or broken, never clamped.</summary>
    private static bool IsStructurallyValid(TestSpec spec) => spec switch
    {
        UdpEchoSpec echo =>
            echo.RatePps > 0
            && IsEchoPayload(echo.SmallPayloadBytes)
            && IsEchoPayload(echo.LargePayloadBytes)
            && echo.LargeEvery >= 0
            && echo.Duration > TimeSpan.Zero
            && echo.WarmupProbes >= 0
            && echo.LateThreshold > TimeSpan.Zero
            && Enum.IsDefined(echo.Schedule)
            && echo.Dscp is >= 0 and <= NetworkTesterDefaults.MaxDscp,
        TcpConnectSpec connect =>
            connect.Attempts > 0
            && connect.Interval > TimeSpan.Zero
            && connect.Interval <= NetworkTesterDefaults.MaxConnectInterval
            && connect.Timeout > TimeSpan.Zero,
        TcpThroughputSpec throughput =>
            Enum.IsDefined(throughput.Direction)
            && throughput.RateMbps >= NetworkTesterDefaults.ThroughputMinRateMbps
            && throughput.DurationPerDirection >= NetworkTesterDefaults.ThroughputMinDurationPerDirection
            && throughput.Omit >= TimeSpan.Zero
            && throughput.Omit < NetworkTesterDefaults.ThroughputMinDurationPerDirection
            && throughput.Omit.Ticks % TimeSpan.TicksPerSecond == 0
            && throughput.Streams > 0
            && throughput.WriteBytes is > 0 and <= NetworkTesterDefaults.ThroughputMaxWriteBytes
            && throughput.WindowOverrideBytes is null or (> 0 and <= NetworkTesterDefaults.ThroughputMaxWindowOverrideBytes),
        PathMtuSpec mtu =>
            Enum.IsDefined(mtu.Direction)
            && IsMtuRange(mtu.AddressFamily, mtu.FloorBytes, mtu.CeilingBytes)
            && mtu.TriesPerSize > 0
            && mtu.PerTryTimeout > TimeSpan.Zero,
        _ => true,
    };

    private static bool IsEchoPayload(int bytes) =>
        bytes is >= NetworkTesterDefaults.EchoMinPayloadBytes and <= NetworkTesterDefaults.EchoMaxPayloadBytesIPv4;

    private static bool IsMtuRange(IpVersion family, int floor, int ceiling)
    {
        var (lowest, highest) = family switch
        {
            IpVersion.IPv4 => (NetworkTesterDefaults.MtuFloorPayloadIPv4, NetworkTesterDefaults.MtuMaxProbeBytesIPv4),
            IpVersion.IPv6 => (NetworkTesterDefaults.MtuFloorPayloadIPv6, NetworkTesterDefaults.MtuMaxProbeBytesIPv6),
            _ => (0, -1),
        };
        return floor >= lowest && ceiling <= highest && floor <= ceiling;
    }
}
