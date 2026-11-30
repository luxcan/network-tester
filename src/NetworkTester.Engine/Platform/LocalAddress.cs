using System.Net;

namespace NetworkTester.Engine.Platform;

public sealed record LocalAddress(string InterfaceName, IPAddress Address);
