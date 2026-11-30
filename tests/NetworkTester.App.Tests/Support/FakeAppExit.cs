using NetworkTester.App.Infrastructure;

namespace NetworkTester.App.Tests.Support;

/// <summary>Records an exit without the close prompt (the real one stops the engine and closes the window).</summary>
internal sealed class FakeAppExit : IAppExit
{
    public int Exits { get; private set; }

    public Task ExitWithoutPromptAsync(CancellationToken ct)
    {
        Exits++;
        return Task.CompletedTask;
    }
}
