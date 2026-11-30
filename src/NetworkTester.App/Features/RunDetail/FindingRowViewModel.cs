using NetworkTester.Domain.Badges;

namespace NetworkTester.App.Features.RunDetail;

/// <summary>One Findings line: the finding's text (PRP 04, delivered in the snapshot) and its dot colour.</summary>
public sealed record FindingRowViewModel(string Text, Level Level);
