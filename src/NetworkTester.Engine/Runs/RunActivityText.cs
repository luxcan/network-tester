using NetworkTester.Domain.Activity;
using NetworkTester.Domain.Devices;
using NetworkTester.Domain.Formatting;
using NetworkTester.Domain.Mtu;
using NetworkTester.Domain.Profiles;
using NetworkTester.Domain.Runs;
using NetworkTester.Domain.Specs;
using NetworkTester.Engine.Sessions;

namespace NetworkTester.Engine.Runs;

/// <summary>
/// The run texts this PRP composes (Activity.dc.html Test rows, RunDetail.dc.html setup line) — from
/// <see cref="DisplayText"/> pieces only, the one place they are put together.
/// </summary>
internal static class RunActivityText
{
    private const string Separator = " · ";

    /// <summary>The Test row, the same on both ends: "Commission link", "HQ ↔ Branch-02", "a.lee on HQ", the grant, the outcome.</summary>
    public static ActivityEntry TestRow(Run run, string initiatorName, string responderName, long? volumeBytes, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(run);
        return new ActivityEntry(
            0,
            nowUtc,
            ActivityKind.Test,
            RunListItem.ProfileName(run.Profile),
            DisplayText.Pair(initiatorName, responderName),
            run.StartedBy.OnText,
            GrantedText(run),
            volumeBytes,
            run.Outcome.DisplayText,
            Tone(run.Outcome),
            run.Id,
            run.PeerId);
    }

    /// <summary>
    /// PRP 11 G10: Find MTU looks like abuse to an IDS, so each device logs it beside the Test row — the pair, who started
    /// it and what it found. Null for a run that granted no Find MTU.
    /// </summary>
    public static ActivityEntry? FindMtuRow(Run run, string initiatorName, string responderName, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(run);
        var searches = run.Granted.OfType<PathMtuSpec>().ToList();
        if (searches.Count == 0)
        {
            return null;
        }

        var granted = searches.Select(s => s.Direction).Distinct().Count() > 1
            ? FindMtuBothDirections
            : searches[0].Direction == TestDirection.InitiatorToResponder
                ? DisplayText.Direction(initiatorName, responderName)
                : DisplayText.Direction(responderName, initiatorName);
        var mtu = run.Summary.Mtu;
        return new ActivityEntry(
            0,
            nowUtc,
            ActivityKind.FindMtu,
            PhaseName(PhaseKind.FindMtu),
            DisplayText.Pair(initiatorName, responderName),
            run.StartedBy.OnText,
            granted,
            null,
            mtu is null ? run.Outcome.DisplayText : MtuOutcomeText(mtu, initiatorName, responderName),
            mtu is null ? Tone(run.Outcome) : OutcomeTone.Normal,
            run.Id,
            run.PeerId);
    }

    /// <summary>
    /// "Path MTU 1,400 B both ways", or per direction "HQ → Branch-02 1,500 B · Branch-02 → HQ 1,400 B"; a direction
    /// whose floor failed or that did not run reads "not found".
    /// </summary>
    public static string MtuOutcomeText(MtuSummary mtu, string initiatorName, string responderName)
    {
        ArgumentNullException.ThrowIfNull(mtu);
        if (mtu.ForwardPathMtu is { } forward && mtu.ReversePathMtu == forward)
        {
            return "Path MTU " + DisplayText.Bytes(forward) + " both ways";
        }

        return DisplayText.Direction(initiatorName, responderName) + " " + MtuOrNotFound(mtu.ForwardPathMtu)
            + Separator + DisplayText.Direction(responderName, initiatorName) + " " + MtuOrNotFound(mtu.ReversePathMtu);
    }

    /// <summary>The Find MTU phase's value (RunDetail.dc.html "Find MTU 1,400 B"): the smaller direction's path MTU found.</summary>
    public static string MtuPhaseValue(MtuSummary? mtu)
    {
        int?[] found = [mtu?.ForwardPathMtu, mtu?.ReversePathMtu];
        var known = found.OfType<int>().ToList();
        return known.Count == 0 ? string.Empty : DisplayText.Bytes(known.Min());
    }

    /// <summary>
    /// "400 Mbit/s · 10 s each way · 4 streams", "Asked 800 Mbit/s, granted 400 Mbit/s · 20 s", "50 pps · 30 s"; a
    /// connect-only run reads "—".
    /// </summary>
    public static string GrantedText(Run run)
    {
        ArgumentNullException.ThrowIfNull(run);
        var granted = run.Granted.OfType<TcpThroughputSpec>().ToList();
        if (granted.Count > 0)
        {
            var rate = granted.Min(t => t.RateMbps);
            var requested = run.Plan.Phases.SelectMany(p => p.Specs).OfType<TcpThroughputSpec>().Select(t => t.RateMbps).DefaultIfEmpty(rate).Max();
            if (requested > rate)
            {
                var total = granted.Aggregate(TimeSpan.Zero, (sum, t) => sum + t.DurationPerDirection);
                return $"Asked {DisplayText.Mbps(requested)}, granted {DisplayText.Mbps(rate)}{Separator}{DisplayText.Duration(total)}";
            }

            return string.Join(
                Separator,
                DisplayText.Mbps(rate),
                DisplayText.Duration(granted[0].DurationPerDirection) + " each way",
                DisplayText.Count(granted[0].Streams) + " streams");
        }

        if (MainEcho(run.Granted) is { } echo)
        {
            return DisplayText.Count(echo.RatePps) + " pps" + Separator + DisplayText.Duration(echo.Duration);
        }

        return DisplayText.Dash;
    }

