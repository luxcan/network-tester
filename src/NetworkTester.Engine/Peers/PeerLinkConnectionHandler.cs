using NetworkTester.Engine.Control;

namespace NetworkTester.Engine.Peers;

/// <summary>The <c>peerLink</c> purpose of the control listener: inbound links go to <see cref="PeerLinkManager"/>.</summary>
internal sealed class PeerLinkConnectionHandler(PeerLinkManager links) : IControlConnectionHandler
{
    public string Purpose => ControlPurposes.PeerLink;

    public Task HandleAsync(ControlConnection connection, CancellationToken ct) => links.ServeInboundAsync(connection, ct);
}
