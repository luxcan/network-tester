---
id: 07-identity-tls-pairing
title: Identity, TLS control channel and CPace pairing
status: done
depends_on: [01-spike-platform-proofs, 05-storage-sqlite, 06-protocol-wire]
milestone: mvp
confidence: 6/10
---

# PRP 07 — Identity, TLS control channel and CPace pairing

## 1. Goal

Give every copy of Network Tester a durable device identity and an authenticated, encrypted control channel,
and let two devices pair with a one-time 8-digit code. At the end of this PRP the Engine can: load or create
`data\identity.key` (DPAPI CurrentUser) and build an SChannel-usable certificate from it; listen on the control
port with mutual TLS against pinned fingerprints, silently dropping anyone else; dial a peer and report every
failure as one of the distinct layers of protocol.md P-11 with its exact text; carry framed control messages
(P-3) with seq checks, Ping and an idle timeout; and run the CPace pairing exchange of P-7 end to end between
two in-process engines on loopback — wrong codes counting down, the window closing after 5, a TLS-terminating
man in the middle failing, pins and `Paired` Activity rows saved on both sides. There is still no UI (PRP 16),
no responder session logic, no peer links and no runs (PRP 08).

**Definition of done**
- [x] `docs/spike-report.md` was read first; the CPace implementation, the `ICertificateLoader` path and the
      TLS 1.3 / 1.2 result it records are the ones used. Anything it marks *not proven* is in *Deviations*.
- [x] `IKeyStore` + `KeyLoadResult` and `ICertificateLoader` exist in `src/NetworkTester.Engine/Platform/` with
      the contracts.md § 5.1 signatures, and `DpapiKeyStore` / `WindowsCertificateLoader` implement them in
      `src/NetworkTester.Platform.Windows/Security/`.
- [x] `IdentityProvider.LoadOrCreateAsync` returns the same `DeviceIdentity` (same `DeviceId`, same
      `Fingerprint`) across restarts, and a new one — with the text "This copy's identity belongs to another
      PC or user" — when the key file is not decryptable by this Windows user on this PC.
- [x] `ControlListener` accepts mutual TLS (TLS 1.3, else TLS 1.2 ECDHE + AES-GCM) only from pinned,
      non-revoked fingerprints, or any non-denied certificate for `purpose: "pair"` while a pairing window is
      open; everyone else gets **no application byte** and the socket closes. Per-IP handshake backoff
      (5 failures / minute) and the 8-connection cap (P-5) are enforced; refused connections become one
      aggregated Activity row per source per 5 minutes.
- [x] `ControlDialer` re-resolves the address on every connect and returns a `DialOutcome` whose
      `DialFailure` and text match P-11 for DNS failed, no route, refused, timed out, identity changed,
      version mismatch and not paired.
- [x] `ControlConnection` frames with `FrameCodec`, numbers frames per direction from 1, closes on a
      non-increasing seq, answers `Ping`, sends `Ping` every 10 s and closes after 30 s without a frame.
- [x] `CPaceSession` passes the draft's published test vectors byte for byte (`CPaceSession_DraftTestVectors_MatchByteForByte`).
- [x] `PairingService` implements P-7 and P-7.1–P-7.7: window off by default, 8-digit single-use code,
      10 min, 5 wrong tries, one exchange at a time, dial-back, NAT detection, pins saved on both sides,
      `Paired` Activity rows on both sides, identity-changed refusal, deny list honoured.
- [x] Codes, CPace scalars, ISK, session secrets and private keys never reach the database, the Logs table,
      a file other than `data\identity.key`, or an exception message (`PairingSecrets_NeverAppearInLogs` passes).
- [x] `dotnet build NetworkTester.sln -warnaserror`, `dotnet format NetworkTester.sln --verify-no-changes` and
      `dotnet test NetworkTester.sln -c Release` all pass.

## 2. Why

- Every later byte between devices rides on this channel: test negotiation and results (PRP 08–11), peer links
  and heartbeats (PRP 08, 14), clock exchange (PRP 12), reachability checks (PRP 20). Without pinned identities
  the responder could not "decide" anything (FEATURES 2.7.2) because it would not know who asks.
- It is the security core of FEATURES 2.1 *Authentication between devices*, *Pair a device*, *Revoke*,
  2.7.1 *Encrypted control channel* and 2.7.8 *Secrets storage*. A plain hash of an 8-digit code would be
  broken offline in milliseconds; CPace makes each try one online guess (5 in 100 million over a window).
- Unblocks PRP 08 (responder, peer links), PRP 16 (Pair device modal binds to `IPairingService`), PRP 17
  (fingerprint and "paired by" in Edit device), PRP 20 (identity notice, reachability dial-back).
- Design references: `design/mockups/PairModal.dc.html` (states and wording the engine must produce:
  "Waiting for the other device…", "Branch-05 (10.50.0.9) is pairing…", "A wrong code was tried from
  10.50.0.9 · 4 tries left. After 5, pairing closes.", "Paired with Branch-05 · v1.0.0", fingerprint
  "2B90-44AF-1C7D", "Who can start tests: Both devices"); `design/mockups/Activity.dc.html` (Paired, Revoked and
  Refused connections rows).

## 3. Scope

**In scope**
- Platform ports `IKeyStore`, `KeyLoadResult`, `ICertificateLoader` and their Windows implementations.
- `DeviceIdentity`, `IdentityProvider` (create, load, replace a foreign identity), the identity key blob format.
- `PinnedCertificateValidator` (pins, deny list, pairing-window acceptance, pending pins for the dial-back).
- `ControlConnection`, `ControlListener`, `IControlDialer`/`ControlDialer`, `DialFailure`, `DialOutcome`,
  the P-11 text table, Hello/HelloAck version negotiation, the connection-purpose dispatch seam used by PRP 08.
