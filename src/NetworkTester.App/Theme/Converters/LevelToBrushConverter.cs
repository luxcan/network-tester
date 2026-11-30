using NetworkTester.Domain.Badges;

namespace NetworkTester.App.Theme.Converters;

/// <summary>A Domain <see cref="Level"/> → its state colour (U-9): Green Ok, Amber Warn, Red Error; null is plain body text.</summary>
public sealed class LevelToBrushConverter : TokenBrushConverter<Level>
{
    public override string? NullTokenKey => "Brush.Text";

    public override string TokenKey(Level state) => state switch
    {
        Level.Green => "Brush.Ok",
        Level.Amber => "Brush.Warn",
        Level.Red => "Brush.Error",
        _ => throw new ArgumentOutOfRangeException(nameof(state), state, "Unknown level."),
    };
}
