namespace NetworkTester.Engine.Hosting;

/// <summary>
/// A part of the engine started in <see cref="Order"/> and stopped in reverse: 300 peer links, 400 clock (PRP 12),
/// 500 monitoring (PRP 14), 900 retention timer. The control listener (100) and the UDP and TCP data ports (200, PRP 09)
/// are the host's own: they bind together, and a failure of either is the Responder's status.
/// </summary>
internal interface IEngineComponent
{
    int Order { get; }

    Task StartAsync(CancellationToken ct);

    Task StopAsync(EngineStopReason reason, CancellationToken ct);
}
