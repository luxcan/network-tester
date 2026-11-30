using NetworkTester.Domain.HostMetrics;

namespace NetworkTester.Domain.Tests.Support;

/// <summary>
/// One device's per-second host samples: <c>HostSeries.Steady(start, 12).WithBusiest(3, 3, 88).Build()</c>. Defaults
/// are a quiet wired PC on a 1 Gbit/s card carrying 400 Mbit/s of test traffic.
/// </summary>
internal sealed class HostSeries
{
    private readonly List<HostMetricsSample> _samples;

    private HostSeries(List<HostMetricsSample> samples) => _samples = samples;

    public static HostSeries Steady(DateTimeOffset start, int seconds, double cpu = 18, double busiest = 31) =>
        new([.. Enumerable.Range(0, seconds).Select(i => new HostMetricsSample(
            (start + TimeSpan.FromSeconds(i)).UtcTicks,
            cpu,
            busiest,
            2.5,
            "Ethernet",
            Summaries.GigabitBps,
            true,
            400_000_000,
            20_000_000,
            0,
            0,
            0,
            0,
            0.01,
            ConnectionKind.Wired,
            null,
            false,
            "Synced ±1.2 ms"))]);

    public HostSeries WithBusiest(int fromSecond, int count, double busiest) =>
        With(fromSecond, count, s => s with { BusiestCorePct = busiest });

    public HostSeries With(int fromSecond, int count, Func<HostMetricsSample, HostMetricsSample> change)
    {
        for (var i = fromSecond; i < fromSecond + count; i++)
        {
            _samples[i] = change(_samples[i]);
        }

        return this;
    }

    public HostSeries All(Func<HostMetricsSample, HostMetricsSample> change) => With(0, _samples.Count, change);

    public IReadOnlyList<HostMetricsSample> Build() => [.. _samples];
}
