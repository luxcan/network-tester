using System.Text.Json.Serialization;
using NetworkTester.Domain.Badges;
using NetworkTester.Domain.Clock;
using NetworkTester.Domain.HostMetrics;
using NetworkTester.Domain.Limits;
using NetworkTester.Domain.Profiles;
using NetworkTester.Domain.Runs;
using NetworkTester.Domain.Specs;
using NetworkTester.Protocol.Framing;
using NetworkTester.Protocol.Messages;
using NetworkTester.Protocol.Messages.Pairing;

namespace NetworkTester.Protocol.Serialization;

/// <summary>
/// The ONE serialiser configuration of the wire (protocol.md P-3): source-generated, camelCase, nulls omitted,
/// unknown members skipped, numbers strict, required members enforced, <c>$kind</c> anywhere in the object.
/// Every enum that reaches the wire has its <see cref="CamelCaseEnumConverter{TEnum}"/> here.
/// </summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    NumberHandling = JsonNumberHandling.Strict,
    RespectNullableAnnotations = true,
    RespectRequiredConstructorParameters = true,
    AllowOutOfOrderMetadataProperties = true,
    MaxDepth = 16,
    Converters =
    [
        typeof(UpperCaseGuidJsonConverter),
        typeof(RunIdJsonConverter),
        typeof(UtcDateTimeOffsetJsonConverter),
        typeof(TimeSpanNanosecondsJsonConverter),
        typeof(CamelCaseEnumConverter<TestKind>),
        typeof(CamelCaseEnumConverter<TestDirection>),
        typeof(CamelCaseEnumConverter<IpVersion>),
        typeof(CamelCaseEnumConverter<ProbeSchedule>),
        typeof(CamelCaseEnumConverter<PhaseKind>),
        typeof(CamelCaseEnumConverter<ProfileKind>),
        typeof(CamelCaseEnumConverter<TestRejectReason>),
        typeof(CamelCaseEnumConverter<ClockStatusKind>),
        typeof(CamelCaseEnumConverter<RunState>),
        typeof(CamelCaseEnumConverter<Level>),
        typeof(CamelCaseEnumConverter<ConnectionKind>),
        typeof(CamelCaseEnumConverter<HelloPurpose>),
        typeof(CamelCaseEnumConverter<StopReason>),
        typeof(CamelCaseEnumConverter<ByeReason>),
        typeof(CamelCaseEnumConverter<ReachabilityResult>),
        typeof(CamelCaseEnumConverter<DialBackResult>),
        typeof(CamelCaseEnumConverter<PairCanDial>),
    ])]
[JsonSerializable(typeof(Envelope))]
[JsonSerializable(typeof(TestSpec))]
[JsonSerializable(typeof(UdpEchoSpec))]
[JsonSerializable(typeof(TcpConnectSpec))]
[JsonSerializable(typeof(TcpThroughputSpec))]
[JsonSerializable(typeof(PathMtuSpec))]
[JsonSerializable(typeof(HelloBody))]
[JsonSerializable(typeof(HelloAckBody))]
[JsonSerializable(typeof(TestRequestBody))]
[JsonSerializable(typeof(TestAcceptBody))]
[JsonSerializable(typeof(TestRejectBody))]
[JsonSerializable(typeof(StartBody))]
[JsonSerializable(typeof(ProgressBody))]
[JsonSerializable(typeof(StopBody))]
[JsonSerializable(typeof(ResultBody))]
[JsonSerializable(typeof(ResultAckBody))]
[JsonSerializable(typeof(PingBody))]
[JsonSerializable(typeof(ByeBody))]
[JsonSerializable(typeof(ErrorBody))]
[JsonSerializable(typeof(AddressAnnounceBody))]
[JsonSerializable(typeof(PeerStatusBody))]
[JsonSerializable(typeof(ReachabilityRequestBody))]
[JsonSerializable(typeof(ReachabilityReportBody))]
[JsonSerializable(typeof(MonitoringMinuteBody))]
[JsonSerializable(typeof(PairStartBody))]
[JsonSerializable(typeof(PairChallengeBody))]
[JsonSerializable(typeof(PairConfirmBody))]
[JsonSerializable(typeof(PairIdentityBody))]
[JsonSerializable(typeof(PairResultBody))]
[JsonSerializable(typeof(RequestedByDto))]
[JsonSerializable(typeof(BusyInfoDto))]
[JsonSerializable(typeof(ResponderCountsDto))]
[JsonSerializable(typeof(HostMetricsDto))]
[JsonSerializable(typeof(ProgressThroughputDto))]
[JsonSerializable(typeof(ProgressMtuDto))]
[JsonSerializable(typeof(ClockAnchorDto))]
[JsonSerializable(typeof(ResultResponderDto))]
[JsonSerializable(typeof(ResultMtuDto))]
[JsonSerializable(typeof(StreamStatsDto))]
[JsonSerializable(typeof(BadgeDto))]
[JsonSerializable(typeof(ClockStatusDto))]
[JsonSerializable(typeof(OutcomeDto))]
public sealed partial class ProtocolJsonContext : JsonSerializerContext;
