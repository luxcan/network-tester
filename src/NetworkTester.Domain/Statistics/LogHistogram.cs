using System.Numerics;

namespace NetworkTester.Domain.Statistics;

/// <summary>
/// Mergeable log-bucket histogram of microsecond values (M-2.2): exact below 2,048 µs, then 1,024 sub-buckets per
/// power of two (at most 0.1 % wide). Counts are allocated lazily (PRP 03 G10). Percentiles are never averaged: an
/// hourly p95 merges the minute histograms first.
/// </summary>
public sealed class LogHistogram
{
    public const long MinValueUs = 1;
    public const long MaxValueUs = 3_600_000_000;
    public const int BucketCount = ExactBuckets + (PowersAboveExact * SubBuckets);

    private const int ExactBuckets = 2_048;
    private const int SubBuckets = 1_024;
    private const int PowersAboveExact = 21;
    private const int ExactBits = 10;
    private const int VarintPayloadBits = 7;
    private const byte VarintPayloadMask = 0x7F;
    private const byte VarintContinue = 0x80;
    private const int MaxVarintBytes = 10;

    private long[]? _counts;

    public long TotalCount { get; private set; }

    /// <summary>Bucket of a value, clamped to [1 µs, 3.6 × 10⁹ µs] (M-2.2); public for tests.</summary>
    public static int BucketIndex(long valueUs)
    {
        var v = Math.Clamp(valueUs, MinValueUs, MaxValueUs);
        if (v < ExactBuckets)
        {
            return (int)v;
        }

        var m = BitOperations.Log2((ulong)v) - ExactBits;
        var sub = (int)(v >> m);
        return ExactBuckets + ((m - 1) * SubBuckets) + (sub - SubBuckets);
    }

    /// <summary>M-2.2: the value a bucket reports, its lower bound + half its width (exact buckets: v + 0.5).</summary>
    public static double BucketMidpointUs(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, BucketCount);
        if (index < ExactBuckets)
        {
            return index + 0.5;
        }

