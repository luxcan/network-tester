using System.Net;

namespace NetworkTester.Engine.Hosting;

/// <summary>
/// "Responder listening on 10.1.2.3:47200 since 08:02", or why it is not: <see cref="FailedPort"/> could not be bound
/// and <see cref="SuggestedPort"/> binds for TCP and UDP outside every excluded range (null when none was found).
/// </summary>
public sealed record ResponderStatus(
    bool IsListening,
    IPEndPoint? Endpoint,
    DateTimeOffset? SinceUtc,
    ResponderFailure? Failure,
    int? FailedPort,
    int? SuggestedPort)
{
    public static ResponderStatus NotStarted { get; } = new(false, null, null, null, null, null);

    public static ResponderStatus Listening(IPEndPoint endpoint, DateTimeOffset sinceUtc) => new(true, endpoint, sinceUtc, null, null, null);

    public static ResponderStatus Failed(ResponderFailure failure, int failedPort, int? suggestedPort) =>
        new(false, null, null, failure, failedPort, suggestedPort);
}
