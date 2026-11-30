using System.Security.Cryptography.X509Certificates;
using System.Text;
using NetworkTester.Domain.Devices;

namespace NetworkTester.Engine.Security;

/// <summary>
/// This copy's identity: device id, the certificate with its private key (owned by <see cref="IdentityProvider"/>),
/// the DER and its fingerprint. <see cref="ReplacedReason"/> is set when the key file belonged to another PC or user
/// (or was corrupt) and a new identity was created this start.
/// </summary>
public sealed record DeviceIdentity(
    DeviceId Id,
    X509Certificate2 Certificate,
    byte[] CertificateDer,
    Fingerprint Fingerprint,
    bool CreatedThisStart,
    string? ReplacedReason)
{
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append("Id = ").Append(Id)
            .Append(", Fingerprint = ").Append(Fingerprint.ShortForm)
            .Append(", CreatedThisStart = ").Append(CreatedThisStart)
            .Append(", Replaced = ").Append(ReplacedReason is not null);
        return true;
    }
}
