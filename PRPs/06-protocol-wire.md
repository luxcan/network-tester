---
id: 06-protocol-wire
title: Protocol — framing, messages, UDP probe codec, golden frames
status: done
depends_on: [02-domain-model]
milestone: mvp
confidence: 8/10
---

# PRP 06 — Protocol — framing, messages, UDP probe codec, golden frames

## 1. Goal

`NetworkTester.Protocol` holds the whole wire protocol v1 of `protocol.md` as pure, socket-free code: version and
capability strings, the 4-byte big-endian frame codec, the envelope, every control and pairing body as a
source-generated `System.Text.Json` contract (camelCase, unknown members ignored, `TestSpec` `$kind`
polymorphism), and the binary UDP probe layer (72-byte header codec, truncated HMAC-SHA256 probe/echo MACs,
session tokens, size limits) that allocates nothing per packet. Golden frames under
`tests/NetworkTester.Protocol.Tests/GoldenFrames/` freeze every message and probe byte for byte, and
parser-hardening tests prove a hostile frame is rejected cleanly. No sockets, no TLS, no CPace maths.

**Definition of done**
- [x] Every type in `contracts.md` § 4 exists at its listed path (except `GrantedDto`, see Contract gap 6), plus the supporting enums and DTOs in § 5 below, one public type per file.
- [x] `ProtocolJsonContext` registers every `*Body`/`*Dto`/`Envelope`; `ProtocolJsonContext_EveryBodyType_IsRegistered` passes.
- [x] `tests/NetworkTester.Protocol.Tests/GoldenFrames/` holds one `.bin` + `.json` per message type (25 frames, § 6) and `Probe_Echo_Small.bin`, `Probe_Echo_Large.bin`, `Probe_Mtu.bin`, `Probe_MtuAck.bin` with `.json` twins; every golden test passes.
- [x] `ProbeMac_KnownKeyAndHeader_MatchesVector` passes against frozen hex constants that were checked by hand once.
- [x] `ProbeHotPath_WriteMacReadVerify_AllocatesZeroBytes` passes in `-c Release`.
- [x] Every parser-hardening test of § 6 passes (truncated, oversized, zero length, mistyped, unknown fields, unknown `$kind`, negative/oversized arrays, out-of-order `$kind`).
- [x] `NetworkTester.Protocol` references only `NetworkTester.Domain` (no package beyond the BCL); no `System.Net.Sockets.Socket`/`SslStream` usage (architecture test).
- [x] The three CLAUDE.md validation commands pass.

## 2. Why

- Two devices — and later a Linux host — interoperate only if the bytes are fixed and OS-neutral (protocol.md
  preamble, FEATURES 2.7.10). Freezing them in golden files turns every accidental protocol change into a red test.
- A frame or a probe from the wire is hostile input (CLAUDE.md § Conventions). Hardening the parsers once, here,
  means PRPs 07–14 handle `JsonException`/`InvalidDataException`/`false` instead of each inventing checks.
- The probe path runs at up to 1,000 pps on dedicated threads with zero allocations per packet (CLAUDE.md §
  Measurement); the codec and MAC must be allocation-free before PRP 09 builds runners on them.
- Unblocks **07** (pairing bodies, `FrameCodec`, `Envelope`), **08** (every control body, `SessionToken`,
  `MessageSerializer`), **09/11** (`ProbeCodec`, `ProbeMac`, `ProbeLimits`, `ResultEncoding`), **10** (stream
  stats DTO), **12** (`ClockStatusDto`, `ClockAnchorDto`), **13** (`HostMetricsDto`).

## 3. Scope

**In scope**
- `ProtocolVersions`, `Capabilities`, `OsFeatures`, `ErrorCodes`, `MessageTypes`.
- `Envelope`, `FrameCodec`, `FrameTooLargeException`.
- `ProtocolJsonContext` and its converters, `MessageSerializer`, `SpecKinds`, `ResultEncoding`.
- All bodies of P-4.1 and P-7 and their nested DTOs and enums.
- `ProbeType`, `ProbeFlags`, `ProbeHeader`, `ProbeCodec`, `ProbeMac`, `SessionToken`, `ProbeLimits`.
- Golden frames + generator (opt-in), parser hardening tests, the zero-allocation test.

**Explicitly out of scope** (owner)
- TLS, `SslStream`, sockets, connection seq state, Ping/idle timers — **PRP 07** (`ControlConnection`) and **PRP 08**.
- CPace maths, computing `ya`/`yb`/tags — **PRP 07** (`CPaceSession`); Protocol only carries the bytes.
- Mapping bodies to Domain records (C-5) — **PRP 07/08** at the Engine boundary.
- Granting/clamping a `TestSpec` (`LimitPolicy`, `RunTestValidator`) — **PRP 02**; Protocol only checks structure.
- Probe sending/receiving, rate limiting, NAT rebind, session admission — **PRPs 08, 09, 11**.
- Fuzzing the parsers — **Phase 2** (P-14).
- The `TestSpec` hierarchy and its `[JsonPolymorphic]`/`[JsonDerivedType]` attributes — **PRP 02** owns the
  Domain records; this PRP verifies them (§ 4 G6) and asks PRP 02 to fix them if wrong.

## 4. Context

### Design references
| What | Where |
| --- | --- |
| Normative protocol (P-1…P-14) | `PRPs/ai_docs/protocol.md` — read all of it |
| Protocol types and files | `PRPs/ai_docs/contracts.md` § 4 |
| `TestSpec` hierarchy, `TestKind`, `RunId`, `HostMetricsSample`, `ClockStatusKind`, `TestRejectReason`, `PhaseKind`, `ProfileKind`, `RunState`, `TestDirection` | `contracts.md` § 3.1 (PRP 02) |
| Probe fields consumed by M-1, M-4, M-5, M-8 | `PRPs/ai_docs/measurement.md` |
| Review must-fixes on the wire: large DF probes (M1), responder receive times (S4), NAT rebind (S8) | `docs/reviews/latency-test-review.md` |

### Existing code to read first
| File | Why |
| --- | --- |
| `src/NetworkTester.Domain/Specs/*.cs` (PRP 02) | Exact property names/types of the four specs become the JSON field names |
| `src/NetworkTester.Domain/Runs/RunId.cs`, `HostMetrics/HostMetricsSample.cs`, `Clock/ClockStatusKind.cs` | Mirrored by DTOs |
| `Directory.Build.props` (PRP 00) | nullable + warnings as errors → `RespectNullableAnnotations` behaves as designed |

### Library / API notes
- BCL only: `System.Text.Json` (in the shared framework; no package), `System.Buffers.Binary.BinaryPrimitives`,
  `System.Security.Cryptography.IncrementalHash`, `CryptographicOperations.FixedTimeEquals`,
  `RandomNumberGenerator.Fill`, `System.Buffers.ArrayPool<byte>`.
- STJ source generation: `[JsonSourceGenerationOptions(...)]` + one `[JsonSerializable(typeof(T))]` per root type.
  .NET 9+ options used: `RespectNullableAnnotations`, `RespectRequiredConstructorParameters`,
  `AllowOutOfOrderMetadataProperties`. `JsonStringEnumConverter<TEnum>(JsonNamingPolicy, bool allowIntegerValues)`.
- `Stream.ReadExactlyAsync` / `ReadAtLeastAsync(buffer, min, throwOnEndOfStream: false)` (.NET 7+).

