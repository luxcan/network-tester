using System.Net;
using NetworkTester.Engine.Control;

namespace NetworkTester.Engine.Tests.Support.Control;

/// <summary>How a <see cref="TestDevice"/> is set up; the defaults pair two devices on 127.0.0.1.</summary>
internal sealed class TestDeviceOptions
{
    public string AdvertisedAddress { get; init; } = "127.0.0.1";

    /// <summary>This device's interface address: its outgoing connections bind to it (127.0.0.2 = "via NAT").</summary>
    public string? InterfaceAddress { get; init; }

    public bool StartListener { get; init; } = true;

    /// <summary>Where the control listener binds: loopback, unless the manual LAN smoke test says otherwise.</summary>
    public IPEndPoint ListenOn { get; init; } = new(IPAddress.Loopback, 0);

    public string UserName { get; init; } = "a.lee";

    internal ISocketConnector? Connector { get; init; }

    internal IReadOnlyList<IControlConnectionHandler> ExtraHandlers { get; init; } = [];
}
