using System.Text;
using System.Text.Json;
using NetworkTester.Domain.Clock;
using NetworkTester.Domain.Devices;
using NetworkTester.Engine.Pairing;
using NetworkTester.Engine.Security;
using NetworkTester.Protocol.Framing;
using NetworkTester.Protocol.Messages;
using NetworkTester.Protocol.Messages.Pairing;
using NetworkTester.Protocol.Serialization;
using NetworkTester.Tests.Shared;

namespace NetworkTester.Engine.Tests.Pairing;

/// <summary>
/// The 8 frames of a P-7 exchange with fixed GUIDs, nonces, certificate bytes, scalars and code (P-14): any change to
/// the pairing wire shape or to the CPace construction shows up here. Regenerate only via the skipped test.
/// </summary>
public sealed class PairingTranscriptTests
{
    private const string Folder = "Golden/Pairing/";
    private const string SourceFolder = "tests/NetworkTester.Engine.Tests/Golden/Pairing/";
    private const string Code = "48291375";

    private static readonly DeviceId s_client = new(Guid.Parse("11111111-1111-1111-1111-111111111111"));
    private static readonly DeviceId s_server = new(Guid.Parse("22222222-2222-2222-2222-222222222222"));
    private static readonly byte[] s_clientCertificate = [.. Enumerable.Repeat((byte)0xC1, 48)];
    private static readonly byte[] s_serverCertificate = [.. Enumerable.Repeat((byte)0x5E, 48)];
    private static readonly byte[] s_clientNonce = [.. Enumerable.Repeat((byte)0x01, 16)];
    private static readonly byte[] s_serverNonce = [.. Enumerable.Repeat((byte)0x02, 16)];
    private static readonly byte[] s_clientScalar = [.. Enumerable.Repeat((byte)0xA1, 32)];
    private static readonly byte[] s_serverScalar = [.. Enumerable.Repeat((byte)0xB2, 32)];
    private static readonly JsonSerializerOptions s_pretty = new() { WriteIndented = true, NewLine = "\r\n" };

    [Fact]
    public async Task PairingTranscript_FixedScalarsAndCode_MatchesGoldenFrames()
    {
        var frames = await BuildAsync();

        frames.Should().HaveCount(8);
        foreach (var (name, bytes) in frames)
        {
            Golden.AssertMatches(Folder + name + ".bin", bytes);
        }
    }

    [Fact]
    public void PairingTranscript_FixedInputs_BothTagsVerify()
    {
        using var client = Client();
        using var server = Server();
        client.ReceivePeerShare(server.OwnShare, AdB);
        server.ReceivePeerShare(client.OwnShare, AdA);
        var tagA = new byte[64];
        var tagB = new byte[64];
        client.WriteOwnTag(tagA);
        server.WriteOwnTag(tagB);

        server.VerifyPeerTag(tagA).Should().BeTrue();
        client.VerifyPeerTag(tagB).Should().BeTrue();
    }

    [Fact(Skip = "regenerate locally: a regenerated pairing golden is a protocol change (P-14)")]
    public async Task Golden_Regenerate_Pairing()
    {
        foreach (var (name, bytes) in await BuildAsync())
        {
            Golden.Write(SourceFolder + name + ".bin", bytes);
            Golden.Write(SourceFolder + name + ".json", PrettyJson(bytes));
        }
    }

    private static Fingerprint ClientFingerprint => Fingerprint.FromCertificateDer(s_clientCertificate);

    private static Fingerprint ServerFingerprint => Fingerprint.FromCertificateDer(s_serverCertificate);

    private static byte[] AdA => PairingFrames.AssociatedData(s_client, ClientFingerprint);

    private static byte[] AdB => PairingFrames.AssociatedData(s_server, ServerFingerprint);

    private static CPaceSession Client() => CPaceSession.CreateForTest(
        true, s_clientScalar, PairingFrames.Prs(Code), PairingFrames.ChannelIdentifier(ClientFingerprint, ServerFingerprint),
        PairingFrames.Sid(s_clientNonce, s_serverNonce), AdA);

    private static CPaceSession Server() => CPaceSession.CreateForTest(
        false, s_serverScalar, PairingFrames.Prs(Code), PairingFrames.ChannelIdentifier(ClientFingerprint, ServerFingerprint),
        PairingFrames.Sid(s_clientNonce, s_serverNonce), AdB);

    private static async Task<List<(string Name, byte[] Bytes)>> BuildAsync()
    {
        using var client = Client();
        using var server = Server();
        server.ReceivePeerShare(client.OwnShare, AdA);
        client.ReceivePeerShare(server.OwnShare, AdB);
        var tagA = new byte[64];
        var tagB = new byte[64];
        client.WriteOwnTag(tagA);
        server.WriteOwnTag(tagB);

        var hello = new HelloBody(
            1, 1, "1.0.0", s_client.Value, "Branch-02", "branch02.example.lan", HelloPurpose.Pair, s_clientNonce, 10_000_000, "10.0.26300.0",
            [], [], "r.singh", "10.20.0.5", 47300, 47301, 480);
        var helloAck = new HelloAckBody(
            1, "1.0.0", s_server.Value, "HQ", "hq.example.lan", s_serverNonce, 10_000_000, "10.0.26300.0", [], [], "10.20.0.5",
            new ClockStatusDto(ClockStatusKind.Unknown), 480);
        var serverIdentity = new PairIdentityBody(s_server.Value, "HQ", "hq.example.lan", "1.0.0", "hq.example.lan", 47200, 47201, s_serverCertificate);
        var clientIdentity = new PairIdentityBody(s_client.Value, "Branch-02", "branch02.example.lan", "1.0.0", "10.20.0.5", 47300, 47301, s_clientCertificate);
        var result = new PairResultBody(DialBackResult.Ok, "10.20.0.5", false, PairCanDial.Both);

        return
        [
            ("01-Hello", await FrameAsync(MessageTypes.Hello, hello, 1)),
            ("02-HelloAck", await FrameAsync(MessageTypes.HelloAck, helloAck, 1)),
            ("03-PairStart", await FrameAsync(MessageTypes.PairStart, new PairStartBody(client.OwnShare.ToArray(), AdA), 2)),
            ("04-PairChallenge", await FrameAsync(MessageTypes.PairChallenge, new PairChallengeBody(server.OwnShare.ToArray(), AdB, tagB), 2)),
            ("05-PairConfirm", await FrameAsync(MessageTypes.PairConfirm, new PairConfirmBody(tagA), 3)),
            ("06-PairIdentity-Server", await FrameAsync(MessageTypes.PairIdentity, serverIdentity, 3)),
            ("07-PairIdentity-Client", await FrameAsync(MessageTypes.PairIdentity, clientIdentity, 4)),
            ("08-PairResult", await FrameAsync(MessageTypes.PairResult, result, 4)),
        ];
    }

    private static async Task<byte[]> FrameAsync<T>(string type, T body, long seq)
    {
        using var stream = new MemoryStream();
        await FrameCodec.WriteAsync(stream, MessageSerializer.Wrap(type, body, null, seq), CancellationToken.None);
        return stream.ToArray();
    }

    private static byte[] PrettyJson(byte[] frame)
    {
        using var document = JsonDocument.Parse(frame.AsMemory(4));
        var json = JsonSerializer.Serialize(document.RootElement, s_pretty);
        return new UTF8Encoding(false).GetBytes(json + "\r\n");
    }
}
