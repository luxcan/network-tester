using System.Globalization;
using NetworkTester.Domain.Profiles;

namespace NetworkTester.Engine.Export;

/// <summary>
/// Export file names (docs/export-csv.md): <c>NetworkTester_{local}-{peer}_{profile}_{yyyyMMdd-HHmmss}Z.csv</c>,
/// <c>NetworkTester_{local}-{peer}_range_{from}Z_{to}Z.csv</c>, <c>NetworkTester_{local}_activity_{now}Z.csv</c>. Device
/// names are sanitised (G10): every character Windows refuses in a file name becomes "-".
/// </summary>
internal static class CsvFileNames
{
    private const string Stamp = "yyyyMMdd-HHmmss";
    private const string Prefix = "NetworkTester_";
    private const string Extension = ".csv";

    private static readonly char[] s_invalid = [.. Path.GetInvalidFileNameChars()];

    public static string ForRun(string localName, string peerName, ProfileKind profile, DateTimeOffset startedUtc) =>
        Prefix + Sanitise(localName) + "-" + Sanitise(peerName) + "_" + profile + "_" + StampOf(startedUtc) + "Z" + Extension;

    public static string ForRange(string localName, string peerName, DateTimeOffset fromUtc, DateTimeOffset toUtc) =>
        Prefix + Sanitise(localName) + "-" + Sanitise(peerName) + "_range_" + StampOf(fromUtc) + "Z_" + StampOf(toUtc) + "Z" + Extension;

    public static string ForActivity(string localName, DateTimeOffset nowUtc) =>
        Prefix + Sanitise(localName) + "_activity_" + StampOf(nowUtc) + "Z" + Extension;

    /// <summary>"Branch/02" → "Branch-02"; a blank name reads "device".</summary>
    public static string Sanitise(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return "device";
        }

        var chars = name.Trim().ToCharArray();
        for (var i = 0; i < chars.Length; i++)
        {
            if (Array.IndexOf(s_invalid, chars[i]) >= 0)
            {
                chars[i] = '-';
            }
        }

        return new string(chars);
    }

    private static string StampOf(DateTimeOffset utc) => utc.UtcDateTime.ToString(Stamp, CultureInfo.InvariantCulture);
}
