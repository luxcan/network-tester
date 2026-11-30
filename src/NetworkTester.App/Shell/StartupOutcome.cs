using NetworkTester.Engine.Hosting;
using NetworkTester.Engine.Platform;

namespace NetworkTester.App.Shell;

/// <summary>
/// What <c>App.OnStartup</c> learnt before the window opens: the folder check, the Responder's state (null when the
/// engine was not started) and a settings problem that stopped the engine.
/// </summary>
internal sealed record StartupOutcome(LocationCheckResult Location, ResponderStatus? Responder, string? OptionsProblem);
