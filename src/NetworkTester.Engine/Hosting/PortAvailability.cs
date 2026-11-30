using System.Net;
using System.Net.Sockets;
using NetworkTester.Engine.Platform;

namespace NetworkTester.Engine.Hosting;

/// <summary>
/// Bind checks and the suggested free port (G1, G3), reused by PRP 20's Settings save. Every test bind uses exclusive
/// address use (G2) and is released at once. A data port must be free for TCP and UDP (P-1).
/// </summary>
internal sealed class PortAvailability
{
    private const int MaxPort = 65_535;
    private const int WrapTo = 49_152;
    private const int MaxCandidates = 200;

    private readonly ILocalSystemInfo _system;
    private readonly Func<IPEndPoint, ProtocolType, SocketError?> _tryBind;

    public PortAvailability(ILocalSystemInfo system)
        : this(system, TryBind)
    {
    }

    /// <summary>Tests replace the bind (an access-denied result cannot be produced on demand).</summary>
    internal PortAvailability(ILocalSystemInfo system, Func<IPEndPoint, ProtocolType, SocketError?> tryBind)
    {
        _system = system;
        _tryBind = tryBind;
    }

    public PortCheck Check(IPAddress bindTo, int port, bool alsoUdp)
    {
        ArgumentNullException.ThrowIfNull(bindTo);
        ArgumentOutOfRangeException.ThrowIfLessThan(port, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(port, MaxPort);
        var endpoint = new IPEndPoint(bindTo, port);
        if (_tryBind(endpoint, ProtocolType.Tcp) is { } tcpError)
        {
            return Classify(tcpError, port, udp: false);
        }

        if (alsoUdp && _tryBind(endpoint, ProtocolType.Udp) is { } udpError)
        {
            return Classify(udpError, port, udp: true);
        }

        return PortCheck.Ok;
    }

    /// <summary>
    /// The first port above <paramref name="startAt"/> (wrapping to 49152 after 65535) that is outside every excluded
    /// range, not in <paramref name="avoid"/>, and binds; at most 200 candidates (and one pass over the port numbers),
    /// else null.
    /// </summary>
    public int? SuggestFree(IPAddress bindTo, int startAt, bool alsoUdp, IReadOnlySet<int> avoid)
    {
        ArgumentNullException.ThrowIfNull(bindTo);
        ArgumentNullException.ThrowIfNull(avoid);
        var excluded = _system.ExcludedPortRanges();
        var candidate = startAt;

        // Bounded by steps as well as by bind attempts: when excluded ranges and avoided ports cover the whole walk,
        // nothing is ever tried, and one pass over every port number is enough to know it.
        for (int tried = 0, steps = 0; tried < MaxCandidates && steps < MaxPort; steps++)
        {
            candidate = candidate >= MaxPort ? WrapTo : candidate + 1;
            if (avoid.Contains(candidate))
            {
                continue;
            }

            if (excluded.FirstOrDefault(r => candidate >= r.Start && candidate <= r.End && (alsoUdp || !r.IsUdp)) is { } range)
            {
                candidate = range.End;
                continue;
            }

            tried++;
            if (Check(bindTo, candidate, alsoUdp) == PortCheck.Ok)
            {
                return candidate;
            }
        }

        return null;
    }

    /// <summary>
    /// 10048 → in use; 10013 → excluded range when the port is in one, else in use (another program holds it
    /// exclusively); 10049 → the interface address is gone.
    /// </summary>
    internal PortCheck Classify(SocketError error, int port, bool udp) => error switch
    {
        SocketError.AddressAlreadyInUse => PortCheck.PortInUse,
        SocketError.AccessDenied => _system.ExcludedPortRanges().Any(r => r.IsUdp == udp && port >= r.Start && port <= r.End)
            ? PortCheck.ExcludedRange
            : PortCheck.PortInUse,
        SocketError.AddressNotAvailable => PortCheck.AddressUnavailable,
        _ => PortCheck.PortInUse,
    };

    private static SocketError? TryBind(IPEndPoint endpoint, ProtocolType protocol)
    {
        var type = protocol == ProtocolType.Udp ? SocketType.Dgram : SocketType.Stream;
        using var socket = new Socket(endpoint.AddressFamily, type, protocol) { ExclusiveAddressUse = true };
        try
        {
            socket.Bind(endpoint);
            return null;
        }
        catch (SocketException ex)
        {
            return ex.SocketErrorCode;
        }
    }
}
