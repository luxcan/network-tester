namespace NetworkTester.Engine.Tests.Support.Impairment;

/// <summary>
/// Snapshot of the proxy's counters. Delivered counts originals actually sent (duplicate copies are in
/// <see cref="Duplicated"/>). <see cref="InternalDrops"/> counts losses the proxy did NOT intend
/// (send failures, truncation, a reply before any initiator); tests assert it is 0 (G14).
/// </summary>
internal sealed record ImpairmentStats(int ForwardSeen, int ForwardDelivered, int ReverseSeen, int ReverseDelivered,
    IReadOnlyList<int> ForwardDropped, IReadOnlyList<int> ReverseDropped, int Duplicated, int Reordered, int InternalDrops);
