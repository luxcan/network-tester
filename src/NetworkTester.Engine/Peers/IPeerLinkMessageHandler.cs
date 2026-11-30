using NetworkTester.Domain.Devices;
using NetworkTester.Engine.Control;
using NetworkTester.Protocol.Framing;

namespace NetworkTester.Engine.Peers;

/// <summary>
/// A later PRP's frames on the peer link: PRP 12 the clock part of PeerStatus, PRP 14 the monitoring session frames,
/// PRP 20 ReachabilityRequest / Report. Called on the link's read loop, one frame at a time.
/// </summary>
internal interface IPeerLinkMessageHandler
{
    IReadOnlyCollection<string> Types { get; }

    Task HandleAsync(DeviceId peer, ControlConnection link, Envelope message, CancellationToken ct);
}