### Known gotchas
| # | What bites | Fix |
| --- | --- | --- |
| G1 | `JsonStringEnumConverter` ignores `PropertyNamingPolicy`: enums come out PascalCase (`"LimitExceeded"`), but P-3 wants camelCase (`"limitExceeded"`). `JsonSourceGenerationOptions.UseStringEnumConverter` has the same problem. | `internal sealed class CamelCaseEnumConverter<TEnum>() : JsonStringEnumConverter<TEnum>(JsonNamingPolicy.CamelCase, allowIntegerValues: false)` — parameterless, so it can sit in `JsonSourceGenerationOptions.Converters`, one closed type per wire enum. `allowIntegerValues: false` rejects `"reason": 3`. |
| G2 | `JsonNamingPolicy.CamelCase` turns `IPv4` into `iPv4`. | Ask PRP 02 to put `[JsonStringEnumMemberName("ipv4")]` / `("ipv6")` on its address-family enum members (.NET 9 attribute, honoured by `JsonStringEnumConverter` and source-gen); golden `TestRequest_PathMtu` pins `"ipv4"`. |
| G3 | STJ writes `Guid` lower case; P-3 requires upper-case GUID text. | `UpperCaseGuidJsonConverter` (writes `ToString("D").ToUpperInvariant()`, reads case-insensitively) and `RunIdJsonConverter`; both registered in the context. |
| G4 | STJ writes `DateTimeOffset` as `…+00:00`, P-3 wants `…Z`; `TimeSpan` as `"00:00:30"`, which is neither ns nor ISO. | `UtcDateTimeOffsetJsonConverter` (write `UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ss.fffffffZ", Invariant)`, read any offset → UTC) and `TimeSpanNanosecondsJsonConverter` (int64 ns = ticks × 100; overflow → `JsonException`). Contract gap 3. |
| G5 | Polymorphic `$kind` must be the **first** property for STJ unless told otherwise; a Linux peer (Later) or a reordered writer breaks it. | `AllowOutOfOrderMetadataProperties = true`. Test `Unwrap_TestRequestWithKindLast_StillDeserialises`. |
| G6 | An unknown `$kind` throws `JsonException`, which would become `Error{BadMessage}` + close — but P-4.1 wants `TestReject{unknownKind}` and the connection kept. | `MessageSerializer.TryReadSpecKind(Envelope, out string?)` reads `body.spec.$kind` from the `JsonElement` **before** `Unwrap`; the responder rejects unknown kinds with `SpecKinds.IsKnown`. |
| G7 | Source-gen `GetTypeInfo(typeof(T))` returns null for an unregistered type → `NotSupportedException` at run time, only on the first message of that type. | `ProtocolJsonContext_EveryBodyType_IsRegistered` reflects over every public `*Body`/`*Dto`. |
| G8 | A missing non-nullable member silently becomes `null`/`0` without `RespectNullableAnnotations`/`RespectRequiredConstructorParameters`. | Both `true`; optional members are nullable ctor parameters with `= null` defaults. Test `Unwrap_MissingRequiredMember_Throws`. |
| G9 | `SslStream.WriteAsync` called twice (header, then body) makes two TLS records and doubles small-frame overhead. | `FrameCodec.WriteAsync` writes length + payload from ONE pooled buffer in ONE `WriteAsync`. |
| G10 | `JsonElement` taken from a document over a pooled buffer is invalid once the buffer is returned. | Deserialise `Envelope` with STJ (its `JsonElement` converter copies via `JsonElement.ParseValue`), then return the buffer. Test `FrameCodec_ReadAsync_BodySurvivesBufferReuse`. |
| G11 | P-4.1's "one `Result` per hour of samples" does **not** fit the 64 KiB frame: 1 h at 50 pps is 180,000 probes ≈ 22 KB of bitmap + ≈ 400 KB of receive-time varints. | Chunk by probe count: `ResultBody.MaxProbesPerChunk = 8_192` — the ONE constant (PRP 09 uses it, no second codec). Worst case 8,192 × 5-byte varints (≈ 1 s deltas) × 4/3 base64 ≈ 55 KB + 1 KB bitmap < 64 KiB; 10,000 would be ≈ 67 KB and overflow. Rule written once in protocol.md P-4.1. Contract gap 2. |
| G12 | P-4.1 encodes receive times as **unsigned** LEB128 deltas "from the first": a reordered probe received before the first gives a negative delta. | `ResultEncoding` uses ZigZag-signed LEB128 deltas from the **previous** value. Contract gap 2. |
| G13 | `IncrementalHash.GetHashAndReset(Span<byte>)` needs a 32-byte destination even though we keep 8. An `IncrementalHash` is **not thread-safe**. | `stackalloc byte[32]`, copy 8. One `ProbeMac` per thread (send thread, receive thread) — documented on the type. If the zero-allocation test shows `IncrementalHash` allocates on this OS build, switch to the static `HMACSHA256.HashData(key, source, destination)` and record it in *Deviations* (verify in test). |
| G14 | A record's generated `ToString()` prints every member — a `SessionToken`, MAC key or pairing tag would reach a log. | `SessionToken.ToString()` returns `"SessionToken(redacted)"`; `TestAcceptBody`, `PairStartBody`, `PairChallengeBody`, `PairConfirmBody` override `PrintMembers` to omit `sessionToken`/`macKey`/`ya`/`yb`/`tagA`/`tagB`. Test `ToString_SecretBearingBodies_NeverContainSecretBytes`. |
| G15 | MtuAck puts the received size (uint32) at bytes 32..36 — the high half of the `SendNs` int64. | `ProbeHeader.MtuAckReceivedBytes => (uint)((ulong)SendNs >> 32)`; `ProbeCodec.WriteMtuAck` writes it with `WriteUInt32BigEndian` at offset 32 and zeroes 36..56. |
| G16 | Golden tests read files from the build output, regeneration must write to the **source** folder. | `<None Include="GoldenFrames\**" CopyToOutputDirectory="PreserveNewest" />`; the opt-in regenerator finds the source folder from `[CallerFilePath]`. |

```
# NOT problems — checked, do not defend against them:
#   - STJ's default encoder escapes '+' in base64 and non-ASCII in names (↔). Valid JSON, any peer decodes it,
#     and the goldens pin it. Do NOT switch to UnsafeRelaxedJsonEscaping.
#   - Unknown JSON members are skipped by default (JsonUnmappedMemberHandling.Skip) — just keep that default.
#   - Source-gen handles positional records with primary constructors; no [JsonConstructor] needed.
```

## 5. Implementation blueprint

### Data model / contracts

```csharp
namespace NetworkTester.Protocol;
public static class ProtocolVersions
{
    public const int Min = 1;
    public const int Max = 1;
    public static int? Choose(int peerMin, int peerMax);   // highest common version, or null (→ Error{UnsupportedVersion, detail "1..1"})
    public static string RangeText => $"{Min}..{Max}";
}
public static class Capabilities   // P-6
{
    public const string UdpEcho = "udp-echo-v1", TcpConnect = "tcp-connect-v1", TcpThroughput = "tcp-tput-v1",
        PathMtu = "path-mtu-v1", HostMetrics = "host-metrics-v1", Clock = "clock-v1", PeerLink = "peer-link-v1",
        Reachability = "reachability-v1";
    public static IReadOnlyList<string> All { get; }
    public static string For(TestKind kind);           // UdpEcho → "udp-echo-v1" …
}
public static class OsFeatures { public const string Tls13 = "tls13", TcpInfoV1 = "tcp-info-v1", IpRecvTtl = "ip-recvttl", IpRecvTos = "ip-recvtos", Uso = "uso", HiresTimer = "hires-timer"; }
public static class ErrorCodes  // P-10 (BadFrame is never sent; listed for logs)
{
    public const string UnsupportedType = "UnsupportedType", UnsupportedVersion = "UnsupportedVersion", BadMessage = "BadMessage",
        BadFrame = "BadFrame", PairingClosed = "PairingClosed", PairingExpired = "PairingExpired", PairingBusy = "PairingBusy",
        WrongCode = "WrongCode", IdentityMismatch = "IdentityMismatch", RunUnknown = "RunUnknown", NotArmed = "NotArmed", Internal = "Internal";
}
```

