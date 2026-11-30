using NetworkTester.Domain.Clock;

namespace NetworkTester.Engine.Clock;

/// <summary>A wall-clock step this device just detected.</summary>
public sealed class TimeStepEventArgs(TimeStep step) : EventArgs
{
    public TimeStep Step { get; } = step;
}
