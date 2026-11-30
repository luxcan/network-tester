using NetworkTester.Domain;
using NetworkTester.Domain.Devices;

namespace NetworkTester.Engine.Pairing;

/// <summary>
/// The code on the screen of the device that pressed Show a code, and where the other device should dial it.
/// <see cref="ToString"/> never shows the digits (G10).
/// </summary>
public sealed record PairingCode(string Digits, DateTimeOffset ExpiresUtc, string Address, int ControlPort)
{
    public string Digits { get; } = RequireDigits(Digits);

    /// <summary>"4829 1375" (U-12).</summary>
    public string DisplayText => Domain.Formatting.DisplayText.PairingCode(Digits);

    /// <summary>"hq.example.lan", or "hq.example.lan:47300" when the port is not the default.</summary>
    public string AddressText => new PeerAddress(Address, ControlPort).ToDisplayText(NetworkTesterDefaults.ControlPort);

    public override string ToString() => "PairingCode(****)";

    /// <summary>
    /// The 8 digits of a typed code ("48291375", "4829 1375", "4829-1375"): spaces and dashes are dropped; null when
    /// anything else was typed or the digits are not exactly 8 (PRP 16 G9). The one parser of a typed code.
    /// </summary>
    public static string? Normalise(string? typed)
    {
        if (typed is null || !typed.All(c => char.IsAsciiDigit(c) || char.IsWhiteSpace(c) || c == '-'))
        {
            return null;
        }

        var digits = new string([.. typed.Where(char.IsAsciiDigit)]);
        return digits.Length == NetworkTesterDefaults.PairingCodeDigits ? digits : null;
    }

    private static string RequireDigits(string digits)
    {
        ArgumentNullException.ThrowIfNull(digits);
        return digits.Length == NetworkTesterDefaults.PairingCodeDigits && digits.All(char.IsAsciiDigit)
            ? digits
            : throw new ArgumentException("A pairing code is 8 digits.", nameof(digits));
    }
}
