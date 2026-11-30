using NetworkTester.Engine.Control;
using NetworkTester.Engine.Pairing;
using NetworkTester.Engine.Security;
using NetworkTester.Protocol.Messages;
using NetworkTester.Protocol.Messages.Pairing;
using NetworkTester.Protocol.Serialization;

namespace NetworkTester.Engine.Tests.Support.Control;

/// <summary>
/// A Show-a-code side that runs CPace honestly with <paramref name="code"/>, then sends a <c>PairIdentity</c> whose
/// certificate is NOT its TLS certificate (PairAsync_ServerIdentityCertificateNotTlsCertificate_ReturnsIdentityMismatch).
/// </summary>
internal sealed class TamperingPairHandler(string code, Func<DeviceIdentity> identity, byte[] foreignCertificateDer) : IControlConnectionHandler
{
    public string Purpose => ControlPurposes.Pair;

    public async Task HandleAsync(ControlConnection connection, CancellationToken ct)
    {
        var own = identity();
        var hello = connection.RemoteHello!;
        var start = MessageSerializer.Unwrap<PairStartBody>((await connection.ReceiveAsync(ct))!);
        var adB = PairingFrames.AssociatedData(own.Id, own.Fingerprint);
        using var cpace = CPaceSession.CreateResponder(
            PairingFrames.Prs(code), PairingFrames.ChannelIdentifier(connection.RemoteFingerprint, own.Fingerprint),
            PairingFrames.Sid(hello.Nonce, connection.LocalNonce!), adB);
        cpace.ReceivePeerShare(start.Ya, start.AdA);
        var tagB = new byte[64];
        cpace.WriteOwnTag(tagB);
        await connection.SendAsync(MessageTypes.PairChallenge, new PairChallengeBody(cpace.OwnShare.ToArray(), adB, tagB), null, ct);
        await connection.ReceiveAsync(ct);
        await connection.SendAsync(
            MessageTypes.PairIdentity,
            new PairIdentityBody(own.Id.Value, "Branch-02", "branch02.example.lan", "1.0.0", "127.0.0.1", 47300, 47301, foreignCertificateDer),
            null,
            ct);
        while (await connection.ReceiveAsync(ct) is not null)
        {
        }
    }
}
