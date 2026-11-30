namespace NetworkTester.Engine.Export;

/// <summary>
/// The two sites of a Copy summary: names, each one's offset from UTC (the peer's as it last reported it; null = unknown,
/// "Branch-02 local time unknown") and the device that measured ("measured from HQ").
/// </summary>
public sealed record SummarySites(string LocalName, TimeSpan LocalUtcOffset, string PeerName, TimeSpan? PeerUtcOffset, string MeasuredFrom);
