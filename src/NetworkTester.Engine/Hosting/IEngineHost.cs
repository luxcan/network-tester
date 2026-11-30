namespace NetworkTester.Engine.Hosting;

/// <summary>Starts and stops the engine inside the app process (FEATURES 2.8): Responder, peer links, retention, later PRPs' parts.</summary>
public interface IEngineHost
{
    ResponderStatus Responder { get; }

    /// <summary>Raised on an engine thread.</summary>
    event EventHandler? ResponderStatusChanged;

    /// <summary>Idempotent; also called by <c>IHostedService.StartAsync</c>.</summary>
    Task StartAsync(CancellationToken ct);

    /// <summary>At most 1 s for <see cref="EngineStopReason.AppClosing"/>: Stop on every run, Bye on every peer link.</summary>
    Task StopAsync(EngineStopReason reason, CancellationToken ct);

    /// <summary>
    /// After a Settings save (PRP 20): reload the options, rebind if the ports or interface changed (deferred while a
    /// run is active), AddressAnnounce if the address changed, recycle peer links if the name changed.
    /// </summary>
    Task ApplySettingsAsync(CancellationToken ct);
}
