using NetworkTester.Domain.Clock;

namespace NetworkTester.App.Features.Devices;

/// <summary>The Clock cell: "±1.1 ms" green, "Unverified" amber, "Out of sync" red, "—" grey (<see cref="ClockStatusKind.Unknown"/>).</summary>
internal sealed record ClockCell(string Text, ClockStatusKind Kind);
