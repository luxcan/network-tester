using System.Globalization;

namespace NetworkTester.Domain.Profiles;

/// <summary>
/// Parses a typed number field (PRP 02 G10): "," or "." as the decimal point, surrounding spaces allowed,
/// anything else (signs, a second separator, trailing letters, NaN, infinity) invalid. A single "," is always the
/// decimal point, so "1,000" reads as 1, as in the TestModal mockup.
/// </summary>
internal static class TypedNumber
{
    private const NumberStyles Style =
        NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite | NumberStyles.AllowDecimalPoint;

    public static bool TryParse(string? text, out double value)
    {
        value = 0;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var normalised = text.Trim().Replace(',', '.');
        return double.TryParse(normalised, Style, CultureInfo.InvariantCulture, out value) && double.IsFinite(value);
    }
}
