using System.Globalization;
using System.Net;
using NetworkTester.Domain;
using NetworkTester.Domain.Profiles;
using NetworkTester.Domain.Validation;
using NetworkTester.Engine.Platform;

namespace NetworkTester.Engine.Maintenance;

/// <summary>
/// The Settings field rules of PRP 20 § 5, word for word, and the typed values they accept: the ONE place their wording
/// lives. Pure: no binding, no I/O (the port bind checks are <see cref="LocalDeviceSettings.SaveAsync"/>'s).
/// </summary>
internal static class LocalDeviceValidator
{
    public const string NameMessage = "Enter a name of 1 to 63 characters.";
    public const string AddressMessage = "Enter a name such as hq.example.lan or an IPv4 address.";
    public const string PortMessage = "Enter a port from 1024 to 65535.";
    public const string SamePortMessage = "The data port must differ from the control port.";
    public const string ThroughputMessage = "Enter 1 to 10,000 Mbit/s, or leave it blank to follow each link's speed.";
    public const string DurationMessage = RunTestValidator.DurationPerDirectionRangeMessage;
    public const string StreamsMessage = "Enter 1 to 16 streams.";
    public const string TimeServerMessage = "Enter a time server name or address, or leave it blank to use Windows' server.";

    public const int MinPort = 1024;
    public const int MaxPort = 65_535;
    public const int MaxThroughputMbps = 10_000;

    private const int MaxNameLength = 63;
    private const int MaxHostLength = 253;
    private const int MaxLabelLength = 63;
    private const int SecondsPerMinute = 60;
    private const int SecondsPerHour = 3600;

    /// <summary>"Enter 0 to 6. 0 refuses every heavy test." — the P-9.1 cap that <c>DeviceLimits</c> enforces (contracts § 3.1).</summary>
    public static string HeavyMessage { get; } =
        "Enter 0 to " + NetworkTesterDefaults.MaxHeavyTestsPerHour.ToString(CultureInfo.InvariantCulture) + ". 0 refuses every heavy test.";

    public static IReadOnlyList<ValidationMessage> Validate(LocalDeviceEdit edit, IReadOnlyList<LocalAddress> interfaces)
    {
        ArgumentNullException.ThrowIfNull(edit);
        ArgumentNullException.ThrowIfNull(interfaces);
        var errors = new List<ValidationMessage>();
        if (!IsName(edit.DeviceName))
        {
            errors.Add(new(nameof(LocalDeviceEdit.DeviceName), NameMessage));
        }

        if (edit.AdvertisedAddress.Trim().Length > 0 && !IsHostOrIPv4(edit.AdvertisedAddress))
        {
            errors.Add(new(nameof(LocalDeviceEdit.AdvertisedAddress), AddressMessage));
        }

        if (edit.InterfaceAddress is { } chosen && !interfaces.Any(i => i.Address.ToString() == chosen))
        {
            errors.Add(new(nameof(LocalDeviceEdit.InterfaceAddress), InterfaceGoneMessage(chosen)));
        }

        var control = Port(edit.ControlPortText);
        var data = Port(edit.DataPortText);
        if (control is null)
        {
            errors.Add(new(nameof(LocalDeviceEdit.ControlPortText), PortMessage));
        }

        if (data is null)
        {
            errors.Add(new(nameof(LocalDeviceEdit.DataPortText), PortMessage));
        }
        else if (data == control)
        {
            errors.Add(new(nameof(LocalDeviceEdit.DataPortText), SamePortMessage));
        }

        if (!TryThroughput(edit.MaxThroughputText, out _))
        {
            errors.Add(new(nameof(LocalDeviceEdit.MaxThroughputText), ThroughputMessage));
        }

        if (Duration(edit.MaxDurationValueText, edit.MaxDurationUnit) is null)
        {
            errors.Add(new(nameof(LocalDeviceEdit.MaxDurationValueText), DurationMessage));
        }

        if (WholeNumber(edit.MaxStreamsText) is not (>= 1 and <= NetworkTesterDefaults.ThroughputMaxStreamsExpert))
        {
            errors.Add(new(nameof(LocalDeviceEdit.MaxStreamsText), StreamsMessage));
        }

        if (WholeNumber(edit.HeavyTestsPerHourText) is not (>= 0 and <= NetworkTesterDefaults.MaxHeavyTestsPerHour))
        {
            errors.Add(new(nameof(LocalDeviceEdit.HeavyTestsPerHourText), HeavyMessage));
        }

        if (edit.TimeServerOverrideText.Trim().Length > 0 && !IsHostOrIPv4(edit.TimeServerOverrideText))
        {
            errors.Add(new(nameof(LocalDeviceEdit.TimeServerOverrideText), TimeServerMessage));
        }

        return errors;
    }

    /// <summary>"10.1.2.3 is no longer on this PC. Choose another interface."</summary>
    public static string InterfaceGoneMessage(string address) => address + " is no longer on this PC. Choose another interface.";

