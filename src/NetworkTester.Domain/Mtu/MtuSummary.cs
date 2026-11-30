using NetworkTester.Domain.Specs;

namespace NetworkTester.Domain.Mtu;

/// <summary>
/// Path MTU per direction (M-14): largest passing payload + 28 (IPv4) / + 48 (IPv6); null when even the floor
/// failed. ICMP returned = true when a lost size was followed by a local "message too large" at or below it, false
/// when oversized probes were blackholed, null when nothing was lost.
/// </summary>
public sealed record MtuSummary(
    IpVersion Family,
    int? ForwardPathMtu,
    int? ReversePathMtu,
    int? ForwardLargestPayload,
    int? ReverseLargestPayload,
    int? LocalPmtuCacheBytes,
    bool? FragmentsPass,
    bool? IcmpReturnedForward,
    bool? IcmpReturnedReverse)
{
    /// <summary>The smaller direction's path MTU, when both are known.</summary>
    public int? SmallerPathMtu => ForwardPathMtu is { } forward && ReversePathMtu is { } reverse
        ? Math.Min(forward, reverse)
        : null;

    /// <summary>"about &lt;1500 − MTU&gt; B tunnel overhead likely", when the smaller path MTU is under 1,500.</summary>
    public int? OverheadGuessBytes => SmallerPathMtu is { } mtu && mtu < NetworkTesterDefaults.StandardMtuBytes
        ? NetworkTesterDefaults.StandardMtuBytes - mtu
        : null;

    /// <summary>Both directions carry the 1,300 B large probe (path MTU ≥ 1,328 B on IPv4, 1,348 B on IPv6).</summary>
    public bool BothPassLargeProbe => SmallerPathMtu is { } mtu
        && mtu >= NetworkTesterDefaults.EchoLargePayloadBytes + MtuAnalyzer.OverheadBytes(Family);
}
