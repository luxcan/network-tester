using System.Globalization;
using NetworkTester.Domain.Devices;
using NetworkTester.Domain.Runs;

namespace NetworkTester.Domain.Formatting;

/// <summary>
/// The only place a number, duration, size or time becomes user text (ui-conventions.md U-12). Every format is
/// invariant-culture with "," thousands separators (PRP 02 G1) and rounds half-up like the mockups (G2).
/// </summary>
public static class DisplayText
{
    public const string Dash = "—";
    public const string TooFewSamples = "too few samples";

    private const string About = "about ";
    private const string MsUnit = " ms";
    private const string MbpsUnit = " Mbit/s";
    private const string SeriesSeparator = " / ";
    private const string UpToOneDecimal = "0.#";
    private const string UpToTwoDecimals = "0.##";
    private const string Grouped = "#,0";
    private const string HourMinute = "HH:mm";
    private const string HourMinuteSecond = "HH:mm:ss";
    private const string DayMonth = "d MMM";
    private const string DayMonthYear = "d MMM yyyy";
    private const char PairArrow = '↔';
    private const char DirectionArrow = '→';
    private const char RangeDash = '–';
    private const int RecentDays = 6;
    private const int MaxPort = 65535;
    private const double BitsPerKilobit = 1e3;
    private const double BitsPerMegabit = 1e6;
    private const double BitsPerGigabit = 1e9;
    private const double BytesPerMegabyte = 1e6;
    private const double MegabytesPerGigabyte = 1e3;
    private const double WholeGigabytesFromMegabytes = 1e4;
    private const double OneDecimalMegabytesBelow = 10;
    private const double RoughMegabytesStep = 10;
    private const int SecondsPerMinute = 60;
    private const int SecondsPerHour = 3600;
    private const int SecondsPerDay = 86400;
    private const int MinutesPerHour = 60;
    private const double MsPerSecond = 1000;

    private static readonly CultureInfo s_invariant = CultureInfo.InvariantCulture;

    /// <summary>RTT / jitter: one decimal, "12.4 ms".</summary>
    public static string Ms(double ms) => Fixed(Finite(ms, nameof(ms)), 1) + MsUnit;

    /// <summary>An RTT figure without its unit, one decimal: "11.9" (a series whose unit is said once, "min 11.9 · p95 14.1", PRP 19).</summary>
    public static string MsNumber(double ms) => Fixed(Finite(ms, nameof(ms)), 1);

    /// <summary>The instrument floor's figures, two decimals: "0.05 ms" (Settings › Self-test and storage, PRP 20).</summary>
    public static string MsFine(double ms) => Fixed(Finite(ms, nameof(ms)), 2) + MsUnit;

    /// <summary>A clock offset with its sign: "+0.3 ms", "-1.2 ms"; zero after rounding reads "0.0 ms".</summary>
    public static string SignedMs(double ms)
    {
        var rounded = Rounding.HalfUp(Finite(ms, nameof(ms)), 1);
        return rounded switch
        {
            > 0 => "+" + Fixed(rounded, 1) + MsUnit,
            < 0 => "-" + Fixed(-rounded, 1) + MsUnit,
            _ => Fixed(0, 1) + MsUnit,
        };
    }

    /// <summary>"About" figures in clock texts: whole milliseconds, "40 ms".</summary>
    public static string MsWhole(double ms) => Whole(Finite(ms, nameof(ms))) + MsUnit;

    /// <summary>A clock step's size, sign dropped: "250 ms" below one second, "2.0 s" from one second.</summary>
    public static string StepSize(double ms)
    {
        var size = Math.Abs(Finite(ms, nameof(ms)));
        return Rounding.HalfUp(size) >= MsPerSecond ? Fixed(size / MsPerSecond, 1) + " s" : MsShort(size);
    }

    /// <summary>Verdict and finding sentences: "72 ms", "14.1 ms".</summary>
    public static string MsShort(double ms) => Trimmed(Finite(ms, nameof(ms)), 1, UpToOneDecimal) + MsUnit;

    /// <summary>"12.4 / 14.1 / 18.9 ms", "0.9 / 2.4 ms".</summary>
    public static string MsSeries(params ReadOnlySpan<double> ms)
    {
        if (ms.IsEmpty)
        {
            throw new ArgumentException("At least one value is needed.", nameof(ms));
        }

        var parts = new string[ms.Length];
        for (var i = 0; i < ms.Length; i++)
        {
            parts[i] = Fixed(Finite(ms[i], nameof(ms)), 1);
        }

        return string.Join(SeriesSeparator, parts) + MsUnit;
    }

