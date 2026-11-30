using NetworkTester.Domain.Runs;

namespace NetworkTester.App.Theme.Converters;

/// <summary>Run state colours (ui-conventions U-9): Running accent, Completed green, Stopped amber, Failed red, Pending muted.</summary>
public sealed class RunStateToBrushConverter : TokenBrushConverter<RunState>
{
    public override string TokenKey(RunState state) => state switch
    {
        RunState.Running => "Brush.Accent",
        RunState.Completed => "Brush.Ok",
        RunState.Stopped => "Brush.Warn",
        RunState.Failed => "Brush.Error",
        RunState.Pending => "Brush.TextMuted",
        _ => throw new ArgumentOutOfRangeException(nameof(state), state, "Unknown run state."),
    };
}
