using NetworkTester.Domain.Profiles;

namespace NetworkTester.Engine.Maintenance;

/// <summary>
/// The Settings tab's editable fields as typed (PRP 20 G10: numbers are text, validated by <c>LocalDeviceValidator</c>).
/// <see cref="InterfaceAddress"/> null = every interface; <see cref="MaxThroughputText"/> "" = follow each link's speed;
/// <see cref="TimeServerOverrideText"/> "" = Windows' own time server.
/// </summary>
public sealed record LocalDeviceEdit(
    string DeviceName,
    string AdvertisedAddress,
    string? InterfaceAddress,
    string ControlPortText,
    string DataPortText,
    string MaxThroughputText,
    string MaxDurationValueText,
    DurationUnit MaxDurationUnit,
    string MaxStreamsText,
    string HeavyTestsPerHourText,
    string TimeServerOverrideText);