```csharp
namespace NetworkTester.Protocol.Framing;
public sealed record Envelope(string Type, int V, RunId? RunId, long Seq, JsonElement Body);
public sealed class FrameTooLargeException(int length) : IOException($"Frame length {length} is outside 1..65536.") { public int Length { get; } = length; }
public static class FrameCodec
{
    public const int MaxFrameBytes = 65_536;
    public static ValueTask WriteAsync(Stream stream, Envelope envelope, CancellationToken ct);  // FrameTooLargeException BEFORE writing anything if > max
    public static ValueTask<Envelope?> ReadAsync(Stream stream, CancellationToken ct);         // null = clean EOF at a frame boundary;
        // EndOfStreamException = EOF inside a frame; FrameTooLargeException = 0 or > max; JsonException / InvalidDataException = bad envelope
    public static void EnsureSeqIncreasing(long previousSeq, long seq);                       // InvalidDataException unless seq > previousSeq (P-3); state lives in ControlConnection (PRP 07)
}
```

```csharp
namespace NetworkTester.Protocol.Messages;
public static class MessageTypes   // P-4 — every `type` string
{
    public const string Hello = "Hello", HelloAck = "HelloAck", PairStart = "PairStart", PairChallenge = "PairChallenge",
        PairConfirm = "PairConfirm", PairIdentity = "PairIdentity", PairResult = "PairResult", TestRequest = "TestRequest",
        TestAccept = "TestAccept", TestReject = "TestReject", Start = "Start", Progress = "Progress", Stop = "Stop",
        Result = "Result", ResultAck = "ResultAck", Ping = "Ping", Bye = "Bye", AddressAnnounce = "AddressAnnounce",
        PeerStatus = "PeerStatus", ReachabilityRequest = "ReachabilityRequest", ReachabilityReport = "ReachabilityReport", Error = "Error";
    public static bool IsKnown(string type);
}

// Wire enums (camelCase on the wire via G1) — one file each, Contract gap 5
public enum HelloPurpose { Pair, Test, PeerLink, Reachability }
public enum StopReason { User, AppClosing, Error, DeadMan }
public enum ByeReason { AppClosing, Revoked, Idle, Done }
public enum ReachabilityResult { Ok, Refused, TimedOut, NoAnswer }

// Bodies — fields exactly P-4.1; required first, optional last (= null). Guid = UPPER text, byte[] = base64.
public sealed record HelloBody(int MinVersion, int MaxVersion, string AppVersion, Guid DeviceId, string DeviceName,
    string Hostname, HelloPurpose Purpose, byte[] Nonce, long StopwatchFrequency, string OsBuild,
    IReadOnlyList<string> OsFeatures, IReadOnlyList<string> Capabilities, string UserName, string AdvertisedAddress,
    int ControlPort, int DataPort, int? UtcOffsetMinutes = null);                              // UtcOffsetMinutes: Contract gap 4
public sealed record HelloAckBody(int ChosenVersion, string AppVersion, Guid DeviceId, string DeviceName, string Hostname,
    byte[] Nonce, long StopwatchFrequency, string OsBuild, IReadOnlyList<string> OsFeatures, IReadOnlyList<string> Capabilities,
    string ObservedSourceAddress, ClockStatusDto Clock, int? UtcOffsetMinutes = null);
public sealed record TestRequestBody(PhaseKind Phase, TestSpec Spec, ProfileKind Profile, RequestedByDto RequestedBy,
    bool Preflight, DateTimeOffset RunStartedUtc);
public sealed record TestAcceptBody(byte[] SessionToken, byte[] MacKey, TestSpec Granted, IReadOnlyList<string> GrantReasons,
    long ExpiresAfterMs, bool Heavy);                                                          // token/key empty only when the request was a preflight
public sealed record TestRejectBody(TestRejectReason Reason, string Detail, BusyInfoDto? Busy = null);
public sealed record StartBody;
public sealed record ProgressBody(int Second, ResponderCountsDto? Responder = null, HostMetricsDto? Host = null,
    ProgressThroughputDto? Throughput = null, ProgressMtuDto? Mtu = null, ClockAnchorDto? ClockAnchor = null);   // ClockAnchor: Contract gap 1
public sealed record StopBody(StopReason Reason, string AtDevice, string? By = null);
public sealed record ResultBody(TestKind Test, ResultResponderDto Responder, IReadOnlyList<BadgeDto> Badges,
    IReadOnlyList<StreamStatsDto>? TcpStreams = null, ResultMtuDto? Mtu = null, HostMetricsDto? HostSummary = null,
    int? Chunk = null, bool? Last = null)
{
    public const int MaxProbesPerChunk = 8_192;                                                // G11
}
public sealed record ResultAckBody(OutcomeDto Outcome);
public sealed record PingBody(bool Reply);
public sealed record ByeBody(ByeReason Reason);
public sealed record ErrorBody(string Code, string? Detail = null, int? TriesLeft = null);
public sealed record AddressAnnounceBody(string Address);
public sealed record PeerStatusBody(ClockStatusDto Clock, string AppVersion, bool Monitoring, BusyInfoDto? Busy = null);
public sealed record ReachabilityRequestBody(int ControlPort, int DataPort);
public sealed record ReachabilityReportBody(ReachabilityResult Control, ReachabilityResult DataTcp, ReachabilityResult DataUdp, DateTimeOffset CheckedUtc);

// Nested DTOs
public sealed record RequestedByDto(string UserName, string DeviceName);                     // Contract gap 5
public sealed record BusyInfoDto(string UserName, string FromDevice, DateTimeOffset UntilUtc);
public sealed record ResponderCountsDto(long Received, uint HighestSeq, long Duplicates, long DroppedBadMac,
    long DroppedRateLimited, bool Busy, bool CpuShort);
public sealed record HostMetricsDto(long UtcTicks, double CpuTotalPct, double BusiestCorePct, double OwnCpuPct, string NicName,
    long NicSpeedBps, bool? FullDuplex, double InBps, double OutBps, double OtherTrafficBps, long NicErrors, long NicDiscards,
    long UdpReceiveDrops, double TcpRetransmitPct, ConnectionKind Connection, int? WifiSignalPct, bool VpnAdapterInPath,
    string ClockText);                                                                          // mirrors HostMetricsSample field for field; PRP 13 keeps them in step
public sealed record ProgressThroughputDto(TestDirection Direction, long ReceivedBytes, IReadOnlyList<long> StreamBytes);
public sealed record ProgressMtuDto(TestDirection Direction, int SizeBytes, bool Acked);
public sealed record ClockAnchorDto(long WallUtcNs, long MonotonicNs);                        // ns since 1970-01-01 UTC / sender's monotonic ns, read at the same instant
public sealed record ResultResponderDto(long Received, byte[] ReceivedBitmap, byte[] ReceiveTimesNs, uint FirstSeq,
    int? TtlSeen = null, int? TosSeen = null);
public sealed record ResultMtuDto(int PathMtuBytes, int? LocalPmtuCacheBytes = null, bool? FragmentsPass = null, bool? IcmpSeen = null);
public sealed record StreamStatsDto(int Stream, long RttUs, long RetransmittedBytes, long BytesSent, long CwndBytes, string CongestionControl);
public sealed record BadgeDto(string Kind, Level Level, string Text);                         // Level is PRP 02 (Domain.Badges); camelCase "green"|"amber"|"red" on the wire, as before
public sealed record ClockStatusDto(ClockStatusKind Kind, double? BoundMs = null, string? Reason = null,
    double? OwnOffsetMs = null, double? OwnBoundMs = null, DateTimeOffset? OwnCheckedUtc = null);   // own SNTP check for the peer cross-check (PRP 12)
public sealed record OutcomeDto(RunState State, bool Partial, string? Reason = null, string? StoppedBy = null);
```

