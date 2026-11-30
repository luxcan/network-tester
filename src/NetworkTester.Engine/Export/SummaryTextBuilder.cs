using System.Globalization;
using NetworkTester.Domain;
using NetworkTester.Domain.Badges;
using NetworkTester.Domain.Devices;
using NetworkTester.Domain.Findings;
using NetworkTester.Domain.Formatting;
using NetworkTester.Domain.Profiles;
using NetworkTester.Domain.Runs;
using NetworkTester.Domain.Specs;
using NetworkTester.Domain.Statistics;
using NetworkTester.Domain.Throughput;
using NetworkTester.Domain.Verdicts;
using NetworkTester.Engine.Monitoring;
using NetworkTester.Engine.Persistence;

namespace NetworkTester.Engine.Export;

/// <summary>
/// Copy summary (FEATURES 2.9): ticket-ready text for a run or a link's monitoring range, UTC plus each site's local time,
/// "Started by a.lee, as reported by HQ" always. Everything printed is what was stored — findings, outcome, trust and the
/// thresholds' version are never recomputed — and every number goes through <see cref="DisplayText"/>; directions are
/// device names. Lines for tests the profile did not run are left out.
/// </summary>
public sealed class SummaryTextBuilder(IRunStore runs, IDeviceStore devices, TimeProvider time)
{
    private const string NewLine = "\r\n";
    private const string Separator = " · ";
    private const int MaxOffsetMinutes = 14 * 60;

    /// <summary>The stored run's summary, with this device's offset at the run's start and the peer's last reported one.</summary>
    public async Task<string> ForRunAsync(RunId runId, CancellationToken ct)
    {
        var run = await runs.GetAsync(runId, ct).ConfigureAwait(false) ?? throw new KeyNotFoundException($"No run {runId}.");
        var (local, peer) = await DevicesAsync(run.PeerId, ct).ConfigureAwait(false);
        var localName = local?.Name ?? run.StartedBy.DeviceName;
        var peerName = peer?.Name ?? run.PeerId.Value.ToString("D");
        return ForRun(run, Sites(localName, peerName, peer, run.StartedUtc, run.IsInitiator ? localName : peerName));
    }

    /// <summary>A monitoring range's summary (Link detail), with the runs listed for that range.</summary>
    public async Task<string> ForRangeAsync(LinkHistory history, IReadOnlyList<RunListItem> runList, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(history);
        ArgumentNullException.ThrowIfNull(runList);
        var (local, peer) = await DevicesAsync(history.PeerId, ct).ConfigureAwait(false);
        var localName = local?.Name ?? "This device";
        var peerName = peer?.Name ?? history.PeerId.Value.ToString("D");
        var sites = Sites(localName, peerName, peer, history.FromUtc, history.IsMeasuredHere ? localName : peerName);
        return ForRange(history, runList, sites, history.FromUtc, history.ToUtc);
    }

    public static string ForRun(Run run, SummarySites sites)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(sites);
        var initiator = run.IsInitiator ? sites.LocalName : sites.PeerName;
        var responder = run.IsInitiator ? sites.PeerName : sites.LocalName;
        var lines = new List<string>
        {
            "Network Tester · " + RunListItem.ProfileName(run.Profile) + Separator + DisplayText.Pair(initiator, responder),
            TimeLine(run.StartedUtc, run.EndedUtc ?? run.StartedUtc, sites),
            "Started by " + run.StartedBy.UserName + ", as reported by " + run.StartedBy.DeviceName + " · measured from " + sites.MeasuredFrom,
            "Outcome: " + run.Outcome.DisplayText,
        };

        if (MethodLine(run) is { } method)
        {
            lines.Add(method);
        }

        if (run.Summary.Latency is { } latency)
        {
            lines.Add(LatencyLine(latency.Small.P50Ms, latency.Small.MinMs, latency.Small.P95Ms, latency.Small.P99Ms));
            var loss = latency.SmallLoss;
            lines.Add(LossLine(loss.Lost + loss.Late, loss.Denominator, loss.LostForward, loss.LostReverse, initiator, responder));
            lines.Add("Jitter: " + DisplayText.MsSeries(latency.Jitter.MeanMs, latency.Jitter.WorstSecondMs) + " (mean / worst second)"
                + Separator + SpreadText(latency.Small.PdvMs));
        }

        if (ThroughputLine(run.Summary.Throughput, initiator, responder) is { } throughput)
        {
            lines.Add(throughput);
        }

        if (UnderLoadLine(run.Summary.UnderLoad, initiator, responder) is { } underLoad)
        {
            lines.Add(underLoad);
        }

        lines.Add("Trust: " + TrustBadgeEvaluator.TrustText(run.Badges).Text);
        if (run.Findings.Count == 0)
        {
            lines.Add("Findings: none");
        }
        else
        {
            lines.Add("Findings:");
            lines.AddRange(run.Findings.Select(f => "- " + f.Text));
        }

        if (ProfilePlanner.IsUserProfile(run.Profile))
        {
            lines.Add(CoverageLine.NotTested(run.Profile));
        }

