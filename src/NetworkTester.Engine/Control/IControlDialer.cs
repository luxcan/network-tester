namespace NetworkTester.Engine.Control;

/// <summary>Opens control connections to other devices (protocol.md P-2, P-5, P-11).</summary>
public interface IControlDialer
{
    /// <summary>
    /// Re-resolves <see cref="DialRequest.Host"/> on every call, tries each IPv4 address with a 5 s connect timeout,
    /// then mutual TLS against the expected pin (any non-denied certificate for <c>pair</c>), then Hello / HelloAck
    /// and the version check. Never reports success before a valid HelloAck (G3). Throws
    /// <see cref="OperationCanceledException"/> only when <paramref name="ct"/> is cancelled.
    /// </summary>
    Task<DialOutcome> DialAsync(DialRequest request, CancellationToken ct);
}
