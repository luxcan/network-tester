using System.Globalization;
using NetworkTester.Domain;
using NetworkTester.Protocol;

namespace NetworkTester.Engine.Control;

/// <summary>
/// The protocol.md P-11 texts, one per <see cref="DialFailure"/>; the port is the dialled (configured) one, never a
/// literal. <c>NotPaired</c> and <c>TlsFailed</c> are PRP 07 § 8 Q4's texts.
/// </summary>
internal static class DialFailureMessages
{
    public static string For(DialFailure failure, DialRequest request, string? remoteVersion = null)
    {
        ArgumentNullException.ThrowIfNull(request);
        var name = request.DisplayName;
        return failure switch
        {
            DialFailure.DnsFailed => Format($"Could not find {request.Host}: check the address."),
            DialFailure.NoRoute => Format($"No route to {request.Host} from this PC."),
            DialFailure.Refused => "Network Tester is not running there.",
            DialFailure.TimedOut => Format(
                $"No answer on port {request.Port} after {NetworkTesterDefaults.ControlConnectTimeout.TotalSeconds:0} s. This is usually a firewall drop, not a wrong code. Ask the other person to check the line under their code."),
            DialFailure.IdentityChanged => Format($"{name}'s identity changed - re-pair."),
            DialFailure.VersionMismatch => Format($"{name} runs {remoteVersion ?? "another version"}; this needs protocol {ProtocolVersions.RangeText}. Update {name}."),
            DialFailure.NotPaired => Format($"{name} does not accept this device: it is not paired there, or it revoked this device. Pair again."),
            DialFailure.TlsFailed => Format($"Could not set up a secure connection with {name}. Check that both devices run Network Tester."),
            DialFailure.TooManyConnections => Format($"{name} has too many connections open right now. Try again in a minute."),
            _ => throw new ArgumentOutOfRangeException(nameof(failure), failure, "Unknown dial failure."),
        };
    }

    private static string Format(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
}
