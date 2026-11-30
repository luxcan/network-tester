using System.Text.Json;
using System.Text.Json.Nodes;
using NetworkTester.Protocol.Framing;
using NetworkTester.Protocol.Messages;
using NetworkTester.Protocol.Messages.Pairing;
using NetworkTester.Protocol.Serialization;
using NetworkTester.Protocol.Tests.Support;

namespace NetworkTester.Protocol.Tests.Serialization;

/// <summary>A frame from the wire is hostile (CLAUDE.md § Conventions): every bad shape fails cleanly, by type.</summary>
public sealed class UnwrapHardeningTests
{
    private static readonly Dictionary<string, (string Frame, Action<JsonObject> Edit)> s_oversized = new()
    {
        ["nonce"] = ("Hello", b => b["nonce"] = Base64(17)),
        ["minVersion"] = ("Hello", b => b["minVersion"] = 0),
        ["maxVersion"] = ("Hello", b => { b["minVersion"] = 2; b["maxVersion"] = 1; }
        ),
        ["controlPort"] = ("Hello", b => b["controlPort"] = 65_536),
        ["dataPort"] = ("ReachabilityRequest", b => b["dataPort"] = 0),
        ["deviceName"] = ("Hello", b => b["deviceName"] = new string('x', 257)),
        ["hostname"] = ("HelloAck", b => b["hostname"] = string.Empty),
        ["appVersion"] = ("PeerStatus", b => b["appVersion"] = new string('x', 257)),
        ["userName"] = ("TestRequest_UdpEcho", b => b["requestedBy"]!["userName"] = string.Empty),
        ["sessionToken"] = ("TestAccept", b => b["sessionToken"] = Base64(15)),
        ["macKey"] = ("TestAccept", b => b["macKey"] = Base64(33)),
        ["grantReasons"] = ("TestAccept", b => b["grantReasons"]![0] = new string('x', 1_025)),
        ["detail"] = ("TestReject_Busy", b => b["detail"] = new string('x', 1_025)),
        ["second"] = ("Progress", b => b["second"] = -1),
        ["received"] = ("Progress", b => b["responder"]!["received"] = -1),
        ["atDevice"] = ("Stop", b => b["atDevice"] = string.Empty),
        ["chunk"] = ("Result", b => b["chunk"] = -1),
        ["text"] = ("Result", b => b["badges"]![0]!["text"] = new string('x', 1_025)),
        ["receiveTimesNs"] = ("Result", b => b["responder"]!["receiveTimesNs"] = Base64((10 * ResultBody.MaxProbesPerChunk) + 1)),
        ["triesLeft"] = ("Error_WrongCode", b => b["triesLeft"] = -1),
        ["code"] = ("Error_WrongCode", b => b["code"] = string.Empty),
        ["address"] = ("AddressAnnounce", b => b["address"] = new string('x', 257)),
        ["ya"] = ("PairStart", b => b["ya"] = Base64(33)),
        ["adA"] = ("PairStart", b => b["adA"] = Base64(0)),
        ["yb"] = ("PairChallenge", b => b["yb"] = Base64(31)),
        ["adB"] = ("PairChallenge", b => b["adB"] = Base64(65)),
        ["tagB"] = ("PairChallenge", b => b["tagB"] = Base64(63)),
        ["tagA"] = ("PairConfirm", b => b["tagA"] = Base64(65)),
        ["certificateDer"] = ("PairIdentity", b => b["certificateDer"] = Base64(8_193)),
        ["utcOffsetMinutes"] = ("Hello", b => b["utcOffsetMinutes"] = 1_441),
        ["osFeatures"] = ("Hello", b => b["osFeatures"] = new JsonArray([.. Enumerable.Range(0, 65).Select(i => (JsonNode)("feature-" + i))])),
        ["osBuild"] = ("Hello", b => b["osBuild"] = new string('x', 257)),
        ["reason"] = ("ResultAck", b => b["outcome"]!["reason"] = new string('x', 1_025)),
        ["stoppedBy"] = ("ResultAck", b => b["outcome"]!["stoppedBy"] = new string('x', 257)),
        ["stoppedAtMs"] = ("ResultAck", b => b["outcome"]!["stoppedAtMs"] = long.MaxValue),
        ["kind"] = ("Result", b => b["badges"]![0]!["kind"] = string.Empty),
    };

    public static TheoryData<string> OversizedFields => [.. s_oversized.Keys];

    public static TheoryData<string, string, string> WrongTypes => new()
    {
        { "Hello", "controlPort", "\"47200\"" },
        { "TestRequest_UdpEcho", "preflight", "1" },
        { "Hello", "nonce", "123" },
        { "Hello", "osFeatures", "\"tls13\"" },
        { "HelloAck", "clock", "null" },
        { "Hello", "deviceName", "null" },
    };

