namespace NetworkTester.Engine.Platform;

/// <summary>What <see cref="IPowerEventsSource"/> reports. Shutdown reaches the engine as the app's own close (PRP 15).</summary>
public enum PowerEventKind
{
    Suspend,
    Resume,
    Shutdown,
    Locked,
    Unlocked,
}
