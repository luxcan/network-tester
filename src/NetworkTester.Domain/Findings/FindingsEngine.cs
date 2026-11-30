using System.Globalization;
using NetworkTester.Domain.Badges;
using NetworkTester.Domain.Formatting;
using NetworkTester.Domain.HostMetrics;
using NetworkTester.Domain.Latency;
using NetworkTester.Domain.Mtu;
using NetworkTester.Domain.Profiles;
using NetworkTester.Domain.Runs;
using NetworkTester.Domain.Specs;
using NetworkTester.Domain.Throughput;
using NetworkTester.Domain.Verdicts;

namespace NetworkTester.Domain.Findings;

/// <summary>
/// The findings on a run (M-17, FEATURES 2.4): a pure check over the run's statistics, trust badges and host metrics.
/// Each finding names the number that triggered it and uses only tests the profile ran. Live (not final), a finding
/// appears once its phase has finished; a verdict still accumulating is amber "… so far". The list never includes
/// the "Not tested" line (<see cref="CoverageLine.NotTested"/>), which the caller appends.
/// </summary>
public static class FindingsEngine
{
    public const int MaxBurstFindings = 3;
    public const double HostQuietPct = 50;
    public const double OtherTrafficRateFraction = 0.10;
    public const double OtherTrafficFloorMbps = 10;

    /// <summary>The other direction counts as steady while its rise is under a quarter of the larger one.</summary>
    public const double SteadyRiseFraction = 0.25;

    private const string FindMtuHint = " Run Find MTU (part of Commission link)";
    private const double BitsPerMegabit = 1e6;
    private const double PercentPerUnit = 100;
    private static readonly TimeSpan s_steadyHour = TimeSpan.FromHours(1);
    private static readonly CultureInfo s_invariant = CultureInfo.InvariantCulture;

