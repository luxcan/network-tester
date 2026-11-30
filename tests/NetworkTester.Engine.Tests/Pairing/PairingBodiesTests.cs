using NetworkTester.Engine.Pairing;
using NetworkTester.Engine.Tests.Support.Control;
using NetworkTester.Protocol.Messages;
using NetworkTester.Protocol.Messages.Pairing;

namespace NetworkTester.Engine.Tests.Pairing;

/// <summary>A pairing frame from the wire is hostile (G16): each malformed field is refused, which the handlers answer with BadMessage.</summary>
public sealed class PairingBodiesTests
{
    private static readonly string s_ad = Convert.ToBase64String(new byte[50]);
    private static readonly string s_tag = Convert.ToBase64String(new byte[64]);

    public static TheoryData<string, string, string> Malformed { get; } = new()
    {
        { "ya 31 B", MessageTypes.PairStart, $$"""{"ya":"{{B64(31)}}","adA":"{{s_ad}}"}""" },
        { "ya 33 B", MessageTypes.PairStart, $$"""{"ya":"{{B64(33)}}","adA":"{{s_ad}}"}""" },
        { "ya bad base64", MessageTypes.PairStart, $$"""{"ya":"not*base64!","adA":"{{s_ad}}"}""" },
        { "ya missing", MessageTypes.PairStart, $$"""{"adA":"{{s_ad}}"}""" },
        { "adA empty", MessageTypes.PairStart, $$"""{"ya":"{{B64(32)}}","adA":""}""" },
        { "adA 65 B", MessageTypes.PairStart, $$"""{"ya":"{{B64(32)}}","adA":"{{B64(65)}}"}""" },
        { "yb as a number", MessageTypes.PairChallenge, $$"""{"yb":32,"adB":"{{s_ad}}","tagB":"{{s_tag}}"}""" },
        { "tagB 63 B", MessageTypes.PairChallenge, $$"""{"yb":"{{B64(32)}}","adB":"{{s_ad}}","tagB":"{{B64(63)}}"}""" },
        { "tagA 65 B", MessageTypes.PairConfirm, $$"""{"tagA":"{{B64(65)}}"}""" },
        { "certificateDer 9 KiB", MessageTypes.PairIdentity, Identity(9 * 1024, 47300) },
        { "certificateDer empty", MessageTypes.PairIdentity, Identity(0, 47300) },
        { "controlPort 0", MessageTypes.PairIdentity, Identity(300, 0) },
        { "controlPort 65536", MessageTypes.PairIdentity, Identity(300, 65_536) },
    };

    [Theory]
    [MemberData(nameof(Malformed))]
    public void PairingBodies_MalformedFields_RejectedWithBadMessage(string field, string type, string json)
    {
        var envelope = RawFrames.Json(type, json, seq: 2);

        var accepted = type switch
        {
            MessageTypes.PairStart => PairingWire.TryRead<PairStartBody>(envelope, type, out _),
            MessageTypes.PairChallenge => PairingWire.TryRead<PairChallengeBody>(envelope, type, out _),
            MessageTypes.PairConfirm => PairingWire.TryRead<PairConfirmBody>(envelope, type, out _),
            _ => PairingWire.TryRead<PairIdentityBody>(envelope, type, out _),
        };

        accepted.Should().BeFalse(field);
    }

    [Fact]
    public void PairingBodies_WellFormedIdentity_IsAccepted()
    {
        var envelope = RawFrames.Json(MessageTypes.PairIdentity, Identity(300, 47300), seq: 2);

        PairingWire.TryRead<PairIdentityBody>(envelope, MessageTypes.PairIdentity, out var body).Should().BeTrue();
        body!.ControlPort.Should().Be(47300);
    }

    [Fact]
    public void PairingBodies_WrongType_IsNotRead()
    {
        var envelope = RawFrames.Json(MessageTypes.PairConfirm, $$"""{"tagA":"{{s_tag}}"}""", seq: 2);

        PairingWire.TryRead<PairStartBody>(envelope, MessageTypes.PairStart, out _).Should().BeFalse();
    }

    private static string B64(int length) => Convert.ToBase64String(new byte[length]);

    private static string Identity(int certificateBytes, int controlPort) =>
        $$"""{"deviceId":"11111111-1111-1111-1111-111111111111","deviceName":"Branch-02","hostname":"branch02.example.lan","appVersion":"1.0.0","advertisedAddress":"10.20.0.5","controlPort":{{controlPort}},"dataPort":47301,"certificateDer":"{{B64(certificateBytes)}}"}""";
}
