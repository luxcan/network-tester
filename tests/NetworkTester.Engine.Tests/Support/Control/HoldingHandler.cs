using NetworkTester.Engine.Control;

namespace NetworkTester.Engine.Tests.Support.Control;

/// <summary>Stands in for PRP 08's <c>test</c> / <c>peerLink</c> handlers: holds the connection until the peer closes it.</summary>
internal sealed class HoldingHandler(string purpose) : IControlConnectionHandler
{
    public string Purpose { get; } = purpose;

    public async Task HandleAsync(ControlConnection connection, CancellationToken ct)
    {
        while (await connection.ReceiveAsync(ct) is not null)
        {
        }
    }
}
