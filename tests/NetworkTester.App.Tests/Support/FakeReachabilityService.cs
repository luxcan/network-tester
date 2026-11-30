using NetworkTester.Domain.Badges;
using NetworkTester.Engine.Peers;

namespace NetworkTester.App.Tests.Support;

/// <summary>An <see cref="IReachabilityService"/> whose state a test sets; a check answers <see cref="CheckResult"/>.</summary>
internal sealed class FakeReachabilityService : IReachabilityService
{
    public event EventHandler? Changed;

    public ReachabilityInfo Current { get; set; } = new(
        Level.Green, "Yes · Branch-02 reached ports 47200–47201 at 09:31", null, null, true, null);

    public ReachabilityInfo? CheckResult { get; set; }

    public int Checks { get; private set; }

    public void Raise() => Changed?.Invoke(this, EventArgs.Empty);

    public Task<ReachabilityInfo> CheckAsync(CancellationToken ct)
    {
        Checks++;
        if (CheckResult is { } result)
        {
            Current = result;
        }

        return Task.FromResult(Current);
    }
}
