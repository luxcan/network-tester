using System.Net;
using NetworkTester.Domain;
using NetworkTester.Domain.Badges;
using NetworkTester.Domain.Clock;
using NetworkTester.Domain.Devices;
using NetworkTester.Domain.Formatting;
using NetworkTester.Engine.Peers;

namespace NetworkTester.App.Features.Devices;

/// <summary>
/// Maps what the engine says about a peer (<see cref="PeerView"/>, PRP 08/12/14) to the Devices table's cell texts and
/// levels (Main.dc.html, PRP 17 § 5). Pure: it never decides whether a peer is up, only words and colours it.
/// </summary>
internal static class DeviceRowMapper
{
    /// <summary>How long "address changed 09:14 (was 10.1.2.3)" stays on the row (PRP 17 § 8 Q8).</summary>
    internal static readonly TimeSpan AddressChangeShownFor = TimeSpan.FromHours(24);

    public static AddressCell Address(PeerDevice peer, string localName, DateTimeOffset nowUtc, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(peer);
        ArgumentException.ThrowIfNullOrWhiteSpace(localName);
        ArgumentNullException.ThrowIfNull(zone);
        var advertised = peer.AdvertisedAddress;
        if (peer.AddressChangedUtc is { } changed && nowUtc - changed < AddressChangeShownFor)
        {
            var was = peer.PreviousAddress is { Length: > 0 } previous ? " (was " + previous + ")" : string.Empty;
            return new AddressCell(advertised, "address changed " + TimeOrDate(changed, nowUtc, zone, inline: true) + was);
        }

        if (peer.ViaNat && peer.DialDirections == DialDirections.ThisToPeer)
        {
            return new AddressCell(advertised, "via NAT · tests run from " + localName);
        }

        if (peer.DialDirections == DialDirections.PeerToThis)
        {
            return new AddressCell(advertised, "tests run from " + peer.Name + " only");
        }

        var isName = !IPAddress.TryParse(advertised, out _);
        return isName && peer.LastResolvedAddress is { Length: > 0 } resolved
                && !string.Equals(resolved, advertised, StringComparison.OrdinalIgnoreCase)
            ? new AddressCell(advertised, resolved)
            : new AddressCell(advertised, null);
    }

    /// <summary>"older than HQ" only when both versions parse and the peer's is lower (G7: never a string compare).</summary>
    public static VersionCell Version(string peerVersion, Version? localVersion, string localName)
    {
        ArgumentNullException.ThrowIfNull(peerVersion);
        ArgumentException.ThrowIfNullOrWhiteSpace(localName);
        var isOlder = localVersion is not null && System.Version.TryParse(peerVersion, out var parsed) && parsed < localVersion;
        return new VersionCell(peerVersion, isOlder ? "older than " + localName : null, isOlder);
    }

    /// <summary>The U-9 Reachable cell; ages come from <see cref="PeerStatus.LastHeardUtc"/> (PRP 14).</summary>
    public static ReachableCell Reachable(PeerStatus status, DateTimeOffset? revokedUtc, DateTimeOffset nowUtc, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(status);
        ArgumentNullException.ThrowIfNull(zone);
        var age = status.LastHeardUtc is { } heard ? nowUtc - heard : (TimeSpan?)null;
        return status.Reachability switch
        {
            Reachability.Up => new(Reachability.Up, true, false,
                age is { } up ? DisplayText.RelativeTime("Up", up) : "Up", null, false),
            Reachability.Degraded => new(Reachability.Degraded, true, false, WithSpan("Degraded", age), null, false),
            Reachability.Unreachable => new(Reachability.Unreachable, true, false, WithSpan("Unreachable", age), null, true),
            Reachability.NotRunning => new(Reachability.NotRunning, true, true, "Not running",
                status.LastHeardUtc is { } closed ? "app closed since " + TimeOrDate(closed, nowUtc, zone, inline: false) : null, false),
            Reachability.Unknown => new(Reachability.Unknown, true, true, "Not heard yet", null, false),
            Reachability.Revoked => new(Reachability.Revoked, false, false, "Revoked",
                revokedUtc is { } revoked ? DisplayText.Date(revoked, nowUtc, zone) : null, false),
            _ => throw new ArgumentOutOfRangeException(nameof(status), status.Reachability, "Unknown reachability."),
        };
    }

