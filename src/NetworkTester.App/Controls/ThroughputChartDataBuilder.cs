using NetworkTester.Domain;
using NetworkTester.Domain.Samples;
using NetworkTester.Domain.Specs;
using NetworkTester.Engine.Runs;

namespace NetworkTester.App.Controls;

/// <summary>
/// Pure: a run's receiver-side throughput seconds as <see cref="ThroughputChartData"/>. Mbit/s = bytes × 8 / 10⁶ (M-13);
/// the reverse direction is drawn after the forward one (its seconds follow the forward's last second), as in
/// RunDetail.dc.html.
/// </summary>
public static class ThroughputChartDataBuilder
{
    private const double BitsPerByte = 8;
    private const double BitsPerMegabit = 1e6;
    private const int Directions = 2;

    public static ThroughputChartData FromRun(RunSnapshot snapshot, double? chosenRateMbps)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var forward = Direction(snapshot.ThroughputSeconds, TestDirection.InitiatorToResponder);
        var reverse = Direction(snapshot.ThroughputSeconds, TestDirection.ResponderToInitiator);
        var offset = forward.Count > 0 ? forward[^1].Second + 1 : 0;

        var perDirection = (snapshot.Request.DurationPerDirection ?? NetworkTesterDefaults.ThroughputDefaultDurationPerDirection)
            + NetworkTesterDefaults.ThroughputOmit;
        var end = reverse.Count > 0 ? offset + reverse[^1].Second + 1 : offset;
        var total = Math.Max(perDirection.TotalSeconds * Directions, end);

        return new ThroughputChartData(
            [.. forward.Select(i => (double)i.Second)],
            [.. forward.Select(Mbps)],
            [.. forward.Select(i => i.IsOmit)],
            [.. reverse.Select(i => (double)(offset + i.Second))],
            [.. reverse.Select(Mbps)],
            [.. reverse.Select(i => i.IsOmit)],
            chosenRateMbps,
            total);
    }

    private static List<ThroughputInterval> Direction(IReadOnlyList<ThroughputInterval> seconds, TestDirection direction) =>
        [.. seconds.Where(i => i.Direction == direction).OrderBy(i => i.Second)];

    private static double Mbps(ThroughputInterval interval) => interval.ReceivedBytes * BitsPerByte / BitsPerMegabit;
}
