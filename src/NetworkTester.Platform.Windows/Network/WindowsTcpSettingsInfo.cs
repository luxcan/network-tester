using System.Management;
using Microsoft.Extensions.Logging;
using NetworkTester.Domain;
using NetworkTester.Engine.Platform;

namespace NetworkTester.Platform.Windows.Network;

/// <summary>
/// Windows' TCP template for ordinary traffic: CIM <c>MSFT_NetTCPSetting</c> in <c>root\StandardCimv2</c>, setting
/// "Internet" (PRP 09 G16; no admin needed). Read once on first use and cached. When it cannot be read, InitialRto is
/// assumed to be 3 s and the auto-tuning level is "unknown", and that is logged.
/// </summary>
internal sealed partial class WindowsTcpSettingsInfo : ITcpSettingsInfo
{
    private const string Scope = @"root\StandardCimv2";
    private const string Query = "SELECT InitialRtoMs, AutoTuningLevelLocal, CongestionProvider FROM MSFT_NetTCPSetting WHERE SettingName = 'Internet'";
    private const string Unknown = "unknown";

    private readonly ILogger<WindowsTcpSettingsInfo> _logger;
    private readonly Lazy<(TimeSpan InitialRto, string AutoTuning, string? Congestion)> _settings;

    public WindowsTcpSettingsInfo(ILogger<WindowsTcpSettingsInfo> logger)
    {
        ArgumentNullException.ThrowIfNull(logger);
        _logger = logger;
        _settings = new Lazy<(TimeSpan, string, string?)>(Read);
    }

    public TimeSpan InitialRto => _settings.Value.InitialRto;

    public string AutoTuningLevel => _settings.Value.AutoTuning;

    public string? CongestionProvider => _settings.Value.Congestion;

    /// <summary>MSFT_NetTCPSetting.AutoTuningLevelLocal: 0 disabled … 4 experimental.</summary>
    internal static string AutoTuningName(object? value) => value is null ? Unknown : Convert.ToUInt32(value, System.Globalization.CultureInfo.InvariantCulture) switch
    {
        0 => "disabled",
        1 => "highlyrestricted",
        2 => "restricted",
        3 => "normal",
        4 => "experimental",
        _ => Unknown,
    };

    /// <summary>MSFT_NetTCPSetting.CongestionProvider: 1 NewReno, 2 CTCP, 3 DCTCP, 4 LEDBAT, 5 CUBIC, 6 BBR2; null otherwise.</summary>
    internal static string? CongestionName(object? value) => value is null ? null : Convert.ToUInt32(value, System.Globalization.CultureInfo.InvariantCulture) switch
    {
        1 => "NewReno",
        2 => "CTCP",
        3 => "DCTCP",
        4 => "LEDBAT",
        5 => "CUBIC",
        6 => "BBR2",
        _ => null,
    };

    private (TimeSpan, string, string?) Read()
    {
        try
        {
            using var searcher = new ManagementObjectSearcher(Scope, Query);
            using var results = searcher.Get();
            foreach (var item in results)
            {
                using (item)
                {
                    var rto = item["InitialRtoMs"] is { } ms ? TimeSpan.FromMilliseconds(Convert.ToUInt32(ms, System.Globalization.CultureInfo.InvariantCulture)) : TimeSpan.Zero;
                    var tuning = AutoTuningName(item["AutoTuningLevelLocal"]);
                    var congestion = CongestionName(item[nameof(CongestionProvider)]);
                    if (rto > TimeSpan.Zero)
                    {
                        LogRead(_logger, (long)rto.TotalMilliseconds, tuning, congestion ?? Unknown);
                        return (rto, tuning, congestion);
                    }
                }
            }

            LogAssumed(_logger, "no Internet setting");
        }
        catch (Exception ex) when (ex is ManagementException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException or InvalidCastException or FormatException or OverflowException)
        {
            LogAssumed(_logger, ex.GetType().Name);
        }

        return (NetworkTesterDefaults.DefaultInitialRto, Unknown, null);
    }

    [LoggerMessage(EventId = 9005, Level = LogLevel.Information, Message = "TCP settings: InitialRto {InitialRtoMs} ms, auto-tuning {AutoTuning}, congestion control {Congestion}")]
    private static partial void LogRead(ILogger logger, long initialRtoMs, string autoTuning, string congestion);

    [LoggerMessage(EventId = 9006, Level = LogLevel.Warning, Message = "InitialRto unknown, assumed 3 s ({Reason})")]
    private static partial void LogAssumed(ILogger logger, string reason);
}
