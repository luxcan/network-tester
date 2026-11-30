using NetworkTester.Domain;
using NetworkTester.Engine.Platform;

namespace NetworkTester.Engine.Tests.Support.Fakes;

/// <summary>Fixed TCP settings (PRP 22 T-9); InitialRto 3 s unless a test sets it.</summary>
internal sealed class FakeTcpSettingsInfo : ITcpSettingsInfo
{
    public TimeSpan InitialRto { get; init; } = NetworkTesterDefaults.DefaultInitialRto;

    public string AutoTuningLevel { get; init; } = "normal";

    public string? CongestionProvider { get; init; } = "CUBIC";
}
