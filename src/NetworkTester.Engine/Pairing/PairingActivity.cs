using System.Globalization;
using System.Net;
using NetworkTester.Domain;
using NetworkTester.Domain.Activity;
using NetworkTester.Domain.Devices;
using NetworkTester.Domain.Formatting;

namespace NetworkTester.Engine.Pairing;

/// <summary>
/// The Activity rows of pairing and identity (wording from Activity.dc.html, PRP 07 § 5): the only place their texts
/// live. A fingerprint appears in its short form only; a source appears as its IP only.
/// </summary>
internal static class PairingActivity
{
    public static ActivityEntry Paired(string localName, PeerDevice peer, string pairedBy, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(peer);
        return new ActivityEntry(
            0, nowUtc, ActivityKind.Paired, "Paired", DisplayText.Pair(localName, peer.Name), pairedBy,
            "Fingerprint " + peer.Fingerprint.ShortForm, null, "Paired", OutcomeTone.Normal, null, peer.Id);
    }

    /// <summary>Built here, written by PRP 08's <c>PeerDirectory.RevokeAsync</c>.</summary>
    public static ActivityEntry Revoked(string peerName, DeviceId peerId, string revokedBy, DateTimeOffset nowUtc) => new(
        0, nowUtc, ActivityKind.Revoked, "Revoked", peerName, revokedBy, "Identity added to deny list", null, "Revoked", OutcomeTone.Warn, null, peerId);

    public static ActivityEntry RefusedConnections(IPAddress source, int refused, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(source);
        var minutes = NetworkTesterDefaults.RefusedConnectionsAggregation.TotalMinutes.ToString("0", CultureInfo.InvariantCulture);
        return new ActivityEntry(
            0, nowUtc, ActivityKind.RefusedConnections, "Refused connections", "from " + source, "not a paired device", DisplayText.Dash,
            null, DisplayText.Count(refused) + " refused in " + minutes + " min, dropped silently", OutcomeTone.Error, null, null);
    }

    public static ActivityEntry IdentityChanged(string localName, Fingerprint newFingerprint, DateTimeOffset nowUtc) => new(
        0, nowUtc, ActivityKind.IdentityChanged, "Identity changed", localName, DisplayText.Dash, "New fingerprint " + newFingerprint.ShortForm,
        null, "This copy's identity belongs to another PC or user", OutcomeTone.Error, null, null);
}
