using NetworkTester.Engine.Peers;

namespace NetworkTester.App.Theme.Converters;

/// <summary>
/// The Reachable dot (ui-conventions U-9): Up green, Degraded amber, Unreachable red; Not running, Unknown and Revoked the
/// grey of a hollow ring, never red (FEATURES 2.2).
/// </summary>
public sealed class ReachabilityToBrushConverter : TokenBrushConverter<Reachability>
{
    public override string TokenKey(Reachability state) => state switch
    {
        Reachability.Up => "Brush.Ok",
        Reachability.Degraded => "Brush.Warn",
        Reachability.Unreachable => "Brush.Error",
        Reachability.NotRunning or Reachability.Unknown or Reachability.Revoked => "Brush.TextDisabled",
        _ => throw new ArgumentOutOfRangeException(nameof(state), state, "Unknown reachability."),
    };
}