    /// <summary>
    /// A stats-row series with gaps (Run detail, PRP 18): "12.4 / 14.1 / — ms" when a percentile is gated (M-3) or missing;
    /// every value missing reads <see cref="Dash"/> alone.
    /// </summary>
    public static string MsSeries(params ReadOnlySpan<double?> ms)
    {
        if (ms.IsEmpty)
        {
            throw new ArgumentException("At least one value is needed.", nameof(ms));
        }

        var parts = new string[ms.Length];
        var any = false;
        for (var i = 0; i < ms.Length; i++)
        {
            if (ms[i] is { } value)
            {
                parts[i] = Fixed(Finite(value, nameof(ms)), 1);
                any = true;
            }
            else
            {
                parts[i] = Dash;
            }
        }

        return any ? string.Join(SeriesSeparator, parts) + MsUnit : Dash;
    }

    /// <summary>Rate: integer, "399 Mbit/s".</summary>
    public static string Mbps(double mbps) => Whole(Finite(mbps, nameof(mbps))) + MbpsUnit;

    /// <summary>"482 / 471 Mbit/s".</summary>
    public static string MbpsPair(double a, double b) =>
        Whole(Finite(a, nameof(a))) + SeriesSeparator + Whole(Finite(b, nameof(b))) + MbpsUnit;

    /// <summary>NIC and link speeds: "1 Gbit/s", "2.5 Gbit/s", "100 Mbit/s".</summary>
    public static string LinkSpeed(long bitsPerSecond)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(bitsPerSecond);

        // The unit is chosen from the rounded figure, so 999.96 Mbit/s reads "1 Gbit/s", never "1000 Mbit/s".
        if (Rounding.HalfUp(bitsPerSecond / BitsPerMegabit, 1) >= BitsPerGigabit / BitsPerMegabit)
        {
            return Trimmed(bitsPerSecond / BitsPerGigabit, 1, UpToOneDecimal) + " Gbit/s";
        }

