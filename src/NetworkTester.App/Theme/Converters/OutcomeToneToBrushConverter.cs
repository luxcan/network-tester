using NetworkTester.Domain.Activity;

namespace NetworkTester.App.Theme.Converters;

/// <summary>
/// An Activity (and Runs table) outcome colour from Domain <see cref="OutcomeTone"/> (Activity.dc.html): Normal plain text,
/// Muted grey ("Not running (app closed)"), Warn amber ("Stopped … · partial"), Error red (refused, failed).
/// </summary>
public sealed class OutcomeToneToBrushConverter : TokenBrushConverter<OutcomeTone>
{
    public override string? NullTokenKey => "Brush.Text";

    public override string TokenKey(OutcomeTone state) => state switch
    {
        OutcomeTone.Normal => "Brush.Text",
        OutcomeTone.Muted => "Brush.TextMuted",
        OutcomeTone.Warn => "Brush.Warn",
        OutcomeTone.Error => "Brush.Error",
        _ => throw new ArgumentOutOfRangeException(nameof(state), state, "Unknown outcome tone."),
    };
}
