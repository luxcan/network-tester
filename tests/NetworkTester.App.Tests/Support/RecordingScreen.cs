using Microsoft.Extensions.Logging.Abstractions;
using NetworkTester.App.Navigation;
using NetworkTester.App.Shell;

namespace NetworkTester.App.Tests.Support;

/// <summary>A screen that counts how navigation loads and unloads it.</summary>
internal sealed class RecordingScreen : ViewModelBase
{
    public RecordingScreen()
        : base(NullLogger.Instance)
    {
    }

    public int LoadCount { get; private set; }

    public int UnloadCount { get; private set; }

    public NavTarget? LastTarget { get; private set; }

    public override Task LoadAsync(NavTarget target, CancellationToken ct)
    {
        LoadCount++;
        LastTarget = target;
        return Task.CompletedTask;
    }

    public override void Unload() => UnloadCount++;
}
