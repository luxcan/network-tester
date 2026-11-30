using System.Globalization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NetworkTester.Domain.Limits;
using NetworkTester.Engine.Persistence;

namespace NetworkTester.Engine.Hosting;

/// <summary>
/// The Settings table as <see cref="EngineOptions"/>: read once at engine start and again on
/// <see cref="IEngineHost.ApplySettingsAsync"/>. Values are invariant-culture text (G14); an unparsable value, or a set
/// that fails <see cref="EngineOptionsValidator"/>, falls back to the defaults with one warning naming the key — never
/// a crash. Until the first load every reader sees the defaults.
/// </summary>
internal sealed partial class EngineSettingsCache(
    ISettingsStore settings,
    IValidateOptions<EngineOptions> validator,
    EngineOptionsChangeTokenSource changes,
    ILogger<EngineSettingsCache> logger)
{
    private volatile EngineOptions _current = new();

    public EngineOptions Current => _current;

    public async Task<EngineOptions> LoadAsync(CancellationToken ct)
    {
        var values = await settings.GetAllAsync(ct).ConfigureAwait(false);
        var built = Build(values);
        var result = validator.Validate(Options.DefaultName, built);
        if (result.Failed)
        {
            LogInvalidSet(logger, result.FailureMessage);
            built = new EngineOptions();
        }

        _current = built;
        changes.Signal();
        return built;
    }

    private EngineOptions Build(IReadOnlyDictionary<string, string> values)
    {
        var defaults = new EngineOptions();
        var limits = BuildLimits(values, defaults.Limits);
        return new EngineOptions
        {
            ControlPort = Int(values, SettingKeys.PortsControl, defaults.ControlPort),
            DataPort = Int(values, SettingKeys.PortsData, defaults.DataPort),
            InterfaceAddress = Text(values, SettingKeys.DeviceInterfaceAddress),
            DeviceName = Text(values, SettingKeys.DeviceName),
            AdvertisedAddress = Text(values, SettingKeys.DeviceAdvertisedAddress),
            Limits = limits,
            LogMinLevel = Level(values, SettingKeys.LoggingMinLevel, defaults.LogMinLevel),
            LogMaxRows = Int(values, SettingKeys.LoggingMaxRows, defaults.LogMaxRows),
            DiskBudgetBytes = Long(values, SettingKeys.StorageDiskBudgetBytes, defaults.DiskBudgetBytes),
            FreeFloorBytes = Long(values, SettingKeys.StorageFreeFloorBytes, defaults.FreeFloorBytes),
            TimeServerOverride = Text(values, SettingKeys.ClockTimeServerOverride),
            ExportFolder = Text(values, SettingKeys.ExportFolder),
        };
    }

    private DeviceLimits BuildLimits(IReadOnlyDictionary<string, string> values, DeviceLimits defaults)
    {
        var limits = defaults;
        limits = Apply(limits, SettingKeys.LimitsMaxThroughputMbps, values, (l, v) => l with { MaxThroughputMbps = v.Length == 0 ? null : ParseInt(v) });
        limits = Apply(limits, SettingKeys.LimitsMaxDurationPerDirectionSeconds, values, (l, v) => l with { MaxDurationPerDirection = TimeSpan.FromSeconds(ParseInt(v)) });
        limits = Apply(limits, SettingKeys.LimitsMaxStreams, values, (l, v) => l with { MaxStreams = ParseInt(v) });
        limits = Apply(limits, SettingKeys.LimitsMaxProbeRatePps, values, (l, v) => l with { MaxProbeRatePps = ParseInt(v) });
        limits = Apply(limits, SettingKeys.LimitsMaxHeavyTestsPerHour, values, (l, v) => l with { MaxHeavyTestsPerHour = ParseInt(v) });
        return limits;
    }

    /// <summary>One limit; a value DeviceLimits refuses (out of the P-9.1 caps) or cannot parse keeps the default.</summary>
    private DeviceLimits Apply(DeviceLimits limits, string key, IReadOnlyDictionary<string, string> values, Func<DeviceLimits, string, DeviceLimits> set)
    {
        if (!values.TryGetValue(key, out var value))
        {
            return limits;
        }

        try
        {
            return set(limits, value.Trim());
        }
        catch (Exception ex) when (ex is FormatException or OverflowException or ArgumentOutOfRangeException)
        {
            LogBadValue(logger, key);
            return limits;
        }
    }

    private int Int(IReadOnlyDictionary<string, string> values, string key, int fallback)
    {
        if (!values.TryGetValue(key, out var value))
        {
            return fallback;
        }

        if (int.TryParse(value.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed))
        {
            return parsed;
        }

        LogBadValue(logger, key);
        return fallback;
    }

    private long Long(IReadOnlyDictionary<string, string> values, string key, long fallback)
    {
        if (!values.TryGetValue(key, out var value))
        {
            return fallback;
        }

        if (long.TryParse(value.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed))
        {
            return parsed;
        }

        LogBadValue(logger, key);
        return fallback;
    }

    private LogLevel Level(IReadOnlyDictionary<string, string> values, string key, LogLevel fallback)
    {
        if (!values.TryGetValue(key, out var value))
        {
            return fallback;
        }

        if (Enum.TryParse<LogLevel>(value.Trim(), ignoreCase: true, out var parsed) && Enum.IsDefined(parsed) && !int.TryParse(value, out _))
        {
            return parsed;
        }

        LogBadValue(logger, key);
        return fallback;
    }

    private static string? Text(IReadOnlyDictionary<string, string> values, string key) =>
        values.TryGetValue(key, out var value) && !string.IsNullOrWhiteSpace(value) ? value.Trim() : null;

    private static int ParseInt(string value) => int.Parse(value, NumberStyles.Integer, CultureInfo.InvariantCulture);

    [LoggerMessage(EventId = 8001, Level = LogLevel.Warning, Message = "Setting {Key} is not valid; the default is used")]
    private static partial void LogBadValue(ILogger logger, string key);

    [LoggerMessage(EventId = 8002, Level = LogLevel.Warning, Message = "The stored settings are not valid ({Failures}); the defaults are used")]
    private static partial void LogInvalidSet(ILogger logger, string? failures);
}
