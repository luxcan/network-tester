namespace NetworkTester.Engine.Control;

/// <summary>
/// A connected, authenticated, version-checked <see cref="ControlConnection"/>, or the P-11 layer it failed at with
/// its exact text. <see cref="RemoteErrorCode"/> is the code of an <c>Error</c> the server sent instead of
/// <c>HelloAck</c>, if any.
/// </summary>
public sealed record DialOutcome(ControlConnection? Connection, DialFailure? Failure, string? FailureText, string? RemoteErrorCode = null)
{
    public bool Succeeded => Connection is not null;

    internal static DialOutcome Success(ControlConnection connection) => new(connection, null, null);

    internal static DialOutcome Failed(DialFailure failure, string text, string? remoteErrorCode = null) => new(null, failure, text, remoteErrorCode);
}
