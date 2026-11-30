using NetworkTester.Engine.Hosting;

namespace NetworkTester.Engine.Tests.Support.Fakes;

/// <summary>An <see cref="IEngineHost"/> for services that only apply settings: counts the applies; <see cref="AfterApply"/> sets the Responder.</summary>
internal sealed class RecordingEngineHost : IEngineHost
{
    public event EventHandler? ResponderStatusChanged;

    public ResponderStatus Responder { get; set; } = ResponderStatus.NotStarted;

    public int Applies { get; private set; }

    /// <summary>The Responder after the next apply (a rebind that failed, G8); null keeps it.</summary>
    public ResponderStatus? AfterApply { get; set; }

    public Task StartAsync(CancellationToken ct) => Task.CompletedTask;

    public Task StopAsync(EngineStopReason reason, CancellationToken ct) => Task.CompletedTask;

    public Task ApplySettingsAsync(CancellationToken ct)
    {
        Applies++;
        if (AfterApply is { } status)
        {
            Responder = status;
            ResponderStatusChanged?.Invoke(this, EventArgs.Empty);
        }

        return Task.CompletedTask;
    }
}