        if (run.ThresholdsUsed is { } thresholds)
        {
            lines.Add("Calls limits: " + (thresholds.IsProvisional ? "provisional set" : thresholds.Name) + " v"
                + thresholds.Version.ToString(CultureInfo.InvariantCulture));
        }

        return string.Join(NewLine, lines);
    }

    public string ForRange(LinkHistory history, IReadOnlyList<RunListItem> runs, SummarySites sites, DateTimeOffset fromUtc, DateTimeOffset toUtc)
    {
        ArgumentNullException.ThrowIfNull(history);
        ArgumentNullException.ThrowIfNull(runs);
        ArgumentNullException.ThrowIfNull(sites);
        var measuring = history.IsMeasuredHere ? sites.LocalName : sites.PeerName;
        var other = history.IsMeasuredHere ? sites.PeerName : sites.LocalName;
        var totals = history.Summary;
        var localZone = ZoneOf(sites.LocalUtcOffset);
        var now = time.GetUtcNow();
        var lines = new List<string>
        {
            "Network Tester · Link " + DisplayText.Pair(sites.LocalName, sites.PeerName) + " · continuous monitoring",
            TimeLine(fromUtc, toUtc, sites),
            history.MeasuredText,
            LatencyLine(totals.P50.Value, totals.MinMs, totals.P95, totals.P99),
            LossLine(totals.Lost, totals.Sent, totals.LostForward, totals.LostReverse, measuring, other),
            "Jitter: " + (totals.JitterMeanMs is { } jitter ? DisplayText.Ms(jitter) : DisplayText.Dash) + " (mean)" + Separator
                + SpreadText(totals.DelaySpreadMs),
            history.Gaps.Count == 0
                ? "Gaps: none"
                : "Gaps: " + string.Join("; ", history.Gaps.Select(g => GapText(g, now, localZone, sites.LocalName))),
            "Runs in this range: " + DisplayText.Count(runs.Count),
        };
        lines.AddRange(runs.Select(r => "- " + DisplayText.WallTime(r.StartedUtc, now, localZone) + " " + r.ProfileText + Separator + r.OutcomeText));
        return string.Join(NewLine, lines);
    }

    private static string? MethodLine(Run run)
    {
        var specs = run.Granted.Count > 0 ? run.Granted : [.. run.Plan.Phases.SelectMany(p => p.Specs)];
        var parts = new List<string>();
        if (specs.OfType<UdpEchoSpec>().OrderBy(s => s.MeasureUnderLoad).FirstOrDefault() is { } echo)
        {
            var sizes = DisplayText.Bytes(echo.SmallPayloadBytes)
                + (echo.LargeEvery > 0 && echo.LargePayloadBytes != echo.SmallPayloadBytes ? " and " + DisplayText.Bytes(echo.LargePayloadBytes) : string.Empty);

            // A port is an identifier, never grouped ("47201", not "47,201"); the stored run keeps no peer port, so the default.
            parts.Add("UDP echo " + sizes + ", " + (echo.Dscp == 0 ? "best effort " : string.Empty) + "(DSCP "
                + DisplayText.Count(echo.Dscp) + ", UDP " + NetworkTesterDefaults.DataPort.ToString(CultureInfo.InvariantCulture) + ")");
        }

        if (specs.OfType<TcpThroughputSpec>().FirstOrDefault() is { } throughput)
        {
            parts.Add("TCP " + DisplayText.Count(throughput.Streams) + " streams at " + DisplayText.Mbps(throughput.RateMbps) + ", "
                + DisplayText.Duration(throughput.DurationPerDirection) + " each way");
        }

        return parts.Count == 0 ? null : "Method: " + string.Join("; ", parts);
    }

    /// <summary>"Latency (small probes): RTT p50 12.4 ms · min 11.9 · p95 14.1 · p99 18.9 ms"; a gated percentile reads "—" (M-3).</summary>
    private static string LatencyLine(double? p50, double? min, PercentileValue p95, PercentileValue p99) =>
        "Latency (small probes): RTT p50 " + (p50 is { } median ? DisplayText.Ms(median) : DisplayText.Dash)
        + " · min " + Number(min) + " · p95 " + Number(p95.Value) + " · p99 " + Number(p99.Value) + " ms";

    /// <summary>"Loss: 0.00 % (0 of 2,900) · HQ → Branch-02 0 · Branch-02 → HQ 0"; an unknown direction split is left out.</summary>
    private static string LossLine(long lost, long denominator, long? forward, long? reverse, string from, string to)
    {
        var text = "Loss: " + DisplayText.LossPercent(lost, denominator) + " (" + DisplayText.CountOf(lost, denominator) + ")";
        if (forward is { } f && reverse is { } r)
        {
            text += Separator + DisplayText.Direction(from, to) + " " + DisplayText.Count(f)
                + Separator + DisplayText.Direction(to, from) + " " + DisplayText.Count(r);
        }

        return text;
    }

    private static string? ThroughputLine(ThroughputSummary? summary, string initiator, string responder)
    {
        var parts = new List<string>();
        if (summary?.Forward is { } forward)
        {
            parts.Add(DisplayText.Direction(initiator, responder) + " " + DisplayText.Mbps(forward.GoodputMbps));
        }

        if (summary?.Reverse is { } reverse)
        {
            parts.Add(DisplayText.Direction(responder, initiator) + " " + DisplayText.Mbps(reverse.GoodputMbps));
        }

        return parts.Count == 0 ? null : "Throughput: " + string.Join(Separator, parts);
    }

    /// <summary>"Under load: +6 ms while loading HQ → Branch-02 (Good) · +4 ms while loading Branch-02 → HQ (Good)".</summary>
    private static string? UnderLoadLine(LoadedLatencySummary? underLoad, string initiator, string responder)
    {
        if (underLoad is null)
        {
            return null;
        }

        var parts = new List<string>();
        if (underLoad.ForwardIncreaseMs is { } forward)
        {
            parts.Add(Increase(forward) + " while loading " + DisplayText.Direction(initiator, responder) + Grade(underLoad.ForwardGrade));
        }

        if (underLoad.ReverseIncreaseMs is { } reverse)
        {
            parts.Add(Increase(reverse) + " while loading " + DisplayText.Direction(responder, initiator) + Grade(underLoad.ReverseGrade));
        }

        return parts.Count == 0 ? null : "Under load: " + string.Join(Separator, parts);
    }

    private static string Increase(double ms) => (ms >= 0 ? "+" : "−") + DisplayText.MsShort(Math.Abs(ms));

    private static string Grade(BufferbloatGrade? grade) => grade is { } g ? " (" + g + ")" : string.Empty;

    private static string SpreadText(PercentileValue spread) =>
        "Delay spread " + (spread.Value is { } value ? DisplayText.Ms(value) : DisplayText.Dash);

    private static string Number(double? ms) => ms is { } value ? DisplayText.MsNumber(value) : DisplayText.Dash;

    /// <summary>"Time: 2026-11-28 01:12:03–01:14:41 UTC · HQ 09:12–09:14 (UTC+08:00) · Branch-02 local time unknown".</summary>
    private static string TimeLine(DateTimeOffset fromUtc, DateTimeOffset toUtc, SummarySites sites)
    {
        var from = fromUtc.UtcDateTime;
        var to = toUtc.UtcDateTime;
        var utc = from.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + "–"
            + to.ToString(from.Date == to.Date ? "HH:mm:ss" : "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + " UTC";
        return "Time: " + utc + Separator + SiteTime(sites.LocalName, sites.LocalUtcOffset, fromUtc, toUtc)
            + Separator + SiteTime(sites.PeerName, sites.PeerUtcOffset, fromUtc, toUtc);
    }

    private static string SiteTime(string name, TimeSpan? offset, DateTimeOffset fromUtc, DateTimeOffset toUtc)
    {
        if (offset is not { } known)
        {
            return name + " local time unknown";
        }

        var zone = ZoneOf(known);
        return name + " " + DisplayText.TimeOfDay(fromUtc, zone) + "–" + DisplayText.TimeOfDay(toUtc, zone) + " (" + OffsetText(known) + ")";
    }

    /// <summary>"UTC+08:00", "UTC-05:00", "UTC+00:00".</summary>
    private static string OffsetText(TimeSpan offset) =>
        "UTC" + (offset < TimeSpan.Zero ? "-" : "+") + offset.Duration().ToString(@"hh\:mm", CultureInfo.InvariantCulture);

    /// <summary>"app closed at DR-Site 08:40–09:05 (HQ time)"; an open gap runs "since 08:40".</summary>
    private static string GapText(Gap gap, DateTimeOffset nowUtc, TimeZoneInfo zone, string localName) =>
        GapLabels.Text(gap, nowUtc) + " "
        + (gap.EndUtc is { } end
            ? DisplayText.TimeOfDay(gap.StartUtc, zone) + "–" + DisplayText.TimeOfDay(end, zone)
            : "since " + DisplayText.TimeOfDay(gap.StartUtc, zone))
        + " (" + localName + " time)";

    private static TimeZoneInfo ZoneOf(TimeSpan offset) =>
        TimeZoneInfo.CreateCustomTimeZone("site", offset, "site", "site");

    private SummarySites Sites(string localName, string peerName, PeerDevice? peer, DateTimeOffset atUtc, string measuredFrom) =>
        new(localName,
            time.LocalTimeZone.GetUtcOffset(atUtc),
            peerName,
            peer?.UtcOffsetMinutes is { } minutes && Math.Abs(minutes) <= MaxOffsetMinutes ? TimeSpan.FromMinutes(minutes) : null,
            measuredFrom);

    private async Task<(LocalDevice? Local, PeerDevice? Peer)> DevicesAsync(DeviceId peerId, CancellationToken ct)
    {
        var local = await devices.GetLocalAsync(ct).ConfigureAwait(false);
        var peer = await devices.FindPeerAsync(peerId, ct).ConfigureAwait(false);
        return (local, peer);
    }
}
