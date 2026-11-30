using NetworkTester.Domain.Specs;

namespace NetworkTester.Engine.Sessions;

/// <summary>
/// How long a granted test loads the link, for the session expiry and heavy lease (+ 10 s) and the dead-man (+ 5 s,
/// P-12.1, P-12.5): an echo its duration; a throughput direction its warm-up + duration; connect tries their spacing +
/// one timeout; a path MTU search its binary-search steps x tries x per-try timeout, plus the ceiling, the floor, the
/// reverse announce and the forward non-DF fragment check (PRP 11) at the same cost each.
/// </summary>
internal static class GrantedDuration
{
    private const int MtuExtraSteps = 4;

    public static TimeSpan Of(TestSpec spec)
    {
        ArgumentNullException.ThrowIfNull(spec);
        return spec switch
        {
            UdpEchoSpec echo => echo.Duration,
            TcpThroughputSpec throughput => throughput.Omit + throughput.DurationPerDirection,
            TcpConnectSpec connect => (connect.Interval * connect.Attempts) + connect.Timeout,
            PathMtuSpec mtu => mtu.PerTryTimeout * mtu.TriesPerSize * (SearchSteps(mtu.CeilingBytes - mtu.FloorBytes) + MtuExtraSteps),
            _ => throw new ArgumentOutOfRangeException(nameof(spec), spec.GetType().Name, "Unknown test kind."),
        };
    }

    private static int SearchSteps(int range) => range <= 0 ? 1 : (int)Math.Ceiling(Math.Log2(range + 1));
}
