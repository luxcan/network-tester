namespace NetworkTester.Domain.Statistics;

/// <summary>RFC 1982 serial-number arithmetic on 32-bit probe sequence numbers (M-4). Never compare seqs with &lt;.</summary>
public static class SequenceArithmetic
{
    /// <summary>M-4: a precedes b, across the 0xFFFFFFFF to 0 wrap.</summary>
    public static bool IsLess(uint a, uint b) => (int)(b - a) > 0;

    /// <summary>M-4: a follows b, across the wrap.</summary>
    public static bool IsGreater(uint a, uint b) => IsLess(b, a);

    /// <summary>M-4: position of <paramref name="seq"/> in a run that started at <paramref name="firstSeq"/> (uint subtraction).</summary>
    public static uint IndexOf(uint seq, uint firstSeq) => seq - firstSeq;

    /// <summary>M-4: the later of two sequence numbers, across the wrap.</summary>
    public static uint Max(uint a, uint b) => IsLess(a, b) ? b : a;
}