    [Fact]
    public void Unwrap_UnknownMembers_AreIgnored()
    {
        foreach (var name in new[] { "HelloAck", "TestRequest_TcpThroughput", "Result" })
        {
            var frame = GoldenFrames.Named(name);
            var root = JsonNode.Parse(FrameBytes.Payload(FrameBytes.Of(frame.Wrap())))!.AsObject();
            root["futureField"] = new JsonObject { ["nested"] = new JsonArray(1, 2, 3) };
            var body = root["body"]!.AsObject();
            body["futureField"] = new JsonObject { ["x"] = true };
            foreach (var child in body.Select(member => member.Value).OfType<JsonObject>().ToList())
            {
                child["futureField"] = "ignored";
            }

            var envelope = FrameBytes.Read(FrameBytes.OfJson(root.ToJsonString()));

            frame.Unwrap(envelope).Should().BeEquivalentTo(frame.Body, options => options.RespectingRuntimeTypes().ComparingRecordsByMembers(), name);
        }
    }

    [Fact]
    public void Unwrap_MissingRequiredMember_Throws()
    {
        var hello = FrameBytes.WithBody(GoldenFrames.Named("Hello").Wrap(), body => body.Remove("deviceId"));
        var spec = FrameBytes.WithBody(GoldenFrames.Named("TestRequest_UdpEcho").Wrap(), body => body["spec"]!.AsObject().Remove("ratePps"));

        var missingDeviceId = () => MessageSerializer.Unwrap<HelloBody>(hello);
        var missingSpecMember = () => MessageSerializer.Unwrap<TestRequestBody>(spec);

        missingDeviceId.Should().Throw<JsonException>();
        missingSpecMember.Should().Throw<JsonException>();
    }

    [Theory]
    [MemberData(nameof(WrongTypes))]
    public void Unwrap_WrongTypeForField_Throws(string frameName, string field, string json)
    {
        var frame = GoldenFrames.Named(frameName);
        var envelope = FrameBytes.WithBody(frame.Wrap(), body => body[field] = JsonNode.Parse(json));

        var act = () => frame.Unwrap(envelope);

        act.Should().Throw<JsonException>();
    }

    [Theory]
    [MemberData(nameof(OversizedFields))]
    public void Unwrap_OversizedFields_ThrowInvalidData(string field)
    {
        var (frameName, edit) = s_oversized[field];
        var frame = GoldenFrames.Named(frameName);
        var envelope = FrameBytes.WithBody(frame.Wrap(), edit);

        var act = () => frame.Unwrap(envelope);

        act.Should().Throw<InvalidDataException>().WithMessage(field);
    }

    [Fact]
    public void Unwrap_NegativeOrOversizedArrays_ThrowInvalidData()
    {
        var progress = GoldenFrames.Named("Progress").Wrap();
        var tooManyStreams = FrameBytes.WithBody(progress, body => body["throughput"] = Throughput(Enumerable.Repeat(1L, 17)));
        var negativeStream = FrameBytes.WithBody(progress, body => body["throughput"] = Throughput([5, -1]));
        var tooManyCapabilities = FrameBytes.WithBody(
            GoldenFrames.Named("Hello").Wrap(), body => body["capabilities"] = new JsonArray([.. Enumerable.Range(0, 65).Select(i => (JsonNode)("cap-" + i))]));
        var bitmapTooLong = FrameBytes.WithBody(
            GoldenFrames.Named("Result").Wrap(), body => body["responder"]!["receivedBitmap"] = Base64(ResultEncoding.BitmapLength(ResultBody.MaxProbesPerChunk) + 1));
        var tooManyBadges = FrameBytes.WithBody(
            GoldenFrames.Named("Result").Wrap(), body => body["badges"] = new JsonArray([.. Enumerable.Range(0, 33).Select(_ => body["badges"]![0]!.DeepClone())]));

        Throws<ProgressBody>(tooManyStreams, "streamBytes");
        Throws<ProgressBody>(negativeStream, "streamBytes");
        Throws<HelloBody>(tooManyCapabilities, "capabilities");
        Throws<ResultBody>(bitmapTooLong, "receivedBitmap");
        Throws<ResultBody>(tooManyBadges, "badges");

        var tooManyGrantReasons = FrameBytes.WithBody(
            GoldenFrames.Named("TestAccept").Wrap(), body => body["grantReasons"] = new JsonArray([.. Enumerable.Range(0, 17).Select(i => (JsonNode)("reason-" + i))]));
        var tooManyTcpStreams = FrameBytes.WithBody(
            GoldenFrames.Named("Result").Wrap(), body => body["tcpStreams"] = new JsonArray([.. Enumerable.Range(0, 17).Select(i => (JsonNode)Stream(i))]));
        var capabilityTooLong = FrameBytes.WithBody(
            GoldenFrames.Named("Hello").Wrap(), body => body["capabilities"]![0] = new string('x', 257));
        var adATooLong = FrameBytes.WithBody(GoldenFrames.Named("PairStart").Wrap(), body => body["adA"] = Base64(65));

        Throws<TestAcceptBody>(tooManyGrantReasons, "grantReasons");
        Throws<ResultBody>(tooManyTcpStreams, "tcpStreams");
        Throws<HelloBody>(capabilityTooLong, "capabilities");
        Throws<PairStartBody>(adATooLong, "adA");
    }