```csharp
namespace NetworkTester.Protocol.Messages.Pairing;   // P-7
public enum DialBackResult { Ok, Failed, Skipped }
public enum PairCanDial { Both, ClientToServer }
public sealed record PairStartBody(byte[] Ya, byte[] AdA);                       // ya 32 B, adA ≤ 64 B
public sealed record PairChallengeBody(byte[] Yb, byte[] AdB, byte[] TagB);      // yb 32 B, tagB 64 B
public sealed record PairConfirmBody(byte[] TagA);                               // 64 B
public sealed record PairIdentityBody(Guid DeviceId, string DeviceName, string Hostname, string AppVersion,
    string AdvertisedAddress, int ControlPort, int DataPort, byte[] CertificateDer);            // DER ≤ 8 KiB
public sealed record PairResultBody(DialBackResult DialBack, string ObservedSourceAddress, bool ViaNat, PairCanDial CanDial);
```

```csharp
namespace NetworkTester.Protocol.Serialization;
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    NumberHandling = JsonNumberHandling.Strict,
    RespectNullableAnnotations = true,
    RespectRequiredConstructorParameters = true,
    AllowOutOfOrderMetadataProperties = true,
    MaxDepth = 16,
    Converters = [typeof(UpperCaseGuidJsonConverter), typeof(RunIdJsonConverter), typeof(UtcDateTimeOffsetJsonConverter),
                  typeof(TimeSpanNanosecondsJsonConverter), typeof(CamelCaseEnumConverter<TestKind>), /* … one per wire enum … */])]
[JsonSerializable(typeof(Envelope))]
[JsonSerializable(typeof(HelloBody))] /* … every body … */
public sealed partial class ProtocolJsonContext : JsonSerializerContext;

public static class MessageSerializer
{
    public static Envelope Wrap<T>(string type, T body, RunId? runId, long seq);   // SerializeToElement with the context's JsonTypeInfo<T>
    public static T Unwrap<T>(Envelope envelope);                                  // JsonException (shape) or InvalidDataException (BodyValidator: sizes, ranges)
    public static bool TryReadSpecKind(Envelope envelope, out string? kind);       // G6 — reads body.spec.$kind without deserialising
}
public static class SpecKinds   // the $kind values of PRP 02's [JsonDerivedType]s
{
    public const string UdpEcho = "udpEcho", TcpConnect = "tcpConnect", TcpThroughput = "tcpThroughput", PathMtu = "pathMtu";
    public static bool IsKnown(string? kind);
}
public static class ResultEncoding   // P-4.1 Result.responder bytes (Contract gap 2)
{
    public static void SetReceived(Span<byte> bitmap, int index);            // bit i, LSB-first within each byte
    public static bool IsReceived(ReadOnlySpan<byte> bitmap, int index);
    public static int BitmapLength(int probeCount);                          // ceil(n / 8)
    public static byte[] EncodeReceiveTimes(ReadOnlySpan<long> receiveNs);   // ZigZag LEB128 of value[i] − value[i−1], value[−1] = 0
    public static long[] DecodeReceiveTimes(ReadOnlySpan<byte> encoded, int expectedCount); // InvalidDataException on overrun, truncation, > 10-byte varint
}
// internal: CamelCaseEnumConverter<TEnum>, UpperCaseGuidJsonConverter, RunIdJsonConverter, UtcDateTimeOffsetJsonConverter,
//           TimeSpanNanosecondsJsonConverter, BodyValidator
```

`BodyValidator` (internal, called by `Unwrap`) — limits, each violation `InvalidDataException(<json field name>)`:

| Field(s) | Rule |
| --- | --- |
| `nonce` | 16 B · `sessionToken` 16 B or 0 B (preflight) · `macKey` 32 B or 0 B · `ya`/`yb` 32 B · `tagA`/`tagB` 64 B · `adA`/`adB` 1–64 B · `certificateDer` 1–8,192 B |
| ports | 1–65,535 · versions ≥ 1 and `minVersion ≤ maxVersion` · `seq` ≥ 1 · `second` ≥ 0 · `chunk` ≥ 0 |
| strings | names, hostnames, addresses, user names, app version, OS build, capability/feature strings ≤ 256 chars, non-empty where required; `detail`, `reason`, grant reasons, badge text ≤ 1,024 |
| lists | `osFeatures`/`capabilities` ≤ 64 · `grantReasons` ≤ 16 · `badges` ≤ 32 · `tcpStreams`/`streamBytes` ≤ 16 |
| `level` | one of `green`, `amber`, `red` |
| `receivedBitmap` | ≤ `BitmapLength(MaxProbesPerChunk)` B · `receiveTimesNs` ≤ 10 × `MaxProbesPerChunk` B |

Semantic limits (rates, durations, link speed) are **not** checked here — `LimitPolicy`/`RunTestValidator` (PRP 02)
do that at the Engine boundary.

