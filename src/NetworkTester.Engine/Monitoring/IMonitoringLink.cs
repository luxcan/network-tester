using System.Net;
using NetworkTester.Domain.Devices;
using NetworkTester.Domain.Runs;
using NetworkTester.Protocol.Framing;
using NetworkTester.Protocol.Messages;

namespace NetworkTester.Engine.Monitoring;

/// <summary>
/// What a <see cref="PairMonitor"/> needs from the pair's peer link (PRP 14 G1): request a segment, send its Start and
/// Stop and the finished minutes, and hear the responder's frames for a segment (its per-minute Results, a Stop). The
/// engine's is <see cref="PeerLinkMonitoringLink"/>; tests script one.
/// </summary>
internal interface IMonitoringLink
{
    /// <summary>The peer's address as the link sees it (the data port's admission is bound to it); null without a link.</summary>
    IPAddress? RemoteAddressOf(DeviceId peer);

    /// <summary>The <c>TestRequest</c> of a segment: the peer's TestAccept, TestReject or Error, or null (no link, no answer in 5 s).</summary>
    Task<Envelope?> RequestSegmentAsync(DeviceId peer, RunId segment, TestRequestBody request, CancellationToken ct);

    /// <summary>One frame on the link; false when there is no link or the write failed.</summary>
    ValueTask<bool> SendAsync<T>(DeviceId peer, string type, T body, RunId? segment, CancellationToken ct);

    /// <summary>The peer's frames carrying <paramref name="segment"/>'s run id, until the subscription is disposed.</summary>
    IDisposable Subscribe(RunId segment, Action<Envelope> onFrame);
}
