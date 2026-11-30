namespace NetworkTester.Protocol.Messages;

/// <summary>What the dial-back saw (protocol.md P-4.1).</summary>
public sealed record ReachabilityReportBody(
    ReachabilityResult Control,
    ReachabilityResult DataTcp,
    ReachabilityResult DataUdp,
    DateTimeOffset CheckedUtc);
