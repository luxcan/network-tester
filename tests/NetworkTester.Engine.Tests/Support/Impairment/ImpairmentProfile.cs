namespace NetworkTester.Engine.Tests.Support.Impairment;

/// <summary>
/// What the proxy does to one direction. Every decision is keyed by the 0-based datagram index in that direction
/// and drawn from a seeded <see cref="Random"/>, so the same seed and profile give the same result on every run.
/// </summary>
internal sealed record ImpairmentProfile
{
    /// <summary>0..1, seeded.</summary>
    public double DropProbability { get; init; }

    /// <summary>Exact loss list: 0-based datagram indexes in this direction that never arrive.</summary>
    public IReadOnlySet<int> DropIndexes { get; init; } = new HashSet<int>();

    /// <summary>Added to every datagram.</summary>
    public TimeSpan Delay { get; init; }

    /// <summary>Uniform ±Jitter added on top of <see cref="Delay"/> (seeded); the total is never negative.</summary>
    public TimeSpan Jitter { get; init; }

    /// <summary>Extra delay for chosen indexes, e.g. 3.5 s on five probes to make them late.</summary>
    public IReadOnlyDictionary<int, TimeSpan> DelayIndexes { get; init; } = new Dictionary<int, TimeSpan>();

    /// <summary>0..1: hold one datagram and release it right after the next one of this direction.</summary>
    public double ReorderProbability { get; init; }

    /// <summary>0..1: send twice, the second copy 1 ms later.</summary>
    public double DuplicateProbability { get; init; }

    /// <summary>Datagrams larger than this vanish silently (tunnel blackhole, G15).</summary>
    public int? SizeCapBytes { get; init; }

    /// <summary>
    /// PRP 11: a probe flagged <c>NoDf</c> (the MTU fragment check) passes <see cref="SizeCapBytes"/> anyway, as if a
    /// router fragmented it and the far end reassembled it; false = it vanishes like any oversized datagram.
    /// </summary>
    public bool PassNoDf { get; init; }

    /// <summary>(index, bytes) → replacement bytes, or null to drop; e.g. flip a byte in [40..48).</summary>
    public Func<int, byte[], byte[]?>? Mutate { get; init; }

    public static ImpairmentProfile Clean { get; } = new();

    /// <summary>Throws when a field is outside its range; the proxy calls it for every profile it receives.</summary>
    public void Validate()
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(DropProbability, 0.0);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(DropProbability, 1.0);
        ArgumentOutOfRangeException.ThrowIfLessThan(ReorderProbability, 0.0);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(ReorderProbability, 1.0);
        ArgumentOutOfRangeException.ThrowIfLessThan(DuplicateProbability, 0.0);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(DuplicateProbability, 1.0);
        ArgumentOutOfRangeException.ThrowIfLessThan(Delay, TimeSpan.Zero);
        ArgumentOutOfRangeException.ThrowIfLessThan(Jitter, TimeSpan.Zero);
        ArgumentNullException.ThrowIfNull(DropIndexes);
        ArgumentNullException.ThrowIfNull(DelayIndexes);
        if (SizeCapBytes is int cap)
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(cap);
        }

        if (DelayIndexes.Values.Any(delay => delay < TimeSpan.Zero))
        {
            throw new ArgumentOutOfRangeException(nameof(DelayIndexes), "A per-index delay cannot be negative.");
        }
    }
}
