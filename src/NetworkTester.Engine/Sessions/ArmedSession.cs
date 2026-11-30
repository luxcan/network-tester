using System.Net;
using System.Net.Sockets;
using NetworkTester.Domain.Devices;
using NetworkTester.Domain.Profiles;
using NetworkTester.Domain.Runs;
using NetworkTester.Domain.Specs;
using NetworkTester.Protocol.Probes;

namespace NetworkTester.Engine.Sessions;

/// <summary>
/// One data-port session armed by an authenticated <c>TestRequest</c> (P-12.1): token, MAC (the 32-byte key stays
/// inside it), the initiator's source address (P-12 binding), the granted spec and the expiry. The UDP source port is
/// learned from the first valid packet (P-12.3). Armed BEFORE <c>TestAccept</c> is sent (P-4.1).
/// </summary>
public sealed class ArmedSession : IDisposable
{
    private const int SocketAddressPortOffset = 2;

    private readonly Action<ArmedSession, string> _firstContact;
    private readonly byte[] _sourceAddressBytes;
    private int _learnedPort;
    private int _contacted;
    private long _expiresUtcTicks;
    private uint _highestSeq;

    internal ArmedSession(
        RunId runId,
        DeviceId peer,
        string peerName,
        ProfileKind profile,
        TestSpec granted,
        SessionToken token,
        ReadOnlySpan<byte> macKey,
        IPAddress sourceAddress,
        bool isHeavy,
        DateTimeOffset expiresUtc,
        Action<ArmedSession, string> firstContact)
    {
        ArgumentNullException.ThrowIfNull(granted);
        ArgumentNullException.ThrowIfNull(sourceAddress);
        RunId = runId;
        Peer = peer;
        PeerName = peerName;
        Profile = profile;
        Granted = granted;
        Token = token;
        Mac = new ProbeMac(macKey);
        StreamMac = new ProbeMac(macKey);
        SourceAddress = sourceAddress.IsIPv4MappedToIPv6 ? sourceAddress.MapToIPv4() : sourceAddress;
        _sourceAddressBytes = SourceAddress.GetAddressBytes();
        IsHeavy = isHeavy;
        _expiresUtcTicks = expiresUtc.UtcTicks;
        _firstContact = firstContact;
    }

    public RunId RunId { get; }

    public DeviceId Peer { get; }

    public string PeerName { get; }

    public ProfileKind Profile { get; }

    public TestKind Kind => Granted.Kind;

    public TestSpec Granted { get; }

    public SessionToken Token { get; }

    /// <summary>Keyed with the session's MAC key. NOT thread-safe: the data port's receive thread is its only user.</summary>
    public ProbeMac Mac { get; }

    /// <summary>
    /// The same key for the TCP data port's stream hellos (P-12.4, PRP 09): a second instance, because a
    /// <see cref="ProbeMac"/> is not thread-safe and <see cref="Mac"/> belongs to the UDP receive thread. Callers lock it.
    /// </summary>
    internal ProbeMac StreamMac { get; }

    /// <summary>Normalised (an IPv4-mapped address is IPv4).</summary>
    public IPAddress SourceAddress { get; }

    /// <summary>For PRP 09's allocation-free source compare.</summary>
    public ReadOnlyMemory<byte> SourceAddressBytes => _sourceAddressBytes;

    public bool IsHeavy { get; }

    /// <summary>Granted duration + 10 s from <c>TestAccept</c> (P-12.1), moved on by <c>Start</c>.</summary>
    public DateTimeOffset ExpiresUtc => new(Volatile.Read(ref _expiresUtcTicks), TimeSpan.Zero);

    /// <summary>0 until the first valid packet (P-12.3).</summary>
    public int LearnedPort => Volatile.Read(ref _learnedPort);

    /// <summary>Maintained by the probe handler (P-12.3 NAT rebind check).</summary>
    public uint HighestSeq
    {
        get => Volatile.Read(ref _highestSeq);
        set => Volatile.Write(ref _highestSeq, value);
    }

    public SessionCounters Counters { get; } = new();

    /// <summary>Learns (or, for a NAT rebind, re-learns) the UDP source port; the first call raises <c>SessionTable.InboundContact</c>.</summary>
    public void LearnPort(SocketAddress from)
    {
        ArgumentNullException.ThrowIfNull(from);
        if (from.Family is not (AddressFamily.InterNetwork or AddressFamily.InterNetworkV6))
        {
            throw new ArgumentException("Only IP socket addresses carry a port.", nameof(from));
        }

        var buffer = from.Buffer.Span;
        var port = (buffer[SocketAddressPortOffset] << 8) | buffer[SocketAddressPortOffset + 1];
        var previous = Interlocked.Exchange(ref _learnedPort, port);
        if (previous != 0 && previous != port)
        {
            Counters.CountNatRebind();
        }

        NotifyContact(InboundContactEventArgs.UdpData);
    }

    public void Dispose()
    {
        Mac.Dispose();
        StreamMac.Dispose();
    }

    internal void ExtendTo(DateTimeOffset expiresUtc) => Volatile.Write(ref _expiresUtcTicks, expiresUtc.UtcTicks);

    internal void NotifyContact(string transport)
    {
        if (Interlocked.Exchange(ref _contacted, 1) == 0)
        {
            _firstContact(this, transport);
        }
    }
}