```csharp
namespace NetworkTester.Protocol.Probes;
public enum ProbeType : byte { Echo = 1, Mtu = 2, MtuAck = 3 }
[Flags] public enum ProbeFlags : byte { None = 0, IsReply = 1, Large = 2, Warmup = 4, NoDf = 8 }

public readonly struct SessionToken : IEquatable<SessionToken>      // two ulongs: no array, no allocation
{
    public const int Length = 16;
    public static SessionToken NewRandom();                          // RandomNumberGenerator.Fill(stackalloc byte[16])
    public static SessionToken FromBytes(ReadOnlySpan<byte> bytes);  // ArgumentException unless 16
    public void WriteTo(Span<byte> destination);
    public byte[] ToArray();                                         // control path only (TestAcceptBody)
    public bool IsEmpty { get; }
    public bool Equals(SessionToken other);                          // ((a ^ o.a) | (b ^ o.b)) == 0 — no early exit
    public override int GetHashCode();
    public override string ToString() => "SessionToken(redacted)";   // G14
}

public readonly record struct ProbeHeader(ProbeFlags Flags, ProbeType Type, SessionToken Token, uint Seq, byte Ttl, byte Tos,
    long SendNs, long TurnaroundNs, long ResponderReceiveNs, ulong ProbeMac, ulong EchoMac)
{
    public uint MtuAckReceivedBytes => (uint)((ulong)SendNs >> 32);  // G15
}

public static class ProbeCodec   // P-8, all big-endian
{
    public const int HeaderLength = 72;
    public const int OffsetMagic = 0, OffsetVersion = 4, OffsetFlags = 5, OffsetType = 6, OffsetReserved7 = 7, OffsetToken = 8,
        OffsetSeq = 24, OffsetTtl = 28, OffsetTos = 29, OffsetReserved30 = 30, OffsetSendNs = 32, OffsetTurnaroundNs = 40,
        OffsetResponderReceiveNs = 48, OffsetProbeMac = 56, OffsetEchoMac = 64, OffsetPadding = 72;
    public const byte Version = 1;
    public const byte NotAvailable = 0xFF;                                 // TTL/TOS unknown
    public static ReadOnlySpan<byte> Magic => "NTE1"u8;
    public static void Write(Span<byte> destination, in ProbeHeader header);   // writes [0..72); padding untouched; ArgumentException if < 72
    public static bool TryRead(ReadOnlySpan<byte> source, out ProbeHeader header); // false: < 72, magic, version, type ∉ 1..3, byte 7 ≠ 0
    public static bool TryPeek(ReadOnlySpan<byte> source, out ProbeType type, out SessionToken token); // P-12.2's cheap first checks only
    public static void WriteReply(Span<byte> packet, byte ttl, byte tos, long turnaroundNs, long responderReceiveNs); // in place: IsReply, 28..30, 40..56
    public static void WriteMtuAck(Span<byte> destination, SessionToken token, uint seq, uint receivedPayloadBytes, ulong ackedProbeMac); // 72 B, type 3
}

public sealed class ProbeMac : IDisposable   // NOT thread-safe: one instance per send/receive thread (G13)
{
    public const int KeyLength = 32, MacLength = 8;
    public ProbeMac(ReadOnlySpan<byte> key);                    // ArgumentException unless 32 B; key copied into IncrementalHash only
    public ulong ComputeProbeMac(ReadOnlySpan<byte> packet);    // HMAC over [0..56) with byte 5 bit 0, [28..32), [40..56) zeroed (stackalloc copy)
    public ulong ComputeEchoMac(ReadOnlySpan<byte> packet);     // HMAC over [0..64) as sent by the replier
    public void WriteProbeMac(Span<byte> packet);               // → [56..64)
    public void WriteEchoMac(Span<byte> packet);                // → [64..72)
    public bool VerifyProbeMac(ReadOnlySpan<byte> packet);      // CryptographicOperations.FixedTimeEquals on 8 B
    public bool VerifyEchoMac(ReadOnlySpan<byte> packet);
    public void Dispose();
}

public static class ProbeLimits   // P-8.2
{
    public const int HeaderBytes = 72, LargeProbeBytes = 1_300, MtuAckBytes = 72;
    public const int EchoMaxIPv4 = 1_472, EchoMaxIPv6 = 1_452;
    public const int MtuMinIPv4 = 548, MtuMaxIPv4 = 8_972, MtuMinIPv6 = 1_232, MtuMaxIPv6 = 8_952;
    public const int UdpHeaderBytes = 8, IPv4HeaderBytes = 20, IPv6HeaderBytes = 40;
    public static bool IsValidLength(ProbeType type, AddressFamily family, int udpPayloadLength);  // System.Net.Sockets.AddressFamily (enum only)
    public static int OnWireBytes(int udpPayloadLength, AddressFamily family);                    // + 8 + 20/40
    public static int LargeProbeFor(AddressFamily family);                                        // min(1,300, family max)
}
```

MtuAck rule (protocol clarification, Contract gap 7): bytes 56..64 of an MtuAck carry the **probe MAC of the
`Mtu` probe it acknowledges**, so its echo MAC over `[0..64)` binds the ack to that exact probe.

### Task list — in order

1. **MODIFY** `src/NetworkTester.Protocol/NetworkTester.Protocol.csproj` — confirm only `ProjectReference` to Domain; add `InternalsVisibleTo NetworkTester.Protocol.Tests`.
2. **CREATE** root files: `ProtocolVersions.cs`, `Capabilities.cs`, `OsFeatures.cs`, `ErrorCodes.cs`.
3. **CREATE** `Framing/Envelope.cs`, `Framing/FrameTooLargeException.cs`.
4. **CREATE** `Messages/MessageTypes.cs`, the four wire enums, every body and DTO (one file each), `Messages/Pairing/*` (5 bodies + 2 enums). Override `PrintMembers` on the four secret-bearing bodies (G14).
5. **CREATE** `Serialization/` converters (internal, one file each), `ProtocolJsonContext.cs`, `BodyValidator.cs` (internal), `MessageSerializer.cs`, `SpecKinds.cs`, `ResultEncoding.cs`.
6. **CREATE** `Framing/FrameCodec.cs` (pseudocode below).
7. **CREATE** `Probes/ProbeType.cs`, `ProbeFlags.cs`, `SessionToken.cs`, `ProbeHeader.cs`, `ProbeLimits.cs`, `ProbeCodec.cs`, `ProbeMac.cs`.
8. **VERIFY** PRP 02's `TestSpec` carries `[JsonPolymorphic(TypeDiscriminatorPropertyName = "$kind", UnknownDerivedTypeHandling = JsonUnknownDerivedTypeHandling.FailSerialization)]` and `[JsonDerivedType(typeof(UdpEchoSpec), "udpEcho")]` … for all four, and the address-family enum names (G2). If not, fix them in PRP 02's files and record a *Deviation* in both PRPs.
9. **MODIFY** `tests/NetworkTester.Protocol.Tests/NetworkTester.Protocol.Tests.csproj` — `<None Include="GoldenFrames\**" CopyToOutputDirectory="PreserveNewest" />`.
10. **CREATE** `tests/NetworkTester.Protocol.Tests/Support/GoldenValues.cs` (the fixed GUIDs/nonces/tokens/keys/padding), `GoldenFrameFiles.cs` (load from output; source path from `[CallerFilePath]`), `GoldenFrameRegenerator.cs` (`[Fact(Skip = "Regenerates golden frames — a protocol change; un-skip locally only")]`).
11. **RUN** the regenerator once locally (un-skip, run, re-skip). Review every `.json` twin by hand against P-4.1/P-8. Compute the `ProbeMac` vector independently with `HMACSHA256.HashData` in a scratch check, compare, then paste the two 8-byte hex constants into `ProbeMacTests` and freeze them.
12. **CREATE** the tests of § 6. Run the validation loop.

### Pseudocode for the non-obvious parts

```csharp
// FrameCodec.WriteAsync
byte[] json = JsonSerializer.SerializeToUtf8Bytes(envelope, ProtocolJsonContext.Default.Envelope);
if (json.Length is 0 or > MaxFrameBytes) throw new FrameTooLargeException(json.Length);
byte[] buf = ArrayPool<byte>.Shared.Rent(4 + json.Length);
try { BinaryPrimitives.WriteUInt32BigEndian(buf, (uint)json.Length); json.CopyTo(buf, 4);
      await stream.WriteAsync(buf.AsMemory(0, 4 + json.Length), ct); }            // ONE write (G9)
finally { ArrayPool<byte>.Shared.Return(buf); }

// FrameCodec.ReadAsync
byte[] head = new byte[4];                                                          // or pooled
int got = await stream.ReadAtLeastAsync(head, 4, throwOnEndOfStream: false, ct);
if (got == 0) return null;                                                          // clean close between frames
if (got < 4) throw new EndOfStreamException();
uint len = BinaryPrimitives.ReadUInt32BigEndian(head);
if (len is 0 or > MaxFrameBytes) throw new FrameTooLargeException((int)Math.Min(len, int.MaxValue));  // caller closes; never Error{BadFrame} (P-3)
byte[] body = ArrayPool<byte>.Shared.Rent((int)len);
try { await stream.ReadExactlyAsync(body.AsMemory(0, (int)len), ct);
      var env = JsonSerializer.Deserialize(body.AsSpan(0, (int)len), ProtocolJsonContext.Default.Envelope)
                ?? throw new InvalidDataException("envelope");
      ValidateEnvelope(env);   // type 1..64 chars, v ≥ 1, seq ≥ 1, body is a JSON object
      return env; }                                                                 // JsonElement already copied (G10)
finally { ArrayPool<byte>.Shared.Return(body); }

// Receiving side, for PRP 07/08 (documented in the XML doc of MessageSerializer):
//   !MessageTypes.IsKnown(env.Type)            → reply Error{UnsupportedType, detail: type}, keep connection
//   env.Type == TestRequest && TryReadSpecKind → !SpecKinds.IsKnown(kind) → TestReject{unknownKind}, keep connection
//   Unwrap<T> throws JsonException / InvalidDataException → Error{BadMessage}, close

// ProbeMac.ComputeProbeMac
Span<byte> masked = stackalloc byte[56];
packet[..56].CopyTo(masked);
masked[5] &= unchecked((byte)~(byte)ProbeFlags.IsReply);
masked[28..32].Clear(); masked[40..56].Clear();
_hmac.AppendData(masked);
Span<byte> full = stackalloc byte[32];
_hmac.GetHashAndReset(full);
return BinaryPrimitives.ReadUInt64BigEndian(full);     // first 8 bytes, as written on the wire

// ResultEncoding.EncodeReceiveTimes: prev = 0; foreach v: d = v − prev; z = (ulong)((d << 1) ^ (d >> 63)); LEB128(z); prev = v.
```

