using System.Globalization;

namespace NetworkTester.Domain.Devices;

/// <summary>
/// A device's identity. Ordering compares the big-endian (RFC 4122) bytes, which equals ordinal order of the
/// upper-case "D" string, so two devices (and a Later Linux host) agree on "lower DeviceId" (PRP 02 G5).
/// </summary>
public readonly record struct DeviceId(Guid Value) : IComparable<DeviceId>
{
    private const int GuidBytes = 16;

    public static DeviceId New() => new(Guid.NewGuid());

    /// <summary>Parses a GUID text; throws <see cref="FormatException"/> when it is not one.</summary>
    public static DeviceId Parse(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return new(Guid.Parse(text, CultureInfo.InvariantCulture));
    }

    public int CompareTo(DeviceId other)
    {
        Span<byte> mine = stackalloc byte[GuidBytes];
        Span<byte> theirs = stackalloc byte[GuidBytes];
        Value.TryWriteBytes(mine, bigEndian: true, out _);
        other.Value.TryWriteBytes(theirs, bigEndian: true, out _);
        return mine.SequenceCompareTo(theirs);
    }

    /// <summary>Upper-case "D" form, the form stored in TEXT columns.</summary>
    public override string ToString() => Value.ToString("D", CultureInfo.InvariantCulture).ToUpperInvariant();

    public static bool operator <(DeviceId left, DeviceId right) => left.CompareTo(right) < 0;

    public static bool operator >(DeviceId left, DeviceId right) => left.CompareTo(right) > 0;

    public static bool operator <=(DeviceId left, DeviceId right) => left.CompareTo(right) <= 0;

    public static bool operator >=(DeviceId left, DeviceId right) => left.CompareTo(right) >= 0;
}
