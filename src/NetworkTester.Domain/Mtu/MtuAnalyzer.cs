using NetworkTester.Domain.Samples;
using NetworkTester.Domain.Specs;

namespace NetworkTester.Domain.Mtu;

/// <summary>The outcome of Find MTU's binary search per direction (M-14).</summary>
public static class MtuAnalyzer
{
    /// <summary>M-14: IP + UDP header bytes: 28 on IPv4, 48 on IPv6.</summary>
    public static int OverheadBytes(IpVersion family) => family switch
    {
        IpVersion.IPv4 => NetworkTesterDefaults.UdpIPv4OverheadBytes,
        IpVersion.IPv6 => NetworkTesterDefaults.UdpIPv6OverheadBytes,
        _ => throw new ArgumentOutOfRangeException(nameof(family), family, "Unknown address family."),
    };

    /// <summary>M-14 the other way round: the largest passing payload behind a path MTU (a peer's <c>Result.mtu</c> carries only the path MTU).</summary>
    public static int LargestPayload(int pathMtuBytes, IpVersion family) => pathMtuBytes - OverheadBytes(family);

    /// <summary>
    /// M-14 over the tries in try order. A size passes when any of its tries was acknowledged; the non-DF fragment
    /// probe is not part of the search and only decides <see cref="MtuSummary.FragmentsPass"/>. The local PMTU cache
    /// is the OS's report, else (smallest payload this device refused to send − 1) + overhead.
    /// </summary>
    public static MtuSummary Analyze(IReadOnlyList<MtuProbeResult> results, IpVersion family, int? osReportedPmtuBytes)
    {
        ArgumentNullException.ThrowIfNull(results);
        var overhead = OverheadBytes(family);
        var forward = Direction(results, TestDirection.InitiatorToResponder);
        var reverse = Direction(results, TestDirection.ResponderToInitiator);
        var noDf = results.Where(r => r.NoDf).ToArray();
        bool? fragmentsPass = noDf.Length == 0 ? null : noDf.Any(r => r.Acked);
        var localRefusals = forward.Where(r => r.LocalMessageSize).Select(r => r.SizeBytes).ToArray();
        var localCache = osReportedPmtuBytes ?? (localRefusals.Length == 0 ? null : localRefusals.Min() - 1 + overhead);
        var forwardLargest = LargestPassing(forward);
        var reverseLargest = LargestPassing(reverse);
        return new MtuSummary(
            family,
            forwardLargest + overhead,
            reverseLargest + overhead,
            forwardLargest,
            reverseLargest,
            localCache,
            fragmentsPass,
            IcmpReturned(forward),
            IcmpReturned(reverse));
    }

    private static MtuProbeResult[] Direction(IReadOnlyList<MtuProbeResult> results, TestDirection direction) =>
        results.Where(r => r.Direction == direction && !r.NoDf).ToArray();

    private static int? LargestPassing(MtuProbeResult[] tries)
    {
        var passing = tries.Where(r => r.Acked).Select(r => r.SizeBytes).ToArray();
        return passing.Length == 0 ? null : passing.Max();
    }

    /// <summary>
    /// True when a size that was lost on the network is followed, later in try order, by a local "message too large"
    /// at or below it; false when sizes were lost without that (blackholed); null when nothing was lost.
    /// </summary>
    private static bool? IcmpReturned(MtuProbeResult[] tries)
    {
        var passed = tries.Where(r => r.Acked).Select(r => r.SizeBytes).ToHashSet();
        var anyLost = false;
        for (var i = 0; i < tries.Length; i++)
        {
            var lost = tries[i];
            if (lost.Acked || lost.LocalMessageSize || passed.Contains(lost.SizeBytes))
            {
                continue;
            }

            anyLost = true;
            for (var later = i + 1; later < tries.Length; later++)
            {
                if (tries[later].LocalMessageSize && tries[later].SizeBytes <= lost.SizeBytes)
                {
                    return true;
                }
            }
        }

        return anyLost ? false : null;
    }
}
