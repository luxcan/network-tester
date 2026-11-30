using NetworkTester.Domain.Devices;
using NetworkTester.Domain.Formatting;
using NetworkTester.Engine.Control;
using NetworkTester.Engine.Peers;

namespace NetworkTester.Engine.Monitoring;

/// <summary>
/// Why the Devices row's Run test is greyed (Main.dc.html tooltips, FEATURES 2.1): revoked, the peer's app is closed,
/// it has not answered for a while, only the peer can start tests, or its identity changed. Null = Run test is enabled
/// (a busy peer only disables heavy profiles inside the modal, FEATURES 2.4).
/// </summary>
internal static class RunTestDisabledText
{
    public static string? For(PeerDevice peer, Reachability reachability, PeerLinkFacts facts, TimeSpan silentFor, DateTimeOffset nowUtc, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(peer);
        ArgumentNullException.ThrowIfNull(facts);
        ArgumentNullException.ThrowIfNull(zone);
        var name = peer.Name;
        if (peer.RevokedUtc is { } revoked)
        {
            return $"{name} was revoked on {DisplayText.Date(revoked, nowUtc, zone)}.";
        }

        if (reachability == Reachability.NotRunning)
        {
            return $"{name}'s app is closed";
        }

        if (reachability == Reachability.Unreachable)
        {
            return $"{name} has not answered for {DisplayText.Span(silentFor)}";
        }

        if (!peer.DialDirections.HasFlag(DialDirections.ThisToPeer) && peer.DialDirections.HasFlag(DialDirections.PeerToThis))
        {
            return $"Tests run from {name} only";
        }

        return facts.LastDialFailure == DialFailure.IdentityChanged ? $"{name}'s identity changed - re-pair." : null;
    }
}