- `CPaceSession` over the Spike's chosen CPace implementation, bound to fingerprints and Hello nonces (P-7).
- `IPairingService`/`PairingService`, `PairingCode`, `PairingWindowState`, `PairingOutcome`, `PairingFailure`.
- Activity rows: `Paired` (both sides), `IdentityChanged`, `RefusedConnections` (aggregated); the `Revoked` row
  *text builder* (PRP 08's `PeerDirectory.RevokeAsync` calls it).
- Golden pairing transcript frames with fixed scalars (Engine.Tests), parser hardening of pairing bodies.

**Explicitly out of scope** (owner in brackets)
- Frame codec, envelope, every `*Body` type and `ProtocolJsonContext` — **PRP 06** (used, not changed; if a
  pairing body lacks a field P-7 needs, extend it in PRP 06's file per C-1 and record it).
- `IDeviceStore`, `IActivityLog`, `ISettingsStore`, `IAppPaths` and the `Devices` / `RevokedIdentities` tables —
  **PRP 05** (used).
- Responder session admission, `TestRequest` handling, heavy lease, runs, peer links (`peerLink` purpose
  handler), `Bye`/`AddressAnnounce`/`PeerStatus`, `IPeerDirectory.RevokeAsync`, `EngineHost` start/stop —
  **PRP 08**. This PRP leaves the purpose-dispatch seam they plug into.
- Reachability check initiated from Settings ("Check reachability") — **PRP 20**; this PRP only performs the
  pairing dial-back (P-7.5).
- Clock status in `HelloAck` — **PRP 12** fills it; this PRP sends `ClockStatusDto` "unknown".
- Capability/OS-feature strings for tests — the runner PRPs (09–11, 13) add them to the shared set created here.
- The Pair device modal, code countdown, copy button — **PRP 16**. Revoke UI — **PRP 17**.
- Pair by device file, CIDR allow-lists, hub CA mode — **Later / Phase 2** (FEATURES 2.1, 2.10).

## 4. Context

### Design references
| What | Where |
| --- | --- |
| Pairing exchange, inputs, rules P-7.1–P-7.7 | `PRPs/ai_docs/protocol.md` P-7 |
| TLS rules, silent drop, backoff | `protocol.md` P-2, P-5, P-13 |
| Framing and envelope | `protocol.md` P-3 |
| Dial-error layers and their texts | `protocol.md` P-11 |
| Error codes | `protocol.md` P-10 |
| Types, owners, file paths | `PRPs/ai_docs/contracts.md` § 2 (`identity.key`), § 5.1 (`IKeyStore`, `ICertificateLoader`), § 5.2 (`IDeviceStore`), § 5.3 (`.Control`, `.Security`, `.Pairing` rows and the `IPairingService` seam), § 8 (Spike outputs) |
| Product rules | `docs/FEATURES.md` 2.1 (Authentication, Pair a device, Revoke), 2.7.1, 2.7.8, 2.7.9 |
| Pair device states and wording | `design/mockups/PairModal.dc.html` (markup and `renderVals()`) |
| Activity row wording | `design/mockups/Activity.dc.html` |

### Files to read first
| File | Why |
| --- | --- |
| `CLAUDE.md` § Security, § Portability | DPAPI CurrentUser only, nothing outside the folder, silent drop |
| `docs/spike-report.md` | **Mandatory.** CPace library or implementation + draft revision + vectors; how SChannel accepts the decrypted key; TLS 1.3 availability per OS build; negotiated suites |
| `PRPs/ai_docs/contracts.md` | Read first, as always |
| `src/NetworkTester.Protocol/Framing/FrameCodec.cs`, `Envelope.cs`, `Serialization/MessageSerializer.cs`, `Messages/HelloBody.cs`, `HelloAckBody.cs`, `ErrorBody.cs`, `Messages/Pairing/*.cs` (PRP 06) | The wire types this PRP drives |
| `src/NetworkTester.Domain/Devices/*.cs` (PRP 02) | `DeviceId`, `Fingerprint` (`FromCertificateDer`, `ShortForm`), `PeerDevice`, `LocalDevice`, `DialDirections` |
| `src/NetworkTester.Engine/Persistence/IDeviceStore.cs`, `IActivityLog.cs` (PRP 05) | Pins, deny list, local device row, Activity |
| `src/NetworkTester.Engine/Hosting/IAppPaths.cs` (PRP 05) | `IdentityKeyPath` — the only source of the key file path |
| `src/NetworkTester.Engine/Platform/ILocalSystemInfo.cs` (PRP 05) | Hostname (default device name), user name for "paired by" |
| `tests/NetworkTester.Engine.Tests/Support/` (PRP 22 spec; throwaway data folder built by 22, loopback harness and in-memory stores by 08, clock fakes by 09 — both after this PRP, so 07's tests use 22's stage-A helpers and their own two-listener fixture) | Reuse, never fork |

### Library / API notes
- `System.Net.Security.SslStream` (.NET 10): `AuthenticateAsServerAsync(SslServerAuthenticationOptions, ct)` /
  `AuthenticateAsClientAsync(SslClientAuthenticationOptions, ct)`. Use `ServerCertificateContext` /
  `ClientCertificateContext = SslStreamCertificateContext.Create(cert, additionalCertificates: null, offline: true)`
  so no chain build ever touches the network. `EnabledSslProtocols = SslProtocols.Tls13 | SslProtocols.Tls12`,
  `CertificateRevocationCheckMode = X509RevocationMode.NoCheck`, `ClientCertificateRequired = true`,
  `AllowRenegotiation = false`. After the handshake read `SslProtocol`, `NegotiatedCipherSuite`,
  `RemoteCertificate`.
- `System.Security.Cryptography.X509Certificates.CertificateRequest` + `ECDsa.Create(ECCurve.NamedCurves.nistP256)`
  for the self-signed certificate; `X509CertificateLoader` (the .NET 9+ loader) for every load — the
  `X509Certificate2(byte[])` constructors are obsolete (SYSLIB0057) and fail the build under warnings-as-errors.
- `System.Security.Cryptography.ProtectedData` package (`ProtectedData.Protect/Unprotect`,
  `DataProtectionScope.CurrentUser`) — **Platform.Windows only**. Already pinned by PRP 00 at 10.0.15
  (`Directory.Packages.props`); this PRP adds only the `PackageReference` (§8 Q1).
- `RandomNumberGenerator.GetInt32(0, 100_000_000)` for the code (uniform, P-7.1); `RandomNumberGenerator.Fill`
  for nonces; `CryptographicOperations.FixedTimeEquals` for every tag/token compare;
  `CryptographicOperations.ZeroMemory` for every secret buffer.
- CPace: **CPACE-X25519-SHA512** per the draft revision in `docs/spike-report.md`. The BCL has no X25519 scalar
  multiplication on an arbitrary point and no Elligator2 map; the Spike chose a library (or a small audited
  implementation) and recorded its licence. Pin that package here (§8 Q2). Do not substitute a different
  library without re-running the vectors.
- `TimeProvider` (`Task.Delay(TimeSpan, TimeProvider, CancellationToken)`, `TimeProvider.CreateTimer`) for the
  control-plane timeouts, so tests drive them with `FakeTimeProvider`. The measurement-path ban
  (`Engine.Timing`, `Engine.Runners.*`) does not cover `Engine.Control`/`Engine.Pairing`, but `Thread.Sleep` and
  `DateTime.Now` are still never used.

### Known gotchas
| # | What bites | Fix |
| --- | --- | --- |
| G1 | SChannel refuses a certificate whose private key exists only in memory: `CertificateRequest.CreateSelfSigned` or an `EphemeralKeySet` PKCS#12 load → `AuthenticationException` "No credentials are available in the security package" (server **and** client certificates). | Use exactly the path `docs/spike-report.md` proved, inside `WindowsCertificateLoader`. If it is the fallback "named CNG key in the user key store, deleted on dispose and on next start", that is **a write outside the app folder** (`%APPDATA%\Microsoft\Crypto\Keys`): name the key `NetworkTester-<DeviceId>`, delete it on `Dispose`, delete any leftover at start (crash residue), add its deletion to `IRemoveFromPcService` (PRP 20) and `Remove.cmd` (PRP 21), and record a *Deviation* + contracts.md change. Never persist it silently. |
| G2 | `CipherSuitesPolicy` throws `PlatformNotSupportedException` on Windows. | Do not set it. After the handshake, check `SslProtocol == Tls13` **or** (`Tls12` and `NegotiatedCipherSuite` ∈ the ECDHE+AES-GCM allow-list in `CipherSuitePolicy`); otherwise close silently and log the suite. |
| G3 | TLS 1.3: the client's `AuthenticateAsClientAsync` completes **before** the server has validated the client certificate. A server that rejects the client surfaces on the client as an alert / connection reset on the **first read**, not as a handshake error. | The dialler treats "closed before `HelloAck` arrived" as `DialFailure.NotPaired`; it never reports success until `HelloAck` is read and validated. |
| G4 | Silent drop is TLS-level: returning `false` from the server's validation callback lets SChannel emit its own alert; the client still receives the TLS ServerHello and the server certificate (public by nature). | "No bytes" means **no application frame**. The test asserts no `Envelope` is ever readable and the socket is closed within the 5 s handshake timeout. Never write an `Error` frame to an unauthenticated peer. |
| G5 | Because unknown certificates are dropped at TLS, a pairing client whose peer has no open window never sees `Error{PairingClosed}` (P-7 step 2): it sees a TLS / first-read failure. | In `PairAsync`, map "TLS failed or closed before `HelloAck`" to `PairingFailure.NotPairing` with the P-11 text "<address> is not pairing right now, or its code expired. Ask for a new code." `Error{PairingClosed|PairingExpired}` (a window closing mid-exchange) maps to the same text. |
| G6 | `SslStream` does not support concurrent writes (two `WriteAsync` in flight corrupt the record layer); one concurrent reader and one writer is fine. | `ControlConnection` serialises writes with a `SemaphoreSlim(1,1)`; one internal read loop owns all reads and feeds a bounded `Channel<Envelope>`. |
| G7 | `ProtectedData.Unprotect` throws the same `CryptographicException` for "another user / another PC" and for "corrupted blob". | The file starts with a plaintext 4-byte magic `NTK1` + 1-byte format version before the DPAPI blob. Magic wrong or file too short → `Corrupt`; magic right but `Unprotect` throws → `NotForThisUser`; decrypted inner blob fails to parse → `Corrupt`. |
| G8 | Windows `connect()` to a port that answers RST is retried by the stack and can take ~1–2 s to report `ConnectionRefused` (verify in Spike). | Never use a connect timeout below the 5 s of P-13; classify by `SocketError` (`ConnectionRefused` → Refused, `NetworkUnreachable`/`HostUnreachable` → NoRoute, `HostNotFound`/`NoData`/no addresses → DnsFailed, timeout → TimedOut). |
| G9 | Dual-mode sockets report IPv4 peers as `::ffff:10.1.2.3`; comparing that with `10.1.2.3` fails (NAT detection, per-IP backoff, observed source address). | Normalise every `IPAddress` with `IsIPv4MappedToIPv6 ? MapToIPv4() : addr` at the socket boundary (internal `AddressNormalizer`). MVP is IPv4 (FEATURES Q21) but keep the normalisation. |
| G10 | A string cannot be zeroed. The code typed in the UI arrives as `string`. | Convert to an ASCII `byte[8]` immediately, zero it in `finally`, keep the string's lifetime to the call; never put it in a log scope, exception or `ToString()`. `PairingCode.ToString()` is overridden to return "PairingCode(****)". |
| G11 | The pairing dial-back (P-7.5) must authenticate against an identity that is not pinned yet on the client. | `PinnedCertificateValidator.AddPending(fingerprint, deviceId, purpose: reachability, expires 30 s)` on both sides between step 6/7 and the end of the exchange; pins are persisted only after `PairResult`. A failed exchange leaves nothing stored. |
| G12 | A client that aborts after reading `PairChallenge` (it can test its guess against `tagB`) would get a free guess if only `tagA` mismatches were counted. | **Every `PairStart` counts as a try unless it ends with a verified `tagA`** — mismatch, abort, timeout or disconnect alike. |
| G13 | `SslStream.AuthenticateAsServerAsync` has no built-in timeout; a client that opens TCP and sends nothing pins a connection slot forever. | Wrap in a linked `CancellationTokenSource` cancelled after 5 s via `TimeProvider`; count it as a failed handshake for the per-IP backoff. |
| G14 | Mutual TLS on Windows: SChannel may filter the client certificates it sends by the server's "trusted issuers" list (verify in Spike). With `ClientCertificateContext` set explicitly .NET sends it regardless; do not rely on `LocalCertificateSelectionCallback` returning a self-signed cert from the store. | Always set `ClientCertificateContext`; never put the certificate in any Windows certificate store (that would also be a write outside the folder). |
| G15 | `IDeviceStore` stores Guids as upper-case TEXT (ref EF Core SQLite). | Never build SQL here; go through the store. |
| G16 | A frame from the wire is hostile (CLAUDE.md). `PairStartBody.ya` could be 0, 31 or 33 bytes, or the identity element. | Validate every decoded body: exact lengths (32 / 64), base64 well-formed, `deviceId` non-empty, ports 1–65535, `certificateDer` ≤ 8 KiB and parseable; reject the X25519 neutral element / all-zero shared secret (the draft requires it). Invalid → `Error{BadMessage}` and close (and it counts as a wrong try if after `PairStart`). |

```
# NOT problems — checked, do not defend against them:
#   - The certificate's subject, validity and chain are never validated: only the fingerprint matters (P-7.4).
#   - SNI: TargetHost is the dialled host text; the server ignores it. A name mismatch is ignored by design.
```

## 5. Implementation blueprint

### Data model / contracts

```csharp
// ---------- src/NetworkTester.Engine/Platform/ (contracts § 5.1) ----------
namespace NetworkTester.Engine.Platform;

public interface IKeyStore
{
    KeyLoadResult TryLoad(string path);                       // never throws for Missing/NotForThisUser/Corrupt
    void Save(string path, ReadOnlySpan<byte> plaintextBlob); // atomic: <path>.tmp then File.Move(overwrite)
}

public abstract record KeyLoadResult                          // KeyLoadResult.cs — nested cases, one file
{
    public sealed record Loaded(byte[] PlaintextBlob) : KeyLoadResult;   // caller zeroes it after parsing
    public sealed record Missing : KeyLoadResult;
    public sealed record NotForThisUser : KeyLoadResult;
    public sealed record Corrupt(string Reason) : KeyLoadResult;         // Reason never contains key bytes
}

public interface ICertificateLoader
{
    // Makes the in-memory key usable by SChannel for BOTH server and client authentication (G1).
    X509Certificate2 CreateServerCertificate(ReadOnlySpan<byte> pkcs8PrivateKey, ReadOnlySpan<byte> certificateDer);
}

// ---------- src/NetworkTester.Engine/Security/ ----------
namespace NetworkTester.Engine.Security;

public sealed record DeviceIdentity(
    DeviceId Id,
    X509Certificate2 Certificate,       // with private key, from ICertificateLoader; owned by IdentityProvider
    byte[] CertificateDer,
    Fingerprint Fingerprint,
    bool CreatedThisStart,
    string? ReplacedReason);            // "This copy's identity belongs to another PC or user, so it has a new identity. Pair it again with the other devices." | null

public sealed class IdentityProvider : IAsyncDisposable
{
    public IdentityProvider(IKeyStore keyStore, ICertificateLoader loader, IAppPaths paths,
        IDeviceStore devices, IActivityLog activity, ILocalSystemInfo system, TimeProvider time,
        ILogger<IdentityProvider> logger);
    public DeviceIdentity Current { get; }                   // throws InvalidOperationException before LoadOrCreateAsync
    public Task<DeviceIdentity> LoadOrCreateAsync(CancellationToken ct);
}

public sealed class PinnedCertificateValidator
{
    public PinnedCertificateValidator(IDeviceStore devices, TimeProvider time, ILogger<PinnedCertificateValidator> logger);
    public Task ReloadAsync(CancellationToken ct);           // pins + deny list from the store; called at start and after revoke
    public void Pin(Fingerprint fingerprint, DeviceId peer);
    public void Unpin(Fingerprint fingerprint, bool deny);   // deny = revoke: also deny-listed in memory
    public void AddPending(Fingerprint fingerprint, DeviceId peer, TimeSpan lifetime); // dial-back only (G11)
    public bool PairingWindowOpen { get; set; }               // set by PairingService only
    public CertificateVerdict Classify(Fingerprint presented);  // Pinned(peer) | Pending(peer) | PairOnly | Denied | Unknown
    public bool IsExpected(Fingerprint presented, DeviceId expectedPeer); // client side: equals that peer's pin
}

// CertificateVerdict: internal sealed record hierarchy in Security/CertificateVerdict.cs (internal; C-2).

public sealed class CPaceSession : IDisposable
{
    // prs = 8 ASCII digits; ci = "NetworkTester-pair-v1" ‖ lv(fpInit) ‖ lv(fpResp); sid = nonceClient ‖ nonceServer;
    // ad = lv(deviceId) ‖ lv(own fingerprint). All per protocol.md P-7.
    public static CPaceSession CreateInitiator(ReadOnlySpan<byte> prs, ReadOnlySpan<byte> ci, ReadOnlySpan<byte> sid, ReadOnlySpan<byte> ad);
    public static CPaceSession CreateResponder(ReadOnlySpan<byte> prs, ReadOnlySpan<byte> ci, ReadOnlySpan<byte> sid, ReadOnlySpan<byte> ad);
    public ReadOnlySpan<byte> OwnShare { get; }                       // Ya or Yb, 32 bytes
    public void ReceivePeerShare(ReadOnlySpan<byte> peerShare, ReadOnlySpan<byte> peerAd); // derives ISK; throws CryptographicException on invalid point / neutral element
    public void WriteOwnTag(Span<byte> destination64);                // explicit key confirmation tag (draft)
    public bool VerifyPeerTag(ReadOnlySpan<byte> tag64);              // constant time
    public void Dispose();                                            // zeroes scalar, K, ISK
    internal static CPaceSession CreateForTest(bool initiator, ReadOnlySpan<byte> fixedScalar, /* same inputs */ ...); // vectors + goldens only
}

// ---------- src/NetworkTester.Engine/Control/ ----------
namespace NetworkTester.Engine.Control;

public enum DialFailure { DnsFailed, NoRoute, Refused, TimedOut, TlsFailed, IdentityChanged, VersionMismatch, NotPaired }

public sealed record DialOutcome(ControlConnection? Connection, DialFailure? Failure, string? FailureText)   // gap: not yet in contracts.md
{
    public bool Succeeded => Connection is not null;
}

public interface IControlDialer
{
    // Re-resolves host on every call (FQDN), tries each IPv4 address with a 5 s connect timeout,
    // TLS with the expected pin (or any certificate for purpose "pair"), Hello/HelloAck, version check.
    Task<DialOutcome> DialAsync(DialRequest request, CancellationToken ct);
}

public sealed record DialRequest(string Host, int Port, string Purpose, DeviceId? ExpectedPeer, string DisplayName); // gap: not yet in contracts.md

public sealed class ControlConnection : IAsyncDisposable
{
    public string Purpose { get; }                    // "pair" | "test" | "peerLink" | "reachability"
    public bool IsServerSide { get; }
    public DeviceId? RemoteDeviceId { get; }          // pinned peer (null for an unpaired pair client)
    public Fingerprint RemoteFingerprint { get; }
    public IPEndPoint RemoteEndPoint { get; }         // normalised (G9)
    public IPEndPoint LocalEndPoint { get; }
    public SslProtocols NegotiatedProtocol { get; }
    public TlsCipherSuite NegotiatedCipherSuite { get; }
    public int ProtocolVersion { get; }               // negotiated (P-6)
    public HelloBody? RemoteHello { get; }            // server side: the client's Hello
    public HelloAckBody? RemoteHelloAck { get; }      // client side: the server's HelloAck
    public Task Completion { get; }                   // completes when the connection is closed for any reason
    public ValueTask SendAsync<T>(string type, T body, RunId? runId, CancellationToken ct);   // seq assigned here
    public ValueTask<Envelope?> ReceiveAsync(CancellationToken ct);  // next non-Ping frame; null = closed
    public ValueTask SendErrorAsync(string code, string? detail, int? triesLeft, CancellationToken ct);
    public ValueTask CloseAsync(CancellationToken ct); // flush ≤ 1 s, then close; idempotent
    public ValueTask DisposeAsync();
}

public sealed class ControlListener : IAsyncDisposable
{
    public ControlListener(IdentityProvider identity, PinnedCertificateValidator pins, IEnumerable<IControlConnectionHandler> handlers,
        LocalHelloFactory hello, IActivityLog activity, TimeProvider time, ILogger<ControlListener> logger);
    public IPEndPoint? LocalEndPoint { get; }
    public void Start(IPEndPoint bindTo);             // throws SocketException; PRP 08 classifies it into ResponderStatus
    public ValueTask StopAsync();
    public event EventHandler<AuthenticatedConnectionEventArgs>? AuthenticatedConnectionAccepted; // PRP 08/20: "reached port 47200"
    public ValueTask CloseConnectionsAsync(Fingerprint fingerprint);   // revoke kills open sessions at once (FEATURES 2.1)
}
// AuthenticatedConnectionEventArgs(DeviceId Peer, string Purpose, int LocalPort, DateTimeOffset AtUtc) — public, Control/ (gap)

internal interface IControlConnectionHandler     // the purpose-dispatch seam; PRP 08 adds "test" and "peerLink", PRP 20 "reachability"
{
    string Purpose { get; }
    Task HandleAsync(ControlConnection connection, CancellationToken ct);   // owns the connection until it returns
}

// ---------- src/NetworkTester.Engine/Pairing/ (contracts § 5.3 seam, verbatim) ----------
namespace NetworkTester.Engine.Pairing;

public interface IPairingService
{
    PairingWindowState Window { get; }
    event EventHandler? WindowChanged;                                // raised on an engine thread
    Task<PairingCode> OpenWindowAsync(CancellationToken ct);          // Show a code / New code
    Task CloseWindowAsync(CancellationToken ct);                      // Stop pairing
    Task<PairingOutcome> PairAsync(string address, string code, CancellationToken ct); // Enter a code
}

public sealed record PairingCode(string Digits, DateTimeOffset ExpiresUtc, string Address, int ControlPort)
{
    public string DisplayText { get; }               // "4829 1375" (U-12)
    public string AddressText { get; }               // "hq.example.lan", or "hq.example.lan:47300" when the port is not the default
    public override string ToString();                // "PairingCode(****)" — never the digits (G10)
}

public abstract record PairingWindowState            // nested cases, one file
{
    public sealed record Off : PairingWindowState;
    public sealed record Waiting(PairingCode Code) : PairingWindowState;
    public sealed record Contact(PairingCode Code, string FromAddress, string? FromName) : PairingWindowState; // "Branch-05 (10.50.0.9) is pairing…"
    public sealed record WrongTry(PairingCode Code, string FromAddress, int TriesLeft) : PairingWindowState;
    public sealed record Paired(PairedPeer Peer) : PairingWindowState;
    public sealed record Expired : PairingWindowState;
    public sealed record Closed(int WrongTries) : PairingWindowState;   // after 5 wrong tries
}

public sealed record PairedPeer(PeerDevice Peer, bool ViaNat);   // data only (contracts § 5.3); DialDirections is on Peer
//   The success panel's texts ("Paired with Branch-05 · v1.0.0", the fingerprint line, "Both devices" | "Branch-05 only")
//   are formatted by PRP 16 through DisplayText.WhoCanStartTests and Fingerprint.ShortForm — never here.

public abstract record PairingOutcome
{
    public sealed record Succeeded(PairedPeer Peer) : PairingOutcome;
    public sealed record Failed(PairingFailure Failure, string Text, int? TriesLeft) : PairingOutcome;
}

public enum PairingFailure
{
    InvalidInput, DnsFailed, NoRoute, Refused, TimedOut, NotPairing, WrongCode, Busy,
    VersionMismatch, IdentityMismatch, TlsFailed, Cancelled
}
```

### Identity key blob (`data\identity.key`, contracts § 2)

```
file   = "NTK1" (4 bytes ASCII) ‖ formatVersion (1 byte = 1) ‖ DPAPI(CurrentUser, entropy = "NetworkTester.identity.v1" UTF-8)(inner)
inner  = version (1 = 1) ‖ deviceId (16, Guid.ToByteArray big-endian via Guid.TryWriteBytes(bigEndian: true))
         ‖ u16 BE pkcs8Length ‖ pkcs8 ‖ u16 BE certLength ‖ certificateDer
```
Key: ECDSA P-256 (`ECDsa.ExportPkcs8PrivateKey`). Certificate: self-signed, subject `CN=Network Tester <DeviceId>`,
SHA-256, validity now − 1 day to now + 30 years, KeyUsage DigitalSignature (critical), EKU serverAuth + clientAuth,
random 16-byte serial. Fingerprint = SHA-256 of the DER (`Fingerprint.FromCertificateDer`). If the Spike's
report says SChannel needs RSA on any site OS build, use RSA-2048 there and record it.

### Task list — in order

1. **READ** `docs/spike-report.md`: note the CPace package/implementation and draft revision, the
   `ICertificateLoader` path (in-memory vs. fallback, G1), the TLS 1.3/1.2 table. Copy anything *not proven*
   into *Deviations* before writing code.
2. **MODIFY** `Directory.Packages.props` — add ONLY the CPace dependency the Spike chose, with its licence in an XML
   comment (`System.Security.Cryptography.ProtectedData` is already pinned by PRP 00 at 10.0.15; a second
   `PackageVersion` is NU1506, an error). Add the `PackageReference`s (no `Version=`): ProtectedData in `NetworkTester.Platform.Windows.csproj`, the CPace
   package in `NetworkTester.Engine.csproj` (it must be cross-platform: Engine is `net10.0`).
3. **MODIFY** `src/NetworkTester.Engine/NetworkTester.Engine.csproj` — `InternalsVisibleTo` for
   `NetworkTester.Engine.Tests` if PRP 00/22 did not add it. **MODIFY**
   `tests/NetworkTester.Engine.Tests/NetworkTester.Engine.Tests.csproj` — `ProjectReference` to
   `NetworkTester.Platform.Windows` if absent (Windows implementations are tested here; there is no
   Platform.Windows test project).
4. **CREATE** `src/NetworkTester.Engine/Platform/IKeyStore.cs`, `KeyLoadResult.cs`, `ICertificateLoader.cs`.
5. **CREATE** `src/NetworkTester.Platform.Windows/Security/DpapiKeyStore.cs` (G7; atomic save to
   `path + ".tmp"` in the same `data\` folder, then `File.Move(tmp, path, overwrite: true)`; `Missing` when the
   file does not exist; never creates the folder — `IAppPaths.EnsureDataDirectory` does) and
   `WindowsCertificateLoader.cs` (the Spike's path; `X509CertificateLoader`, never a certificate store; G1/G14).
6. **MODIFY** `src/NetworkTester.Platform.Windows/WindowsPlatformServiceCollectionExtensions.cs`
   (`AddNetworkTesterWindowsPlatform`, created by PRP 05): `services.AddSingleton<IKeyStore, DpapiKeyStore>()`,
   `services.AddSingleton<ICertificateLoader, WindowsCertificateLoader>()`.
7. **CREATE** `src/NetworkTester.Engine/Security/`: `DeviceIdentity.cs`, `IdentityBlob.cs` (internal: write/parse
   the inner blob, zeroes its buffers), `SelfSignedCertificateFactory.cs` (internal), `IdentityProvider.cs`,
   `CertificateVerdict.cs` (internal), `PinnedCertificateValidator.cs`, `CipherSuitePolicy.cs` (internal, G2:
   TLS 1.3 any; TLS 1.2 only `TLS_ECDHE_ECDSA_WITH_AES_128_GCM_SHA256`, `…_AES_256_GCM_SHA384`,
   `TLS_ECDHE_RSA_WITH_AES_128_GCM_SHA256`, `…_AES_256_GCM_SHA384`), `CPaceSession.cs` (thin wrapper over the
   Spike's implementation; all draft constants in one internal `CPaceConstants`).
8. **CREATE** `src/NetworkTester.Domain/Devices/PeerAddress.cs` — **public** (contracts § 3.1, owner 07): parses
   "host", "host:port", "[v6]:port"; port 1–65535; default = the configured control port passed in. `ControlDialer`
   uses it, and so do PRP 16 (Pair device) and PRP 17 (Edit device) — App cannot use an Engine-internal parser.
   **CREATE** `src/NetworkTester.Engine/Control/`: `DialFailure.cs`, `DialRequest.cs`, `DialOutcome.cs`,
   `IControlDialer.cs`, `ControlDialer.cs`, `ControlConnection.cs`, `ControlListener.cs`,
   `AuthenticatedConnectionEventArgs.cs`, and internal helpers one per file: `IControlConnectionHandler`,
   `ControlPurposes` (the four purpose strings), `LocalHelloFactory` (builds `HelloBody`/`HelloAckBody` from the
   local device row, `IdentityProvider`, `LocalCapabilities`, `ILocalSystemInfo`; `clock` = unknown until PRP 12),
   `LocalCapabilities` (thread-safe set; this PRP adds nothing — `peer-link-v1` is PRP 08's, the test kinds are
   09–11's, `host-metrics-v1` 13's, `clock-v1` 12's, `reachability-v1` 20's), `HandshakeThrottle` (5 failures per
   source IP per rolling minute; blocked IPs closed before TLS for the rest of that minute),
   `RefusedConnectionAggregator` (per source IP, one Activity row per 5 minutes),
   `DialFailureMessages` (P-11 texts, port from the request, never a literal), `AddressNormalizer` (G9),
   `ConnectionRegistry` (every open `ControlConnection` by fingerprint, for `CloseConnectionsAsync` and for
   PRP 08's outbound links).
9. **CREATE** `src/NetworkTester.Engine/Pairing/`: `IPairingService.cs`, `PairingCode.cs`, `PairingWindowState.cs`,
   `PairedPeer.cs`, `PairingOutcome.cs`, `PairingFailure.cs`, `PairingService.cs`, and internal:
   `PairingWindow` (state machine; one exchange at a time; tries; expiry via `TimeProvider.CreateTimer`),
   `PairingServerHandler` (`IControlConnectionHandler` for `pair`), `PairingClient` (the Enter-a-code side),
   `ReachabilityDialBackHandler` (`IControlConnectionHandler` for `reachability` that answers only pending
   pins with `HelloAck` then waits for `Bye`; PRP 20 extends it for Settings' check), `PairingTexts`,
   `PairingActivity` (`Paired`, `Revoked`, `IdentityChanged`, `RefusedConnections` entries — the only place their
   wording lives).
10. **CREATE** `src/NetworkTester.Engine/Hosting/EngineServiceCollectionExtensions.cs` (`AddNetworkTesterEngine`;
    this PRP is its owner, contracts § 5.3; 08–14, 19, 20 extend it). Register: `IdentityProvider`, `PinnedCertificateValidator`,
    `LocalHelloFactory`, `LocalCapabilities`, `ConnectionRegistry`, `ControlListener`,
    `IControlDialer → ControlDialer`, `IPairingService → PairingService` (singleton), the two
    `IControlConnectionHandler`s, `TimeProvider.System` if not registered (`TryAddSingleton`).
11. **CREATE** tests (§6) under `tests/NetworkTester.Engine.Tests/Security/`, `Control/`, `Pairing/`,
    `Platform/Windows/`, golden frames under `tests/NetworkTester.Engine.Tests/GoldenFrames/Pairing/`
    (`.bin` + pretty `.json` twin, written by an opt-in `[Fact(Skip = "regenerate locally")]`, P-14 rules).
12. Run §6 until green; tick §1; set `status: done`.

### Pseudocode for the non-obvious parts

**Identity load (once, at engine start, before the listener binds).**
```csharp
var result = _keyStore.TryLoad(_paths.IdentityKeyPath);
switch (result)
{
    case KeyLoadResult.Loaded l:
        try { (id, pkcs8, der) = IdentityBlob.Parse(l.PlaintextBlob); }   // throws FormatException → Corrupt
        finally { CryptographicOperations.ZeroMemory(l.PlaintextBlob); }
        break;
    case KeyLoadResult.Missing:
        (id, pkcs8, der) = Create(); Save(); break;                        // first run
    case KeyLoadResult.NotForThisUser:
    case KeyLoadResult.Corrupt:
        (id, pkcs8, der) = Create(); Save();                               // overwrite (§8 Q3)
        replacedReason = PairingTexts.IdentityReplaced;                    // "This copy's identity belongs to another PC or user, so it has a new identity. Pair it again with the other devices."
        await _activity.AppendAsync(PairingActivity.IdentityChanged(...), ct);
        break;
}
cert = _loader.CreateServerCertificate(pkcs8, der);  ZeroMemory(pkcs8);
await EnsureLocalDeviceRowAsync(id, ct);   // IDeviceStore.SaveLocalAsync: Id = id, Name defaults to ILocalSystemInfo.Hostname
```
The old peers in `Devices` are kept on identity replacement (they still trust the old identity, so they will drop
this copy silently — the rows then read "not paired there" when dialled); §8 Q3.

**Server accept (one task per accepted socket; never on the accept loop).**
```csharp
var remoteIp = AddressNormalizer.Normalize(((IPEndPoint)socket.RemoteEndPoint!).Address);
if (_throttle.IsBlocked(remoteIp, now)) { _refused.Count(remoteIp, now); socket.Close(0); return; }
using var hs = CancellationTokenSource.CreateLinkedTokenSource(ct); hs.CancelAfter(5 s via TimeProvider);  // G13
var ssl = new SslStream(new NetworkStream(socket, ownsSocket: true), leaveInnerStreamOpen: false);
CertificateVerdict verdict = Unknown;
options.RemoteCertificateValidationCallback = (_, cert, _, _) =>
{
    if (cert is null) return false;
    verdict = _pins.Classify(Fingerprint.FromCertificateDer(cert.GetRawCertData()));
    return verdict is Pinned or Pending or PairOnly;                      // Denied/Unknown → SChannel aborts (G4)
};
try { await ssl.AuthenticateAsServerAsync(options, hs.Token); }
catch { _throttle.RecordFailure(remoteIp, now); _refused.Count(remoteIp, now); await ssl.DisposeAsync(); return; }  // silent
if (!CipherSuitePolicy.IsAllowed(ssl)) { log suite; close silently; return; }
var hello = await ReadHelloAsync(ssl, 5 s);                                // null/invalid → close silently (unauthenticated)
if (!PurposeAllowed(verdict, hello.Purpose)) { close silently; return; }   // Pinned: test|peerLink|reachability; Pending: reachability; PairOnly: pair
if (verdict is Pinned p && p.Peer != new DeviceId(hello.DeviceId)) { log mismatch; close silently; return; }
var version = ProtocolVersions.Choose(hello.MinVersion, hello.MaxVersion);
if (version is null) { send Error{UnsupportedVersion, "1..1"}; close; return; }            // authenticated → may send
if (!_caps.TryEnter(hello.Purpose)) { send Error{Internal, "too many connections"}; close; return; }  // §8 Q6
send HelloAck(...observedSourceAddress = remoteIp...);
AuthenticatedConnectionAccepted?.Invoke(...) when verdict is Pinned;
await handlers[hello.Purpose].HandleAsync(connection, ct);                 // finally: _caps.Exit, registry remove
```

**Pairing, server side (`PairingServerHandler`, the device that pressed Show a code).**
```
window must be Waiting/WrongTry/Contact-free; else Error{PairingBusy} (P-7.3) and close.
state → Contact(code, fromIp, hello.DeviceName)                              // "Branch-05 (10.50.0.9) is pairing…"
read PairStart within 15 s total budget; tries++  ← counts NOW (G12)
validate ya (32 B), adA == lv(hello.deviceId) ‖ lv(observed client fp)   else Error{IdentityMismatch}, close
ci  = "NetworkTester-pair-v1" ‖ lv(clientFp) ‖ lv(serverFp)              // as observed in THIS TLS session
cpace = CPaceSession.CreateResponder(codeAscii, ci, nonceClient ‖ nonceServer, adB)
cpace.ReceivePeerShare(ya, adA) ; send PairChallenge{yb, adB, tagB}
read PairConfirm; if !cpace.VerifyPeerTag(tagA):
     triesLeft = 5 - tries; send Error{WrongCode, triesLeft}; close;
     state → triesLeft == 0 ? Closed(5) : WrongTry(code, fromIp, triesLeft)   // validator.PairingWindowOpen = triesLeft > 0
     return
tries--  (this try succeeded)  ; send PairIdentity(server) ; read PairIdentity(client)
check SHA-256(client.certificateDer) == observed client fp   else Error{IdentityMismatch}, close (no pin)
check !IsDenied(clientFp)                                    else close silently
pins.AddPending(clientFp, clientId, 30 s)
dialBack = client.advertisedAddress empty ? "skipped" : await DialBackAsync(client, 5 s)   // purpose "reachability", then Bye
viaNat   = observed client IP ∉ resolved(client.advertisedAddress)
send PairResult{dialBack, observedSourceAddress, viaNat, canDial = dialBack=="ok" ? "both" : "clientToServer"}
persist: IDeviceStore.UpsertPeerAsync(peer{..., DialDirections = both ? Both : PeerToThis, ViaNat, PairedBy = local user}),
         default LinkSettings (store defaults), pins.Pin(clientFp, clientId), Activity Paired
discard code (zero), validator.PairingWindowOpen = false, state → Paired(peer)
```
Client side mirrors it: verify `tagB` (on mismatch still send a `PairConfirm` carrying its own tag so the server
records the wrong try and returns `triesLeft`), verify the server's `PairIdentity` certificate against the TLS
fingerprint, `AddPending(serverFp)` before sending its own `PairIdentity` (so the dial-back authenticates), then
on `PairResult` persist the peer (`DialDirections = both ? Both : ThisToPeer`) and write its own `Paired` row.
Any failure after `AddPending` removes the pending entry; nothing is persisted.

**Dial classification (`ControlDialer`).**
```
addresses = await Dns.GetHostAddressesAsync(host, AddressFamily.InterNetwork, ct)   // IP literal: no DNS
   SocketException(HostNotFound|NoData|TryAgain) or empty → DnsFailed  "Could not find <name>: check the address."
for each address: connect with 5 s timeout
   ConnectionRefused → remember Refused ; NetworkUnreachable|HostUnreachable → NoRoute ; timeout → TimedOut
first connected → TLS (ClientCertificateContext = own; validation: purpose pair → accept any not-denied, else IsExpected)
   server cert ≠ expected pin → IdentityChanged  "<name>'s identity changed - re-pair."
   handshake exception, or closed before HelloAck (G3) → NotPaired (pin known) / TlsFailed (other)   (§8 Q4 texts)
send Hello ; read HelloAck (5 s) ; Error{UnsupportedVersion} → VersionMismatch "<name> runs <v>; this needs protocol <range>. Update <name>."
precedence when several addresses fail: Refused > NoRoute > TimedOut (a refusal proves the host is up)
```

### Integration points
| Concern | Change |
| --- | --- |
| DI (Engine) | `AddNetworkTesterEngine()` — task 10 |
| DI (Windows) | `AddNetworkTesterWindowsPlatform()` — task 6 |
| Packages | `Directory.Packages.props`: ProtectedData, CPace dependency (task 2) |
| Storage | none new: `Devices`, `RevokedIdentities`, `Activity` tables already exist (PRP 05). No migration. |
| Engine start | PRP 08's `EngineHost.StartAsync` calls `IdentityProvider.LoadOrCreateAsync`, `PinnedCertificateValidator.ReloadAsync`, then `ControlListener.Start` |
| Files written | `data\identity.key` (+ transient `data\identity.key.tmp`). Nothing else — unless the Spike forced the G1 fallback, which writes a CNG key under `%APPDATA%\Microsoft\Crypto\Keys` and must be called out, cleaned and recorded |
| Activity texts | `PairingActivity` (below) |

Activity rows written by this PRP (wording from `Activity.dc.html`):

| Kind | EventText | DevicesText | StartedByText | GrantedText | VolumeBytes | OutcomeText | OutcomeTone |
| --- | --- | --- | --- | --- | --- | --- | --- |
| `Paired` | "Paired" | "HQ ↔ Branch-03" | "a.lee" (local user) | "Fingerprint 2B90-44AF-1C7D" (peer's) | null ("—") | "Paired" | Normal |
| `Revoked` (builder only) | "Revoked" | "Branch-06" | "a.lee" | "Identity added to deny list" | null | "Revoked" | Warn |
| `RefusedConnections` | "Refused connections" | "from 203.0.113.7" | "not a paired device" | null | null | "14 refused in 5 min, dropped silently" | Error |
| `IdentityChanged` | "Identity changed" | "HQ" | "—" | "New fingerprint 9C11-07D2-A4E8" | null | "This copy's identity belongs to another PC or user" | Error |

## 6. Validation loop

### Level 1 — build & style
```bash
dotnet build NetworkTester.sln -warnaserror
dotnet format NetworkTester.sln --verify-no-changes
```

### Level 2 — unit and loopback tests
All tests follow PRP 22 (naming, `-c Release`, fakes, the loopback harness on random ports, `FakeTimeProvider`).
Two in-process "devices" = two `IdentityProvider`s over two throwaway data folders, two in-memory or SQLite stores
(PRP 22 fixture), two listeners on `127.0.0.1:0`.

| Test | Asserts |
| --- | --- |
| `CPaceSession_DraftTestVectors_MatchByteForByte` | Generator, Ya, Yb, K, ISK and both tags equal the draft's appendix vectors for CPACE-X25519-SHA512 (revision named in the spike report) |
| `CPaceSession_SameCodeBothSides_TagsVerify` | Initiator and responder with the same PRS/CI/sid verify each other's tags |
| `CPaceSession_DifferentCodes_TagVerificationFails` | One digit different → both `VerifyPeerTag` false |
| `CPaceSession_DifferentChannelIdentifier_TagVerificationFails` | Same code, CI built from a different fingerprint (MITM view) → fails |
| `CPaceSession_NeutralElementShare_Throws` | All-zero / low-order point → `CryptographicException` |
| `CPaceSession_Dispose_ZeroesSecrets` | Internal test hook shows scalar and ISK buffers all zero after `Dispose` |
| `IdentityBlob_RoundTrip_PreservesIdKeyAndCertificate` | Parse(Write(x)) == x; truncated / bad lengths → `FormatException` |
| `DpapiKeyStore_SaveThenLoad_ReturnsLoaded` | Real DPAPI, throwaway folder |
| `DpapiKeyStore_BlobProtectedWithOtherEntropy_ReturnsNotForThisUser` | Simulates another user/PC: a file with the right magic but a DPAPI blob made with a different entropy → `NotForThisUser` |
| `DpapiKeyStore_WrongMagic_ReturnsCorrupt` · `DpapiKeyStore_MissingFile_ReturnsMissing` | — |
| `DpapiKeyStore_Save_WritesOnlyInsideDataFolder` | Uses PRP 22's "every written path is inside the app folder" helper; no `.tmp` left behind |
| `IdentityProvider_NoKey_CreatesAndSavesIdentity` | Fake key store: `Save` called once, `CreatedThisStart`, local device row saved with Name = hostname |
| `IdentityProvider_ExistingKey_LoadsSameFingerprint` | Two starts → same `DeviceId` and `Fingerprint` |
| `IdentityProvider_KeyNotForThisUser_CreatesNewIdentityWithReason` | Fake store returns `NotForThisUser` → new id, `ReplacedReason` = "This copy's identity belongs to another PC or user, so it has a new identity. Pair it again with the other devices.", one `IdentityChanged` Activity row |
| `IdentityProvider_KeyCorrupt_CreatesNewIdentity` | — |
| `WindowsCertificateLoader_LoadedIdentity_ServesMutualTlsOnLoopback` | A real `SslStream` server and client handshake with certificates from the loader (proves G1 on this PC) |
| `PinnedCertificateValidator_PinnedFingerprint_ClassifiesPinned` · `_UnknownOutsideWindow_ClassifiesUnknown` · `_UnknownInsideWindow_ClassifiesPairOnly` · `_DeniedInsideWindow_ClassifiesDenied` · `_PendingExpired_ClassifiesUnknown` | Classification table |
| `CipherSuitePolicy_Tls12NonGcmSuite_IsNotAllowed` · `_Tls13AnySuite_IsAllowed` | Allow-list |
| `ControlConnection_FramesBothWays_SeqStartsAtOneAndIncreases` | Over a loopback TLS pair |
| `ControlConnection_NonIncreasingSeq_ClosesConnection` | Raw frame with seq 1 twice → `Completion` done, `ReceiveAsync` null |
| `ControlConnection_NoFrameFor30Seconds_Closes` | `FakeTimeProvider` advanced 31 s |
| `ControlConnection_PingEvery10Seconds_AnsweredAndNotSurfaced` | `ReceiveAsync` never returns a `Ping` |
| `ControlConnection_UnknownType_RepliesUnsupportedTypeAndStaysOpen` | P-3 |
| `ControlConnection_ConcurrentSends_DoNotInterleave` | 100 parallel `SendAsync` → 100 well-formed frames, seq 1..100 (G6) |
| `ControlConnection_OversizedFrame_Closes` | Length 65,537 → closed, no `Error` sent (P-3) |
| `ControlListener_UnpairedClient_ReceivesNoApplicationFrameAndIsClosed` | Client with an unknown cert: no `Envelope` ever readable; socket closed ≤ 5 s (G4) |
| `ControlListener_RevokedClient_IsDroppedSilently` | Pinned then `Unpin(deny: true)` → same as unpaired, even with a pairing window open |
| `ControlListener_HelloDeviceIdNotMatchingPin_IsDroppedSilently` | Pinned cert, foreign `deviceId` in `Hello` |
| `ControlListener_SixthFailedHandshakeInOneMinute_ClosedBeforeTls` | Five failures then the sixth socket closes without a ServerHello; after 61 s (fake time) handshakes resume |
| `ControlListener_SilentClientAfterTcpConnect_ClosedAfter5Seconds` | G13 |
| `ControlListener_NinthConcurrentTestConnection_Refused` | 8 `test` connections open; the 9th gets `Error{Internal}` and closes; `peerLink` not counted |
| `ControlListener_RefusedConnections_OneActivityRowPerSourcePerFiveMinutes` | 14 refusals → one row, OutcomeText "14 refused in 5 min, dropped silently", DevicesText "from 127.0.0.1" |
| `ControlListener_CloseConnectionsForFingerprint_ClosesOpenSessionsAtOnce` | Revoke kills open sessions |
| `ControlDialer_UnknownHost_ReturnsDnsFailedText` | `nosuchhost.invalid` → "Could not find nosuchhost.invalid: check the address." |
| `ControlDialer_ClosedPort_ReturnsRefusedNotRunningText` | "Network Tester is not running there." |
| `ControlDialer_ConnectTimesOut_ReturnsFirewallText` | Fake socket connector (internal seam) times out → "No answer on port 47200 after 5 s. This is usually a firewall drop, not a wrong code. Ask the other person to check the line under their code." with the *configured* port |
| `ControlDialer_ServerPresentsDifferentCertificate_ReturnsIdentityChanged` | "Branch-02's identity changed - re-pair." |
| `ControlDialer_ServerOffersNoCommonVersion_ReturnsVersionMismatchText` | Fake server answering `Error{UnsupportedVersion, "2..3"}` |
| `ControlDialer_ServerDropsUnknownClient_ReturnsNotPaired` | G3 |
| `DialFailureMessages_EveryLayer_MatchesProtocolTable` | Theory over P-11 rows; port and names substituted |
| `PeerAddressTests.Parse_HostPortForms_ParseOrReject` (Domain.Tests) | "branch05.example.lan", "10.20.0.5:47300", "[fd00::5]:47300"; ":0", ":70000", "" rejected |
| `PairingService_NoWindowOpened_WindowIsOff` | Default state `Off`; validator window closed |
| `PairingService_OpenWindow_EightDigitCodeValidTenMinutes` | 8 digits, `DisplayText` "dddd dddd", expires now + 10 min |
| `PairingService_NewCode_ReplacesOldCode` | Old code no longer pairs |
| `PairAsync_CorrectCode_BothSidesPinAndRecordPaired` | Both stores hold the other peer with the right fingerprint; both Activity logs have a `Paired` row; outcome texts "Paired with <name> · v1.0.0", fingerprint short form + "(should match the one on <name>'s screen)", "Both devices" |
| `PairAsync_CodeUsedOnce_SecondPairingRefused` | After success the window is `Paired` and a second client gets `NotPairing` |
| `PairAsync_WrongCode_ReturnsTextWithFourTriesLeft` | "The code did not match. Check the 8 digits with the other person and press Pair again (4 tries left)."; server state `WrongTry(…, 4)` |
| `PairAsync_FiveWrongCodes_ClosesWindow` | 5th → server `Closed(5)`; a 6th attempt with the right code gets `NotPairing` |
| `PairAsync_ClientAbortsAfterChallenge_CountsAsWrongTry` | G12 |
| `PairAsync_ConcurrentSecondClient_ReturnsBusy` | P-7.3 |
| `PairAsync_AfterTenMinutes_ReturnsNotPairingAndWindowExpired` | `FakeTimeProvider` |
| `PairAsync_MitmTerminatingTls_FailsAndPinsNothing` | A TLS-terminating proxy with its own certificate relays frames both ways: CPace fails on both sides, nothing stored, both see failure |
| `PairAsync_ServerIdentityCertificateNotTlsCertificate_ReturnsIdentityMismatch` | Tampered `PairIdentity.certificateDer` |
| `PairAsync_DeniedIdentityInsideOpenWindow_DroppedSilently` | Deny list wins over an open window |
| `PairAsync_DialBackSucceeds_DialDirectionsBoth` · `PairAsync_DialBackFails_ClientToServerOnly` | Client listener stopped before step 8 → server stores `PeerToThis`, client `ThisToPeer`, "Only <client name>" |
| `PairAsync_SourceAddressDiffersFromAdvertised_ReportsViaNat` | Client binds `127.0.0.2`, advertises `127.0.0.1` → `ViaNat` true both sides |
| `PairAsync_StopPressed_ReturnsCancelledAndStoresNothing` | — |
| `PairAsync_InvalidCode_ReturnsInvalidInputWithoutDialling` | 7 digits / letters |
| `PairingTranscript_FixedScalarsAndCode_MatchesGoldenFrames` | Fixed GUIDs `11111111-…`, nonces, scalars → frames 1–8 equal `GoldenFrames/Pairing/*.bin` |
| `PairingBodies_MalformedFields_RejectedWithBadMessage` | `ya` 31/33 B, bad base64, `certificateDer` 9 KiB, port 0 — each a named theory row |
| `PairingSecrets_NeverAppearInLogs` | Capture `ILogger` output and Activity rows during a full pairing: neither the digits nor base64 of `ya`, `yb`, tags or the private key appear |

```bash
dotnet test tests/NetworkTester.Engine.Tests/NetworkTester.Engine.Tests.csproj -c Release --filter "FullyQualifiedName~Security|FullyQualifiedName~Control|FullyQualifiedName~Pairing"
dotnet test NetworkTester.sln -c Release
```

### Level 3 — run it
There is no UI yet. Run the Engine-level smoke test on two real PCs (or a PC and a VM) when available:
- [ ] `PairingSmoke` (an `[Trait("Category","Manual")]` test, skipped by default) pairs two engines across a real
      LAN; both data folders contain only `networktester.db*` and `identity.key`.
- [ ] Copy one data folder to another Windows user: on start, a new identity and the `IdentityChanged` row; the
      other PC's listener drops it silently.
- [ ] Block TCP 47200 on one PC's firewall: the other gets the firewall-drop text, not a wrong-code text.
- [x] Nothing new under `%APPDATA%\Microsoft\Crypto\Keys`, `%LocalAppData%`, `%TEMP%` or the certificate stores
      after a run (unless G1's fallback was required, in which case the key is gone after close).

## 7. Anti-patterns

- ❌ Don't hash or HMAC the code as a proof, and don't send it in any form — CPace only (CLAUDE.md § Security).
- ❌ Don't validate peers against the Windows CA store, chains, names or revocation lists — fingerprints only.
- ❌ Don't import the certificate into a Windows certificate store, and don't use `DataProtectionScope.LocalMachine`.
- ❌ Don't send `Error` or any frame to an unpaired or revoked peer; don't log its certificate bytes either
  (log the short fingerprint and source IP only).
- ❌ Don't count only `tagA` mismatches as wrong tries (G12).
- ❌ Don't persist a pin before `PairResult`; don't keep a pending pin longer than its 30 s.
- ❌ Don't put secrets in exception messages, `ToString()`, log scopes or Activity text.
- ❌ Don't compose the key path yourself — `IAppPaths.IdentityKeyPath` (CLAUDE.md § Portability).
- ❌ Don't create a second frame reader, a second envelope type or parallel `*Body` records — PRP 06's types only.
- ❌ Don't hard-code 47200 in a message — the configured port (P-11).
- ❌ Don't use `X509Certificate2(byte[])` constructors (SYSLIB0057) or `CipherSuitesPolicy` (G2).

## 8. Open questions

| # | Question | Blocking? | Default if unanswered |
| --- | --- | --- | --- |
| 1 | `System.Security.Cryptography.ProtectedData` pin. | — | Closed: PRP 00 pins it at 10.0.15; this PRP adds only the `PackageReference`. |
| 2 | The Spike found no acceptable CPace library. | **yes** for pairing | contracts § 8: 07 is blocked; there is no non-PAKE fallback. Build everything else (identity, TLS, dialer, listener), stop before task 9, set `status: in-progress` and report the blocker; never ship a pairing path without the PAKE. |
| 3 | A data folder alternately used by two Windows users would flip identities on each start (each overwrite destroys the other's key). | no | Overwrite (FEATURES 2.7.8: "creates a new identity"); the `IdentityChanged` row says so. Keep existing peer rows (they become "not paired there" until re-paired). |
| 4 | P-11 has no texts for `NotPaired` and `TlsFailed`. | no | `NotPaired`: "<name> does not accept this device: it is not paired there, or it revoked this device. Pair again." `TlsFailed`: "Could not set up a secure connection with <name>. Check that both devices run Network Tester." Add both to protocol.md P-11 and record. |
| 5 | Wording when only one direction can dial ("Who can start tests"). | — | Moved to PRP 16 (`DisplayText.WhoCanStartTests`, its § 8); `PairedPeer` carries data only. |
| 6 | P-10 has no code for "connection cap reached" (P-5's 8-connection cap). | no | `Error{code: "Internal", detail: "too many connections"}` then close; propose a `ConnectionLimit` code in P-10. |
| 7 | Owners of the two DI extension files. | — | Closed in contracts.md § 5.3: `EngineServiceCollectionExtensions` owner 07 (task 10 creates it), `AddNetworkTesterWindowsPlatform` owner 05 (task 6 extends it). |
| 8 | `PairingBusy` has no P-11 text. | no | "<address> is pairing with another device right now. Try again in a minute." |
| 9 | Does the dialled side need to *show* "the address it was reached on is not the one it advertises" (FEATURES 2.1 How it works)? | no | Log it (Information) and keep it out of the UI in the MVP. |
| 10 | A pairing client that is itself unreachable (no listener because its Responder failed to start) cannot be dialled back. | no | `dialBack: "failed"` → one-way pair; the modal says "Only <name>". |

## Deviations

Built 29 Nov 2026 on the development PC (Windows 11 26300, .NET 10.0.15, SDK 10.0.404).

**Spike items not proven (docs/spike-report.md, copied before writing code)**
1. *SChannel accepts the DPAPI-decrypted key without persisting it* — **not proven**; the proven fallback (e′) is used:
   `WindowsCertificateLoader` imports the PKCS#8 into the named Microsoft Software KSP key `NetworkTester-<DeviceId>`
   (`NCryptImportKey` + `NCRYPTBUFFER_PKCS_KEY_NAME`), binds the certificate with `CopyWithPrivateKey`, and never tries
   an in-memory key (each refusal writes Schannel event 36869). One key file sits in `%APPDATA%\Microsoft\Crypto\Keys`
   while the app runs — the exception the user accepted on 29 Nov 2026 (CLAUDE.md § Portability). It is deleted by
   `IdentityProvider.DisposeAsync` and, after a crash, at the next start of the same identity. A crashed run whose
   identity is then *replaced* (key file of another user / corrupt) leaves its key under the old id: only `Remove.cmd`
   / Remove from this PC (PRPs 21 / 20, prefix `NetworkTester-`, already in their text) clean that one.
2. *TLS 1.3 vs 1.2 on Win 10 / Server* — not run (one PC). Every handshake is checked after the fact by
   `CipherSuitePolicy` (TLS 1.3 any suite; TLS 1.2 ECDHE + AES-GCM only) and closed silently otherwise.
3. *DPAPI copy to another user / PC* — not run. The spike's PRP 01 § 8 Q2 default (MachineGuid-derived entropy) was
   **not** added: this PRP's § 5 fixes the blob format with the constant entropy `NetworkTester.identity.v1`, and
   CurrentUser DPAPI already binds the blob to the Windows user. Open question for the user: add MachineGuid entropy
   (separates a domain user's roaming copy onto a second PC; cloned VMs still share it)?

**Contract changes (contracts.md updated in the same piece of work)**
4. `ICertificateLoader` takes the `DeviceId` on both methods: `CreateServerCertificate(DeviceId, pkcs8, der)` and
   `RemoveLeftoverKey(DeviceId)` — the key name derives from the device id (G1), which a parameterless
   `RemoveLeftoverKey()` cannot know.
5. `ControlListener`, `ControlDialer` and `PairingService` have **internal** constructors (they take internal types:
   `IControlConnectionHandler`, `LocalHelloFactory`, `ConnectionRegistry`, `ISocketConnector`, `PairingWindow`,
   `PairingClient`) and are registered by factory in `AddNetworkTesterEngine`. `ControlListener` takes
   `ConnectionRegistry` and `RefusedConnectionAggregator` instead of `IActivityLog`. A later handler of the same
   purpose replaces an earlier one (PRP 08 / 20 extend by registering theirs).
6. `DialRequest` gained `BindAddress` (the local interface address; also what the NAT test binds to);
   `DialOutcome` gained `RemoteErrorCode` (an `Error` sent instead of `HelloAck`, e.g. `Internal` at the cap).
7. `PinnedCertificateValidator.Classify` is internal (it returns the internal `CertificateVerdict`); added
   `RemovePending` and `IsDenied`; `IsExpected` also accepts a live pending pin (the dial-back authenticates with it).
8. `PeerAddress` API: `PeerAddress(Host, Port)`, `TryParse(text, defaultPort, out)`, `Parse`, `ToDisplayText(defaultPort)`.
9. `NetworkTesterDefaults` gained `ControlConnectTimeout` (5 s), `PairingExchangeTimeout` (15 s),
   `PairingDialBackTimeout` (5 s), `PairingPendingPinLifetime` (30 s) — P-13 values that had no constant.
10. protocol.md: P-11 gained the § 8 Q4 texts (`NotPaired`, `TlsFailed`) and the § 8 Q8 `PairingBusy` text; P-10 notes
    the cap's `Error{Internal, "too many connections"}` (§ 8 Q6, `ConnectionLimit` proposed for later).

**Behaviour choices the PRP left open**
11. Texts with no source, all in `PairingTexts`: invalid code "Enter the 8 digits shown on the other device.",
    invalid address, "Pairing stopped." (Cancelled), `IdentityMismatch` and "stopped answering" (TimedOut mid-exchange).
    The wrong-code text says "1 try left" for one (P-11 writes "N tries left").
12. Activity rows: where § 5's table says null ("—") for `StartedByText` / `GrantedText`, the row stores
    `DisplayText.Dash` because `ActivityEntry`'s texts are non-nullable. Refused connections counts TLS failures,
    throttled closes and drops after TLS (wrong device id, purpose not allowed).
13. A pinned peer may also use purpose `pair` while a window is open (re-pairing). The listener classifies the
    certificate again after `Hello`, so a revoke or a closed window between the handshake and the Hello wins.
14. `PairAsync_CorrectCode_BothSidesPinAndRecordPaired` asserts the data (`Name`, `AppVersion` "1.0.0", fingerprint,
    `DialDirections`), not the strings "Paired with <name> · v1.0.0" / "Both devices": § 5 and § 8 Q5 give those texts
    to PRP 16 (`DisplayText.WhoCanStartTests`, `Fingerprint.ShortForm`).
15. Golden pairing frames live in `tests/NetworkTester.Engine.Tests/Golden/Pairing/` (PRP 22 T-8, already copied to
    output), not `GoldenFrames/Pairing/`. They are built from the shared `PairingFrames` builders and fixed-scalar
    `CPaceSession`s with fixed certificate bytes and nonces (a live TLS session has random fingerprints and nonces);
    regenerated only by the skipped `Golden_Regenerate_Pairing`.
16. `PeerAddressTests.Parse_HostPortForms_ParseOrReject` is two theories, `Parse_HostPortForms_Parse` and
    `Parse_HostPortForms_Reject`. `PairingBodies_MalformedFields_RejectedWithBadMessage` checks the parser
    (`PairingWire.TryRead`) per field; `PairingBodies_MalformedPairStartOnTheWire_RepliesBadMessageAndCountsATry`
    checks the wire answer once.
17. `AddNetworkTesterEngine` is created but not yet called from `AddNetworkTesterApp` (its `ANCHOR PRP-08` stays):
    PRP 08's `EngineHost` owns the start order (identity → pins → listener).
18. `Directory.Packages.props` already pinned BouncyCastle.Cryptography 2.6.2 (MIT) for the Spike; only its comment
    changed. Engine references it; Platform.Windows references System.Security.Cryptography.ProtectedData.

**Bugs found while building (a test that fails once is a bug)**
19. `PairAsync_ConcurrentSecondClient_ReturnsBusy` failed in every Release run at first: "Expected … Failure =
    PairingFailure.Busy … but found … Failure = PairingFailure.NotPairing, Text = "127.0.0.1:58932 is not pairing right
    now, or its code expired. Ask for a new code."". The server sends `Error{PairingBusy}` and closes before the client
    writes `PairStart`; the failed write hid the buffered Error. Fixed in `PairingClient`: on a failed write it reads
    the frames received before the close and maps their Error.
20. The known `PortReservationTests.ReserveTcpAndUdp_PortIsFreeForBothUntilReleased` failed 2 of 25 full Engine runs,
    every time with: "System.InvalidOperationException : No loopback port free for both TCP and UDP after 50
    attempts." at `PortReservation.ReserveTcpAndUdp()` (PortReservation.cs line 56). Cause: this PC excludes blocks of
    UDP ports (Hyper-V / WSL, `netsh int ipv4 show excludedportrange protocol=udp`: e.g. 59752–60151) and ephemeral
    numbers are handed out in sequence, so all 50 neighbouring tries fell in one excluded block; this PRP's many
    loopback connections move the ephemeral counter faster. Swapping to TCP-first did not help (3 of 30 runs, same
    message). Fixed in the helper (PRP 22's): after a failure the next candidate jumps a prime stride (397) across the
    dynamic range — 0 failures in 30 further full runs.

**Level 3 (run it)**
21. Done on this PC: the full Engine suite left no `NetworkTester-` key in `%APPDATA%\Microsoft\Crypto\Keys` (103 key
    files before and after, none carrying the prefix), `Cert:\CurrentUser\My` unchanged (8 / 8), and the only new
    `%TEMP%` entries were the .NET SDK's own (`Microsoft.NET.Workload_*.log` and two random-named folders created by
    `dotnet test`).
22. **Not run — needs a second PC or a second Windows user:** `PairingSmoke` (written: `Pairing/PairingSmokeTests.cs`,
    `[Trait("Category","Manual")]`, skipped, driven by `NETWORKTESTER_SMOKE_*` variables); copying the data folder to
    another Windows user; blocking TCP 47200 on one PC's firewall (also needs a firewall rule, which the app and this
    work never add — the firewall-drop text is covered by `ControlDialer_ConnectTimesOut_ReturnsFirewallText`).

**Review fixes (29 Nov 2026, two independent reviews)**
23. *Contract change:* `DialFailure` gained `TooManyConnections`. The dialer used to report every `Error` sent instead
    of `HelloAck` (other than `UnsupportedVersion`) as "Not paired there" / "not pairing", so a paired device at the
    8-connection cap was told to pair again. Now `Error{Internal}` → `TooManyConnections`, text "<name> has too many
    connections open right now. Try again in a minute." (protocol.md P-11 row added, contracts.md updated); any other
    `Error` code before `HelloAck` → `TlsFailed`; `NotPaired` stays "closed before HelloAck" only. `PairingClient` maps
    it to `PairingFailure.Busy` with the dial's text. `ControlListener_NinthConcurrentTestConnection_Refused` now asserts
    the failure and the text.
24. `ControlConnection.SendAsync` closes the connection on every failed write, including the caller cancelling
    mid-write (the close used to be skipped by the rethrow, leaving a half-written frame on an open connection).
25. `ControlDialer.HandshakeAsync` closes the connection when `HelloAsync` throws (caller cancellation — e.g. the 5 s
    dial-back budget — or a missing local row); it used to leak the SslStream, socket and read loop.
26. `HostResolver` treats every `SocketException` from name resolution as "DNS failed" (it named only HostNotFound /
    NoData / TryAgain, so NoRecovery escaped `DialAsync` against `IControlDialer`'s contract). Not unit-tested: there is
    no resolver seam and a real NoRecovery cannot be produced on demand; the code path is the same `return []`.
27. `ControlListener.ServeAsync` catches and logs (event 7046, Warning, exception type + exception) any handler fault
    such as a store write failing, so one connection's fault no longer goes unobserved or fails `StopAsync`.
    `PairingServerHandler` refuses a `Hello` carrying this device's own id with `Error{IdentityMismatch}` before the
    window counts it (the device store would throw on such a peer).
28. `PairingServerHandler` now stores the peer and pins it BEFORE sending `PairResult`, and writes the Paired Activity
    row with the listener's stop token instead of the 15 s exchange budget: the client can no longer pin a pairing the
    server failed to keep. Residual, accepted: if sending `PairResult` itself fails, the server keeps the pin while the
    client reports a failure; pairing again overwrites it (a pinned peer may re-pair, deviation 13).
29. `IdentityProvider`: when anything after the KSP import fails (local row, IdentityChanged row, cancellation), the
    certificate is disposed and the named `NetworkTester-<id>` key deleted before rethrowing
    (`IdentityProvider_StoreFailsAfterKeyImport_RemovesTheKspKey`).
30. `RefusedConnectionAggregator` logs every exception from the Activity write (Engine cannot name EF Core / SQLite
    types, so the old `IOException or InvalidOperationException` filter let real store faults fault the write task and
    `DisposeAsync`) — `RefusedConnectionAggregator_StoreThrowsAnyException_LoggedAndDisposeStillCompletes`.
31. `CPaceSession` also zeroes the PRS-derived generator on dispose (added to `SecretBuffersForTest`), the LvCat buffer
    that holds K, and Elligator2's field temporaries; `LvCat` / `PrependLen` now write one exactly-sized array (no
    `List<byte>` growth copies of K). Draft vectors still match byte for byte.
32. `ControlDialer_ConnectTimesOut_ReturnsFirewallText` now exercises the 5 s connect timeout itself (a connector that
    waits on its token, `FakeTimeProvider` advanced 5 s); the immediate `SocketError.TimedOut` case is kept as
    `ControlDialer_ConnectReportsTimedOut_ReturnsFirewallText`.
33. **Open, not dismissed:** a reviewer's first full Release run reported "Failed: 1, Passed: 170, Skipped: 3, Total:
    174 … NetworkTester.Engine.Tests.dll" with the `[FAIL]` block cut off and no .trx, so the test and its message are
    unknown. After the fixes above, 31 full-solution Release runs with every console log kept (one full run plus 30
    `--no-build` runs) had 0 failures, so it could not be captured. It is NOT recorded as stable: whoever sees an Engine
    failure next must keep the whole log (`--logger "trx;LogFileName=run.trx"`) and record the test's message here.
    Fixes 24 and 25 removed two close-on-failure races in the control connection that could plausibly have caused it,
    but that is not proven.
    PRP 09 fixer, 29 Nov 2026: one Engine failure was captured from its trx, but it is a PRP 09 test (it did not exist when
    this item was opened), so it is not proven to be the same one: `TcpConnectLoopbackTests.RunAsync_TenAttempts_AllConnectedAndPositive`
    — "System.TimeoutException : The operation has timed out." at `serve.WaitAsync(5 s)`. Root cause reproduced and fixed in
    PRP 09 Deviation 37 (the TCP data port's accept ran on the thread pool). This item stays open for the PRP 07 one.
    PRP 10 builder, 29 Nov 2026: one Engine failure seen in a filtered Release run (console log kept), a PRP 08 test:
    `ResponderSessionHostTests.ResponderSessionHost_InitiatorFallsSilent_DeadManEndsSessionAtGrantedPlusFive` —
    "Expected pair.Responder.Sessions.TryGetArmed(token, out _) to be False, but found True." Root cause (a test race, not
    the product): the test waited for `FakeTestResponder.Ended`, which fires inside the fake's `ServeAsync`, BEFORE
    `ResponderSessionHost.ServeAsync`'s `finally` disarms the session; with the fake clock nothing else waits, so the
    final assertion could run before the disarm. Fixed: the test now waits for the host's `SessionEnded` event (raised
    after the disarm). Not proven to be the PRP 07 one either; this item stays open.
    PRP 13 fixer, 29 Nov 2026: one Engine failure captured from its trx (`fixer1`), a PRP 08 test, so again not proven to be
    the PRP 07 one: `SessionTableTests.SessionTable_TryGetArmed_DoesNotAllocate` — "Expected value to be 0L because the probe
    path looks sessions up for every packet, but found 5352L". `TryGetArmed` allocates nothing (a loop over an array and a
    struct `Equals`); the bytes were runtime work on the test thread during the measured loop (the loop ran at tier 0 and
    was compiled on that thread by on-stack replacement; whether that needs type loads depends on what parallel tests
    already loaded). Fixed: the loop is its own `AggressiveOptimization` method (no OSR) and runs once as a warm-up before
    the measured pass, as `HotPathAllocationTests` measure after warm-up. This item stays open.
34. **Code review fixes, 30 Nov 2026** (`/code-review high` of pairing, TLS and the control channel):
    - The server commits through `PairingWindow.TryCommit` (replaces `IsCurrent`): after it, Stop pairing, New code or
      expiry no longer hide a stored pairing (`Succeed` still shows Paired unless a new code is on screen). If the store,
      pin or `PairResult` send fails after the row was written, the row is undone (a new peer is deleted and unpinned, a
      re-paired one gets its old row back) and the code stays usable. **Contract change:** `IDeviceStore.DeletePeerAsync`
      (contracts.md § 5.2), used only for that undo. `window.Succeed` now runs before the Activity row.
    - Both sides refuse (IdentityMismatch) a device id that is already a peer row with another fingerprint
      (`PairingPeerCheck`): a self-declared id can no longer take over or un-revoke another peer's row and pin.
    - The client stores, pins and writes its Activity row with `CancellationToken.None` once `PairResult` arrived, so Stop
      or the 15 s budget can no longer report a failure for a pairing it keeps.
    - `HandshakeThrottle` also caps handshakes in progress (`MaxPendingHandshakes` 64, `MaxPendingHandshakesPerSource`
      16, Domain defaults) and prunes stale IPs past 256; the listener builds its `SslStreamCertificateContext` once per
      start and `AuthenticateAsync` never throws or leaks the socket on an unexpected error.
    - `PairingWindow.TryBegin` returns the ticket it created under the lock.
    - Not changed: the Pair modal's "Pairing failed: " + message follows the app-wide `RunSafeAsync` pattern. A residual
      one-sided case remains by design of the protocol: `PairResult` written into the socket but never read by a client
      that closed at that instant.
