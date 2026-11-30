using NetworkTester.Domain;
using NetworkTester.Domain.Devices;
using NetworkTester.Engine.Control;

namespace NetworkTester.Engine.Peers;

/// <summary>
/// The Reachable column (FEATURES 2.2, P-5, P-13), first match wins: Revoked for a revoked row; Not running when the
/// last thing heard was <c>Bye{appClosing}</c> or a dial got TCP refused on the control port, with no frame since;
/// Unreachable once nothing at all came for 2 min; Degraded once the heartbeat or this device's monitoring echo has
/// been silent for 60 s (§8 Q6: echoes failing while pings arrive is Degraded, never Unreachable); Up while heard. A
/// peer never heard since this app started is Unknown - for good when this side cannot dial it (§8 Q4: it cannot tell
/// closed from cut), otherwise until 2 min after the start.
/// </summary>
internal static class ReachabilityRules
{
    public static Reachability Evaluate(PeerDevice peer, PeerLinkFacts facts, DateTimeOffset now, DateTimeOffset? engineStartUtc = null, EchoActivity? echo = null)
    {
        ArgumentNullException.ThrowIfNull(peer);
        ArgumentNullException.ThrowIfNull(facts);
        if (peer.IsRevoked)
        {
            return Reachability.Revoked;
        }

        var lastHeard = facts.LastFrameUtc ?? DateTimeOffset.MinValue;
        if (facts.LastByeReason == PeerLinkFacts.AppClosing && facts.ByeUtc is { } bye && bye >= lastHeard)
        {
            return Reachability.NotRunning;
        }

        if (facts.LastDialFailure == DialFailure.Refused && facts.LastDialUtc is { } dial && dial >= lastHeard)
        {
            return Reachability.NotRunning;
        }

        if (facts.LastFrameUtc is not { } frame)
        {
            var cannotDial = !peer.DialDirections.HasFlag(DialDirections.ThisToPeer);
            var since = engineStartUtc ?? now;
            return !cannotDial && now - since >= NetworkTesterDefaults.UnreachableAfter ? Reachability.Unreachable : Reachability.Unknown;
        }

        var heartbeatSilent = now - frame;
        if (heartbeatSilent >= NetworkTesterDefaults.UnreachableAfter)
        {
            return Reachability.Unreachable;
        }

        var echoSilent = echo is null ? TimeSpan.Zero : now - (echo.LastEchoUtc ?? echo.ActiveSinceUtc);
        if (heartbeatSilent >= NetworkTesterDefaults.DegradedAfter || echoSilent >= NetworkTesterDefaults.DegradedAfter)
        {
            return Reachability.Degraded;
        }

        return Reachability.Up;
    }

    /// <summary>"Last heard": the newer of the last frame on the link and the last monitoring echo.</summary>
    public static DateTimeOffset? LastHeard(PeerLinkFacts facts, EchoActivity? echo)
    {
        ArgumentNullException.ThrowIfNull(facts);
        var echoUtc = echo?.LastEchoUtc;
        return (facts.LastFrameUtc, echoUtc) switch
        {
            (null, null) => null,
            ({ } frame, null) => frame,
            (null, { } e) => e,
            ({ } frame, { } e) => frame > e ? frame : e,
        };
    }
}
