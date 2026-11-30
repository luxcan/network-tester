using System.Globalization;

namespace NetworkTester.Engine.Pairing;

/// <summary>Every pairing sentence the engine produces (protocol.md P-11, PRP 07 § 8 Q4 / Q8, PairModal mockup). The only place they live.</summary>
internal static class PairingTexts
{
    public const string IdentityReplaced =
        "This copy's identity belongs to another PC or user, so it has a new identity. Pair it again with the other devices.";

    public const string InvalidCode = "Enter the 8 digits shown on the other device.";

    public const string InvalidAddress = "Enter the other device's name or IP address, with :port only when it is not the default port.";

    public const string Cancelled = "Pairing stopped.";

    public static string WrongCode(int triesLeft) => Format(
        $"The code did not match. Check the 8 digits with the other person and press Pair again ({triesLeft} {(triesLeft == 1 ? "try" : "tries")} left).");

    public static string NotPairing(string address) => Format($"{address} is not pairing right now, or its code expired. Ask for a new code.");

    public static string Busy(string address) => Format($"{address} is pairing with another device right now. Try again in a minute.");

    public static string IdentityMismatch(string address) => Format(
        $"{address} sent an identity that does not match its secure connection. Nothing was saved. Ask for a new code and try again.");

    public static string StoppedAnswering(string address) => Format(
        $"{address} stopped answering during pairing. Nothing was saved. Ask for a new code and try again.");

    private static string Format(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
}