### Integration points
| Concern | Change |
| --- | --- |
| DI | none — all static/value types; `ProbeMac` is created per session per thread by PRP 09/11 |
| Engine (PRP 07/08) | `ControlConnection` keeps `lastSeqIn`/`lastSeqOut` and calls `FrameCodec.EnsureSeqIncreasing`; maps bodies ↔ Domain (C-5) |
| Domain (PRP 02) | `TestSpec` polymorphism attributes and enum member names (task 8) |
| Golden files | `tests/NetworkTester.Protocol.Tests/GoldenFrames/*.bin` + `*.json`; regenerating one = protocol change needing a version decision (P-14) |

## 6. Validation loop

### Level 1 — build & style
```bash
dotnet build NetworkTester.sln -warnaserror
dotnet format NetworkTester.sln --verify-no-changes
```

### Level 2 — unit tests (`tests/NetworkTester.Protocol.Tests`)

Golden values (P-14): device GUIDs `11111111-1111-1111-1111-111111111111` / `22222222-2222-2222-2222-222222222222`,
run id `0F8FAD5B-D9CB-469F-A165-70867728950E`, nonces 16 × `0x11` / 16 × `0x22`, session token 16 × `0x33`, MAC key
`00 01 … 1F`, CPace bytes 32/64 × `0x44`, certificate 64 × `0x55`, padding `0xA5`, times `2026-01-02T03:04:05Z`,
names `HQ` / `Branch-02`, user `a.lee`, addresses `hq.example.lan` / `10.20.0.5`, ports 47200/47201.

Golden frames (one `.bin` + `.json` each, 25): `Hello`, `HelloAck`, `PairStart`, `PairChallenge`, `PairConfirm`,
`PairIdentity`, `PairResult`, `TestRequest_UdpEcho`, `TestRequest_TcpConnect`, `TestRequest_TcpThroughput`,
`TestRequest_PathMtu`, `TestAccept`, `TestReject_Busy`, `Start`, `Progress`, `Stop`, `Result`, `ResultAck`, `Ping`,
`Bye`, `Error_WrongCode`, `AddressAnnounce`, `PeerStatus`, `ReachabilityRequest`, `ReachabilityReport`.

| Test | Asserts |
| --- | --- |
| `FrameCodec_GoldenHello_RoundTripsByteForByte` | read `.bin` → `Envelope` → write → identical bytes |
| `MessageSerializer_EveryType_MatchesGolden` (Theory over the 25) | `Wrap` of the golden value + `WriteAsync` equals the `.bin`; `Unwrap` of the `.bin` equals the value (`BeEquivalentTo`) |
| `ProbeCodec_GoldenEcho_DecodesAllOffsets` | every field of `Probe_Echo_Small.bin` at P-8's offsets; padding all `0xA5` |
| `ProbeCodec_GoldenLargeMtuAndMtuAck_RoundTrip` | the other three probe goldens; `MtuAckReceivedBytes` correct (G15) |
| `ProbeMac_KnownKeyAndHeader_MatchesVector` | frozen probe MAC and echo MAC hex for key `00..1F` and the golden header |
| `ProbeMac_ProbeMac_IgnoresResponderWrittenFields` | changing bytes 5 bit 0, 28..32, 40..56 leaves the probe MAC unchanged; changing seq changes it |
| `ProbeMac_EchoMac_CoversProbeMacButNotPadding` | flipping byte 60 fails echo verify; flipping byte 80 does not |
| `ProbeMac_VerifyWrongKey_ReturnsFalse` | — |
| `ProbeHotPath_WriteMacReadVerify_AllocatesZeroBytes` | after 1,000 warm-up iterations, `GC.GetAllocatedBytesForCurrentThread()` delta over 10,000 iterations of Write → WriteProbeMac → TryRead → VerifyProbeMac → WriteReply → WriteEchoMac → VerifyEchoMac is 0 (Release) |
| `SessionToken_EqualsAndHash_ByValue_ToStringRedacted` | — |
| `ProbeCodec_TryRead_ShortBadMagicBadVersionBadTypeReservedSet_ReturnsFalse` (Theory) | each malformed variant → false |
| `ProbeLimits_IsValidLength_FamilyBoundaries` (Theory) | 71/72/1472/1473 v4, 1452/1453 v6, MTU 547/548/8972/8973 … |
| `ProtocolVersions_Choose_HighestCommonOrNull` | (1,1)→1, (2,3)→null |
| `ProtocolJsonContext_EveryBodyType_IsRegistered` | reflection over public `*Body`/`*Dto` types: `GetTypeInfo` non-null (G7) |
| `Json_Enums_AreCamelCaseStrings` | `"reason":"limitExceeded"`, `"purpose":"peerLink"`, `"kind":"outOfSync"`; integer enum value → `JsonException` (G1) |
| `Json_Guids_AreUpperCase_AndReadEitherCase` | (G3) |
| `Json_Times_AreIsoZ_AndDurationsAreNanoseconds` | (G4) |
| `Json_NullOptionalMembers_AreOmitted` | no `"busy":null` |
| `Unwrap_UnknownMembers_AreIgnored` | extra `"futureField": {...}` at every level → still deserialises |
| `Unwrap_MissingRequiredMember_Throws` | missing `deviceId` → `JsonException` (G8) |
| `Unwrap_WrongTypeForField_Throws` (Theory) | `"controlPort":"47200"`, `"preflight":1`, `"nonce":123` → `JsonException` |
| `Unwrap_OversizedFields_ThrowInvalidData` (Theory over the `BodyValidator` table) | each limit + 1 → `InvalidDataException` naming the field |
| `Unwrap_NegativeOrOversizedArrays_ThrowInvalidData` | 17 `streamBytes`, 65 capabilities, bitmap over the chunk maximum |
| `Unwrap_TestRequestWithKindLast_StillDeserialises` | `$kind` after other members (G5) |
| `TryReadSpecKind_UnknownKind_ReturnsKindAndIsKnownFalse` | `"$kind":"udpFixedRate"` → kind returned, `SpecKinds.IsKnown` false, `Unwrap` not needed (G6) |
| `FrameCodec_ReadAsync_ZeroLength_ThrowsFrameTooLarge` | — |
| `FrameCodec_ReadAsync_LengthAboveLimit_ThrowsBeforeReadingBody` | stream with header 65,537 and no body → throws, does not hang |
| `FrameCodec_WriteAsync_EnvelopeOverLimit_ThrowsAndWritesNothing` | stream length 0 afterwards |
| `FrameCodec_ReadAsync_TruncatedHeaderOrBody_ThrowsEndOfStream` | 2 header bytes; full header + half body |
| `FrameCodec_ReadAsync_CleanEofBetweenFrames_ReturnsNull` | — |
| `FrameCodec_ReadAsync_GarbageJson_ThrowsJsonException` | — |
| `FrameCodec_ReadAsync_EnvelopeSeqZeroOrEmptyType_ThrowsInvalidData` | — |
| `FrameCodec_ReadAsync_BodySurvivesBufferReuse` | read two frames, then inspect the first's `Body` (G10) |
| `FrameCodec_WriteAsync_IssuesOneWrite` | counting stream sees one `WriteAsync` (G9) |
| `FrameCodec_EnsureSeqIncreasing_EqualOrLower_Throws` | — |
| `ResultEncoding_ReceiveTimes_RoundTripIncludingReorderedNegativeDelta` | (G12) |
| `ResultEncoding_DecodeTruncatedOrOverlongVarint_ThrowsInvalidData` | — |
| `ResultEncoding_Bitmap_LsbFirst` | index 0 → byte0 bit0, index 9 → byte1 bit1 |
| `ResultBody_MaxProbesPerChunk_FitsInOneFrame` | worst case (8,192 probes, 5-byte varints for ≈ 1 s deltas) wraps into an envelope < 65,536 B; 10,000 probes would not |
| `ToString_SecretBearingBodies_NeverContainSecretBytes` | base64 of token/key/tags absent from `ToString()` (G14) |
| `ProtocolAssembly_ReferencesOnlyDomainAndBcl` (App.Tests ArchitectureTests, PRP 00 adds the case) | no Engine/Storage/package references |

