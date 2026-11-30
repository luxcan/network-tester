namespace NetworkTester.Protocol;

/// <summary>Protocol versions this build speaks (protocol.md P-6). Chosen = the highest common version.</summary>
public static class ProtocolVersions
{
    public const int Min = 1;
    public const int Max = 1;

    /// <summary>"1..1" — the detail of <c>Error{UnsupportedVersion}</c>.</summary>
    public static string RangeText => $"{Min}..{Max}";

    /// <summary>The highest version both sides speak, or null when the ranges do not overlap (or the peer's is empty).</summary>
    public static int? Choose(int peerMin, int peerMax)
    {
        if (peerMin > peerMax)
        {
            return null;
        }

        var highest = Math.Min(Max, peerMax);
        var lowest = Math.Max(Min, peerMin);
        return highest >= lowest ? highest : null;
    }
}
