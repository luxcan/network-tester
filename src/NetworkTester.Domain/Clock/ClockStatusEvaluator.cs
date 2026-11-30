using System.Globalization;
using NetworkTester.Domain.Devices;
using NetworkTester.Domain.Formatting;

namespace NetworkTester.Domain.Clock;

/// <summary>
/// M-19: Windows' view, the own SNTP check and the peer cross-check become ONE <see cref="ClockStatus"/>. The rules
/// are tried in order and the first match wins (PRP 12 § 5); exactly 2 h since the last sync and exactly 10.0 ms are
/// still Green. The cross-check can prove a clock wrong, never right.
/// </summary>
public static class ClockStatusEvaluator
{
    public const string NoPeersText = "No reachable devices to compare with yet";

    private const double Median = 50;

    public static ClockStatus Evaluate(ClockInputs inputs)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        var windows = inputs.Windows;
        var now = inputs.NowUtc;
        var own = inputs.OwnCheck is { } check && check.IsFreshAt(now) ? check : null;
        var windowsFresh = windows.LastSyncUtc is { } last && now - last <= NetworkTesterDefaults.ClockMaxSyncAge;

        if (inputs.UnresolvedStep is { } step)
        {
            return Red(string.Create(
                CultureInfo.InvariantCulture,
                $"The clock stepped by {DisplayText.StepSize(step.StepMs)} at {DisplayText.TimeOfDay(step.AtUtc, inputs.TimeZone)}."));
        }

        if (windows.IsKnown && !windows.IsSyncing)
        {
            return Red("Windows has no time source for this clock.");
        }

        if (windows.IsKnown && !windowsFresh)
        {
            return Red(windows.LastSyncUtc is { } lastSync
                ? "Windows last synced the clock " + DisplayText.Age(now - lastSync) + "."
                : "Windows has not synced the clock since it started.");
        }

        if (own is not null && Math.Abs(own.OffsetMs) > NetworkTesterDefaults.ClockMaxOffsetMs)
        {
            return Red("This clock is off by " + DisplayText.MsShort(Math.Abs(own.OffsetMs)) + " against " + own.Server + ".");
        }

        if (inputs.CrossCheck is { WrongDeviceName: { } wrong } cross && string.Equals(wrong, inputs.LocalName, StringComparison.Ordinal))
        {
            return Red(cross.Text);
        }

        if (own is null && windows.IsKnown)
        {
            return new ClockStatus(ClockStatusKind.Unverified, null, string.IsNullOrWhiteSpace(inputs.TimeServer)
                ? "Windows says the clock is synced, but the app has no time server to check against."
                : "Windows says the clock is synced, but the app could not reach " + inputs.TimeServer + " to check.");
        }

        if (!windows.IsKnown)
        {
            return own is null
                ? new ClockStatus(ClockStatusKind.Unknown, null, "Not checked yet.")
                : new ClockStatus(ClockStatusKind.Unverified, null, "Windows' own sync status could not be read.");
        }

        return new ClockStatus(ClockStatusKind.Synced, own!.BoundMs, null);
    }

    /// <summary>
    /// Every peer with evidence at most 1 h old, when this device's own check and the peer's are both fresh: expected
    /// (peer − local) = own offset − peer's own offset; consistent when |estimate − expected| ≤ estimate bound + both
    /// own bounds. Inconsistent with all of ≥ 2 peers blames this clock; otherwise each inconsistent peer is blamed,
    /// except one compared peer with both own checks within ±10 ms: both are named.
    /// </summary>
    public static CrossCheckOutcome CrossCheck(string localName, SntpMeasurement? ownCheck, IReadOnlyList<PeerClockEvidence> evidence, DateTimeOffset nowUtc)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(localName);
        ArgumentNullException.ThrowIfNull(evidence);
        if (ownCheck is null || !ownCheck.IsFreshAt(nowUtc))
        {
            return CrossCheckOutcome.None;
        }

        var compared = new List<(DeviceId PeerId, string Peer, double DisagreementMs, bool Consistent, SntpMeasurement PeerCheck)>();
        foreach (var item in evidence)
        {
            if (nowUtc - item.AtUtc > NetworkTesterDefaults.PeerEvidenceMaxAge || item.PeerOwnCheck is not { } peerCheck || !peerCheck.IsFreshAt(nowUtc))
            {
                continue;
            }

            var expected = ownCheck.OffsetMs - peerCheck.OffsetMs;
            var disagreement = Math.Abs(item.Estimate.OffsetMs - expected);
            var tolerance = item.Estimate.BoundMs + ownCheck.BoundMs + peerCheck.BoundMs;
            compared.Add((item.PeerId, item.PeerName, disagreement, disagreement <= tolerance, peerCheck));
        }

        if (compared.Count == 0)
        {
            return CrossCheckOutcome.None;
        }

        var consistent = compared.Count(c => c.Consistent);
        var text = "Consistent with " + DisplayText.CountOf(consistent, compared.Count) + " reachable devices";
        if (consistent == compared.Count)
        {
            return new CrossCheckOutcome(consistent, compared.Count, null, null, text);
        }

        if (compared.Count >= 2 && consistent == 0)
        {
            var median = MedianOf(compared.Select(c => c.DisagreementMs));
            return new CrossCheckOutcome(consistent, compared.Count, localName, median, WrongText(localName, median));
        }

        if (compared.Count == 1 && GreenGrade(ownCheck) && GreenGrade(compared[0].PeerCheck))
        {
            var (peerId, peer, d, _, _) = compared[0];
            var both = "Clocks at " + localName + " and " + peer + " disagree by about " + DisplayText.MsWhole(d);
            return new CrossCheckOutcome(0, 1, localName, d, both)
            {
                BlamedPeers = new Dictionary<DeviceId, string> { [peerId] = both },
            };
        }

        var blamed = new Dictionary<DeviceId, string>();
        foreach (var (peerId, peer, d, ok, _) in compared)
        {
            if (!ok)
            {
                blamed[peerId] = WrongText(peer, d);
            }
        }

        return new CrossCheckOutcome(consistent, compared.Count, null, null, text) { BlamedPeers = blamed };
    }

    /// <summary>The status the Devices table shows for a peer: Red when this device's evidence blames it, else what it reported.</summary>
    public static ClockStatus ForPeer(ClockStatus reportedByPeer, DeviceId peerId, CrossCheckOutcome localCrossCheck)
    {
        ArgumentNullException.ThrowIfNull(reportedByPeer);
        ArgumentNullException.ThrowIfNull(localCrossCheck);
        return localCrossCheck.BlamedPeers.TryGetValue(peerId, out var reason)
            ? new ClockStatus(ClockStatusKind.OutOfSync, null, reason) { OwnCheck = reportedByPeer.OwnCheck }
            : reportedByPeer;
    }

    private static bool GreenGrade(SntpMeasurement check) => Math.Abs(check.OffsetMs) <= NetworkTesterDefaults.ClockMaxOffsetMs;

    private static string WrongText(string device, double ms) => "Clock at " + device + " is wrong by about " + DisplayText.MsWhole(ms);

    private static double MedianOf(IEnumerable<double> values)
    {
        var sorted = values.Order().ToArray();
        return Statistics.Percentiles.NearestRank(sorted, Median);
    }

    private static ClockStatus Red(string reason) => new(ClockStatusKind.OutOfSync, null, reason);
}