```bash
dotnet test tests/NetworkTester.Protocol.Tests -c Release
```

### Level 3 — run it
No UI. Manual checks:
- [x] Open three `.json` twins (`Hello`, `TestRequest_TcpThroughput`, `Result`) and compare field by field with P-4.1; camelCase everywhere, GUIDs upper case, times `…Z`, durations in ns.
- [x] Hex-dump `Probe_Echo_Small.bin` (`Format-Hex`): `4E 54 45 31 01 …`, 72 bytes, padding none (small = 72).

## 7. Anti-patterns

- ❌ Don't open a socket, `SslStream` or timer in Protocol.
- ❌ Don't add reflection-based `JsonSerializer` calls without `ProtocolJsonContext` (it silently differs: enums, Guids, times).
- ❌ Don't regenerate a golden file to make a test pass — a changed byte is a protocol change (P-14).
- ❌ Don't compare MACs or tokens with `SequenceEqual`/`==` on arrays — `FixedTimeEquals` / `SessionToken.Equals`.
- ❌ Don't allocate in `ProbeCodec`/`ProbeMac` (no `ToArray`, LINQ, `BitConverter.GetBytes`, string formatting) on the hot path.
- ❌ Don't send `Error{BadFrame}` — close (P-3).
- ❌ Don't leak a `*Body` above Engine (C-5); don't put display text into Protocol.
- ❌ Don't put random values in goldens (P-14).

## 8. Open questions

| # | Question | Blocking? | Default if unanswered |
| --- | --- | --- | --- |
| 1 | Result chunk size (G11). | no | 8,192 probes per `Result` (`ResultBody.MaxProbesPerChunk`, the only constant; PRP 09 reuses it), `chunk` from 0, `last: true` on the final one; also used for runs shorter than an hour when they exceed it (Latency at 50 pps passes it after 200 s) |
| 2 | `HostMetricsDto.UtcTicks` is .NET ticks, not ns/ISO (P-3 says times are ns or ISO). | no | Keep it mirroring `HostMetricsSample` field for field (P-4.1 says so); .NET ticks are OS-neutral 100 ns since 0001-01-01 UTC, a Linux .NET host reads them identically |
| 3 | `BadgeDto.level` as string vs `Level` enum. | no | Typed `Level` (PRP 02, which 06 depends on); the camelCase enum converter writes `green`/`amber`/`red` exactly as the string did, and an unknown value fails deserialisation → `Error{BadMessage}` |

## Contract gaps raised by this PRP

**Applied** in this piece of work (Deviation 1): every gap below is now in `contracts.md` § 4 and `protocol.md`; the
list is kept only as the record of what changed.

1. M-19 says wall-clock stamps for the peer clock cross-check are "exchanged in Progress", but P-4.1 `Progress` has no such field → add `clockAnchor?: {wallUtcNs, monotonicNs}` (`ClockAnchorDto`), sent by the responder in every `Progress` (PRP 12 fills it). `ClockStatusDto` gains `ownOffsetMs?`, `ownBoundMs?`, `ownCheckedUtc?` so the cross-check can compare both devices' own SNTP offsets.
2. P-4.1 `Result` chunking "one per hour" overflows the 64 KiB frame; and unsigned deltas "from the first" cannot encode a reordered probe → chunk by `ResultBody.MaxProbesPerChunk = 8,192` and ZigZag-signed LEB128 deltas from the previous value; codec in `ResultEncoding` (new public type).
3. P-3 is silent on `TestSpec` field encoding → field names = camelCase of PRP 02's property names; `TimeSpan` = int64 nanoseconds; enum values camelCase (address family `ipv4`/`ipv6` via `[JsonStringEnumMemberName]`).
4. Copy summary (PRP 19) needs "each site's local time" and nothing on the wire carries a peer's UTC offset → `utcOffsetMinutes?` on `Hello` and `HelloAck` (PRP 08 stores it on the peer; PRP 19 reads it).
5. Types not in `contracts.md` § 4 that P-4.1/P-7 require: `HelloPurpose`, `StopReason`, `ByeReason`, `ReachabilityResult`, `DialBackResult`, `PairCanDial`, `RequestedByDto`, `ProgressThroughputDto`, `ProgressMtuDto`, `ClockAnchorDto`, `ResultResponderDto`, `ResultMtuDto`, `OutcomeDto`, `SpecKinds`, `ResultEncoding`; and the member `FrameCodec.EnsureSeqIncreasing` (seq checks without a stateful codec).
6. `GrantedDto` is listed in § 4 but no P-4.1 field uses it (`TestAccept.granted` is a `TestSpec`) → not created; remove it from § 4 (or name the field that needs it).
7. P-8.5 does not say what MtuAck carries at bytes 56..64 → the acknowledged probe's probe MAC (binds the ack to that probe).

## Deviations

1. **Contract gaps 1–7 applied.** `contracts.md` § 4: `GrantedDto` removed (gap 6); rows added for `SpecKinds`, the
   four `Messages` enums, the two `Pairing` enums and every nested DTO (gap 5); `FrameCodec.EnsureSeqIncreasing`,
   `MessageSerializer.TryReadSpecKind`, `ProbeCodec.TryPeek`/`WriteReply`/`WriteMtuAck` named. `protocol.md`:
   `Hello`/`HelloAck.utcOffsetMinutes?` (gap 4), the `ClockStatusDto` field list with `own*` and
   `Progress.clockAnchor?` (gap 1), the MtuAck bytes 56..64 rule (gap 7). Gaps 2 and 3 were already in `protocol.md`
   (chunking, zig-zag deltas, `TimeSpan` = ns, `ipv4`/`ipv6`).
2. **`ResultEncoding` lives in `NetworkTester.Protocol.Messages`** (`Messages/ResultEncoding.cs`), as `contracts.md`
   § 4 says; § 5 of this PRP placed it in `Serialization` (the PRP is wrong where it disagrees with contracts).
3. **`HostMetricsDto.InBps`/`OutBps`/`OtherTrafficBps` are `long`**, not `double`: they mirror `HostMetricsSample`
   type for type (P-4.1 "field for field"; § 5 sketched them as `double`). Recorded in `contracts.md`.
