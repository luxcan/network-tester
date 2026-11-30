using NetworkTester.Protocol.Messages;
using NetworkTester.Protocol.Messages.Pairing;
using NetworkTester.Protocol.Tests.Support;

namespace NetworkTester.Protocol.Tests.Messages;

public sealed class SecretRedactionTests
{
    private static readonly string[] s_secretMembers = ["sessionToken", "macKey", "ya", "yb", "tagB", "tagA"];

    [Fact]
    public void ToString_SecretBearingBodies_NeverContainSecretBytes()
    {
        var accept = (TestAcceptBody)GoldenFrames.Named("TestAccept").Body;
        var start = (PairStartBody)GoldenFrames.Named("PairStart").Body;
        var challenge = (PairChallengeBody)GoldenFrames.Named("PairChallenge").Body;
        var confirm = (PairConfirmBody)GoldenFrames.Named("PairConfirm").Body;
        string[] secrets =
        [
            Convert.ToBase64String(accept.SessionToken), Convert.ToBase64String(accept.MacKey),
            Convert.ToBase64String(start.Ya), Convert.ToBase64String(challenge.Yb),
            Convert.ToBase64String(challenge.TagB), Convert.ToBase64String(confirm.TagA),
            Convert.ToHexString(accept.SessionToken), Convert.ToHexString(accept.MacKey), Convert.ToHexString(confirm.TagA),
        ];

        foreach (var text in new[] { accept.ToString(), start.ToString(), challenge.ToString(), confirm.ToString() })
        {
            text.Should().Contain("redacted");
            foreach (var secret in secrets)
            {
                text.Should().NotContain(secret);
            }
        }

        accept.ToString().Should().Contain("ExpiresAfterMs = 40000");
    }

    [Fact]
    public void ToString_EnvelopeCarryingSecrets_NeverPrintsTheBody()
    {
        foreach (var name in new[] { "TestAccept", "PairStart", "PairChallenge", "PairConfirm" })
        {
            var envelope = GoldenFrames.Named(name).Wrap();
            var bodyText = envelope.Body.GetRawText();

            var text = envelope.ToString();

            text.Should().Contain("Type = " + envelope.Type).And.Contain("redacted");
            foreach (var secret in s_secretMembers
                .Where(member => envelope.Body.TryGetProperty(member, out _))
                .Select(member => envelope.Body.GetProperty(member).GetString()!))
            {
                text.Should().NotContain(secret, name);
            }

            text.Should().NotContain(bodyText);
        }
    }
}
