using NetworkTester.Domain.Badges;

namespace NetworkTester.App.Features.Devices;

/// <summary>
/// RTT p50, Loss and Jitter over the last 5 minutes. <see cref="IsDisabled"/>: dashes or stale values, drawn in the grey of
/// "—" and never coloured; <see cref="AgeText"/> says how old stale values are.
/// </summary>
internal sealed record LiveCells(string Rtt, string Loss, string Jitter, Level? LossLevel, bool IsDisabled, bool IsStale, string? AgeText);
