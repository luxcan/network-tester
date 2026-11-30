namespace NetworkTester.Domain.Devices;

/// <summary>Which side may open the control connection.</summary>
[Flags]
public enum DialDirections
{
    None = 0,
    ThisToPeer = 1,
    PeerToThis = 2,
    Both = ThisToPeer | PeerToThis,
}
