using NetworkTester.Domain.HostMetrics;
using NetworkTester.Domain.Latency;
using NetworkTester.Domain.Mtu;
using NetworkTester.Domain.Throughput;

namespace NetworkTester.Domain.Runs;

/// <summary>
/// The analysed results of a run, stored with it and never recomputed (CLAUDE.md Measurement). A phase that did not
/// run leaves its summary null; <see cref="Host"/> is filled for every run (PRP 13).
/// </summary>
public sealed record RunSummary
{
    public static RunSummary Empty { get; } = new();

    public LatencySummary? Latency { get; init; }

    public ConnectTimeSummary? Connect { get; init; }

    public ThroughputSummary? Throughput { get; init; }

    public LoadedLatencySummary? UnderLoad { get; init; }

    public MtuSummary? Mtu { get; init; }

    public HostMetricsSummary? Host { get; init; }
}
