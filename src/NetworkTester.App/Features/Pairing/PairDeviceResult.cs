using NetworkTester.Domain.Devices;

namespace NetworkTester.App.Features.Pairing;

/// <summary>How the Pair device modal ended: the paired peer (null when cancelled) and whether Run Quick check was pressed.</summary>
public sealed record PairDeviceResult(DeviceId? PairedPeer, bool RunQuickCheck)
{
    public static PairDeviceResult Cancelled { get; } = new(null, false);
}
