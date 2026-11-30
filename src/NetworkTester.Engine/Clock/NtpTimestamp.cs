using System.Buffers.Binary;

namespace NetworkTester.Engine.Clock;

/// <summary>
/// RFC 4330 timestamps: 32-bit seconds since 1900-01-01 + 32-bit fraction, big-endian. Seconds with the top bit clear
/// are era 1 (from 2036-02-07, PRP 12 G5). Unix nanoseconds are since 1970-01-01 UTC.
/// </summary>
internal static class NtpTimestamp
{
    public const int Length = 8;

    /// <summary>1900-01-01 to 1970-01-01.</summary>
    public const long SecondsTo1970 = 2_208_988_800;

    private const long NanosPerSecond = 1_000_000_000;
    private const long EraSeconds = 1L << 32;
    private const uint EraOneBelow = 0x8000_0000;

    public static long ToUnixNs(ReadOnlySpan<byte> source)
    {
        long seconds = BinaryPrimitives.ReadUInt32BigEndian(source);
        var fraction = BinaryPrimitives.ReadUInt32BigEndian(source[4..]);
        if (seconds < EraOneBelow)
        {
            seconds += EraSeconds;
        }

        var fractionNs = (long)((fraction * (ulong)NanosPerSecond) >> 32);
        return ((seconds - SecondsTo1970) * NanosPerSecond) + fractionNs;
    }

    public static void WriteUnixNs(Span<byte> target, long unixNs)
    {
        var ntpSeconds = Math.DivRem(unixNs, NanosPerSecond, out var remainderNs) + SecondsTo1970;
        if (remainderNs < 0)
        {
            ntpSeconds--;
            remainderNs += NanosPerSecond;
        }

        var fraction = (uint)(((ulong)remainderNs << 32) / NanosPerSecond);
        BinaryPrimitives.WriteUInt32BigEndian(target, unchecked((uint)ntpSeconds));
        BinaryPrimitives.WriteUInt32BigEndian(target[4..], fraction);
    }

    public static long ToUnixNs(DateTimeOffset utc) => (utc.UtcTicks - DateTimeOffset.UnixEpoch.UtcTicks) * TimeSpan.NanosecondsPerTick;

    public static DateTimeOffset FromUnixNs(long unixNs) => DateTimeOffset.UnixEpoch.AddTicks(unixNs / TimeSpan.NanosecondsPerTick);
}
