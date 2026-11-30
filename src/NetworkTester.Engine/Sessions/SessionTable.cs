using System.Diagnostics.CodeAnalysis;
using System.Net;
using Microsoft.Extensions.Options;
using NetworkTester.Domain.Devices;
using NetworkTester.Domain.Profiles;
using NetworkTester.Domain.Specs;
using NetworkTester.Engine.Hosting;
using NetworkTester.Protocol.Probes;

namespace NetworkTester.Engine.Sessions;

/// <summary>
/// Every armed data-port session (P-12). A copy-on-write array: lookups by token are a linear, allocation-free,
/// constant-time-per-entry scan (at most a few dozen sessions); arming and disarming swap the array under a lock.
/// </summary>
public sealed class SessionTable(TimeProvider time, IOptionsMonitor<EngineOptions> options)
{
    private readonly Lock _lock = new();
    private ArmedSession[] _sessions = [];

    /// <summary>The first packet of a session reached a data port (PRP 20 "Reachable"). Raised on the data port's thread.</summary>
    public event EventHandler<InboundContactEventArgs>? InboundContact;

    /// <summary>Armed sessions that are not heavy (P-9.4 caps them at 8); monitoring segments have their own cap (PRP 14).</summary>
    public int LightSessionCount
    {
        get
        {
            var sessions = Volatile.Read(ref _sessions);
            var count = 0;
            foreach (var session in sessions)
            {
                if (!session.IsHeavy && session.Profile != ProfileKind.Monitoring)
                {
                    count++;
                }
            }

            return count;
        }
    }

    /// <summary>Armed monitoring segments of one peer (PRP 14: at most the running one and the next).</summary>
    public int MonitoringSessionCount(DeviceId peer) =>
        Volatile.Read(ref _sessions).Count(s => s.Peer == peer && s.Profile == ProfileKind.Monitoring);

    internal int Count => Volatile.Read(ref _sessions).Length;

    /// <summary>Allocation-free; every entry is compared in constant time (<see cref="SessionToken.Equals(SessionToken)"/>).</summary>
    public bool TryGetArmed(in SessionToken token, [NotNullWhen(true)] out ArmedSession? session)
    {
        var sessions = Volatile.Read(ref _sessions);
        session = null;
        foreach (var candidate in sessions)
        {
            if (candidate.Token.Equals(token) && session is null)
            {
                session = candidate;
            }
        }

        return session is not null;
    }

    /// <summary>TCP data port admission (P-12.4): an armed session exists for this source address.</summary>
    public bool HasArmedSessionFrom(IPAddress source)
    {
        ArgumentNullException.ThrowIfNull(source);
        var normalised = source.IsIPv4MappedToIPv6 ? source.MapToIPv4() : source;
        return Array.Exists(Volatile.Read(ref _sessions), s => s.SourceAddress.Equals(normalised));
    }

    /// <summary>
    /// TCP data port (PRP 09): the armed session of <paramref name="kind"/> whose source is <paramref name="source"/>,
    /// the oldest first when there are several. Not on a per-packet path.
    /// </summary>
    internal bool TryGetArmedFrom(IPAddress source, TestKind kind, [NotNullWhen(true)] out ArmedSession? session)
    {
        ArgumentNullException.ThrowIfNull(source);
        var normalised = source.IsIPv4MappedToIPv6 ? source.MapToIPv4() : source;
        session = Array.Find(Volatile.Read(ref _sessions), s => s.Kind == kind && s.SourceAddress.Equals(normalised));
        return session is not null;
    }

    /// <summary>Raises <see cref="InboundContact"/> once per session for the TCP data port.</summary>
    public void NotifyTcpAdmitted(ArmedSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (IsArmed(session.Token))
        {
            session.NotifyContact(InboundContactEventArgs.TcpData);
        }
    }

    internal ArmedSession Create(ArmedSessionRequest request, SessionToken token, ReadOnlySpan<byte> macKey) => new(
        request.RunId, request.Peer, request.PeerName, request.Profile, request.Granted, token, macKey, request.Source, request.IsHeavy,
        request.ExpiresUtc, OnFirstContact);

    internal void Arm(ArmedSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        lock (_lock)
        {
            _sessions = [.. _sessions, session];
        }
    }

    internal bool Disarm(SessionToken token)
    {
        lock (_lock)
        {
            var kept = _sessions.Where(s => !s.Token.Equals(token)).ToArray();
            var removed = kept.Length != _sessions.Length;
            _sessions = kept;
            return removed;
        }
    }

    /// <summary>Revoke: every session of that peer, at once. Returns what was disarmed.</summary>
    internal IReadOnlyList<ArmedSession> DisarmAll(DeviceId peer)
    {
        lock (_lock)
        {
            var removed = _sessions.Where(s => s.Peer == peer).ToArray();
            _sessions = [.. _sessions.Where(s => s.Peer != peer)];
            return removed;
        }
    }

    internal bool IsArmed(SessionToken token) => TryGetArmed(token, out _);

    private void OnFirstContact(ArmedSession session, string transport) =>
        InboundContact?.Invoke(this, new InboundContactEventArgs(session.Peer, session.PeerName, transport, options.CurrentValue.DataPort, time.GetUtcNow()));
}
