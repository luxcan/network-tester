using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using NetworkTester.Engine.Hosting;
using NetworkTester.Storage.Logging;
using NetworkTester.Storage.Maintenance;

namespace NetworkTester.App.Composition;

/// <summary>
/// Hands the logging and storage settings (<c>Logging.*</c>, <c>Storage.*</c>) from <see cref="EngineOptions"/> to the
/// Logs provider and the disk guard, at start and after every Settings save. Engine cannot name Storage types, so the
/// composition root does it (contracts.md § 6). Registered after the engine, whose start loads the options.
/// </summary>
internal sealed class StorageSettingsBridge(IOptionsMonitor<EngineOptions> options, DbLoggerProvider logs, DiskSpaceGuard disk)
    : IHostedService, IDisposable
{
    private IDisposable? _subscription;

    public Task StartAsync(CancellationToken cancellationToken)
    {
        Apply(options.CurrentValue);
        _subscription = options.OnChange(Apply);
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        Dispose();
        return Task.CompletedTask;
    }

    public void Dispose()
    {
        _subscription?.Dispose();
        _subscription = null;
    }

    private void Apply(EngineOptions current)
    {
        logs.MinLevel = current.LogMinLevel;
        logs.MaxRows = current.LogMaxRows;
        disk.BudgetBytes = current.DiskBudgetBytes;
        disk.FreeFloorBytes = current.FreeFloorBytes;
    }
}
