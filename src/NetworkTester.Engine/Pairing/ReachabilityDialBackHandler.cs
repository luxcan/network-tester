using NetworkTester.Engine.Control;
using NetworkTester.Engine.Persistence;
using NetworkTester.Engine.Sessions;
using NetworkTester.Protocol.Messages;

namespace NetworkTester.Engine.Pairing;

/// <summary>
/// The <c>reachability</c> purpose (P-5, P-7.5): the listener has already answered HelloAck to a pending (or pinned)
/// peer. During pairing this only waits for its <c>Bye</c> or for it to close. PRP 20: a PAIRED peer that dials back for
/// Settings' "Check reachability" is served by <see cref="ResponderSessionHost"/>, which arms its one TCP connect and one
/// UDP echo check without a run copy, host samples or an Activity row.
/// </summary>
internal sealed class ReachabilityDialBackHandler(IDeviceStore devices, ResponderSessionHost sessions) : IControlConnectionHandler
{
    public string Purpose => ControlPurposes.Reachability;

    public async Task HandleAsync(ControlConnection connection, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(connection);
        if (connection.RemoteDeviceId is { } peer && await devices.FindPeerAsync(peer, ct).ConfigureAwait(false) is { IsRevoked: false })
        {
            await sessions.ServeConnectionAsync(connection, ct).ConfigureAwait(false);
            return;
        }

        while (await connection.ReceiveAsync(ct).ConfigureAwait(false) is { } envelope)
        {
            if (envelope.Type == MessageTypes.Bye)
            {
                return;
            }
        }
    }
}
