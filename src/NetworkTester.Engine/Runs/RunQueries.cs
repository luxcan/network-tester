using NetworkTester.Domain.Devices;
using NetworkTester.Domain.HostMetrics;
using NetworkTester.Domain.Latency;
using NetworkTester.Domain.Runs;
using NetworkTester.Domain.Samples;
using NetworkTester.Engine.Persistence;

namespace NetworkTester.Engine.Runs;

/// <summary>A stored run as the same <see cref="RunSnapshot"/> the live run showed: the run row plus its per-second chunks.</summary>
public sealed class RunQueries(IRunStore runs, IDeviceStore devices) : IRunQueries
{
    public async Task<RunSnapshot?> LoadSnapshotAsync(RunId id, CancellationToken ct)
    {
        var run = await runs.GetAsync(id, ct).ConfigureAwait(false);
        if (run is null)
        {
            return null;
        }

        var local = await devices.GetLocalAsync(ct).ConfigureAwait(false);
        var peer = await devices.FindPeerAsync(run.PeerId, ct).ConfigureAwait(false);
        var link = await devices.GetLinkSettingsAsync(run.PeerId, ct).ConfigureAwait(false);
        try
        {
            var seconds = new List<SecondInterval>();
            var spans = new List<LoadedSpan>();
            await foreach (var chunk in runs.ReadChunksAsync(id, SampleChunkKind.Intervals1s, ct).ConfigureAwait(false))
            {
                var decoded = SampleChunkCodec.DecodeIntervals(chunk.Payload);
                seconds.AddRange(decoded.Seconds);
                spans.AddRange(decoded.LoadedSpans);
            }

            var throughput = new List<ThroughputInterval>();
            await foreach (var chunk in runs.ReadChunksAsync(id, SampleChunkKind.ThroughputIntervals, ct).ConfigureAwait(false))
            {
                throughput.AddRange(SampleChunkCodec.DecodeThroughput(chunk.Payload));
            }

            var localHost = await ReadHostAsync(id, SampleChunkKind.HostMetricsLocal, ct).ConfigureAwait(false);
            var peerHost = await ReadHostAsync(id, SampleChunkKind.HostMetricsPeer, ct).ConfigureAwait(false);
            return RunSnapshotBuilder.Build(
                run,
                local?.Name ?? run.StartedBy.DeviceName,
                peer?.Name ?? run.PeerId.ToString(),
                RunActivityText.SetupText(run, link),
                seconds,
                spans,
                throughput,
                localHost,
                peerHost,
                [],
                isLive: false,
                TimeSpan.Zero);
        }
        catch (InvalidDataException ex)
        {
            throw new InvalidDataException($"Run {id}: {ex.Message}", ex);
        }
    }

    public Task<IReadOnlyList<RunListItem>> ListForPeerAsync(DeviceId peerId, DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken ct) =>
        runs.ListForPeerAsync(peerId, fromUtc, toUtc, ct);

    private async Task<List<HostMetricsSample>> ReadHostAsync(RunId id, SampleChunkKind kind, CancellationToken ct)
    {
        var samples = new List<HostMetricsSample>();
        await foreach (var chunk in runs.ReadChunksAsync(id, kind, ct).ConfigureAwait(false))
        {
            samples.AddRange(SampleChunkCodec.DecodeHostMetrics(chunk.Payload));
        }

        return samples;
    }
}
