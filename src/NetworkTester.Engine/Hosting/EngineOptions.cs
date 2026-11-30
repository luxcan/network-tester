using Microsoft.Extensions.Logging;
using NetworkTester.Domain;
using NetworkTester.Domain.Limits;

namespace NetworkTester.Engine.Hosting;

/// <summary>
/// The engine's bootstrap settings, read from the Settings table over <see cref="NetworkTesterDefaults"/>
/// (FEATURES 2.8 Config). Read <c>IOptionsMonitor&lt;EngineOptions&gt;.CurrentValue</c> when starting, never in a
/// constructor: the values are loaded from the database at engine start.
/// </summary>
public sealed record EngineOptions
{
    public int ControlPort { get; init; } = NetworkTesterDefaults.ControlPort;

    public int DataPort { get; init; } = NetworkTesterDefaults.DataPort;

    /// <summary>Null = every IPv4 interface.</summary>
    public string? InterfaceAddress { get; init; }

    /// <summary>Null = keep the stored local name (the host name on first start).</summary>
    public string? DeviceName { get; init; }

    public string? AdvertisedAddress { get; init; }

    public DeviceLimits Limits { get; init; } = DeviceLimits.Default;

    public LogLevel LogMinLevel { get; init; } = LogLevel.Information;

    public int LogMaxRows { get; init; } = NetworkTesterDefaults.LogMaxRows;

    public long DiskBudgetBytes { get; init; } = NetworkTesterDefaults.DiskBudgetBytes;

    public long FreeFloorBytes { get; init; } = NetworkTesterDefaults.FreeFloorBytes;

    public string? TimeServerOverride { get; init; }

    public string? ExportFolder { get; init; }
}
