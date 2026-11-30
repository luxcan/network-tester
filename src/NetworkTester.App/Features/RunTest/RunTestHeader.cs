using NetworkTester.App.Features.Devices;
using NetworkTester.Domain.Formatting;
using NetworkTester.Domain.Profiles;
using NetworkTester.Engine.Peers;
using NetworkTester.Engine.Sessions;

namespace NetworkTester.App.Features.RunTest;

/// <summary>
/// Pure: the Run test header line (TestModal.dc.html <c>statusText</c>, PRP 18 § 5 table), first match wins: app closed,
/// a Run test disabled reason (revoked, unreachable, one-way, identity changed), a preflight that could not reach the peer,
/// this device serving a heavy test, the peer busy with one, throughput not allowed by the peer, else ready.
/// </summary>
internal static class RunTestHeader
{
    public const string LightStillWork = " Quick check and Latency still work.";

    public static RunTestHeaderState For(RunTestHeaderInputs inputs)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        var peer = inputs.PeerName;
        var status = inputs.Status;
        if (status.Reachability == Reachability.NotRunning)
        {
            var since = status.LastHeardUtc is { } heard
                ? " since " + DeviceRowMapper.TimeOrDate(heard, inputs.NowUtc, inputs.Zone, inline: true)
                : string.Empty;
            return new(PeerReadiness.AppClosed, $"{peer}'s app is closed{since}. Ask someone there to open Network Tester.",
                RunTestValidator.AppClosedReason, null);
        }

        if (status.RunTestDisabledReason is { } disabled)
        {
            return new(PeerReadiness.Unavailable, Sentence(disabled), Phrase(disabled), null);
        }

        if (inputs.UnreachableText is { } unreachable)
        {
            return new(PeerReadiness.Unavailable, Sentence(unreachable), Phrase(unreachable), null);
        }

        if (inputs.LocalBusy is { } local)
        {
            return new(PeerReadiness.BusyHeavy, BusyLine(inputs.LocalName, "is serving", local, inputs.Zone) + LightStillWork,
                null, RunTestValidator.HeavyBusyReason);
        }

        if ((status.Busy ?? inputs.PeerBusy) is { } busy)
        {
            return new(PeerReadiness.BusyHeavy, BusyLine(peer, "is running", busy, inputs.Zone) + LightStillWork,
                null, RunTestValidator.HeavyBusyReason);
        }

        if (inputs.HeavyRefusalText is { } refused)
        {
            return new(PeerReadiness.BusyHeavy, Sentence(refused) + LightStillWork, null, Phrase(refused));
        }

        return new(PeerReadiness.Ready, ReadyLine(inputs), null, null);
    }

    /// <summary>"Branch-02 is up · v1.0.0 · last test 09:12" ("· last test …" only when there is one).</summary>
    private static string ReadyLine(RunTestHeaderInputs inputs)
    {
        var state = inputs.Status.Reachability switch
        {
            Reachability.Degraded => "is degraded",
            Reachability.Up => "is up",
            _ when inputs.PreflightReached => "is up",
            _ => "has not answered yet",
        };
        var line = $"{inputs.PeerName} {state} · v{inputs.PeerVersion}";
        return inputs.LastTestUtc is { } last
            ? line + " · last test " + DeviceRowMapper.TimeOrDate(last, inputs.NowUtc, inputs.Zone, inline: true)
            : line;
    }

    /// <summary>"Branch-02 is running a heavy test for r.singh (from Branch-03) until 09:40."</summary>
    private static string BusyLine(string who, string verb, BusyInfo busy, TimeZoneInfo zone) =>
        $"{who} {verb} a heavy test for {busy.UserName} (from {busy.FromDevice}) until {DisplayText.TimeOfDay(busy.UntilUtc, zone)}.";

    private static string Sentence(string text) => text.EndsWith('.') ? text : text + ".";

    private static string Phrase(string text) => text.TrimEnd('.');
}