    /// <summary>The findings in rule order (M-17); every text ends with exactly one ".".</summary>
    public static IReadOnlyList<Finding> Evaluate(FindingsInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentException.ThrowIfNullOrWhiteSpace(input.LocalName);
        ArgumentException.ThrowIfNullOrWhiteSpace(input.PeerName);
        ArgumentNullException.ThrowIfNull(input.Summary);
        ArgumentNullException.ThrowIfNull(input.Badges);
        ArgumentNullException.ThrowIfNull(input.MeasuringSpans);
        ArgumentNullException.ThrowIfNull(input.CompletedPhases);
        ArgumentNullException.ThrowIfNull(input.Outcome);
        ArgumentNullException.ThrowIfNull(input.Thresholds);
        ArgumentNullException.ThrowIfNull(input.LocalHost);
        ArgumentNullException.ThrowIfNull(input.PeerHost);
        ArgumentNullException.ThrowIfNull(input.TimeZone);
        ArgumentOutOfRangeException.ThrowIfLessThan(input.DataPort, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(input.DataPort, ushort.MaxValue);

        var findings = new List<Finding>();
        var latency = ReadyLatency(input);
        var latencyBlocked = Reachability(input, latency, findings);
        if (latency is not null && !latencyBlocked)
        {
            CallsVerdict(input, latency, findings);
            LossBursts(input, latency, findings);
            LossDirection(input, latency, findings);
            DirectionalDelayRise(input, latency, findings);
            LevelShiftOrSteadyHour(input, latency, findings);
            LargePacketsLost(input, latency, findings);
        }

        PathMtu(input, findings);
        Bufferbloat(input, findings);
        Throughput(input, findings);
        HostLimit(input, findings);
        OtherTraffic(input, findings);
        AdapterInPath(input, findings);
        ConnectFailures(input, findings);
        BadgeEcho(input, findings);
        return findings;
    }

    private static void Add(List<Finding> findings, FindingCode code, Level level, string text) =>
        findings.Add(new Finding(code, level, EnsurePeriod(text)));

    private static string EnsurePeriod(string text) => text.EndsWith('.') ? text : text + ".";

    private static bool IsLatencyProfile(ProfileKind profile) =>
        profile is ProfileKind.QuickCheck or ProfileKind.Latency or ProfileKind.CommissionLink;

    /// <summary>Final: everything that ran. Live: only phases that have finished.</summary>
    private static bool Finished(FindingsInput input, PhaseKind phase) => input.IsFinal || input.CompletedPhases.Contains(phase);

    /// <summary>
    /// The phase ran to its end: listed in <see cref="FindingsInput.CompletedPhases"/>, or the run completed. Unlike
    /// <see cref="Finished"/>, a stopped or failed final run does not count a phase it never finished, so a rule whose
    /// summary is empty for a phase that never ran makes no claim about it.
    /// </summary>
    private static bool Ran(FindingsInput input, PhaseKind phase) =>
        input.CompletedPhases.Contains(phase) || (input.IsFinal && input.Outcome.State == RunState.Completed);

    private static PhaseKind LoadPhase(TestDirection direction) =>
        direction == TestDirection.InitiatorToResponder ? PhaseKind.ThroughputForward : PhaseKind.ThroughputReverse;

    private static LatencySummary? ReadyLatency(FindingsInput input) =>
        IsLatencyProfile(input.Profile) && Finished(input, PhaseKind.Latency) ? input.Summary.Latency : null;

    private static string Initiator(FindingsInput input) => input.LocalIsInitiator ? input.LocalName : input.PeerName;

    private static string Responder(FindingsInput input) => input.LocalIsInitiator ? input.PeerName : input.LocalName;

    private static string Dir(FindingsInput input, TestDirection direction) => direction == TestDirection.InitiatorToResponder
        ? DisplayText.Direction(Initiator(input), Responder(input))
        : DisplayText.Direction(Responder(input), Initiator(input));

    private static string Device(FindingsInput input, BadgeSide side) => side == BadgeSide.Peer ? input.PeerName : input.LocalName;

    private static IReadOnlyList<HostMetricsSample> Host(FindingsInput input, BadgeSide side) =>
        side == BadgeSide.Peer ? input.PeerHost : input.LocalHost;

    /// <summary>Rule 1. Returns true when echoes never came back: every other latency finding would be "100 % loss" in disguise.</summary>
    private static bool Reachability(FindingsInput input, LatencySummary? latency, List<Finding> findings)
    {
        if (input.PeerNotRunning)
        {
            Add(findings, FindingCode.NotRunning, Level.Red, "Network Tester is not running there");
        }

        var blocked = false;
        if (latency is { ReturnPathBlocked: true })
        {
            Add(findings, FindingCode.Unreachable, Level.Red,
                "Probes reached " + Responder(input) + " but no echo came back: the return path is blocked");
            blocked = true;
        }
        else if (latency is { NoEchoes: true })
        {
            Add(findings, FindingCode.Unreachable, Level.Red,
                "Responder unreachable on UDP " + input.DataPort.ToString(s_invariant) + " (firewall?)");
            blocked = true;
        }

        // RunOutcome.StoppedAppClosed is the only stopped outcome with a reason and no user ("app closed at Branch-02").
        if (input.Outcome is { State: RunState.Stopped, StoppedBy: null, Reason: { } reason })
        {
            Add(findings, FindingCode.StoppedAppClosed, Level.Amber, "Stopped: " + reason);
        }

        return blocked;
    }

    /// <summary>Rule 2 (M-15).</summary>
    private static void CallsVerdict(FindingsInput input, LatencySummary latency, List<Finding> findings)
    {
        var verdict = CallsVerdictEvaluator.Evaluate(latency, input.Thresholds, input.Profile, Initiator(input), Responder(input));
        if (input.IsFinal)
        {
            Add(findings, FindingCode.CallsVerdict, verdict.Level, verdict.Text);
        }
        else if (verdict.IsGood)
        {
            Add(findings, FindingCode.CallsVerdict, Level.Green, "Idle latency is good for calls so far");
        }
        else
        {
            Add(findings, FindingCode.CallsVerdict, verdict.Level, verdict.Text + " so far");
        }
    }

    /// <summary>Rule 3 (M-5): each burst with its wall-clock span, up to <see cref="MaxBurstFindings"/>.</summary>
    private static void LossBursts(FindingsInput input, LatencySummary latency, List<Finding> findings)
    {
        var bursts = latency.SmallLoss.Bursts;
        foreach (var burst in bursts.Take(MaxBurstFindings))
        {
            Add(findings, FindingCode.LossBurst, Level.Red,
                "Loss burst " + DisplayText.TimeOfDaySeconds(burst.StartUtc, input.TimeZone)
                + "-" + DisplayText.TimeOfDaySeconds(burst.EndUtc, input.TimeZone)
                + ", " + DisplayText.Duration(TimeSpan.FromMilliseconds(burst.GapMs)));
        }

        var more = bursts.Count - MaxBurstFindings;
        if (more > 0)
        {
            Add(findings, FindingCode.LossBurst, Level.Amber,
                DisplayText.Count(more) + (more == 1 ? " more loss burst" : " more loss bursts") + " (see the chart)");
        }
    }

    /// <summary>Rule 4 (M-5): all attributed loss on one direction.</summary>
    private static void LossDirection(FindingsInput input, LatencySummary latency, List<Finding> findings)
    {
        var loss = latency.SmallLoss;
        if (loss.LostForward is not { } forward || loss.LostReverse is not { } reverse || forward + reverse == 0
            || (forward > 0 && reverse > 0))
        {
            return;
        }

        var (direction, lost) = forward > 0
            ? (TestDirection.InitiatorToResponder, forward)
            : (TestDirection.ResponderToInitiator, reverse);
        Add(findings, FindingCode.LossDirection, Level.Amber,
            "Lost on " + Dir(input, direction) + " only: " + DisplayText.CountOf(lost, loss.Denominator));
    }

    /// <summary>Rule 5 (M-8): the larger rise, and whether the other direction stayed steady.</summary>
    private static void DirectionalDelayRise(FindingsInput input, LatencySummary latency, List<Finding> findings)
    {
        if (latency.Directional is not { } d)
        {
            return;
        }

        var forward = d.ForwardLargestRiseMs is { } fr && d.ForwardLargestRiseAtUtc is { } fa
            ? (Direction: TestDirection.InitiatorToResponder, Rise: fr, At: fa)
            : ((TestDirection Direction, double Rise, DateTimeOffset At)?)null;
        var reverse = d.ReverseLargestRiseMs is { } rr && d.ReverseLargestRiseAtUtc is { } ra
            ? (Direction: TestDirection.ResponderToInitiator, Rise: rr, At: ra)
            : ((TestDirection Direction, double Rise, DateTimeOffset At)?)null;
        if (forward is null && reverse is null)
        {
            return;
        }

        var larger = reverse is null || (forward is { } f && f.Rise >= reverse.Value.Rise) ? forward!.Value : reverse.Value;
        var otherDirection = larger.Direction == TestDirection.InitiatorToResponder
            ? TestDirection.ResponderToInitiator
            : TestDirection.InitiatorToResponder;
        var otherRise = larger.Direction == TestDirection.InitiatorToResponder ? reverse?.Rise : forward?.Rise;
        var other = otherRise is { } o && o >= SteadyRiseFraction * larger.Rise
            ? " rose " + DisplayText.MsShort(o)
            : " steady";
        Add(findings, FindingCode.DirectionalDelayRise, Level.Amber,
            Dir(input, larger.Direction) + " delay rose " + DisplayText.MsShort(larger.Rise)
            + " at " + DisplayText.TimeOfDay(larger.At, input.TimeZone) + ", " + Dir(input, otherDirection) + other);
    }

    /// <summary>Rule 6 (M-10), Latency and Commission link.</summary>
    private static void LevelShiftOrSteadyHour(FindingsInput input, LatencySummary latency, List<Finding> findings)
    {
        if (input.Profile is not (ProfileKind.Latency or ProfileKind.CommissionLink) || !latency.LevelShiftEvaluated)
        {
            return;
        }

        if (latency.LevelShift is { } shift)
        {
            Add(findings, FindingCode.LevelShift, Level.Amber,
                "RTT stepped from " + DisplayText.MsShort(shift.FromMs) + " to " + DisplayText.MsShort(shift.ToMs)
                + " at " + DisplayText.TimeOfDay(shift.AtUtc, input.TimeZone)
                + " and stayed: the path probably changed (failover or reroute)");
        }
        else if (latency.Duration >= s_steadyHour && latency.SmallLoss.Bursts.Count == 0)
        {
            Add(findings, FindingCode.SteadyHour, Level.Green, "Steady for the whole hour: no step in RTT, no loss burst");
        }
    }

    /// <summary>Rule 7 (M-9), Quick check and Latency: points to Find MTU instead of wording a test not run.</summary>
    private static void LargePacketsLost(FindingsInput input, LatencySummary latency, List<Finding> findings)
    {
        if (input.Profile is not (ProfileKind.QuickCheck or ProfileKind.Latency) || !latency.MtuHint)
        {
            return;
        }

        var text = latency.LargeSendFailures > 0
            ? "Large packets refused by this PC"
              + (latency.LocalPmtuCacheBytes is { } cache ? ": local PMTU cache says " + DisplayText.Bytes(cache) : string.Empty)
              + "." + FindMtuHint
            : "Large packets lost, small fine: MTU or fragmentation likely." + FindMtuHint;
        Add(findings, FindingCode.LargePacketsLost, Level.Amber, text);
    }

    /// <summary>Rule 8 (M-14), Commission link.</summary>
    private static void PathMtu(FindingsInput input, List<Finding> findings)
    {
        if (input.Profile != ProfileKind.CommissionLink || input.Summary.Mtu is not { } mtu || !Ran(input, PhaseKind.FindMtu))
        {
            return;
        }

        if (mtu.BothPassLargeProbe && mtu.SmallerPathMtu is { } smaller)
        {
            var pass = "Large packets pass both ways (path MTU " + DisplayText.Bytes(smaller) + ")";
            Add(findings, FindingCode.PathMtu, Level.Green, input.IsFinal ? pass + ": no tunnel fragmentation problem" : pass);
        }

        // The live list stays short: the overhead guess explains the final result.
        if (input.IsFinal && mtu.SmallerPathMtu is { } path && mtu.OverheadGuessBytes is { } overhead)
        {
            Add(findings, FindingCode.PathMtu, Level.Green,
                string.Create(s_invariant, $"Path MTU {path} ({mtu.Family}), about {overhead} B tunnel overhead likely"));
        }

        var largeProbeMtu = NetworkTesterDefaults.EchoLargePayloadBytes + MtuAnalyzer.OverheadBytes(mtu.Family);
        FailsLargeProbe(input, mtu.ForwardPathMtu, TestDirection.InitiatorToResponder, largeProbeMtu, findings);
        FailsLargeProbe(input, mtu.ReversePathMtu, TestDirection.ResponderToInitiator, largeProbeMtu, findings);
    }

    private static void FailsLargeProbe(FindingsInput input, int? pathMtu, TestDirection direction, int largeProbeMtu, List<Finding> findings)
    {
        if (pathMtu >= largeProbeMtu)
        {
            return;
        }

        var measured = pathMtu is { } n ? " (path MTU " + DisplayText.Bytes(n) + ")" : string.Empty;
        Add(findings, FindingCode.PathMtu, Level.Red,
            "Large packets fail " + Dir(input, direction) + measured + ": TCP may work while large UDP/VPN frames fail");
    }

    /// <summary>Rule 9 (M-13.1), Commission link: "so far" while a load phase runs, then the grade per direction.</summary>
    private static void Bufferbloat(FindingsInput input, List<Finding> findings)
    {
        if (input.Profile != ProfileKind.CommissionLink || input.Summary.UnderLoad is not { } underLoad)
        {
            return;
        }

        var directions = new[]
        {
            (Direction: TestDirection.InitiatorToResponder, Increase: underLoad.ForwardIncreaseMs, Grade: underLoad.ForwardGrade, Loss: underLoad.ForwardLoss),
            (Direction: TestDirection.ResponderToInitiator, Increase: underLoad.ReverseIncreaseMs, Grade: underLoad.ReverseGrade, Loss: underLoad.ReverseLoss),
        };
        var increases = directions.Where(d => d.Increase is not null).Select(d => Math.Max(0, d.Increase!.Value)).ToArray();

        if (!input.IsFinal && (!Ran(input, PhaseKind.ThroughputForward) || !Ran(input, PhaseKind.ThroughputReverse)))
        {
            if (increases.Length > 0)
            {
                Add(findings, FindingCode.Bufferbloat, Level.Amber,
                    "Latency under load is +" + DisplayText.MsShort(increases.Max()) + " so far; final verdict when the load ends");
            }

            return;
        }

        // "No bufferbloat" is a claim about both directions; a stopped run words only the directions whose load finished.
        var graded = directions
            .Where(d => d.Grade is not null && d.Increase is not null && Ran(input, LoadPhase(d.Direction)))
            .ToArray();
        if (graded.Length == directions.Length && graded.All(d => d.Grade == BufferbloatGrade.Good))
        {
            Add(findings, FindingCode.Bufferbloat, Level.Green,
                "Latency rises only " + DisplayText.MsShort(graded.Max(d => Math.Max(0, d.Increase!.Value))) + " under load: no bufferbloat");
        }
        else
        {
            foreach (var d in graded.Where(d => d.Grade != BufferbloatGrade.Good))
            {
                Add(findings, FindingCode.Bufferbloat, d.Grade == BufferbloatGrade.Poor ? Level.Red : Level.Amber,
                    "+" + DisplayText.MsShort(d.Increase!.Value) + " while loading " + Dir(input, d.Direction)
                    + " (" + d.Grade + "): bufferbloat in that direction");
            }
        }

        foreach (var d in directions)
        {
            if (d.Loss is { } loss && loss.Lost + loss.Late > 0)
            {
                Add(findings, FindingCode.Bufferbloat, Level.Amber,
                    DisplayText.CountOf(loss.Lost + loss.Late, loss.Denominator) + " probes lost while loading "
                    + Dir(input, d.Direction) + ": likely tail drop");
            }
        }
    }

    /// <summary>Rule 10 (M-13), Throughput and Commission link, final only.</summary>
    private static void Throughput(FindingsInput input, List<Finding> findings)
    {
        if (input.Profile is not (ProfileKind.Throughput or ProfileKind.CommissionLink) || !input.IsFinal
            || input.Summary.Throughput is not { } throughput)
        {
            return;
        }

        DirectionThroughput[] directions = [.. new[] { throughput.Forward, throughput.Reverse }.OfType<DirectionThroughput>()];
        if (directions.Length == 0)
        {
            return;
        }

        var rate = DisplayText.Mbps(directions[0].RateMbps);
        var bothWays = directions.Length == 2;
        var ways = bothWays ? " both ways" : " on " + Dir(input, directions[0].Direction);
        var streams = DisplayText.Count(directions.Max(d => d.StreamMbps.Count));
        var allReached = directions.All(d => d.ReachedRate);
        var allEven = directions.All(d => !TrustBadgeEvaluator.IsUneven(d));

        if (allReached && allEven)
        {
            Add(findings, FindingCode.ThroughputReachedRate, Level.Green,
                "Throughput reached the chosen " + rate + ways + ", all " + streams + " streams even: no bad link member");
        }
        else
        {
            if (allReached)
            {
                Add(findings, FindingCode.ThroughputReachedRate, Level.Green, "Throughput reached the chosen " + rate + ways);
            }

            foreach (var d in directions.Where(d => !d.ReachedRate && d.WindowLimited))
            {
                Add(findings, FindingCode.WindowLimited, Level.Amber,
                    "Window-limited: " + Dir(input, d.Direction) + " reached " + DisplayText.Mbps(d.GoodputMbps) + " of " + rate);
            }

            if (directions.Any(d => !d.ReachedRate && !d.WindowLimited))
            {
                var reached = bothWays
                    ? DisplayText.MbpsPair(directions[0].GoodputMbps, directions[1].GoodputMbps)
                    : DisplayText.Mbps(directions[0].GoodputMbps);
                Add(findings, FindingCode.ThroughputReachedRate, Level.Amber,
                    "Throughput reached " + reached + " of the chosen " + rate + (bothWays ? string.Empty : ways));
            }

            if (allEven)
            {
                Add(findings, FindingCode.StreamsEven, Level.Green, "All " + streams + " streams even: no bad link member");
            }
            else
            {
                Add(findings, FindingCode.EcmpSuspect, Level.Amber, "Possible ECMP/LAG hashing onto a bad member");
            }
        }

        foreach (var badge in input.Badges.Where(b => b.Kind == BadgeKind.AboveLinkSpeed))
        {
            Add(findings, FindingCode.AboveContract, badge.Level, badge.Text);
        }
    }

    /// <summary>Rule 11 (all profiles): which PC, if either, was the limit. "Neither PC" is a whole-run claim, final only.</summary>
    private static void HostLimit(FindingsInput input, List<Finding> findings)
    {
        var problem = false;
        foreach (var badge in input.Badges)
        {
            switch (badge.Kind)
            {
                case BadgeKind.CpuBound:
                    problem = true;
                    Add(findings, FindingCode.HostLimit, badge.Level, CpuLimitText(input, badge));
                    break;
                case BadgeKind.LocalNicLimit:
                    problem = true;
                    Add(findings, FindingCode.HostLimit, Level.Red, badge.Text);
                    break;
                case BadgeKind.HostReceiveDrops:
                    problem = true;
                    Add(findings, FindingCode.HostLimit, Level.Amber,
                        Device(input, badge.Side) + " dropped received UDP packets during the run");
                    break;
                default:
                    break;
            }
        }

        if (!problem && input.IsFinal && IsQuiet(input, BadgeSide.Local) && IsQuiet(input, BadgeSide.Peer))
        {
            Add(findings, FindingCode.HostLimit, Level.Green,
                "Neither PC was the limit: busiest core under 50 %, network card under 50 %, no drops");
        }
    }

    private static string CpuLimitText(FindingsInput input, TrustBadge badge)
    {
        var stretch = HostSampleScan.WorstCpuStretch(
            Host(input, badge.Side), input.MeasuringSpans, TrustBadgeEvaluator.CpuMinSeconds, TrustBadgeEvaluator.CpuAmberPct);
        if (stretch is null)
        {
            // The badge came with the run but the samples behind it are not here: restate the badge.
            return badge.Text;
        }

        return Device(input, badge.Side) + " was the limit: one core at " + DisplayText.Percent(stretch.PeakPct)
            + " during " + stretch.Span.ShortName + ", so "
            + (badge.Level == Level.Red ? "this is not a measure of the link" : "treat this result with care");
    }

    /// <summary>Every measuring second: busiest core and card load under 50 %, no drops, errors or discards.</summary>
    private static bool IsQuiet(FindingsInput input, BadgeSide side)
    {
        var samples = HostSampleScan.Measuring(Host(input, side), input.MeasuringSpans);
        return samples.Count > 0 && samples.All(s =>
            s.BusiestCorePct < HostQuietPct
            && s.NicSpeedBps > 0
            && Math.Max(s.InBps, s.OutBps) * PercentPerUnit / s.NicSpeedBps < HostQuietPct
            && s.UdpReceiveDrops == 0
            && s.NicErrors == 0
            && s.NicDiscards == 0);
    }

    /// <summary>Rule 12: other traffic of at least max(10 % of the test rate, 10 Mbit/s) on a PC during a span.</summary>
    private static void OtherTraffic(FindingsInput input, List<Finding> findings)
    {
        foreach (var side in new[] { BadgeSide.Local, BadgeSide.Peer })
        {
            foreach (var span in input.MeasuringSpans.Where(s => Finished(input, s.Kind)))
            {
                var samples = Host(input, side).Where(s => span.Contains(s.UtcTicks)).ToArray();
                if (samples.Length == 0)
                {
                    continue;
                }

                var meanMbps = samples.Average(s => (double)s.OtherTrafficBps) / BitsPerMegabit;
                var thresholdMbps = Math.Max(OtherTrafficRateFraction * span.TestRateMbps, OtherTrafficFloorMbps);
                if (meanMbps >= thresholdMbps)
                {
                    Add(findings, FindingCode.OtherTraffic, Level.Amber,
                        Device(input, side) + " also carried " + DisplayText.Mbps(meanMbps) + " of other traffic during " + span.ShortName);
                }
            }
        }
    }

    /// <summary>Rule 13: each adapter badge, placed on its device.</summary>
    private static void AdapterInPath(FindingsInput input, List<Finding> findings)
    {
        foreach (var badge in input.Badges.Where(b => b.Kind == BadgeKind.AdapterType))
        {
            Add(findings, FindingCode.AdapterInPath, Level.Amber, badge.Text + " at " + Device(input, badge.Side));
        }
    }

    /// <summary>Rule 14 (M-12).</summary>
    private static void ConnectFailures(FindingsInput input, List<Finding> findings)
    {
        if (!IsLatencyProfile(input.Profile) || input.Summary.Connect is not { } connect || !Finished(input, PhaseKind.ConnectTime))
        {
            return;
        }

        if (connect.Failures > 0)
        {
            var kinds = new List<string>();
            if (connect.Refused > 0)
            {
                kinds.Add("refused");
            }

            if (connect.TimedOut > 0)
            {
                kinds.Add("timed out");
            }

            if (connect.Reset > 0)
            {
                kinds.Add("reset");
            }

            Add(findings, FindingCode.ConnectFailures, connect.Failures >= connect.Attempts ? Level.Red : Level.Amber,
                "TCP handshake failures " + DisplayText.Count(connect.Failures) + "/" + DisplayText.Count(connect.Attempts)
                + " (" + string.Join(", ", kinds) + ")");
        }

        if (connect.SynRetransmitted > 0)
        {
            Add(findings, FindingCode.SynRetransmitted, Level.Amber,
                "SYN retransmitted on " + DisplayText.CountOf(connect.SynRetransmitted, connect.Attempts) + " connects");
        }
    }

    /// <summary>Rule 15: the drift, floor and too-few-samples badges restated.</summary>
    private static void BadgeEcho(FindingsInput input, List<Finding> findings)
    {
        foreach (var badge in input.Badges.Where(b =>
            b.Kind is BadgeKind.ScheduleDrift or BadgeKind.NearInstrumentFloor or BadgeKind.TooFewSamples))
        {
            Add(findings, FindingCode.BadgeEcho, badge.Level, badge.Text);
        }
    }
}