    [Theory]
    [InlineData("badges")]
    [InlineData("tcpStreams")]
    public void Unwrap_NullListElement_ThrowsInvalidData(string field)
    {
        var envelope = FrameBytes.WithBody(GoldenFrames.Named("Result").Wrap(), body => body[field] = new JsonArray((JsonNode?)null));

        Throws<ResultBody>(envelope, field);
    }

    [Fact]
    public void Wrap_NonFiniteDouble_ThrowsInvalidData()
    {
        var status = (PeerStatusBody)GoldenFrames.Named("PeerStatus").Body;
        var result = (ResultBody)GoldenFrames.Named("Result").Body;

        var clockNaN = () => MessageSerializer.Wrap(MessageTypes.PeerStatus, status with { Clock = status.Clock with { BoundMs = double.NaN } }, null, 1);
        var hostInfinity = () => MessageSerializer.Wrap(
            MessageTypes.Result, result with { HostSummary = result.HostSummary! with { CpuTotalPct = double.PositiveInfinity } }, null, 1);

        clockNaN.Should().Throw<InvalidDataException>().WithMessage("boundMs");
        hostInfinity.Should().Throw<InvalidDataException>().WithMessage("cpuTotalPct");
    }

    [Fact]
    public void Unwrap_TestRequestWithKindLast_StillDeserialises()
    {
        var frame = GoldenFrames.Named("TestRequest_TcpConnect");
        var envelope = FrameBytes.WithBody(frame.Wrap(), body =>
        {
            var spec = body["spec"]!.AsObject();
            var kind = spec["$kind"]!.GetValue<string>();
            spec.Remove("$kind");
            spec["$kind"] = kind;
        });

        FrameBytes.BodyText(envelope).Should().MatchRegex("\"spec\":\\{\"attempts\".*\"\\$kind\":\"tcpConnect\"\\}");
        MessageSerializer.Unwrap<TestRequestBody>(envelope)
            .Should().BeEquivalentTo((TestRequestBody)frame.Body, options => options.RespectingRuntimeTypes().ComparingRecordsByMembers());
    }

    [Fact]
    public void TryReadSpecKind_UnknownKind_ReturnsKindAndIsKnownFalse()
    {
        var envelope = FrameBytes.WithBody(GoldenFrames.Named("TestRequest_UdpEcho").Wrap(), body => body["spec"]!["$kind"] = "udpFixedRate");

        MessageSerializer.TryReadSpecKind(envelope, out var kind).Should().BeTrue();
        kind.Should().Be("udpFixedRate");
        SpecKinds.IsKnown(kind).Should().BeFalse();
        var unwrap = () => MessageSerializer.Unwrap<TestRequestBody>(envelope);
        unwrap.Should().Throw<JsonException>("an unknown kind never reaches Unwrap on a real responder");

        MessageSerializer.TryReadSpecKind(GoldenFrames.Named("TestRequest_PathMtu").Wrap(), out var known).Should().BeTrue();
        SpecKinds.IsKnown(known).Should().BeTrue();
        MessageSerializer.TryReadSpecKind(GoldenFrames.Named("Ping").Wrap(), out var none).Should().BeFalse();
        none.Should().BeNull();
    }

    [Fact]
    public void Unwrap_BodyNotAnObject_Throws()
    {
        var envelope = GoldenFrames.Named("Ping").Wrap();
        using var document = JsonDocument.Parse("[1]");

        var act = () => MessageSerializer.Unwrap<PingBody>(envelope with { Body = document.RootElement.Clone() });

        act.Should().Throw<JsonException>();
    }

    [Fact]
    public void Wrap_InvalidBody_ThrowsBeforeSending()
    {
        var act = () => MessageSerializer.Wrap(MessageTypes.PairConfirm, new PairConfirmBody(new byte[3]), null, 1);

        act.Should().Throw<InvalidDataException>().WithMessage("tagA");
    }

    private static void Throws<T>(Envelope envelope, string field)
    {
        var act = () => MessageSerializer.Unwrap<T>(envelope);
        act.Should().Throw<InvalidDataException>().WithMessage(field);
    }

    private static JsonObject Throughput(IEnumerable<long> streamBytes) => new()
    {
        ["direction"] = "initiatorToResponder",
        ["receivedBytes"] = 10,
        ["streamBytes"] = new JsonArray([.. streamBytes.Select(b => (JsonNode)b)]),
    };

    private static JsonObject Stream(int index) => new()
    {
        ["stream"] = index,
        ["rttUs"] = 1_000,
        ["retransmittedBytes"] = 0,
        ["bytesSent"] = 1_000_000,
        ["cwndBytes"] = 65_536,
        ["congestionControl"] = "cubic",
    };

    private static string Base64(int length) => Convert.ToBase64String(new byte[length]);
}