    /// <summary>
    /// The Run detail setup line: "1 h at 50 pps · small + large packets · no load", "400 Mbit/s (50 %) · 10 s each way
    /// · 4 streams", "latency 1 min · 400 Mbit/s (50 %) · 10 s each way", then " · started by a.lee on HQ".
    /// </summary>
    public static string SetupText(Run run, LinkSettings link)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(link);
        var specs = run.Granted.Count > 0 ? run.Granted : [.. run.Plan.Phases.SelectMany(p => p.Specs)];
        var throughput = specs.OfType<TcpThroughputSpec>().FirstOrDefault();
        var echo = MainEcho(specs);
        var parts = new List<string>();
        if (throughput is null && echo is not null)
        {
            parts.Add(run.Plan.Phases.FirstOrDefault(p => p.Kind == PhaseKind.Latency)?.Detail is { Length: > 0 } detail
                ? detail
                : DisplayText.Duration(echo.Duration) + " at " + DisplayText.Count(echo.RatePps) + " pps");
            parts.Add("no load");
        }
        else if (throughput is not null)
        {
            if (echo is not null)
            {
                parts.Add("latency " + DisplayText.Duration(echo.Duration));
            }

            parts.Add(DisplayText.Mbps(throughput.RateMbps) + " (" + DisplayText.Percent(throughput.RateMbps * 100.0 / link.EffectiveLinkSpeedMbps) + ")");
            parts.Add(DisplayText.Duration(throughput.DurationPerDirection) + " each way");
            if (echo is null)
            {
                parts.Add(DisplayText.Count(throughput.Streams) + " streams");
            }
        }

        parts.Add("started by " + run.StartedBy.OnText);
        return string.Join(Separator, parts);
    }

    /// <summary>Who <see cref="ServingHeavy"/> names when the busy device is this one.</summary>
    public const string ThisDevice = "This device";

    public const string LatencyRunOnPair = "A Latency run is already in progress on this pair.";

    /// <summary>"This device is serving a heavy test for r.singh (from Branch-03) until 09:40." (§8 Q4, the TestModal busy line).</summary>
    public static string ServingHeavy(string who, BusyInfo busy, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(busy);
        return $"{who} is serving a heavy test for {busy.UserName} (from {busy.FromDevice}) until {DisplayText.TimeOfDay(busy.UntilUtc, zone)}.";
    }

    /// <summary>The peer answered a TestRequest with an Error frame.</summary>
    public static string RequestRefused(string peerName, string code) => $"{peerName} refused the request ({code}).";

    /// <summary>The peer did not answer a TestRequest within the reply budget (P-13).</summary>
    public static string NoAnswer(string peerName) => $"{peerName} did not answer the test request.";

    /// <summary>"Branch-02 cannot run throughput tests yet: update Network Tester there."</summary>
    public static string MissingCapability(string peerName, TestKind kind) => $"{peerName} cannot run {KindName(kind)} tests yet: update Network Tester there.";

    /// <summary>The phase list's name of a phase the responder only knows by its kind.</summary>
    public static string PhaseName(PhaseKind kind) => kind switch
    {
        PhaseKind.Connecting => "Connecting",
        PhaseKind.ConnectTime => "Connect time",
        PhaseKind.Latency => "Latency",
        PhaseKind.FindMtu => "Find MTU",
        PhaseKind.ThroughputForward => "Throughput forward",
        PhaseKind.ThroughputReverse => "Throughput reverse",
        PhaseKind.LatencyAfterLoad => "Latency after load",
        PhaseKind.Saving => "Saving",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown phase."),
    };

    public static OutcomeTone Tone(RunOutcome outcome)
    {
        ArgumentNullException.ThrowIfNull(outcome);
        return outcome.State switch
        {
            RunState.Stopped => OutcomeTone.Warn,
            RunState.Failed => OutcomeTone.Error,
            _ => OutcomeTone.Normal,
        };
    }

    private const string FindMtuBothDirections = "both directions";

    private static string MtuOrNotFound(int? pathMtu) => pathMtu is { } bytes ? DisplayText.Bytes(bytes) : "not found";

    private static string KindName(TestKind kind) => kind switch
    {
        TestKind.UdpEcho => "latency",
        TestKind.TcpConnect => "connect-time",
        TestKind.TcpThroughput => "throughput",
        TestKind.PathMtu => "Find MTU",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown test kind."),
    };

    /// <summary>The idle latency echo: not the one that runs under load.</summary>
    private static UdpEchoSpec? MainEcho(IEnumerable<TestSpec> specs) =>
        specs.OfType<UdpEchoSpec>().FirstOrDefault(e => !e.MeasureUnderLoad) ?? specs.OfType<UdpEchoSpec>().FirstOrDefault();
}
