using NetworkTester.Domain.Devices;

namespace NetworkTester.Engine.Control;

/// <summary>A pinned peer reached this device's control port ("reached port 47200", PRP 08 / 20).</summary>
public sealed class AuthenticatedConnectionEventArgs(DeviceId peer, string purpose, int localPort, DateTimeOffset atUtc) : EventArgs
{
    public DeviceId Peer { get; } = peer;

    public string Purpose { get; } = purpose;

    public int LocalPort { get; } = localPort;

    public DateTimeOffset AtUtc { get; } = atUtc;
}
