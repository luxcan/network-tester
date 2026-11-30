using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using NetworkTester.Domain.Clock;
using NetworkTester.Domain.Limits;
using NetworkTester.Domain.Specs;
using NetworkTester.Protocol.Framing;
using NetworkTester.Protocol.Messages;
using NetworkTester.Protocol.Serialization;
using NetworkTester.Protocol.Tests.Support;

namespace NetworkTester.Protocol.Tests.Serialization;

/// <summary>P-3's JSON rules, each pinned on its own.</summary>
public sealed class JsonConventionTests
{
    [Fact]
    public void ProtocolJsonContext_EveryBodyType_IsRegistered()
    {
        var wireTypes = typeof(Envelope).Assembly.GetExportedTypes()
            .Where(type => type.Name.EndsWith("Body", StringComparison.Ordinal) || type.Name.EndsWith("Dto", StringComparison.Ordinal))
            .Append(typeof(Envelope))
            .ToList();

        wireTypes.Should().HaveCount(23 + 13 + 1, "23 bodies (PRP 14 added MonitoringMinute), 13 nested DTOs and the envelope");
        wireTypes.Where(type => ProtocolJsonContext.Default.GetTypeInfo(type) is null).Should().BeEmpty();
    }

    [Fact]
    public void Json_Enums_AreCamelCaseStrings()
    {
        Body(MessageTypes.TestReject, new TestRejectBody(TestRejectReason.LimitExceeded, "x")).Should().Contain("\"reason\":\"limitExceeded\"");
        Body(MessageTypes.Error, new ClockStatusDto(ClockStatusKind.OutOfSync)).Should().Contain("\"kind\":\"outOfSync\"");
        FrameBytes.BodyText(GoldenFrames.Named("Hello").Wrap()).Should().Contain("\"purpose\":\"test\"");
        Body(MessageTypes.Hello, ((HelloBody)GoldenFrames.Named("Hello").Body) with { Purpose = HelloPurpose.PeerLink })
            .Should().Contain("\"purpose\":\"peerLink\"");
        FrameBytes.BodyText(GoldenFrames.Named("TestRequest_PathMtu").Wrap()).Should().Contain("\"addressFamily\":\"ipv4\"");

        var integer = FrameBytes.EnvelopeFromJson("{\"type\":\"TestReject\",\"v\":1,\"runId\":null,\"seq\":1,\"body\":{\"reason\":3,\"detail\":\"x\"}}");
        var act = () => MessageSerializer.Unwrap<TestRejectBody>(integer);
        act.Should().Throw<JsonException>();
    }

    [Fact]
    public void Json_Guids_AreUpperCase_AndReadEitherCase()
    {
        var hello = GoldenFrames.Named("Hello").Wrap();
        var lower = new Guid("0f8fad5b-d9cb-469f-a165-70867728950e");

        Body(MessageTypes.Hello, ((HelloBody)GoldenFrames.Named("Hello").Body) with { DeviceId = lower })
            .Should().Contain("\"deviceId\":\"0F8FAD5B-D9CB-469F-A165-70867728950E\"");
        FrameBytes.Payload(FrameBytes.Of(GoldenFrames.Named("Start").Wrap())).Should().Contain("\"runId\":\"0F8FAD5B-D9CB-469F-A165-70867728950E\"");

        var lowered = FrameBytes.WithBody(hello, body => body["deviceId"] = "22222222-aaaa-bbbb-cccc-dddddddddddd");
        MessageSerializer.Unwrap<HelloBody>(lowered).DeviceId.Should().Be(new Guid("22222222-AAAA-BBBB-CCCC-DDDDDDDDDDDD"));
        var lowerRunId = FrameBytes.EnvelopeFromJson("{\"type\":\"Start\",\"v\":1,\"runId\":\"0f8fad5b-d9cb-469f-a165-70867728950e\",\"seq\":1,\"body\":{}}");
        lowerRunId.RunId.Should().Be(GoldenValues.TestRunId);
    }

