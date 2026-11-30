using NetworkTester.Domain.Devices;

namespace NetworkTester.Engine.Security;

/// <summary>What <see cref="PinnedCertificateValidator.Classify"/> makes of a presented certificate (P-2).</summary>
internal abstract record CertificateVerdict
{
    private CertificateVerdict()
    {
    }

    /// <summary>A paired, non-revoked peer: <c>test</c>, <c>peerLink</c>, <c>reachability</c>.</summary>
    public sealed record Pinned(DeviceId Peer) : CertificateVerdict;

    /// <summary>A peer half-way through pairing (G11): the dial-back <c>reachability</c> only.</summary>
    public sealed record Pending(DeviceId Peer) : CertificateVerdict;

    /// <summary>Unknown, inside an open pairing window: <c>pair</c> only.</summary>
    public sealed record PairOnly : CertificateVerdict;

    /// <summary>Revoked (deny list): dropped, even inside a pairing window.</summary>
    public sealed record Denied : CertificateVerdict;

    /// <summary>Unknown outside a pairing window: dropped.</summary>
    public sealed record Unknown : CertificateVerdict;

    public bool IsAccepted => this is Pinned or Pending or PairOnly;
}
