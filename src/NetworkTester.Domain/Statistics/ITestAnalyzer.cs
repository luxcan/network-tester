namespace NetworkTester.Domain.Statistics;

/// <summary>
/// A pure analyser: raw data in, an immutable summary out. No sockets, no clocks, no I/O (contracts.md § 5.3).
/// </summary>
public interface ITestAnalyzer<in TRaw, out TSummary>
{
    TSummary Analyze(TRaw raw);
}
