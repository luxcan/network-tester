using NetworkTester.Domain.Activity;
using NetworkTester.Domain.Devices;
using NetworkTester.Domain.Formatting;

namespace NetworkTester.Engine.Peers;

/// <summary>The peer-link Activity rows (Activity.dc.html): App closed and Address changed.</summary>
internal static class PeerActivityText
{
    public static ActivityEntry AppClosed(PeerDevice peer, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(peer);
        return new ActivityEntry(
            0, nowUtc, ActivityKind.AppClosed, "App closed", peer.Name, DisplayText.Dash, DisplayText.Dash, null,
            "Not running (app closed)", OutcomeTone.Muted, null, peer.Id);
    }

    public static ActivityEntry AddressChanged(PeerDevice peer, string previous, string current, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(peer);
        return new ActivityEntry(
            0, nowUtc, ActivityKind.AddressChanged, "Address changed", peer.Name, DisplayText.Dash,
            previous + " → " + current, null, "Saved", OutcomeTone.Normal, null, peer.Id);
    }
}
