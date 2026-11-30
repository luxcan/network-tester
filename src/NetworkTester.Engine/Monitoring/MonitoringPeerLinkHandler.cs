using System.Collections.Concurrent;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using NetworkTester.Domain.Devices;
using NetworkTester.Domain.Latency;
using NetworkTester.Domain.Runs;
using NetworkTester.Domain.Statistics;
using NetworkTester.Engine.Control;
using NetworkTester.Engine.Peers;
using NetworkTester.Engine.Persistence;
using NetworkTester.Engine.Sessions;
using NetworkTester.Protocol;
using NetworkTester.Protocol.Framing;
using NetworkTester.Protocol.Messages;
using NetworkTester.Protocol.Serialization;

namespace NetworkTester.Engine.Monitoring;

/// <summary>
/// Monitoring's frames on the peer link (PRP 14, P-5 extension). A frame carrying the run id of one of THIS device's
/// segments goes to its <see cref="PairMonitor"/> (the responder's per-minute Results, its Stop); a TestRequest, Start
/// or Stop of the peer's segments goes to the <see cref="ResponderSessionHost"/>; a <c>MonitoringMinute</c> from the
/// pair's designated initiator is stored in this device's own Rollups (§8 Q1, G9) - a minute from the side that is NOT
/// the initiator, or one that does not decode, is dropped (a frame from the wire is hostile).
/// </summary>
internal sealed partial class MonitoringPeerLinkHandler(
    ResponderSessionHost responder,
    IDeviceStore devices,
    IRollupStore rollups,
    TimeProvider time,
    ILogger<MonitoringPeerLinkHandler> logger) : IPeerLinkMessageHandler
{
    private static readonly TimeSpan s_futureTolerance = TimeSpan.FromMinutes(2);

    private readonly ConcurrentDictionary<RunId, Action<Envelope>> _segments = new();

    /// <summary>A shared minute was stored (engine thread): the monitoring service refreshes the pair's live values.</summary>
    public event EventHandler<MinuteReceivedEventArgs>? MinuteReceived;

    public IReadOnlyCollection<string> Types { get; } =
    [
        MessageTypes.TestRequest, MessageTypes.Start, MessageTypes.Stop, MessageTypes.Result, MessageTypes.Progress, MessageTypes.MonitoringMinute,
    ];

    public IDisposable Subscribe(RunId segment, Action<Envelope> onFrame)
    {
        ArgumentNullException.ThrowIfNull(onFrame);
        if (!_segments.TryAdd(segment, onFrame))
        {
            throw new InvalidOperationException("That segment already has a subscriber.");
        }

        return new Subscription(this, segment);
    }

    public async Task HandleAsync(DeviceId peer, ControlConnection link, Envelope message, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(link);
        ArgumentNullException.ThrowIfNull(message);
        if (message.RunId is { } run && _segments.TryGetValue(run, out var onFrame))
        {
            onFrame(message);
            return;
        }

        switch (message.Type)
        {
            case MessageTypes.TestRequest or MessageTypes.Start or MessageTypes.Stop:
                await responder.HandlePeerLinkFrameAsync(link, message, ct).ConfigureAwait(false);
                return;
            case MessageTypes.MonitoringMinute:
                await OnMinuteAsync(peer, link, message, ct).ConfigureAwait(false);
                return;
            default:
                // A Result or Progress of a segment that already ended here: nothing to do.
                return;
        }
    }

    /// <summary>The wire minute as a stored rollup, or null when it does not fit one minute of monitoring.</summary>
    internal static MinuteRollup? ToRollup(DeviceId peer, MonitoringMinuteBody body, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(body);
        if (MinuteRollupBuilder.MinuteOf(body.MinuteUtc) != body.MinuteUtc || body.MinuteUtc > nowUtc + s_futureTolerance)
        {
            return null;
        }

        try
        {
            LogHistogram.FromBytes(body.Histogram);
        }
        catch (FormatException)
        {
            return null;
        }

        return new MinuteRollup(
            peer,
            body.MinuteUtc,
            (int)body.Sent,
            (int)body.Received,
            body.LostForward is { } forward ? (int)forward : null,
            body.LostReverse is { } reverse ? (int)reverse : null,
            body.MinUs,
            body.Histogram,
            body.JitterMeanUs,
            (int)body.LongestGapMs,
            body.UnderLoad,
            body.Label,
            IsHourly: false);
    }

    /// <summary>A finished minute as the peer receives it (§8 Q1).</summary>
    internal static MonitoringMinuteBody ToBody(MinuteRollup rollup, int ratePps)
    {
        ArgumentNullException.ThrowIfNull(rollup);
        return new MonitoringMinuteBody(
            rollup.MinuteUtc,
            rollup.Sent,
            rollup.Received,
            rollup.HistogramBytes,
            rollup.LongestGapMs,
            rollup.UnderLoad,
            ratePps,
            rollup.LostForward,
            rollup.LostReverse,
            rollup.MinUs,
            rollup.JitterMeanUs,
            rollup.Label);
    }

    private async Task OnMinuteAsync(DeviceId peer, ControlConnection link, Envelope message, CancellationToken ct)
    {
        MonitoringMinuteBody body;
        try
        {
            body = MessageSerializer.Unwrap<MonitoringMinuteBody>(message);
        }
        catch (Exception ex) when (ex is JsonException or InvalidDataException)
        {
            await link.SendErrorAsync(ErrorCodes.BadMessage, ex is InvalidDataException ? ex.Message : null, null, ct).ConfigureAwait(false);
            return;
        }

        var local = await devices.GetLocalAsync(ct).ConfigureAwait(false);
        var row = await devices.FindPeerAsync(peer, ct).ConfigureAwait(false);
        if (local is null || row is null || row.IsRevoked || PeerLinkManager.IsDesignatedDialler(local, row))
        {
            LogMinuteDropped(logger, peer, "not from the pair's initiator");
            return;
        }

        if (ToRollup(peer, body, time.GetUtcNow()) is not { } rollup)
        {
            LogMinuteDropped(logger, peer, "not one minute of monitoring");
            return;
        }

        await rollups.AppendAsync(rollup, ct).ConfigureAwait(false);
        MinuteReceived?.Invoke(this, new MinuteReceivedEventArgs(peer, rollup, body.RatePps));
    }

    [LoggerMessage(EventId = 14020, Level = LogLevel.Warning, Message = "A monitoring minute from {Peer} was dropped: {Reason}")]
    private static partial void LogMinuteDropped(ILogger logger, DeviceId peer, string reason);

    private sealed class Subscription(MonitoringPeerLinkHandler owner, RunId segment) : IDisposable
    {
        public void Dispose() => owner._segments.TryRemove(segment, out _);
    }
}
