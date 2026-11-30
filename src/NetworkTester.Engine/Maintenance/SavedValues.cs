using NetworkTester.Domain.Limits;

namespace NetworkTester.Engine.Maintenance;

/// <summary>The typed values of a valid <see cref="LocalDeviceEdit"/> (or of what is saved now), compared field by field on Save.</summary>
internal sealed record SavedValues(
    string Name,
    string AdvertisedAddress,
    string? InterfaceAddress,
    int ControlPort,
    int DataPort,
    DeviceLimits Limits,
    string? TimeServer);
