using NetworkTester.Domain.Clock;

namespace NetworkTester.App.Theme.Converters;

/// <summary>The Devices table's Clock cell (Main.dc.html): synced green, unverified amber, out of sync red, unknown the grey of "—".</summary>
public sealed class ClockStatusKindToBrushConverter : TokenBrushConverter<ClockStatusKind>
{
    public override string TokenKey(ClockStatusKind state) => state switch
    {
        ClockStatusKind.Synced => "Brush.Ok",
        ClockStatusKind.Unverified => "Brush.Warn",
        ClockStatusKind.OutOfSync => "Brush.Error",
        ClockStatusKind.Unknown => "Brush.TextDisabled",
        _ => throw new ArgumentOutOfRangeException(nameof(state), state, "Unknown clock status."),
    };
}
