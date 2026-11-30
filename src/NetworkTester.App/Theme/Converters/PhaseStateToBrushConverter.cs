using NetworkTester.Domain.Runs;

namespace NetworkTester.App.Theme.Converters;

/// <summary>
/// Phase colours (ui-conventions U-9): done green, current accent ring, waiting and not run the #C8C8C8 ring, stopped amber,
/// failed red.
/// </summary>
public sealed class PhaseStateToBrushConverter : TokenBrushConverter<PhaseState>
{
    public override string TokenKey(PhaseState state) => state switch
    {
        PhaseState.Done => "Brush.Ok",
        PhaseState.Current => "Brush.Accent",
        PhaseState.Waiting or PhaseState.NotRun => "Brush.PhaseWaiting",
        PhaseState.Stopped => "Brush.Warn",
        PhaseState.Failed => "Brush.Error",
        _ => throw new ArgumentOutOfRangeException(nameof(state), state, "Unknown phase state."),
    };
}
