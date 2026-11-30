using NetworkTester.Engine.Platform;

namespace NetworkTester.Engine.Tests.Support.Fakes;

/// <summary>A scripted <see cref="IPowerEventsSource"/> (PRP 14): the test raises suspend and resume itself.</summary>
internal sealed class FakePowerEventsSource : IPowerEventsSource
{
    public event EventHandler<PowerEventArgs>? PowerEvent;

    public void Raise(PowerEventKind kind, DateTimeOffset atUtc) => PowerEvent?.Invoke(this, new PowerEventArgs(kind, atUtc));
}
