namespace NetworkTester.Platform.Windows.Firewall;

/// <summary>
/// Security Center's undocumented <c>productState</c> bit field (PRP 20 G2): the nibble at bits 12–15 is the product's
/// state, 0 = off, 1 = on. The Spike recorded 0x041000 (a third-party firewall, on) and 0x060100 (Windows Defender
/// antivirus beside it, off). Any other value counts as on: naming a product that is off misleads less than hiding one.
/// </summary>
internal static class ProductStateDecoder
{
    private const int StateShift = 12;
    private const uint StateMask = 0xF;
    private const uint Off = 0;

    public static bool IsOn(uint productState) => ((productState >> StateShift) & StateMask) != Off;
}
