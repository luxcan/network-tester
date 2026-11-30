namespace NetworkTester.Engine.Platform;

/// <summary>The OS's TCP settings that the connect-time and throughput tests read (M-12, M-13).</summary>
public interface ITcpSettingsInfo
{
    /// <summary>Get-NetTCPSetting InitialRto equivalent; 3 s when it cannot be read.</summary>
    TimeSpan InitialRto { get; }

    /// <summary>normal | disabled | restricted | highlyrestricted | experimental | unknown.</summary>
    string AutoTuningLevel { get; }

    /// <summary>The congestion control in use ("CUBIC", "NewReno", …; contracts gap C-G7, PRP 10); null when it cannot be read.</summary>
    string? CongestionProvider { get; }
}
