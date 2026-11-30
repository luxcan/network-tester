using System.Globalization;
using NetworkTester.Domain.Formatting;
using NetworkTester.Engine.Hosting;

namespace NetworkTester.App.Shell;

/// <summary>
/// The Responder's state in words (PRP 15 § 8 Q5): the status strip line, and the Settings-first notice when it could not
/// listen. Ports come from <see cref="ResponderStatus"/>, never literals.
/// </summary>
internal static class ResponderStatusText
{
    public const string NotListening = "Not listening";

    /// <summary>"Listening on 10.1.2.3:47200 since 08:02" / "Not listening: port 47200 is in use".</summary>
    public static string StatusLine(ResponderStatus status, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(status);
        ArgumentNullException.ThrowIfNull(zone);
        if (status is { IsListening: true, Endpoint: { } endpoint, SinceUtc: { } since })
        {
            return "Listening on " + endpoint.ToString() + " since " + DisplayText.TimeOfDay(since, zone);
        }

        return NotListeningReason(status) is { } reason ? NotListening + ": " + reason : NotListening;
    }

    /// <summary>
    /// "port 47200 is in use", "port 47200 is reserved by Windows (excluded range)", "the chosen address is not on this
    /// PC"; null when listening or the reason is unknown. The Devices tab's this-device line uses it too (PRP 16).
    /// </summary>
    public static string? NotListeningReason(ResponderStatus status)
    {
        ArgumentNullException.ThrowIfNull(status);
        var port = status.FailedPort?.ToString(CultureInfo.InvariantCulture);
        return status switch
        {
            { IsListening: true } => null,
            { Failure: ResponderFailure.PortInUse } when port is not null => "port " + port + " is in use",
            { Failure: ResponderFailure.ExcludedRange } when port is not null => "port " + port + " is reserved by Windows (excluded range)",
            { Failure: ResponderFailure.AddressUnavailable } => "the chosen address is not on this PC",
            _ => null,
        };
    }

    /// <summary>The inline notice the window opens Settings with; null when the Responder listens or was never started.</summary>
    public static string? StartupNotice(ResponderStatus status, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(status);
        return status.IsListening || status.Failure is null
            ? null
            : StatusLine(status, zone) + ". Change the port in Settings › This device.";
    }
}
