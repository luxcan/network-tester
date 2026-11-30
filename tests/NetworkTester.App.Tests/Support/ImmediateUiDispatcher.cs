using NetworkTester.App.Infrastructure;

namespace NetworkTester.App.Tests.Support;

/// <summary>Runs every action inline and counts the posts, so a test can prove engine events went through the dispatcher.</summary>
internal sealed class ImmediateUiDispatcher : IUiDispatcher
{
    private int _posted;

    public int Posted => Volatile.Read(ref _posted);

    public bool CheckAccess() => true;

    public void Post(Action action)
    {
        ArgumentNullException.ThrowIfNull(action);
        Interlocked.Increment(ref _posted);
        action();
    }

    public Task InvokeAsync(Action action)
    {
        ArgumentNullException.ThrowIfNull(action);
        action();
        return Task.CompletedTask;
    }
}