4. **Nullable members without a default are always written** (as `null`). `RespectRequiredConstructorParameters`
   makes every positional member without a default required on read, while `WhenWritingNull` dropped them on write,
   so a `TcpThroughputSpec` with no window override or a host sample with no Wi-Fi signal could not round-trip.
   Fixed with `[property: JsonIgnore(Condition = JsonIgnoreCondition.Never)]` on `HostMetricsDto.FullDuplex`,
   `HostMetricsDto.WifiSignalPct` and PRP 02's `TcpThroughputSpec.WindowOverrideBytes` (PRP 02 Deviation 14; task 8
   otherwise found PRP 02's `$kind` attributes and `IpVersion` names correct). The rule is written in P-3 and guarded
   by `Json_RequiredNullableMembers_AreAlwaysWritten`. `Envelope.RunId` gets the same attribute, so `"runId": null`
   is always present as P-3's envelope shape shows.
5. **MtuAck details P-8.5 left open** (now written in P-8.5): flags = `IsReply`, TTL/TOS = `0xFF` (not available),
   bytes 56..64 = the acknowledged probe's MAC.
6. **`MessageSerializer.Wrap` validates the body** with `BodyValidator` before serialising (a bug on our side fails
   here, not at the peer), and writes `v` = `ProtocolVersions.Max` (the signature has no version parameter; v1 is the
   only version).
7. **`BodyValidator` checks a little more than the § 5 table**, all structural: `stopwatchFrequency` ≥ 1,
   `utcOffsetMinutes` within ±1,440, counts and byte totals non-negative (`received`, `duplicates`, `dropped*`,
   `receivedBytes`, each `streamBytes` entry, `sizeBytes`), `expiresAfterMs` ≥ 0, `triesLeft` ≥ 0, a preflight's empty
   token requires an empty key, `appVersion`/`deviceName`/`hostname`/`atDevice`/`code`/`address`/badge `kind`/user and
   device names non-empty (user name, advertised address and OS build may be empty). Envelope checks (`type` 1–64
   chars, `v` ≥ 1, `seq` ≥ 1, body an object) are in `FrameCodec`.
8. **A time without an explicit offset is refused** (`JsonException`): STJ would read it as local time, which differs
   per machine. Any explicit offset is accepted and converted to UTC.
9. **Golden helper reused, not duplicated.** No `GoldenFrameFiles.cs`: `tests/Shared/Golden.cs` (PRP 22 T-8) already
   reads goldens from the output folder and writes to the source folder through `RepositoryRootLocator`. The
   regenerator is `GoldenFrameRegenerator.Golden_Regenerate_Frames`, named and skipped exactly as T-8 says
   (`"Opt-in: un-skip locally to rewrite goldens"`). It was run once (un-skipped, run, re-skipped), every `.json` twin
   reviewed against P-4.1/P-8, and the probe/echo MACs (`33FDB7A551183485` / `0346C476EF5666A4`) recomputed with
   .NET's `HMACSHA256` from a PowerShell script reading `Probe_Echo_Small.bin` (masked per P-8.1) before freezing them
   in `ProbeMacTests`. The `.csproj` already had `None Update="Golden\**;GoldenFrames\**"` (PRP 22), so task 9 needed
   no change. Values not fixed by § 6 (hostnames `HQ-PC`/`BRANCH02-PC`, `adA`/`adB` fill bytes `0x66`/`0x77`, seqs,
   times in ns) are constants in `Support/GoldenValues.cs` / `GoldenProbes.cs`.
10. **G13 checked:** `IncrementalHash` HMAC allocates nothing per call on this Windows build
    (`ProbeHotPath_WriteMacReadVerify_AllocatesZeroBytes` passes in Release), so no switch to `HMACSHA256.HashData`.
11. **`ProbeFlags` keeps its contract name** with a justified `CA1711` suppression (the analyzer dislikes the `Flags`
    suffix).
12. **Tests added beyond § 6:** `GoldenFrames_JsonTwin_IsTheIndentedBinary`, `GoldenFrames_Folder_HoldsExactlyTheListedFiles`,
    `ProbeCodec_TryPeek_ValidProbe_ReturnsTypeAndToken`, `ProbeCodec_WriteShorterThanHeader_Throws`,
    `ProbeMac_KeyNot32Bytes_Throws`, `SessionToken_NewRandom_IsNotEmptyAndDiffers`, `SessionToken_FromBytesWrongLength_Throws`,
    `ProbeLimits_OnWireAndLargeProbe_AddHeadersAndClamp`, `Capabilities_For_EveryTestKind_IsItsCapability`,
    `MessageTypes_IsKnown_OnlyTheCatalogue`, `Envelope_OutsideARun_WritesRunIdNull`,
    `ResultEncoding_ReceiveTimes_AreZigZagDeltasFromThePrevious`, `Json_EveryWireEnum_HasACamelCaseConverter`,
    `Json_RequiredNullableMembers_AreAlwaysWritten`, `Unwrap_BodyNotAnObject_Throws`, `Wrap_InvalidBody_ThrowsBeforeSending`,
    and `ProtocolSources_UseNoSocketTlsOrTimer` (Protocol.Tests, a `SourceScanner` scan). `ProtocolAssembly_ReferencesOnlyDomainAndBcl`
    is in App.Tests `ArchitectureTests` as § 6 says.
13. **Flagged, not changed:** `ConnectionKind.WiFi` goes on the wire as `"wiFi"` (the camelCase policy, like G2's
    `iPv4`). It is consistent and frozen by the goldens; renaming it would need `[JsonStringEnumMemberName("wifi")]` on
    PRP 02's enum and a golden regeneration.
14. **Note for PRP 09 (chunk size).** The 8,192-probe worst case fits (`ResultBody_MaxProbesPerChunk_FitsInOneFrame`),
    but STJ's default encoder writes each `+` of base64 as `\u002B` (6 bytes), so the margin under 64 KiB depends on
    the data. `FrameCodec.WriteAsync` throws `FrameTooLargeException` before writing anything if a chunk ever does not
    fit; PRP 09 should treat that as "split this chunk", not as a failed run.
15. **Level 3:** both manual checks were done on this PC (no second machine needed): the `Hello`,
    `TestRequest_TcpThroughput` and `Result` twins match P-4.1 field by field (camelCase, upper-case GUIDs, `…Z` times,
    durations in ns), and `Format-Hex Probe_Echo_Small.bin` starts `4E 54 45 31 01 01 01 00`, 72 bytes, no padding.
16. **Review fixes (recorded in `contracts.md` § 4).** `Envelope.ToString()` prints `Type`, `V`, `RunId`, `Seq` and the
    body's kind, never the body text, so a logged envelope cannot leak what G14 hides on the bodies
    (`ToString_EnvelopeCarryingSecrets_NeverPrintsTheBody`). `BodyValidator` rejects a `null` element in `badges` or
    `tcpStreams` (nullable annotations do not reach collection elements, so it was a `NullReferenceException`) and a
    NaN or infinite `cpuTotalPct`/`busiestCorePct`/`ownCpuPct`/`tcpRetransmitPct`/`boundMs`/`ownOffsetMs`/`ownBoundMs`
    (STJ would throw `ArgumentException` on write), both as `InvalidDataException` naming the field.
    `ResultEncoding.EncodeReceiveTimes` refuses a difference that overflows int64 (`ArgumentException`), so it never
    writes bytes its own decoder refuses. The § 6 limit Theory now also covers `osFeatures`, `osBuild`, a capability
    string, `grantReasons` and `tcpStreams` counts, `reason`, `stoppedBy`, badge `kind` and a 65-byte `adA`.
