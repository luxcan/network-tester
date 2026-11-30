using System.Globalization;
using NetworkTester.Domain.Formatting;
using NetworkTester.Domain.Profiles;

namespace NetworkTester.Domain.Findings;

/// <summary>The fixed coverage sentence and the "Not tested" line per profile (M-18, review M4).</summary>
public static class CoverageLine
{
    private const string NotTestedWithLoad = "Not tested: load (run Commission link), QoS classes, other times of day (see monitoring).";
    private const string NotTestedWithoutLoad = "Not tested: QoS classes, other times of day (see monitoring).";

    /// <summary>
    /// "Idle link, 72 B and 1,300 B best-effort packets (DSCP 0, UDP 47201), 30 s at 09:12. Not tested: …";
    /// null for Throughput, which sends no idle echo probes.
    /// </summary>
    public static string? ResultLine(ProfileKind profile, int dataPort, TimeSpan duration, DateTimeOffset startUtc, TimeZoneInfo zone)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(dataPort, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(dataPort, ushort.MaxValue);
        ArgumentNullException.ThrowIfNull(zone);
        var notTested = NotTested(profile);
        if (profile == ProfileKind.Throughput)
        {
            return null;
        }

        // A port is an identifier, never grouped ("47201", not "47,201").
        var port = dataPort.ToString(CultureInfo.InvariantCulture);
        return "Idle link, " + DisplayText.Bytes(NetworkTesterDefaults.EchoSmallPayloadBytes)
            + " and " + DisplayText.Bytes(NetworkTesterDefaults.EchoLargePayloadBytes)
            + " best-effort packets (DSCP " + DisplayText.Count(NetworkTesterDefaults.EchoDscp) + ", UDP " + port + "), "
            + DisplayText.Duration(duration) + " at " + DisplayText.TimeOfDay(startUtc, zone) + ". " + notTested;
    }

    /// <summary>The line every findings list ends with; Throughput and Commission link leave out "load".</summary>
    public static string NotTested(ProfileKind profile) => profile switch
    {
        ProfileKind.QuickCheck or ProfileKind.Latency => NotTestedWithLoad,
        ProfileKind.Throughput or ProfileKind.CommissionLink => NotTestedWithoutLoad,
        _ => throw new ArgumentOutOfRangeException(nameof(profile), profile, "Only user profiles have a coverage line."),
    };
}