    /// <summary>"Port 47200 is in use by another program. 47202 is free." (no second sentence without a suggestion).</summary>
    public static string InUseMessage(int port, int? suggested) =>
        "Port " + Text(port) + " is in use by another program." + Free(suggested);

    /// <summary>"Port 47200 is reserved by Windows (excluded range). 50000 is free."</summary>
    public static string ReservedMessage(int port, int? suggested) =>
        "Port " + Text(port) + " is reserved by Windows (excluded range)." + Free(suggested);

    /// <summary>"An FQDN such as hq-pc01.example.lan keeps working when this PC's IP address changes."</summary>
    public static string FqdnHint(string fqdn) => "An FQDN such as " + fqdn + " keeps working when this PC's IP address changes.";

    /// <summary>1–63 characters after trimming, none of them a control character.</summary>
    public static bool IsName(string text)
    {
        var name = text.Trim();
        return name.Length is >= 1 and <= MaxNameLength && !name.Any(char.IsControl);
    }

    /// <summary>A host name of RFC 1123 labels (at most 253 characters) or a dotted IPv4 literal; never a port or a scheme.</summary>
    public static bool IsHostOrIPv4(string text)
    {
        var host = text.Trim();
        if (IsIPv4(host))
        {
            return true;
        }

        if (host.Length is 0 or > MaxHostLength)
        {
            return false;
        }

        var labels = host.Split('.');
        return labels.All(IsLabel) && !labels.All(label => label.All(char.IsAsciiDigit));
    }

    /// <summary>Four dotted decimal parts of 0–255, nothing else ("10.1.2.3"; not "10.1.2" nor "1").</summary>
    public static bool IsIPv4(string text)
    {
        var parts = text.Trim().Split('.');
        return parts.Length == 4
            && parts.All(part => part.Length is >= 1 and <= 3 && part.All(char.IsAsciiDigit) && int.Parse(part, CultureInfo.InvariantCulture) <= byte.MaxValue)
            && IPAddress.TryParse(text.Trim(), out _);
    }

    public static int? Port(string text) => WholeNumber(text) is { } port and >= MinPort and <= MaxPort ? port : null;

    /// <summary>Blank = follow the link speed (null); else a whole 1–10,000 Mbit/s.</summary>
    public static bool TryThroughput(string text, out int? mbps)
    {
        mbps = null;
        if (text.Trim().Length == 0)
        {
            return true;
        }

        if (WholeNumber(text) is { } value and >= 1 and <= MaxThroughputMbps)
        {
            mbps = value;
            return true;
        }

        return false;
    }

    /// <summary>The typed number in its unit when it is 5 s – 1 h (whole seconds), else null.</summary>
    public static TimeSpan? Duration(string text, DurationUnit unit)
    {
        if (!double.TryParse(Strip(text), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var amount) || !double.IsFinite(amount))
        {
            return null;
        }

        var seconds = Math.Round(amount * SecondsIn(unit), MidpointRounding.AwayFromZero);
        if (seconds > int.MaxValue)
        {
            return null;
        }

        var duration = TimeSpan.FromSeconds(seconds);
        return RunTestValidator.IsDurationPerDirectionValid(duration) ? duration : null;
    }

    /// <summary>The value and unit a stored duration is shown in: whole hours, whole minutes, else seconds.</summary>
    public static (string Value, DurationUnit Unit) DurationText(TimeSpan duration)
    {
        var seconds = (long)duration.TotalSeconds;
        return seconds % SecondsPerHour == 0
            ? (Text(seconds / SecondsPerHour), DurationUnit.Hours)
            : seconds % SecondsPerMinute == 0
                ? (Text(seconds / SecondsPerMinute), DurationUnit.Minutes)
                : (Text(seconds), DurationUnit.Seconds);
    }

    /// <summary>A whole number; spaces and "," separators are ignored, signs and decimals are refused.</summary>
    public static int? WholeNumber(string text) =>
        int.TryParse(Strip(text), NumberStyles.None, CultureInfo.InvariantCulture, out var value) ? value : null;

    private static string Strip(string text) => text.Replace(" ", string.Empty, StringComparison.Ordinal).Replace(",", string.Empty, StringComparison.Ordinal);

    private static bool IsLabel(string label) =>
        label.Length is >= 1 and <= MaxLabelLength
        && label.All(c => char.IsAsciiLetterOrDigit(c) || c == '-')
        && label[0] != '-'
        && label[^1] != '-';

    private static int SecondsIn(DurationUnit unit) => unit switch
    {
        DurationUnit.Seconds => 1,
        DurationUnit.Minutes => SecondsPerMinute,
        DurationUnit.Hours => SecondsPerHour,
        _ => throw new ArgumentOutOfRangeException(nameof(unit), unit, "Unknown duration unit."),
    };

    private static string Free(int? suggested) => suggested is { } port ? " " + Text(port) + " is free." : string.Empty;

    private static string Text(long value) => value.ToString(CultureInfo.InvariantCulture);
}