        var m = ((index - ExactBuckets) / SubBuckets) + 1;
        var sub = ((index - ExactBuckets) % SubBuckets) + SubBuckets;
        var lower = (long)sub << m;
        var width = 1L << m;
        return lower + (width / 2.0);
    }

    /// <summary>M-2.2: reads <see cref="ToBytes"/> output; throws <see cref="FormatException"/> on anything malformed.</summary>
    public static LogHistogram FromBytes(ReadOnlySpan<byte> bytes)
    {
        var histogram = new LogHistogram();
        histogram.MergeBytes(bytes);
        return histogram;
    }

    /// <summary>
    /// M-2.2: adds <see cref="ToBytes"/> output into this histogram without decoding it into a second dense array
    /// (PRP 03 G10). Throws <see cref="FormatException"/> on anything malformed, and then nothing has changed.
    /// </summary>
    public void MergeBytes(ReadOnlySpan<byte> bytes)
    {
        var buckets = Decode(bytes, TotalCount);
        if (buckets.Count == 0)
        {
            return;
        }

        var counts = EnsureCounts();
        foreach (var (index, count) in buckets)
        {
            counts[index] += count;
            TotalCount += count;
        }
    }

    /// <summary>M-2.2: records one value in microseconds.</summary>
    public void Record(long valueUs) => Record(valueUs, 1);

    /// <summary>M-2.2: records <paramref name="count"/> copies of a value in microseconds.</summary>
    public void Record(long valueUs, long count)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(count);
        EnsureCounts()[BucketIndex(valueUs)] += count;
        TotalCount += count;
    }

    /// <summary>Adds <paramref name="other"/>'s counts bucket-wise (M-2.2).</summary>
    public void Merge(LogHistogram other)
    {
        ArgumentNullException.ThrowIfNull(other);
        if (other._counts is not { } theirs)
        {
            return;
        }

        var mine = EnsureCounts();
        for (var i = 0; i < BucketCount; i++)
        {
            mine[i] += theirs[i];
        }

        TotalCount += other.TotalCount;
    }

    /// <summary>Nearest rank over the cumulative counts, reported as the bucket midpoint (M-2.2); null when empty.</summary>
    public double? ValueAtPercentile(double p)
    {
        _ = Percentiles.MinSamplesFor(p);
        if (_counts is not { } counts || TotalCount == 0)
        {
            return null;
        }

        var rank = Percentiles.Rank(TotalCount, p);
        var cumulative = 0L;
        for (var i = 0; i < BucketCount; i++)
        {
            cumulative += counts[i];
            if (cumulative >= rank)
            {
                return BucketMidpointUs(i);
            }
        }

        throw new InvalidOperationException("The histogram's total does not match its buckets.");
    }

    /// <summary><see cref="ValueAtPercentile"/> gated by <see cref="Percentiles.MinSamplesFor"/> on the total (M-3).</summary>
    public PercentileValue GatedValueAtPercentile(double p)
    {
        var minimum = Percentiles.MinSamplesFor(p);
        if (TotalCount == 0)
        {
            return PercentileValue.None;
        }

        return TotalCount < minimum ? PercentileValue.TooFew : PercentileValue.Of(ValueAtPercentile(p)!.Value);
    }

    /// <summary>M-2.2 storage form, unsigned LEB128: the count of non-empty buckets, then (index, count) pairs ascending; empty → 0x00.</summary>
    public byte[] ToBytes()
    {
        var output = new List<byte>();
        if (_counts is not { } counts)
        {
            WriteVarint(output, 0);
            return [.. output];
        }

        var nonEmpty = 0;
        foreach (var count in counts)
        {
            if (count > 0)
            {
                nonEmpty++;
            }
        }

        WriteVarint(output, nonEmpty);
        for (var i = 0; i < BucketCount; i++)
        {
            if (counts[i] > 0)
            {
                WriteVarint(output, i);
                WriteVarint(output, counts[i]);
            }
        }

        return [.. output];
    }

    private long[] EnsureCounts() => _counts ??= new long[BucketCount];

    /// <summary>The (index, count) pairs of serialised bytes, checked so that adding them to <paramref name="totalCount"/> cannot overflow.</summary>
    private static List<(int Index, long Count)> Decode(ReadOnlySpan<byte> bytes, long totalCount)
    {
        var position = 0;
        var nonEmpty = ReadVarint(bytes, ref position);
        if (nonEmpty > BucketCount)
        {
            throw new FormatException($"A histogram has at most {BucketCount} buckets, not {nonEmpty}.");
        }

        var buckets = new List<(int Index, long Count)>((int)nonEmpty);
        var previous = -1L;
        for (var i = 0L; i < nonEmpty; i++)
        {
            var index = ReadVarint(bytes, ref position);
            var count = ReadVarint(bytes, ref position);
            if (index is < MinValueUs or >= BucketCount || index <= previous)
            {
                throw new FormatException($"Bucket index {index} is out of range or not ascending.");
            }

            if (count <= 0 || count > long.MaxValue - totalCount)
            {
                throw new FormatException($"Bucket {index} has an invalid count {count}.");
            }

            buckets.Add(((int)index, count));
            totalCount += count;
            previous = index;
        }

        if (position != bytes.Length)
        {
            throw new FormatException("Trailing bytes after the histogram.");
        }

        return buckets;
    }

    private static void WriteVarint(List<byte> output, long value)
    {
        var remaining = (ulong)value;
        while (remaining >= VarintContinue)
        {
            output.Add((byte)((remaining & VarintPayloadMask) | VarintContinue));
            remaining >>= VarintPayloadBits;
        }

        output.Add((byte)remaining);
    }

    private static long ReadVarint(ReadOnlySpan<byte> bytes, ref int position)
    {
        var value = 0UL;
        for (var i = 0; i < MaxVarintBytes; i++)
        {
            if (position >= bytes.Length)
            {
                throw new FormatException("The histogram bytes end inside a number.");
            }

            var next = bytes[position++];
            if (i == MaxVarintBytes - 1 && (next & VarintPayloadMask) > 1)
            {
                throw new FormatException("A histogram number overflows 64 bits.");
            }

            value |= (ulong)(next & VarintPayloadMask) << (i * VarintPayloadBits);
            if ((next & VarintContinue) == 0)
            {
                return value <= long.MaxValue
                    ? (long)value
                    : throw new FormatException("A histogram number is too large.");
            }
        }

        throw new FormatException("A histogram number is longer than 10 bytes.");
    }
}
