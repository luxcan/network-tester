using NetworkTester.Protocol.Messages;

namespace NetworkTester.Engine.Control;

/// <summary>The four connection purposes of protocol.md P-5, as strings, and their wire form.</summary>
internal static class ControlPurposes
{
    public const string Pair = "pair";
    public const string Test = "test";
    public const string PeerLink = "peerLink";
    public const string Reachability = "reachability";

    public static bool IsKnown(string? purpose) => purpose is Pair or Test or PeerLink or Reachability;

    /// <summary>Counted against the 8-connection cap (P-5); <c>peerLink</c> is capped separately (PRP 08).</summary>
    public static bool IsCapped(string purpose) => purpose is Pair or Test or Reachability;

    public static HelloPurpose ToWire(string purpose) => purpose switch
    {
        Pair => HelloPurpose.Pair,
        Test => HelloPurpose.Test,
        PeerLink => HelloPurpose.PeerLink,
        Reachability => HelloPurpose.Reachability,
        _ => throw new ArgumentOutOfRangeException(nameof(purpose), purpose, "Unknown connection purpose."),
    };

    public static string? FromWire(HelloPurpose purpose) => purpose switch
    {
        HelloPurpose.Pair => Pair,
        HelloPurpose.Test => Test,
        HelloPurpose.PeerLink => PeerLink,
        HelloPurpose.Reachability => Reachability,
        _ => null,
    };
}
