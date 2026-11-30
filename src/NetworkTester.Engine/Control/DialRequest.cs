using NetworkTester.Domain.Devices;

namespace NetworkTester.Engine.Control;

/// <summary>
/// One control connection to open. <see cref="ExpectedPeer"/> is required for every purpose but <c>pair</c>: the server's
/// certificate must then equal that peer's pin (or its pending pin, for the pairing dial-back). <see cref="DisplayName"/>
/// names the device in failure texts. <see cref="BindAddress"/> is this device's chosen interface address, if any.
/// </summary>
public sealed record DialRequest(string Host, int Port, string Purpose, DeviceId? ExpectedPeer, string DisplayName, string? BindAddress = null);
