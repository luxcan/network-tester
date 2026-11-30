namespace NetworkTester.App.Infrastructure;

/// <summary>
/// Ends the app without the Close Network Tester? prompt (PRP 20 § 8 Q3: after "Remove from this PC" the operator has
/// decided to remove the app): the engine stops (Stop on runs, Bye to peers), then the window closes.
/// </summary>
public interface IAppExit
{
    Task ExitWithoutPromptAsync(CancellationToken ct);
}
