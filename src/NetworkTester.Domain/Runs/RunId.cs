using System.Globalization;

namespace NetworkTester.Domain.Runs;

/// <summary>One run id, recorded on both ends.</summary>
public readonly record struct RunId(Guid Value)
{
    public static RunId New() => new(Guid.NewGuid());

    /// <summary>Parses a GUID text; throws <see cref="FormatException"/> when it is not one.</summary>
    public static RunId Parse(string s)
    {
        ArgumentNullException.ThrowIfNull(s);
        return new(Guid.Parse(s, CultureInfo.InvariantCulture));
    }

    /// <summary>Upper-case "D" form, the form stored in TEXT columns.</summary>
    public override string ToString() => Value.ToString("D", CultureInfo.InvariantCulture).ToUpperInvariant();
}
