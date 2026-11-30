namespace NetworkTester.Engine.Control;

/// <summary>
/// The purpose-dispatch seam of <see cref="ControlListener"/>: PRP 07 adds <c>pair</c> and <c>reachability</c>, PRP 08
/// <c>test</c> and <c>peerLink</c>, PRP 20 extends <c>reachability</c>.
/// </summary>
internal interface IControlConnectionHandler
{
    string Purpose { get; }

    /// <summary>Owns the established connection until it returns; the listener closes it afterwards.</summary>
    Task HandleAsync(ControlConnection connection, CancellationToken ct);
}
