namespace NetworkTester.App.Features.Devices;

/// <summary>What every Devices row needs to know about this device: its name, its app version ("older than HQ") and the viewer's zone.</summary>
internal sealed record RowContext(string LocalName, Version? LocalVersion, TimeZoneInfo LocalZone);