        return Rounding.HalfUp(bitsPerSecond / BitsPerKilobit, 1) >= BitsPerMegabit / BitsPerKilobit
            ? Trimmed(bitsPerSecond / BitsPerMegabit, 1, UpToOneDecimal) + MbpsUnit
            : Trimmed(bitsPerSecond / BitsPerKilobit, 1, UpToOneDecimal) + " kbit/s";
    }

    /// <summary>"50 %" (decimals 0), "0.01 %" (decimals 2).</summary>
    public static string Percent(double percent, int decimals = 0)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(decimals);
        return Fixed(Finite(percent, nameof(percent)), decimals) + " %";
    }

    /// <summary>"1.4 %", "0.42 %", "1 %".</summary>
    public static string PercentShort(double percent) =>
        Trimmed(Finite(percent, nameof(percent)), 2, UpToTwoDecimals) + " %";

    /// <summary>Loss with two decimals, "0.42 %"; a zero denominator reads <see cref="Dash"/>.</summary>
    public static string LossPercent(long lost, long denominator)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(lost);
        ArgumentOutOfRangeException.ThrowIfNegative(denominator);
        return denominator == 0 ? Dash : Percent(lost * 100.0 / denominator, 2);
    }

    /// <summary>A bare limit in a verdict sentence, no unit: "200", "1.5", "1,000".</summary>
    public static string NumberShort(double value) => Trimmed(Finite(value, nameof(value)), 1, "#,0.#");

    /// <summary>"2,900".</summary>
    public static string Count(long n) => n.ToString(Grouped, s_invariant);

    /// <summary>"1 of 2,900".</summary>
    public static string CountOf(long n, long total) => Count(n) + " of " + Count(total);

    /// <summary>"1,400 B".</summary>
    public static string Bytes(long bytes) => Count(bytes) + " B";

    /// <summary>Typed durations, the mockup's <c>fmt()</c>: "10 s", "1 min 5 s", "5 min", "1 h", "1 h 30 min".</summary>
    public static string Duration(TimeSpan d)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(d, TimeSpan.Zero);
        var s = (long)Rounding.HalfUp(d.TotalSeconds);
        if (s >= SecondsPerHour)
        {
            var hours = s / SecondsPerHour;
            var minutes = (long)Rounding.HalfUp(s % SecondsPerHour / (double)SecondsPerMinute);
            return minutes switch
            {
                0 => string.Create(s_invariant, $"{hours} h"),
                MinutesPerHour => string.Create(s_invariant, $"{hours + 1} h"),
                _ => string.Create(s_invariant, $"{hours} h {minutes} min"),
            };
        }

        if (s >= SecondsPerMinute)
        {
            return s % SecondsPerMinute == 0
                ? string.Create(s_invariant, $"{s / SecondsPerMinute} min")
                : string.Create(s_invariant, $"{s / SecondsPerMinute} min {s % SecondsPerMinute} s");
        }

        return string.Create(s_invariant, $"{s} s");
    }

    /// <summary>"1:18" (m:ss) or, in long form, "0:42:10" (h:mm:ss). Whole seconds, truncated.</summary>
    public static string Elapsed(TimeSpan t, bool longForm)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(t, TimeSpan.Zero);
        var seconds = (long)Math.Floor(t.TotalSeconds);
        return longForm
            ? string.Create(s_invariant, $"{seconds / SecondsPerHour}:{seconds % SecondsPerHour / SecondsPerMinute:00}:{seconds % SecondsPerMinute:00}")
            : string.Create(s_invariant, $"{seconds / SecondsPerMinute}:{seconds % SecondsPerMinute:00}");
    }

    /// <summary>
    /// "1:18 of about 1:45", "0:09 of 0:24", "0:42:10 of 1:00:00"; both sides use the form the total (or, without
    /// one, the elapsed time) needs.
    /// </summary>
    public static string Clock(TimeSpan elapsed, TimeSpan? total, bool approximate)
    {
        var longForm = (total ?? elapsed) >= TimeSpan.FromSeconds(SecondsPerHour);
        var text = Elapsed(elapsed, longForm);
        return total is { } whole
            ? text + " of " + (approximate ? About : string.Empty) + Elapsed(whole, longForm)
            : text;
    }

    /// <summary>
    /// The Run detail header state (RunDetail.dc.html, PRP 18): "Running", "Completed", "Stopped by a.lee · partial",
    /// "Stopped: app closed at Branch-02 · partial", "Failed: app closed at Branch-02" — the outcome without "at 0:14".
    /// </summary>
    public static string RunStateHeader(RunOutcome outcome)
    {
        ArgumentNullException.ThrowIfNull(outcome);
        return outcome.HeaderText;
    }

    /// <summary>Planned load volume (M-13): "about 1.0 GB", "about 250 MB", "about 12 GB".</summary>
    public static string Volume(long bytes) => About + VolumeCore(bytes, exact: false);

    /// <summary>
    /// A rough estimate (Edit device's monitoring volume, PRP 17 § 8 Q13): whole GB from 1 GB ("about 5 GB"), otherwise MB
    /// to the nearest 10 ("about 520 MB"), whole MB below 10 MB.
    /// </summary>
    public static string VolumeRounded(long bytes)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(bytes);
        var megabytes = bytes / BytesPerMegabyte;
        if (megabytes < RoughMegabytesStep)
        {
            return About + Whole(megabytes) + " MB";
        }

        var tens = Rounding.HalfUp(megabytes / RoughMegabytesStep) * RoughMegabytesStep;
        return tens >= MegabytesPerGigabyte
            ? About + Whole(megabytes / MegabytesPerGigabyte) + " GB"
            : About + Whole(tens) + " MB";
    }

    /// <summary>Measured volume (Activity column): "1.0 GB", "250 MB", "0.1 MB".</summary>
    public static string VolumeExact(long bytes) => VolumeCore(bytes, exact: true);

    /// <summary>A size without a needless ".0": "5 GB", "2.5 GB", "312 MB" (Settings' "312 MB of 5 GB budget", PRP 20).</summary>
    public static string VolumeShort(long bytes)
    {
        var text = VolumeCore(bytes, exact: false);
        return text.Replace(".0 ", " ", StringComparison.Ordinal);
    }

    /// <summary>Table wall time: "Today 09:12", "Yesterday 17:40", "12 Nov", "12 Nov 2025".</summary>
    public static string WallTime(DateTimeOffset utc, DateTimeOffset nowUtc, TimeZoneInfo zone) =>
        DatedTime(utc, nowUtc, zone, "Today ", "Yesterday ");

    /// <summary>Breadcrumb wall time: "today 09:12", "yesterday 17:40", otherwise as <see cref="WallTime"/>.</summary>
    public static string WallTimeInline(DateTimeOffset utc, DateTimeOffset nowUtc, TimeZoneInfo zone) =>
        DatedTime(utc, nowUtc, zone, "today ", "yesterday ");

    /// <summary>"today 09:12", "yesterday", "3 days ago", otherwise as <see cref="WallTime"/>.</summary>
    public static string WallTimeRecent(DateTimeOffset utc, DateTimeOffset nowUtc, TimeZoneInfo zone)
    {
        var (local, daysAgo) = LocalDay(utc, nowUtc, zone);
        return daysAgo switch
        {
            0 => "today " + local.ToString(HourMinute, s_invariant),
            1 => "yesterday",
            > 1 and <= RecentDays => string.Create(s_invariant, $"{daysAgo} days ago"),
            _ => WallTime(utc, nowUtc, zone),
        };
    }

    /// <summary>A date without the time: "26 Nov" this year, "26 Nov 2025" before it (PRP 14: "was revoked on 26 Nov").</summary>
    public static string Date(DateTimeOffset utc, DateTimeOffset nowUtc, TimeZoneInfo zone)
    {
        var (local, _) = LocalDay(utc, nowUtc, zone);
        var nowLocal = TimeZoneInfo.ConvertTime(nowUtc, zone);
        return local.ToString(local.Year == nowLocal.Year ? DayMonth : DayMonthYear, s_invariant);
    }

    /// <summary>"09:12" in the viewer's zone.</summary>
    public static string TimeOfDay(DateTimeOffset utc, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(zone);
        return TimeZoneInfo.ConvertTime(utc, zone).ToString(HourMinute, s_invariant);
    }

    /// <summary>"09:14:20" in the viewer's zone.</summary>
    public static string TimeOfDaySeconds(DateTimeOffset utc, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(zone);
        return TimeZoneInfo.ConvertTime(utc, zone).ToString(HourMinuteSecond, s_invariant);
    }

    /// <summary>
    /// "4 s ago", "2 min ago", "3 h ago", "1 day ago", "3 days ago" (floored). A negative age, which a wall-clock
    /// step between two devices can produce, reads as "0 s ago".
    /// </summary>
    public static string Age(TimeSpan age) => Span(age) + " ago";

    /// <summary>How long a state has lasted: "59 s", "2 min", "3 h", "3 days" (floored, negative reads "0 s").</summary>
    public static string Span(TimeSpan span)
    {
        var seconds = span <= TimeSpan.Zero ? 0 : (long)Math.Floor(span.TotalSeconds);
        return seconds switch
        {
            < SecondsPerMinute => string.Create(s_invariant, $"{seconds} s"),
            < SecondsPerHour => string.Create(s_invariant, $"{seconds / SecondsPerMinute} min"),
            < SecondsPerDay => string.Create(s_invariant, $"{seconds / SecondsPerHour} h"),
            < 2 * SecondsPerDay => "1 day",
            _ => string.Create(s_invariant, $"{seconds / SecondsPerDay} days"),
        };
    }

    /// <summary>"Up · 4 s ago".</summary>
    public static string RelativeTime(string state, TimeSpan age)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(state);
        return state + " · " + Age(age);
    }

    /// <summary>"HQ ↔ Branch-02".</summary>
    public static string Pair(string a, string b)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(a);
        ArgumentException.ThrowIfNullOrWhiteSpace(b);
        return string.Create(s_invariant, $"{a} {PairArrow} {b}");
    }

    /// <summary>"HQ → Branch-02". Never upload/download (CLAUDE.md Measurement).</summary>
    public static string Direction(string from, string to)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(from);
        ArgumentException.ThrowIfNullOrWhiteSpace(to);
        return string.Create(s_invariant, $"{from} {DirectionArrow} {to}");
    }

    /// <summary>"4829 1375": the digits in two halves.</summary>
    public static string PairingCode(string eightDigits)
    {
        ArgumentNullException.ThrowIfNull(eightDigits);
        if (eightDigits.Length != NetworkTesterDefaults.PairingCodeDigits || !eightDigits.All(char.IsAsciiDigit))
        {
            throw new ArgumentException(
                string.Create(s_invariant, $"A pairing code is {NetworkTesterDefaults.PairingCodeDigits} digits."),
                nameof(eightDigits));
        }

        var half = NetworkTesterDefaults.PairingCodeDigits / 2;
        return eightDigits[..half] + " " + eightDigits[half..];
    }

    /// <summary>"A", "A and B", "A, B and C" (U-13: the close prompt's peer list); empty for none.</summary>
    public static string NameList(IReadOnlyList<string> names)
    {
        ArgumentNullException.ThrowIfNull(names);
        return names.Count switch
        {
            0 => string.Empty,
            1 => names[0],
            _ => string.Join(", ", names.Take(names.Count - 1)) + " and " + names[^1],
        };
    }

    /// <summary>
    /// Who can start tests on a paired link (Pair device success panel, Edit device): "Both devices", "HQ only",
    /// "Branch-05 only", "Neither device (no direction can dial)". The ONE producer of this wording (PRP 16 § 8 Q10).
    /// </summary>
    public static string WhoCanStartTests(DialDirections directions, string localName, string peerName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(localName);
        ArgumentException.ThrowIfNullOrWhiteSpace(peerName);
        return directions switch
        {
            DialDirections.Both => "Both devices",
            DialDirections.ThisToPeer => localName + " only",
            DialDirections.PeerToThis => peerName + " only",
            DialDirections.None => "Neither device (no direction can dial)",
            _ => throw new ArgumentOutOfRangeException(nameof(directions), directions, "Not a DialDirections value."),
        };
    }

    /// <summary>
    /// The control and data ports together (PRP 20): "47200–47201" when the data port follows the control port, else
    /// "47300 and 47201" (never a range that runs backwards or covers ports in between).
    /// </summary>
    public static string PortPair(int controlPort, int dataPort) =>
        dataPort == controlPort + 1 ? PortRange(controlPort, dataPort) : string.Create(s_invariant, $"{controlPort} and {dataPort}");

    /// <summary>"47200–47201" (en dash); one port when both are equal.</summary>
    public static string PortRange(int first, int last)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(first, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(last, MaxPort);
        ArgumentOutOfRangeException.ThrowIfLessThan(last, first);
        return first == last
            ? first.ToString(s_invariant)
            : string.Create(s_invariant, $"{first}{RangeDash}{last}");
    }

    private static string VolumeCore(long bytes, bool exact)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(bytes);
        var megabytes = bytes / BytesPerMegabyte;

        // Each unit boundary is tested on the rounded figure, so 999.6 MB reads "1.0 GB", never "1,000 MB".
        if (Rounding.HalfUp(megabytes / MegabytesPerGigabyte, 1) * MegabytesPerGigabyte >= WholeGigabytesFromMegabytes)
        {
            return Whole(megabytes / MegabytesPerGigabyte) + " GB";
        }

        if (Rounding.HalfUp(megabytes) >= MegabytesPerGigabyte)
        {
            return Fixed(megabytes / MegabytesPerGigabyte, 1) + " GB";
        }

        return exact && Rounding.HalfUp(megabytes, 1) < OneDecimalMegabytesBelow
            ? Fixed(megabytes, 1) + " MB"
            : Whole(megabytes) + " MB";
    }

    private static string DatedTime(DateTimeOffset utc, DateTimeOffset nowUtc, TimeZoneInfo zone, string today, string yesterday)
    {
        var (local, daysAgo) = LocalDay(utc, nowUtc, zone);
        var nowLocal = TimeZoneInfo.ConvertTime(nowUtc, zone);
        return daysAgo switch
        {
            0 => today + local.ToString(HourMinute, s_invariant),
            1 => yesterday + local.ToString(HourMinute, s_invariant),
            _ when local.Year == nowLocal.Year => local.ToString(DayMonth, s_invariant),
            _ => local.ToString(DayMonthYear, s_invariant),
        };
    }

    /// <summary>The time in the viewer's zone and how many local calendar days before "now" it falls.</summary>
    private static (DateTimeOffset Local, int DaysAgo) LocalDay(DateTimeOffset utc, DateTimeOffset nowUtc, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(zone);
        var local = TimeZoneInfo.ConvertTime(utc, zone);
        var nowLocal = TimeZoneInfo.ConvertTime(nowUtc, zone);
        var daysAgo = DayNumber(nowLocal) - DayNumber(local);
        return (local, daysAgo);
    }

    private static int DayNumber(DateTimeOffset local) => new DateOnly(local.Year, local.Month, local.Day).DayNumber;

    private static string Fixed(double value, int decimals) =>
        (Rounding.HalfUp(value, decimals) + 0.0).ToString("F" + decimals.ToString(s_invariant), s_invariant);

    private static string Trimmed(double value, int decimals, string format) =>
        (Rounding.HalfUp(value, decimals) + 0.0).ToString(format, s_invariant);

    private static string Whole(double value) => (Rounding.HalfUp(value) + 0.0).ToString(Grouped, s_invariant);

    private static double Finite(double value, string name) =>
        double.IsFinite(value) ? value : throw new ArgumentOutOfRangeException(name, value, "The value must be a finite number.");
}
