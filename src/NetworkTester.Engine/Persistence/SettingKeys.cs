namespace NetworkTester.Engine.Persistence;

/// <summary>Every key of the Settings table (contracts.md § 5.2).</summary>
public static class SettingKeys
{
    public const string DeviceName = "Device.Name";
    public const string DeviceAdvertisedAddress = "Device.AdvertisedAddress";
    public const string DeviceInterfaceAddress = "Device.InterfaceAddress";
    public const string PortsControl = "Ports.Control";
    public const string PortsData = "Ports.Data";
    public const string LoggingMinLevel = "Logging.MinLevel";
    public const string LoggingMaxRows = "Logging.MaxRows";
    public const string LimitsMaxThroughputMbps = "Limits.MaxThroughputMbps";
    public const string LimitsMaxDurationPerDirectionSeconds = "Limits.MaxDurationPerDirectionSeconds";
    public const string LimitsMaxStreams = "Limits.MaxStreams";
    public const string LimitsMaxProbeRatePps = "Limits.MaxProbeRatePps";
    public const string LimitsMaxHeavyTestsPerHour = "Limits.MaxHeavyTestsPerHour";
    public const string StorageDiskBudgetBytes = "Storage.DiskBudgetBytes";
    public const string StorageFreeFloorBytes = "Storage.FreeFloorBytes";
    public const string ClockTimeServerOverride = "Clock.TimeServerOverride";
    public const string ExportFolder = "Export.Folder";
    public const string SelfTestLastJson = "SelfTest.LastJson";
    public const string SelfTestLastAppVersion = "SelfTest.LastAppVersion";
    public const string SelfTestLastOsBuild = "SelfTest.LastOsBuild";
}
