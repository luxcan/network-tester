using NetworkTester.Domain.HostMetrics;
using NetworkTester.Domain.Runs;

namespace NetworkTester.Engine.Runs;

/// <summary>
/// One device's per-second host samples as <see cref="SampleChunk"/>s, one per hour of the run (PRP 08 codec), for the
/// initiator's two series and the responder's own (PRP 13): the stored series equals the live one.
/// </summary>
internal static class HostMetricsChunks
{
    public static IReadOnlyList<SampleChunk> Build(RunId runId, DateTimeOffset runStartUtc, IReadOnlyList<HostMetricsSample> samples, SampleChunkKind kind)
    {
        ArgumentNullException.ThrowIfNull(samples);
        var chunks = new List<SampleChunk>();
        foreach (var group in samples.GroupBy(h => HourOf(runStartUtc, new DateTimeOffset(h.UtcTicks, TimeSpan.Zero))))
        {
            var items = group.ToList();
            chunks.Add(new SampleChunk(
                runId, kind, group.Key, new DateTimeOffset(items[0].UtcTicks, TimeSpan.Zero), new DateTimeOffset(items[^1].UtcTicks, TimeSpan.Zero),
                items.Count, SampleChunkCodec.EncodeHostMetrics(items, kind)));
        }

        return chunks;
    }

    private static int HourOf(DateTimeOffset runStartUtc, DateTimeOffset utc) => Math.Max(0, (int)Math.Floor((utc - runStartUtc).TotalHours));
}
