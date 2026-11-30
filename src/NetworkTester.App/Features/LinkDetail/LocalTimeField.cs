using System.Globalization;

namespace NetworkTester.App.Features.LinkDetail;

/// <summary>
/// The date-and-time fields of the Custom range and Timeline note modals: the viewer's local time typed as
/// "yyyy-MM-dd HH:mm" (PRP 19 § 5). A time that does not exist locally (the spring-forward hour) does not parse.
/// </summary>
internal static class LocalTimeField
{
    public const string Format = "yyyy-MM-dd HH:mm";
    public const string FormatError = "Enter a date and time like 2026-11-28 09:00.";

    public static string Text(DateTimeOffset utc, TimeZoneInfo zone) =>
        TimeZoneInfo.ConvertTime(utc, zone).ToString(Format, CultureInfo.InvariantCulture);

    public static bool TryParse(string? text, TimeZoneInfo zone, out DateTimeOffset utc)
    {
        utc = default;
        if (string.IsNullOrWhiteSpace(text)
            || !DateTime.TryParseExact(text.Trim(), Format, CultureInfo.InvariantCulture, DateTimeStyles.None, out var local)
            || zone.IsInvalidTime(local))
        {
            return false;
        }

        utc = new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(local, DateTimeKind.Unspecified), zone), TimeSpan.Zero);
        return true;
    }
}
