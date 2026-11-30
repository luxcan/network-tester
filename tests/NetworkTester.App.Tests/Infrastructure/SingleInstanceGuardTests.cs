using NetworkTester.App.Infrastructure;
using NetworkTester.Tests.Shared;

namespace NetworkTester.App.Tests.Infrastructure;

/// <summary>Kernel object names are machine-wide: every test uses its own prefix, never the app's (PRP 15 G7).</summary>
public sealed class SingleInstanceGuardTests
{
    [Fact]
    public void Create_Twice_SecondIsRunningHere()
    {
        var prefix = UniquePrefix();
        using var first = new SingleInstanceGuard(prefix);

        using var second = new SingleInstanceGuard(prefix);

        first.State.Should().Be(SingleInstanceState.Acquired);
        second.State.Should().Be(SingleInstanceState.RunningHere);
    }

    [Fact]
    public void Dispose_First_LetsTheNextAcquire()
    {
        var prefix = UniquePrefix();
        new SingleInstanceGuard(prefix).Dispose();

        using var next = new SingleInstanceGuard(prefix);

        next.State.Should().Be(SingleInstanceState.Acquired);
    }

    [Fact]
    [Trait("Category", "Timing")]
    public async Task SignalFirstInstance_InvokesActivationCallback()
    {
        var prefix = UniquePrefix();
        using var first = new SingleInstanceGuard(prefix);
        var activated = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        first.ListenForActivation(() => activated.TrySetResult());

        using (var second = new SingleInstanceGuard(prefix))
        {
            second.SignalFirstInstance();
        }

        await AsyncAssert.CompletesAsync(activated.Task, TimeSpan.FromSeconds(5));
    }

    [Fact]
    public void SignalFirstInstance_FromTheFirst_Throws()
    {
        using var first = new SingleInstanceGuard(UniquePrefix());

        var signal = first.SignalFirstInstance;

        signal.Should().Throw<InvalidOperationException>();
    }

    private static string UniquePrefix() => @"Global\NetworkTester.Test." + Guid.NewGuid().ToString("N");
}
