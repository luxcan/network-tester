using Microsoft.Extensions.Logging;
using NetworkTester.Domain;
using NetworkTester.Engine.Hosting;
using NetworkTester.Engine.Persistence;
using NetworkTester.Engine.Tests.Support.Fakes;
using NetworkTester.Engine.Tests.Support.Logging;

namespace NetworkTester.Engine.Tests.Hosting;

public sealed class EngineSettingsCacheTests : IDisposable
{
    private readonly InMemorySettingsStore _store = new();
    private readonly CapturingLoggerProvider _logs = new();

    public void Dispose() => _logs.Dispose();

    [Fact]
    public async Task EngineSettingsCache_StoredValues_OverrideDefaults()
    {
        _store.Set(SettingKeys.PortsControl, "47300");
        _store.Set(SettingKeys.DeviceName, "Branch-02");
        _store.Set(SettingKeys.LimitsMaxThroughputMbps, "600");
        _store.Set(SettingKeys.LoggingMinLevel, "Warning");

        var options = await NewCache().LoadAsync(CancellationToken.None);

        options.ControlPort.Should().Be(47300);
        options.DeviceName.Should().Be("Branch-02");
        options.Limits.MaxThroughputMbps.Should().Be(600);
        options.LogMinLevel.Should().Be(LogLevel.Warning);
        options.DataPort.Should().Be(NetworkTesterDefaults.DataPort, "absent keys keep the defaults");
        options.Limits.MaxStreams.Should().Be(NetworkTesterDefaults.ThroughputStreams);
        options.DiskBudgetBytes.Should().Be(NetworkTesterDefaults.DiskBudgetBytes);
    }

    [Fact]
    public async Task EngineSettingsCache_UnparsableValue_FallsBackToDefaultAndLogs()
    {
        _store.Set(SettingKeys.PortsControl, "1,5");
        _store.Set(SettingKeys.LimitsMaxStreams, "99");
        _store.Set(SettingKeys.PortsData, "47301");

        var options = await NewCache().LoadAsync(CancellationToken.None);

        options.ControlPort.Should().Be(NetworkTesterDefaults.ControlPort, "an invariant-culture parse of \"1,5\" fails (G14)");
        options.Limits.MaxStreams.Should().Be(NetworkTesterDefaults.ThroughputStreams, "99 streams is outside the P-9.1 cap");
        options.DataPort.Should().Be(47301);
        _logs.Lines.Should().Contain(l => l.Contains("Warning", StringComparison.Ordinal) && l.Contains(SettingKeys.PortsControl, StringComparison.Ordinal));
        _logs.Lines.Should().Contain(l => l.Contains(SettingKeys.LimitsMaxStreams, StringComparison.Ordinal));
    }

    [Fact]
    public async Task EngineSettingsCache_InvalidSet_FallsBackToDefaultsAndSignalsChange()
    {
        _store.Set(SettingKeys.PortsControl, "47201");
        var changes = new EngineOptionsChangeTokenSource();
        var token = changes.GetChangeToken();

        var options = await NewCache(changes).LoadAsync(CancellationToken.None);

        options.Should().Be(new EngineOptions(), "the control port equals the default data port, so the whole set is refused");
        token.HasChanged.Should().BeTrue("IOptionsMonitor rebuilds after every load");
    }

    private EngineSettingsCache NewCache(EngineOptionsChangeTokenSource? changes = null) =>
        new(_store, new EngineOptionsValidator(), changes ?? new EngineOptionsChangeTokenSource(), new Logger<EngineSettingsCache>(_logs));
}
