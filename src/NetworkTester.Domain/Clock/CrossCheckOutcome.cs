using NetworkTester.Domain.Devices;

namespace NetworkTester.Domain.Clock;

/// <summary>
/// The peer cross-check (M-19 step 3): how many compared peers agree, the device whose clock is proven wrong when it
/// is this one (<see cref="WrongDeviceName"/>, by <see cref="WrongByMs"/>), the line Settings shows, and the red
/// reason of every peer this device's evidence blames, by peer id (<see cref="ClockStatusEvaluator.ForPeer"/>).
/// </summary>
public sealed record CrossCheckOutcome(int Consistent, int Compared, string? WrongDeviceName, double? WrongByMs, string Text)
{
    public static CrossCheckOutcome None { get; } = new(0, 0, null, null, ClockStatusEvaluator.NoPeersText);

    public IReadOnlyDictionary<DeviceId, string> BlamedPeers { get; init; } = new Dictionary<DeviceId, string>();

    /// <summary>Same counts, wrong device, text and blamed peers (the record's own equality compares the dictionary by reference).</summary>
    public bool SameAs(CrossCheckOutcome other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return Consistent == other.Consistent
            && Compared == other.Compared
            && string.Equals(WrongDeviceName, other.WrongDeviceName, StringComparison.Ordinal)
            && string.Equals(Text, other.Text, StringComparison.Ordinal)
            && BlamedPeers.Count == other.BlamedPeers.Count
            && BlamedPeers.All(b => other.BlamedPeers.TryGetValue(b.Key, out var reason) && string.Equals(reason, b.Value, StringComparison.Ordinal));
    }
}