    [Fact]
    public void Json_Times_AreIsoZ_AndDurationsAreNanoseconds()
    {
        var request = FrameBytes.BodyText(GoldenFrames.Named("TestRequest_UdpEcho").Wrap());

        request.Should().Contain("\"runStartedUtc\":\"2026-01-02T03:04:05.0000000Z\"");
        request.Should().Contain("\"duration\":30000000000");
        request.Should().Contain("\"lateThreshold\":3000000000");

        var report = GoldenFrames.Named("ReachabilityReport").Wrap();
        var offset = FrameBytes.WithBody(report, body => body["checkedUtc"] = "2026-01-02T11:04:05+08:00");
        MessageSerializer.Unwrap<ReachabilityReportBody>(offset).CheckedUtc.Should().Be(GoldenValues.Time);
        MessageSerializer.Unwrap<ReachabilityReportBody>(offset).CheckedUtc.Offset.Should().Be(TimeSpan.Zero);

        var local = FrameBytes.WithBody(report, body => body["checkedUtc"] = "2026-01-02T03:04:05");
        var act = () => MessageSerializer.Unwrap<ReachabilityReportBody>(local);
        act.Should().Throw<JsonException>("a time without an offset would be read as local time");
    }

    [Fact]
    public void Json_NullOptionalMembers_AreOmitted()
    {
        var reject = Body(MessageTypes.TestReject, new TestRejectBody(TestRejectReason.NotAllowed, "x"));
        var error = Body(MessageTypes.Error, new ErrorBody(ErrorCodes.Internal));

        reject.Should().NotContain("busy");
        error.Should().Be("{\"code\":\"Internal\"}");
        FrameBytes.BodyText(GoldenFrames.Named("Start").Wrap()).Should().Be("{}");
    }

    [Fact]
    public void Json_EveryWireEnum_HasACamelCaseConverter()
    {
        var converters = typeof(ProtocolJsonContext).GetCustomAttribute<JsonSourceGenerationOptionsAttribute>()!
            .Converters!.Where(type => type.IsGenericType).Select(type => type.GetGenericArguments()[0]).ToList();
        var wireEnums = typeof(ProtocolJsonContext).Assembly.GetExportedTypes()
            .Where(type => type.Name.EndsWith("Body", StringComparison.Ordinal) || type.Name.EndsWith("Dto", StringComparison.Ordinal))
            .SelectMany(type => type.GetProperties())
            .Select(property => Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType)
            .Where(type => type.IsEnum)
            .Distinct();

        converters.Should().Contain(wireEnums);
    }

    [Fact]
    public void Json_RequiredNullableMembers_AreAlwaysWritten()
    {
        // A nullable member without a default is required on read (RespectRequiredConstructorParameters), so it must
        // be written even as null, or WhenWritingNull would drop it and the peer would refuse the body.
        var wireTypes = typeof(Envelope).Assembly.GetExportedTypes()
            .Where(type => type.Name.EndsWith("Body", StringComparison.Ordinal) || type.Name.EndsWith("Dto", StringComparison.Ordinal))
            .Append(typeof(Envelope))
            .Concat(typeof(TestSpec).Assembly.GetExportedTypes().Where(type => type.IsSubclassOf(typeof(TestSpec))));
        var nullability = new NullabilityInfoContext();

        var offenders = wireTypes
            .SelectMany(type => type.GetConstructors().SelectMany(ctor => ctor.GetParameters())
                .Where(parameter => !parameter.HasDefaultValue)
                .Where(parameter => Nullable.GetUnderlyingType(parameter.ParameterType) is not null
                    || nullability.Create(parameter).ReadState == NullabilityState.Nullable)
                .Where(parameter => type.GetProperty(parameter.Name!, BindingFlags.Public | BindingFlags.Instance)!
                    .GetCustomAttribute<JsonIgnoreAttribute>()?.Condition != JsonIgnoreCondition.Never)
                .Select(parameter => type.Name + "." + parameter.Name))
            .Distinct()
            .ToList();

        offenders.Should().BeEmpty();
    }

    private static string Body<T>(string type, T body) => FrameBytes.BodyText(MessageSerializer.Wrap(type, body, null, 1));
}