    /// <summary>
    /// RTT p50, Loss (2 decimals) and Jitter from <see cref="PeerStatus.Live"/>: "—" when there is none, the peer is not Up
    /// or Degraded, or nothing was sent; stale values (PRP 14's <see cref="LiveLinkSummary.IsStale"/>) grey with their age.
    /// </summary>
    public static LiveCells Live(PeerStatus status, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(status);
        var measured = status.Reachability is Reachability.Up or Reachability.Degraded;
        if (!measured || status.Live is not { Sent: > 0 } live)
        {
            return new LiveCells(DisplayText.Dash, DisplayText.Dash, DisplayText.Dash, null, IsDisabled: true, IsStale: false, AgeText: null);
        }

        var lossLevel = live.IsStale ? null : LossLevel(live.LossPercent);
        return new LiveCells(
            live.RttP50Ms is { } rtt ? DisplayText.Ms(rtt) : DisplayText.Dash,
            live.LossPercent is { } loss ? DisplayText.Percent(loss, 2) : DisplayText.Dash,
            live.JitterMs is { } jitter ? DisplayText.Ms(jitter) : DisplayText.Dash,
            lossLevel,
            IsDisabled: live.IsStale,
            IsStale: live.IsStale,
            AgeText: live.IsStale ? DisplayText.Age(nowUtc - live.AsOfUtc) : null);
    }

    /// <summary>Table loss colour (§ 8 Q2): none at 0, amber below the Calls limit (1 %), red at or above it.</summary>
    public static Level? LossLevel(double? lossPercent) => lossPercent switch
    {
        null or <= 0 => null,
        < NetworkTesterDefaults.CallsMaxLossPercent => Level.Amber,
        _ => Level.Red,
    };

    /// <summary>"482 / 471 Mbit/s" (this device → peer first) over "today 09:12" / "yesterday" / "3 days ago" / "12 Nov".</summary>
    public static ThroughputCell LastThroughput(PeerStatus status, DateTimeOffset nowUtc, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(status);
        ArgumentNullException.ThrowIfNull(zone);
        var live = status.Live;
        if (live is null || (live.LastForwardMbps is null && live.LastReverseMbps is null))
        {
            return new ThroughputCell(DisplayText.Dash, null, IsMissing: true, IsMuted: false);
        }

        var text = (live.LastForwardMbps, live.LastReverseMbps) switch
        {
            ({ } forward, { } reverse) => DisplayText.MbpsPair(forward, reverse),
            ({ } forward, null) => DisplayText.Mbps(forward) + " / " + DisplayText.Dash,
            (null, { } reverse) => DisplayText.Dash + " / " + DisplayText.Mbps(reverse),
            _ => DisplayText.Dash,
        };
        var when = live.LastThroughputUtc is { } at ? DisplayText.WallTimeRecent(at, nowUtc, zone) : null;
        return new ThroughputCell(text, when, IsMissing: false, IsMuted: status.Reachability != Reachability.Up);
    }

    /// <summary>
    /// The peer's clock as <see cref="ClockStatus.ShortText"/>; "—" while its app is closed or it is revoked. An unreachable
    /// peer keeps its last reported status (Main.dc.html row 4: "Unverified").
    /// </summary>
    public static ClockCell Clock(ClockStatus clock, Reachability reachability)
    {
        ArgumentNullException.ThrowIfNull(clock);
        return reachability is Reachability.NotRunning or Reachability.Revoked
            ? new ClockCell(DisplayText.Dash, ClockStatusKind.Unknown)
            : new ClockCell(clock.ShortText, clock.Kind);
    }

    /// <summary>"Degraded · 60 s", "Unreachable · 2 min"; the state alone when it was never heard.</summary>
    private static string WithSpan(string state, TimeSpan? age) => age is { } span ? state + " · " + DisplayText.Span(span) : state;

    /// <summary>"09:14" today, otherwise "yesterday 17:40" / "12 Nov" (inline) or "12 Nov" (date only).</summary>
    internal static string TimeOrDate(DateTimeOffset utc, DateTimeOffset nowUtc, TimeZoneInfo zone, bool inline)
    {
        var local = TimeZoneInfo.ConvertTime(utc, zone);
        var today = TimeZoneInfo.ConvertTime(nowUtc, zone);
        if (local.Date == today.Date)
        {
            return DisplayText.TimeOfDay(utc, zone);
        }

        return inline ? DisplayText.WallTimeInline(utc, nowUtc, zone) : DisplayText.Date(utc, nowUtc, zone);
    }
}
