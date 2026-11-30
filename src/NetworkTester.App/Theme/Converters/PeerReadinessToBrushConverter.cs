using NetworkTester.App.Features.RunTest;

namespace NetworkTester.App.Theme.Converters;

/// <summary>The Run test header line's dot and text (TestModal.dc.html <c>statusColor</c>): ready green, busy amber, app closed grey, unavailable red.</summary>
public sealed class PeerReadinessToBrushConverter : TokenBrushConverter<PeerReadiness>
{
    public override string TokenKey(PeerReadiness state) => state switch
    {
        PeerReadiness.Ready => "Brush.Ok",
        PeerReadiness.BusyHeavy => "Brush.Warn",
        PeerReadiness.AppClosed => "Brush.TextMuted",
        PeerReadiness.Unavailable => "Brush.Error",
        _ => throw new ArgumentOutOfRangeException(nameof(state), state, "Unknown peer readiness."),
    };
}
