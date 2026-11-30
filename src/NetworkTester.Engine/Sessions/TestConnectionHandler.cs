using NetworkTester.Engine.Control;

namespace NetworkTester.Engine.Sessions;

/// <summary>The <c>test</c> purpose of the control listener (P-5): one connection per run, served by <see cref="ResponderSessionHost"/>.</summary>
internal sealed class TestConnectionHandler(ResponderSessionHost host) : IControlConnectionHandler
{
    public string Purpose => ControlPurposes.Test;

    public Task HandleAsync(ControlConnection connection, CancellationToken ct) => host.ServeConnectionAsync(connection, ct);
}
