namespace NetworkTester.Engine.Platform;

/// <summary>
/// This PC's power and session events (PRP 14): a suspend or shutdown starts a "measuring host down" gap, the resume ends
/// it. Locked / Unlocked are confirmed by the one lock source PRP 13 reads too. Raised on a platform thread.
/// </summary>
public interface IPowerEventsSource
{
    event EventHandler<PowerEventArgs> PowerEvent;
}
