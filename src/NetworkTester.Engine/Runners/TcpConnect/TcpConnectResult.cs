using NetworkTester.Domain.Samples;

namespace NetworkTester.Engine.Runners.TcpConnect;

/// <summary>How one attempt ended and how long the handshake took (monotonic ns, from the connect call to its signal).</summary>
internal readonly record struct TcpConnectResult(ConnectOutcome Outcome, long DurationNs);
