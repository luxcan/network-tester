using NetworkTester.Engine.Peers;

namespace NetworkTester.App.Features.Devices;

/// <summary>The Reachable cell (U-9): the dot (none for a revoked peer), its text, the second line and the SemiBold red of Unreachable.</summary>
internal sealed record ReachableCell(Reachability Reachability, bool HasDot, bool IsHollow, string Text, string? Note, bool IsStrong);
