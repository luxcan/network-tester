using NetworkTester.Domain.Badges;

namespace NetworkTester.Engine.Maintenance;

/// <summary>
/// The report under "Remove from this PC…" (PRP 20 § 5): <see cref="Lines"/> in order, coloured by <see cref="Level"/>;
/// <see cref="ShowClose"/> only when nothing of Network Tester remains outside the folder.
/// </summary>
public sealed record RemoveFromPcResult(bool Succeeded, bool Cancelled, Level Level, IReadOnlyList<string> Lines, bool ShowClose);
