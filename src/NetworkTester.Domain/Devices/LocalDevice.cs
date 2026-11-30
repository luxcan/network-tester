namespace NetworkTester.Domain.Devices;

/// <summary>This PC as the other devices see it.</summary>
public sealed record LocalDevice(
    DeviceId Id,
    string Name,
    string Hostname,
    string AdvertisedAddress,
    string? InterfaceAddress,
    int ControlPort,
    int DataPort);
