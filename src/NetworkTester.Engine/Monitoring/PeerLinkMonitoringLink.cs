using System.Net;
using NetworkTester.Domain.Devices;
using NetworkTester.Domain.Runs;
using NetworkTester.Engine.Peers;
using NetworkTester.Engine.Runs;
using NetworkTester.Protocol.Framing;
using NetworkTester.Protocol.Messages;

namespace NetworkTester.Engine.Monitoring;

/// <summary>The engine's <see cref="IMonitoringLink"/>: the pair's long-lived peer link (P-5 extension, PRP 14 G1).</summary>
internal sealed class PeerLinkMonitoringLink(PeerLinkManager links, MonitoringPeerLinkHandler handler) : IMonitoringLink
{
    private static readonly string[] s_replies = [MessageTypes.TestAccept, MessageTypes.TestReject, MessageTypes.Error];

    public IPAddress? RemoteAddressOf(DeviceId peer) => links.RemoteAddressOf(peer);

    public async Task<Envelope?> RequestSegmentAsync(DeviceId peer, RunId segment, TestRequestBody request, CancellationToken ct) =>
        await links.RequestAsync(peer, MessageTypes.TestRequest, request, segment, s_replies, RunSession.ReplyTimeout, ct).ConfigureAwait(false);

    public ValueTask<bool> SendAsync<T>(DeviceId peer, string type, T body, RunId? segment, CancellationToken ct) =>
        links.TrySendAsync(peer, type, body, segment, ct);

    public IDisposable Subscribe(RunId segment, Action<Envelope> onFrame) => handler.Subscribe(segment, onFrame);
}
