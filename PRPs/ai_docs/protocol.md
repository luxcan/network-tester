# Wire protocol v1 — normative

Source: FEATURES 2.1 (pairing), 2.2 (heartbeat, close), 2.3.1/2.3.2/2.3.3/2.3.8 (tests), 2.7.1 (control
channel), 2.7.2/2.7.3 (caps, lease), 2.7.6 (admission), 2.7.10 (versioning), 2.7.11 (no remote control),
and the latency review's must-fixes (M1 large probes with DF, S4 responder receive times). Types live in
`NetworkTester.Protocol` (PRP 06); the transport (TLS, sockets) is Engine's (PRPs 07–11). "MUST", "MUST NOT",
"SHOULD" are normative. Rule ids `P-n` are cited by PRPs and tests.

The protocol is **OS-neutral**: every time on the wire is nanoseconds (`int64`) or UTC ISO-8601 text, never
raw Stopwatch ticks. A Linux host (Later) must interoperate unchanged.

## P-1 Ports and transports

| Port | Default | Transport | Carries |
| --- | --- | --- | --- |
| Control | TCP 47200 | TLS (P-2) over TCP | Every control message, pairing, peer links |
| Data (TCP) | TCP 47201 | plain TCP | Connect-time attempts, throughput streams (each starts with a 32-byte stream hello, P-12.4) |
| Data (UDP) | UDP 47201 | plain UDP, binary probes (P-8) | Echo probes, MTU probes |

All sessions share the two data ports and are told apart by session token. Ports are configurable
(`Ports.Control`, `Ports.Data`); the data port number is the same for TCP and UDP.

## P-2 TLS

- `SslStream` with `EnabledSslProtocols = SslProtocols.Tls13 | SslProtocols.Tls12`. TLS 1.2 cipher suites
  MUST be restricted to ECDHE + AES-GCM (`CipherSuitesPolicy` where the OS allows it; otherwise rely on the
  SChannel default ordering and record the negotiated suite — the Spike reports what Windows allows).
- **Mutual TLS.** The server requires a client certificate (`ClientCertificateRequired = true`). Both sides
  supply their self-signed certificate via `LocalCertificateSelectionCallback` / `ServerCertificate`.
- `RemoteCertificateValidationCallback` MUST ignore chain/name errors and accept **only** a certificate whose
  SHA-256 fingerprint (over the DER) equals the pinned fingerprint of a non-revoked peer — except inside an
  open pairing window (P-7), where any certificate is accepted for the `pair` purpose only.
- `CheckCertificateRevocationList = false`. Peers are never validated against the Windows CA store.
- Server side, an unpaired/revoked client certificate outside a pairing window: abort the handshake (close
  the TCP connection). Send **nothing**: no alert beyond what SChannel itself emits, no error frame.
- Handshake timeout 5 s. Failed handshakes per source IP: at most 5 per minute; beyond that new connections
  from that IP are closed immediately for the rest of the minute, and counted for the 5-minute aggregated
  "Refused connections" activity row.
- The client records the negotiated protocol (`SslStream.SslProtocol`) — results store it.

## P-3 Framing

```
+----------------+---------------------------------------------+
| length: uint32 | UTF-8 JSON envelope, exactly `length` bytes |
|  big-endian    |                                             |
+----------------+---------------------------------------------+
```

- `1 ≤ length ≤ 65,536` (64 KiB). A length of 0 or above the limit MUST close the connection
  (`FrameTooLargeException`, then `Error{BadFrame}` is NOT sent — the stream is untrusted after a bad length).
- Envelope: `{"type": string, "v": int, "runId": string|null, "seq": int64, "body": object}`.
  - `type`: one of P-4. `v`: the negotiated protocol version (in `Hello` the sender's max).
  - `runId`: upper-case GUID text `"0F8FAD5B-D9CB-469F-A165-70867728950E"` or `null` outside a run.
  - `seq`: per-connection, per-direction, starts at 1, +1 per frame. A receiver MUST close on a non-increasing
    seq (replay inside the TLS stream is impossible, this catches bugs).
- JSON: System.Text.Json **source generation** (`ProtocolJsonContext`), camelCase property names, enums as
  camelCase strings, `null` members omitted on write, **unknown members ignored** on read, numbers never as
  strings. Binary fields are base64 (standard alphabet, padded). Times are `int64` nanoseconds (`...Ns`) or
  ISO-8601 UTC text with `Z` (`...Utc`).
- `runId` is always present (`null` outside a run). A body member that is nullable but has no default (for
  example `HostMetricsDto.wifiSignalPct`, `TcpThroughputSpec.windowOverrideBytes`) is required and therefore always
  written, as `null` when empty; only members with a default are omitted when null.
- **`TestSpec` and other Domain records on the wire:** camelCase names; every `TimeSpan` is `int64`
  nanoseconds through `TimeSpanNanosecondsJsonConverter` (PRP 06; storage JSON keeps STJ's default, PRP 05);
  enums are camelCase strings, except where a member carries `[JsonStringEnumMemberName]` (`IpVersion` →
  `"ipv4"` / `"ipv6"`, PRP 02); `AllowOutOfOrderMetadataProperties = true`, so `$kind` may appear anywhere.
- An unknown `type` → reply `Error{code: "UnsupportedType", detail: <type>}` and keep the connection.
- A body that fails to deserialise or fails validation → `Error{BadMessage}` and close.

## P-4 Message catalogue

| `type` | Direction | Purpose |
| --- | --- | --- |
| `Hello` | client → server, first frame | Version range, identity, purpose, capabilities |
| `HelloAck` | server → client | Chosen version, server identity, capabilities |
| `PairStart`, `PairChallenge`, `PairConfirm`, `PairIdentity`, `PairResult` | both | Pairing (P-7) |
| `TestRequest` | initiator → responder | Ask for one test of a run (or a dry-run grant, `preflight: true`) |
| `TestAccept` | responder → initiator | Granted parameters, session token, MAC key |
| `TestReject` | responder → initiator | Reason (P-9) |
| `Start` | initiator → responder | Begin the armed test now |
| `Progress` | both | 1 s interval records: responder counts, host metrics |
| `Stop` | either | End the test or run now (user Stop, app closing, error) |
| `Result` | responder → initiator | Responder-side report at the end of a test |
| `ResultAck` | initiator → responder | The initiator saved the run; the responder saves its copy with the same outcome |
| `Ping` | either | Liveness; answered with `Ping{reply: true}` |
| `Bye` | either | Orderly close with reason |
| `AddressAnnounce` | either, peer link | "My address is now …" |
| `PeerStatus` | either, peer link | Busy/heavy lease state, clock status, app version |
| `ReachabilityRequest` | either, peer link | "Connect back to my ports and tell me what you saw" |
| `ReachabilityReport` | answer | What the dial-back saw |
| `Error` | either | P-10 |

### P-4.1 Bodies

All field names below are the JSON names. `?` = optional.

**`Hello`** — `minVersion:int, maxVersion:int, appVersion:string, deviceId:guid, deviceName:string,
hostname:string, purpose:"pair"|"test"|"peerLink"|"reachability", nonce:base64(16),
stopwatchFrequency:int64, osBuild:string, osFeatures:[string], capabilities:[string], userName:string,
advertisedAddress:string, controlPort:int, dataPort:int, utcOffsetMinutes?:int`
- `utcOffsetMinutes`: the sender's local offset from UTC (−1,440…1,440), so Copy summary can show each site's
  local time (PRP 19).

**`HelloAck`** — `chosenVersion:int, appVersion, deviceId, deviceName, hostname, nonce:base64(16),
stopwatchFrequency, osBuild, osFeatures, capabilities, observedSourceAddress:string, clock:ClockStatusDto,
utcOffsetMinutes?:int`
- `ClockStatusDto`: `kind:"synced"|"unverified"|"outOfSync"|"unknown", boundMs?:double, reason?:string,
  ownOffsetMs?:double, ownBoundMs?:double, ownCheckedUtc?:string` — the `own*` members are the sender's own SNTP
  check, compared by the peer clock cross-check (measurement.md M-19, PRP 12).
- If no common version: send `Error{UnsupportedVersion, detail:"1..1"}` and close. The client shows
  "Device C runs 1.0, this test needs 1.2 - update Device C" style text (FEATURES 2.7.10).

**`TestRequest`** — `phase:string(PhaseKind), spec:TestSpec ($kind-discriminated), profile:string(ProfileKind),
requestedBy:{userName, deviceName}, preflight:bool, runStartedUtc:string`
- `$kind` values: `udpEcho`, `tcpConnect`, `tcpThroughput`, `pathMtu`. An unknown `$kind` → `TestReject{UnknownKind}`.

**`TestAccept`** — `sessionToken:base64(16), macKey:base64(32), granted:TestSpec, grantReasons:[string],
expiresAfterMs:int64, heavy:bool, dataPort?:int`
- `dataPort`: the responder's data port for this session (TCP and UDP, P-1); the initiator's probes and connects go there.
  Optional and omitted when null (added by PRP 09: the peer's data port is not stored at pairing); absent = 47201.
- `grantReasons` are display sentences ("Branch-02 allows at most 600 Mbit/s, so the test runs at that").
- For `preflight: true` the responder answers `TestAccept` with empty token/key and does NOT arm a session.

**`TestReject`** — `reason:"busy"|"limitExceeded"|"outsideWindow"|"disabled"|"unknownKind"|"notAllowed",
detail:string, busy?:{userName, fromDevice, untilUtc}`

**`Start`** — `{}`. The responder MUST have armed the session before sending `TestAccept`; `Start` only begins
its dead-man clock (granted duration + 5 s) and, for reverse tests, its sending. `Start` begins **every** session
armed on the connection since the previous `Start` (a concurrent phase sends two `TestRequest`s, then one `Start`;
PRP 08 G4). A `TestRequest` for a different `phase` means the initiator abandoned the phase whose sessions are still
waiting for `Start` (one of its specs was refused, or its own heavy lease was lost): the responder disarms them, so a
`Start` never begins a session of an abandoned phase.

**`Progress`** — `second:int, responder?:ResponderCountsDto, host?:HostMetricsDto, throughput?:{direction,
receivedBytes, streamBytes:[int64]}, mtu?:{direction, sizeBytes, acked:bool}, clockAnchor?:{wallUtcNs:int64,
monotonicNs:int64}`
- `clockAnchor`: the sender's wall clock (ns since 1970-01-01 UTC) and its own monotonic clock (ns), read at the
  same instant. The responder sends one in **every** `Progress` (the M-19 wall-clock stamps, PRP 12).
- `ResponderCountsDto`: `received:int64, highestSeq:uint32, duplicates:int64, droppedBadMac:int64,
  droppedRateLimited:int64, busy:bool, cpuShort:bool`.
- `HostMetricsDto` mirrors `HostMetricsSample` field for field (camelCase).

**`Stop`** — `reason:"user"|"appClosing"|"error"|"deadMan", by?:string, atDevice:string`

**`Result`** — `test:string(TestKind), responder:{received:int64, receivedBitmap:base64,
receiveTimesNs:base64, firstSeq:uint32, ttlSeen?:int, tosSeen?:int}, tcpStreams?:[StreamStatsDto],
mtu?:{pathMtuBytes:int, localPmtuCacheBytes?:int, fragmentsPass?:bool, icmpSeen?:bool},
badges:[BadgeDto], hostSummary?:HostMetricsDto`
- `receivedBitmap`: bit *i* (LSB-first within each byte) = probe `firstSeq + i` was received (review S4). At
  3,000 probes ≈ 375 B. **Chunking rule (the one rule, written only here):** a `Result` covers at most
  `ResultBody.MaxProbesPerChunk = 8_192` probes (worst case ≈ 55 KB of base64 receive times plus a 1 KB
  bitmap, inside the 64 KiB frame); a longer test sends several `Result`s with `chunk:int` (0-based) and
  `last:bool`, each with its own `firstSeq`. Encoded and decoded only by PRP 06's `ResultEncoding`.
- `receiveTimesNs`: the responder's monotonic receive time for each received probe, in bitmap order, encoded
  as **zig-zag signed LEB128** varints of the difference from the previous entry (the first entry from 0),
  base64 of the byte stream — a reordered probe gives a negative delta. Used only for per-direction delay
  variation (measurement M-8); the turnaround in each echo is still authoritative for RTT.
- `StreamStatsDto`: `stream:int, rttUs:int64, retransmittedBytes:int64, bytesSent:int64, cwndBytes:int64,
  congestionControl:string` — **sender-side** stats (P-12.4).
- `BadgeDto`: `kind:string, level:"green"|"amber"|"red", text:string`.

**`ResultAck`** — `outcome:{state, reason?, stoppedBy?, stoppedAtMs?:int64, partial:bool}`
- `stoppedAtMs`: the run time when the user pressed Stop, so the responder's copy reads "Stopped by a.lee at 0:14 ·
  partial" like the initiator's (added by PRP 08; optional and omitted when null, so older frames and the golden
  `ResultAck` are unchanged). At most `TimeSpan.MaxValue` in whole milliseconds (922337203685477); a larger value is
  `Error{BadMessage}`.

**`Ping`** — `reply:bool`. **`Bye`** — `reason:"appClosing"|"revoked"|"idle"|"done"`.

**`AddressAnnounce`** — `address:string` (FQDN or IP). Accepted only on an authenticated peer link; updates
the peer's stored address and records "address changed hh:mm (was …)".

**`PeerStatus`** — `busy?:{userName, fromDevice, untilUtc}, clock:ClockStatusDto, appVersion, monitoring:bool`
- `monitoring`: the sender's own "Continuous monitoring" tick FOR THIS PAIR (PRP 14). Sent again whenever that tick changes. The
  designated initiator does not request monitoring segments while the peer says `false`.

**`MonitoringMinute`** (PRP 14, peer link, designated initiator → the other side) — `minuteUtc:string, sent:int64,
received:int64, histogram:base64, longestGapMs:int64, underLoad:bool, ratePps:int, lostForward?:int64, lostReverse?:int64,
minUs?:int64, jitterMeanUs?:int64, label?:string`
- One finished monitoring minute, so the other device shows the pair "measured from <initiator>". `histogram` = the minute's
  RTT `LogHistogram` (µs, ≤ 16 KiB); `lostForward`/`lostReverse` absent = direction unknown (the responder's chunk never came).
  The receiver stores it under the SENDER's id, and drops it (no reply) when the sender is not the pair's designated initiator,
  the minute is not on a minute boundary or more than 2 min in the future, or the histogram does not decode.

**`ReachabilityRequest`** — `controlPort:int, dataPort:int`. **`ReachabilityReport`** — `control:"ok"|"refused"|
"timedOut", dataTcp:…, dataUdp:"ok"|"noAnswer", checkedUtc`. The UDP check is a single armed echo (P-12). How the dial-back gets armed sessions
(PRP 20): the asked device sends ordinary `TestRequest`s on its `reachability` connection — first `tcpConnect` (1 attempt, phase
`connectTime`), `Start`, then `udpEcho` (3 small probes at 5 pps, phase `latency`), `Start` — under one `runId`, profile
`quickCheck`; the asking device grants them through its normal admission (caps, light-session count) but keeps no run copy, host
samples or Activity row for that connection, and refuses any other kind there (`notAllowed`). Only a paired, non-revoked peer's
`reachability` connection is served this way; during pairing the purpose still only waits for `Bye`. The report goes back on the peer
link; no report (a dial that failed on TLS or identity) reads as "did not answer" after 20 s.

**`Error`** — `code:string, detail?:string, triesLeft?:int`.

## P-5 Connection kinds and lifetimes

| Purpose | Dialled by | Lifetime | Notes |
| --- | --- | --- | --- |
| `pair` | the device where someone pressed **Enter a code** | one pairing exchange | P-7 |
| `test` | the initiator of a run | **one connection per Run**; carries every phase's `TestRequest…ResultAck` in order | Closing it = Stop |
| `peerLink` | the designated dialler of the pair (the side that can dial; both can → the lower `DeviceId`) | long-lived while both apps are open | Heartbeat = `Ping` every 10 s; idle timeout 30 s; carries `AddressAnnounce`, `PeerStatus`, `Bye`, `ReachabilityRequest`; re-dialled with backoff 5 s → 60 s |
| `reachability` | the peer asked to dial back | one check | Hello purpose `reachability`, then `Bye` |

**Monitoring on the peer link (PRP 14, P-5 extension).** Continuous monitoring is NOT a `test` connection: the designated
initiator (= the designated dialler of the link) sends `TestRequest{profile: "monitoring", phase: "latency", spec: udpEcho}` on
the peer link, each with a fresh `runId` per **segment** (≤ 1 h, minute-aligned), and gets `TestAccept`/`TestReject` there; one
`Start` (with the segment's `runId`) 1 s before the segment's first probe; `Stop{reason: "user", by: "monitoring"}` to end one
early. Segment n + 1 is requested 15 s before segment n ends. The responder accepts the `monitoring` profile ONLY on a peer link
and refuses every other profile there (`notAllowed`); it applies its own monitoring tick (`disabled` "<name> has turned monitoring
off for this pair") and metered tick (rate clamped to 1 pps with the reason "<name> marks this link metered, so monitoring runs at
1 pps") before `LimitPolicy.Grant`, and refuses anything but 72 B small probes at ≤ 10 pps for ≤ 1 h + 1 min (`notAllowed`).
Monitoring sessions are capped at 2 per peer (the running segment and the next) and do NOT count against P-9.4's 8 light
sessions; they write no run copy, no host samples and no Activity row. A monitoring responder sends no `Progress`: instead
`Result{chunk: n, last: false}` 60 s × (n + 1) + late threshold + 1.5 s after its `Start` — the seqs received since the previous
chunk (from the previous chunk's end to the highest seq seen; `receiveTimesNs` empty); the segment's final `Result` carries
the remainder (`chunk`/`last` absent, or `last: true`). A probe sent before the initiator's segment start + n + 1 minutes is
then either in the set (an unanswered one was lost on the way back) or lost on the way there. The link's end ends every
monitoring session on it; it never closes the link itself (Bye stays the peer link's).

- **Cap:** at most 8 concurrent `test` + `pair` + `reachability` connections per responder (FEATURES 2.7.1).
  `peerLink` connections are capped separately at the number of paired, non-revoked peers.
- **Heartbeat state** (FEATURES 2.2): a peer is *Up* while `Ping` replies arrive; *Degraded* (amber) when
  heartbeats or monitoring echoes have failed for 60 s; *Unreachable* (red) after 2 minutes; *Not running*
  when the last thing received was `Bye{appClosing}` or a dial got TCP RST on the control port.
- **Close:** on app close each side sends `Stop{appClosing}` on every run connection and `Bye{appClosing}` on
  every peer link, waits at most 1 s for flush, then closes.

## P-6 Versioning and capabilities

- Protocol versions: `Min = 1`, `Max = 1`. Chosen = highest common. Support current and previous.
- Capability strings (a test checks its capability before `TestRequest`; missing → the Run test modal shows why):
  `udp-echo-v1`, `tcp-connect-v1`, `tcp-tput-v1`, `path-mtu-v1`, `host-metrics-v1`, `clock-v1`,
  `peer-link-v1`, `reachability-v1`.
- OS feature strings (degrade explicitly, never fail oddly): `tls13`, `tcp-info-v1`, `ip-recvttl`,
  `ip-recvtos`, `uso`, `hires-timer`.
- No auto-update across the link, ever.

## P-7 Pairing with CPace (inside TLS)

Ciphersuite: **CPACE-X25519-SHA512** from the IETF CFRG CPace draft (the revision chosen and its test vectors
are recorded in `docs/spike-report.md` by PRP 01; implementation in `Engine.Security.CPaceSession`).

Inputs:
- `PRS` = the 8 code digits as ASCII (spaces removed), e.g. `"48291375"`.
- `CI` (channel identifier) = `"NetworkTester-pair-v1" ‖ lv(fpInit) ‖ lv(fpResp)` where `fpInit`/`fpResp`
  are the SHA-256 fingerprints of the initiator's (enterer's) and responder's (shower's) TLS certificates
  **as each side observed them in this TLS session**. A man-in-the-middle terminating TLS presents different
  certificates, so the two sides compute different generators and the exchange fails.
- `sid` = `nonceClient ‖ nonceServer` (the 16-byte `Hello`/`HelloAck` nonces).
- `ADa` = `lv(deviceIdInit) ‖ lv(fpInit)`, `ADb` = `lv(deviceIdResp) ‖ lv(fpResp)`. `lv` = 1-byte length prefix.

Exchange (client = the device where **Enter a code** was pressed; server = the device showing the code):

| # | Frame | Body |
| --- | --- | --- |
| 1 | `Hello` (`purpose: "pair"`) → | |
| 2 | ← `HelloAck` | or `Error{PairingClosed}` if no window is open (then close) |
| 3 | `PairStart` → | `ya: base64(32)` (CPace Ya), `adA: base64` |
| 4 | ← `PairChallenge` | `yb: base64(32)`, `adB: base64`, `tagB: base64(64)` (explicit key confirmation of the draft) |
| 5 | `PairConfirm` → | `tagA: base64(64)` |
| 6 | ← `PairIdentity` | `deviceId, deviceName, hostname, appVersion, advertisedAddress, controlPort, dataPort, certificateDer: base64` — sent only after `tagA` verified |
| 7 | `PairIdentity` → | same fields for the client |
| 8 | ← `PairResult` | `dialBack: "ok"|"failed"|"skipped", observedSourceAddress, viaNat: bool, canDial: "both"|"clientToServer"` |

Rules:
- **P-7.1** The server opens a pairing window only when someone presses **Show a code**: a fresh 8-digit code
  from `RandomNumberGenerator` (uniform 00000000–99999999), valid 10 minutes, **single use**. `New code`
  replaces it. `Stop pairing` closes it.
- **P-7.2** Each `PairStart` is one online guess. A wrong code shows up as a `tagB`/`tagA` mismatch: the
  server replies `Error{WrongCode, triesLeft}` and closes; the client shows "The code did not match. Check the
  8 digits with the other person and press Pair again (4 tries left)." After **5** wrong tries the window
  closes (`Error{PairingClosed}` thereafter).
- **P-7.3** Only one pairing exchange at a time per window; a second concurrent `PairStart` gets
  `Error{PairingBusy}`.
- **P-7.4** After step 7, both sides check that the `certificateDer` hashes to the TLS-observed fingerprint,
  pin it, discard the code, and record "Paired" in Activity. The certificates are self-signed; nothing else
  about them is validated.
- **P-7.5** Dial-back (FEATURES 2.1): the server tries ONE `reachability`-purpose connection to the client's
  `advertisedAddress:controlPort` within 5 s and reports the result; `viaNat` = the TLS source address differs
  from what the client says it dialled from. Directions recorded: `Both`, or only client → server.
- **P-7.6** The code, `ya`/`yb` scalars and `ISK` are zeroed after use and never logged.
- **P-7.7** A peer that later presents a different certificate for a known `deviceId` is refused with
  `IdentityChanged` on the dialling side ("identity changed - re-pair"); it is never accepted automatically.

## P-8 UDP probe layout (echo and MTU)

All integers **big-endian**. Header = **72 bytes** (the minimum echo payload). Offsets are bytes.

| Offset | Size | Field | Written by | Notes |
| --- | --- | --- | --- | --- |
| 0 | 4 | magic `0x4E 0x54 0x45 0x31` ("NTE1") | initiator | |
| 4 | 1 | version = `1` | initiator | |
| 5 | 1 | flags (`ProbeFlags`) | initiator; bit 0 by responder | `IsReply=0x01` (set by the responder on the echo), `Large=0x02`, `Warmup=0x04`, `NoDf=0x08` (MTU fragment check only) |
| 6 | 1 | type (`ProbeType`) | initiator | `1` Echo, `2` Mtu, `3` MtuAck |
| 7 | 1 | reserved = 0 | — | MUST be 0 |
| 8 | 16 | session token | initiator | from `TestAccept` |
| 24 | 4 | seq (`uint32`) | initiator | starts at a random value; wraps (RFC 1982) |
| 28 | 1 | received TTL / hop limit | responder | `0xFF` = not available |
| 29 | 1 | received TOS (ECN bits masked) | responder | `0xFF` = not available |
| 30 | 2 | reserved = 0 | — | |
| 32 | 8 | initiator send time ns (`int64`, initiator's own monotonic clock) | initiator | stamped just before `Send` |
| 40 | 8 | responder turnaround ns (`int64`) = t3 − t2 | responder | converted to ns by the responder |
| 48 | 8 | responder receive time ns (`int64`, responder's own monotonic clock) | responder | per-direction delay variation (M-8) |
| 56 | 8 | probe MAC | initiator | P-8.1 |
| 64 | 8 | echo MAC | responder | P-8.1 |
| 72 | n | padding | initiator | **random bytes**, refreshed per probe from a fast PRNG; echoed unchanged |

**P-8.1 MACs.** Key = the 32-byte `macKey` from `TestAccept`. HMAC-SHA256, truncated to the first 8 bytes.
- Probe MAC = HMAC(key, bytes `[0..56)` with bytes 5 bit 0, `[28..32)` and `[40..56)` set to zero).
- Echo MAC = HMAC(key, bytes `[0..64)` as sent by the responder, i.e. after it wrote flags bit 0, TTL/TOS,
  turnaround, receive time and kept the probe MAC).
- The responder verifies the probe MAC before doing anything else that costs; the initiator verifies the echo
  MAC and drops a failing echo silently (counted as `droppedBadMac` for diagnostics only).
- Comparison is constant-time (`CryptographicOperations.FixedTimeEquals`).

**P-8.2 Sizes.** Echo probes: total UDP payload 72–1,472 B (IPv4) / 72–1,452 B (IPv6). Size classes: small =
72 B (or the preset: Voice-like 172 B), large = 1,300 B clamped to the family maximum; every 10th probe
(seq relative to the first, `i % 10 == 9`) is large in Quick check and Latency. MTU probes: 548–8,972 B (IPv4) /
1,232–8,952 B (IPv6). On-wire size shown in the UI = payload + 8 (UDP) + 20 (IPv4) or 40 (IPv6).

**P-8.3 DF.** Every echo probe and every echo reply is sent with DF set (`IP_DONTFRAGMENT` / `IPV6_DONTFRAG`),
including large probes. MTU probes are DF except the single `NoDf` 1,472 B fragment check. A local
`WSAEMSGSIZE` on send is recorded as `EchoStatus.SendFailedMessageSize` ("local PMTU cache says X"), never loss.

**P-8.4 Echo.** Same size as the probe, sent only to the session's verified source address and port, from the
data port. Amplification factor ≤ 1.

**P-8.5 MtuAck.** 72 bytes, type 3, flags `IsReply`, TTL/TOS `0xFF`, same token and seq as the probe it
acknowledges, bytes 32..36 = received UDP payload size (`uint32`), remaining time fields 0, bytes 56..64 = the
**probe MAC of the `Mtu` probe it acknowledges** (so the ack is bound to that exact probe), echo MAC over `[0..64)`
as for echoes. Written only by `ProbeCodec.WriteMtuAck`. The reverse
direction (responder → initiator) is run by the responder after `TestRequest{pathMtu, direction:
responderToInitiator}`: it sends `Mtu` probes to the learned initiator endpoint, the initiator replies `MtuAck`.

## P-9 Negotiation, caps and leases (the responder decides)

- **P-9.1** Every requested parameter is clamped to `min(global cap from Settings > Limits, per-peer cap)` by
  `LimitPolicy.Grant` (Domain, PRP 02) — the same validator the UI uses. Throughput rate cap = link speed
  (100 Mbit/s if blank) and never above `Limits.MaxThroughputMbps`; duration per direction ≤ 1 h (or the
  device's lower limit); streams ≤ 4 (expert up to 16); probe rate ≤ 1,000 pps; light latency ≤ 24 h, heavy
  latency ≤ 1 h; heavy tests per hour ≤ 6.
- **P-9.2** Heavy = any throughput test, or any latency session above max(1 % of link speed, 256 kbit/s).
  A heavy test needs the responder's single **heavy lease**, expiry = granted duration + 10 s. A device serving
  a heavy test MUST NOT start one as initiator. When both ends need leases (a device's own lease and the
  peer's), acquire in ascending `DeviceId` order.
- **P-9.3** Refusals: busy lease → `TestReject{busy, busy:{userName, fromDevice, untilUtc}}`; "Allow throughput
  tests from <name>" unticked → `notAllowed`; heavy-per-hour exceeded → `limitExceeded`; unknown kind →
  `unknownKind`.
- **P-9.4** Light latency sessions run in parallel, up to 8 per responder (monitoring segments are capped apart: P-5 extension).
- **P-9.5** One Latency run per pair at a time (`busy` with detail `latencyRun`).
- **P-9.6** No remote control: there is no message that changes the other device's settings or limits.

## P-10 Error codes

`UnsupportedType`, `UnsupportedVersion`, `BadMessage`, `BadFrame` (never sent; close instead),
`PairingClosed`, `PairingExpired`, `PairingBusy`, `WrongCode` (+ `triesLeft`), `IdentityMismatch`
(PairIdentity cert ≠ TLS cert), `RunUnknown`, `NotArmed`, `Internal`. An unpaired or revoked identity gets
**no error at all** — it is dropped (P-2). The P-5 connection cap answers `Error{Internal, detail: "too many
connections"}` and closes (PRP 07 § 8 Q6; a dedicated `ConnectionLimit` code is proposed for a later version).

## P-11 Dial errors → user text (pairing and Run test), distinct layers (FEATURES 2.1)

| Layer | Detection | Text |
| --- | --- | --- |
| DNS failed | `SocketException HostNotFound` / no addresses | "Could not find <name>: check the address." |
| No route | `NetworkUnreachable` / `HostUnreachable` | "No route to <address> from this PC." |
| TCP refused | RST on the control port | "Network Tester is not running there." |
| TCP timed out | no SYN-ACK within 5 s | "No answer on port 47200 after 5 s. This is usually a firewall drop, not a wrong code. Ask the other person to check the line under their code." |
| Wrong code | `Error{WrongCode}` | "The code did not match. Check the 8 digits with the other person and press Pair again (N tries left)." |
| Not pairing / expired | `Error{PairingClosed|PairingExpired}` | "<address> is not pairing right now, or its code expired. Ask for a new code." |
| Version mismatch | `Error{UnsupportedVersion}` | "<name> runs <v>; this needs protocol <range>. Update <name>." |
| Identity changed | cert ≠ pin | "<name>'s identity changed - re-pair." |
| Not paired there | pin known, but the server closes before `HelloAck` (it dropped this device, G3 of PRP 07) | "<name> does not accept this device: it is not paired there, or it revoked this device. Pair again." |
| TLS failed | handshake error with no pin to compare, or a suite outside P-2 | "Could not set up a secure connection with <name>. Check that both devices run Network Tester." |
| Pairing busy | `Error{PairingBusy}` | "<address> is pairing with another device right now. Try again in a minute." |
| Too many connections | `Error{Internal, "too many connections"}` instead of `HelloAck` (P-5 cap, P-10) — an answer, so NOT "Not paired there" | "<name> has too many connections open right now. Try again in a minute." |
| NAT | `observedSourceAddress` ≠ dialled-from | "This link goes through NAT." (information) |

The port in messages is the configured one, never a literal.

## P-12 Data-channel admission (no open reflector, FEATURES 2.7.6)

- **P-12.1** Nothing on either data port is answered unless an authenticated `TestRequest` has armed a
  session: `ArmedSession {token, macKey, sourceIp, granted, expiresUtc = granted duration + 10 s}`.
- **P-12.2** UDP receive path, in order, cheapest first: length < 72 or > the family maximum for its type →
  drop; magic/version/type mismatch → drop; token not armed → drop; source IP ≠ the session's → drop; probe
  MAC bad → drop; per-session rate above granted pps × 1.2 (token bucket, 1 s depth) → drop and count. All drops
  are silent: no reply, no ICMP (the socket is bound with `SIO_UDP_CONNRESET` off).
- **P-12.3** The source **port** is learned from the first valid packet. A later valid packet from the same IP
  with a different port and a seq above the highest seen is accepted as a NAT rebind and logged as an event,
  not loss (review S8).
- **P-12.4** TCP data port: accept only from the source IP of an armed session, then require within 2 s a
  32-byte stream hello `token(16) ‖ streamIndex(uint32 BE) ‖ purpose(uint32: 1 connect, 2 tput-forward,
  3 tput-reverse) ‖ HMAC-SHA256(macKey, first 24 bytes) truncated to 8`; else close with linger 0. Connect-time
  attempts send NO hello (FEATURES 2.3.2): the responder arms the listener for that source IP and simply waits
  for the initiator's RST (backstop close at linger 0 after 2 s).
- **P-12.5** Dead-man: the responder ends a session at granted duration + 5 s after `Start` even if the
  initiator falls silent, and closes throughput sockets with RST.

## P-13 Timeouts and timers (defaults; all in `NetworkTesterDefaults`)

| What | Value |
| --- | --- |
| TLS handshake | 5 s |
| Control idle timeout / Ping interval | 30 s / 10 s |
| Peer-link heartbeat state: amber / red | 60 s / 2 min |
| Pairing code lifetime / wrong tries | 10 min / 5 |
| Pair contact timeout ("Contacting …") | 5 s TCP connect, 15 s whole exchange |
| `TestRequest` → `TestAccept` | 5 s |
| Echo late threshold | 3 s |
| Responder dead-man | granted + 5 s |
| Session expiry / heavy lease expiry | granted + 10 s |
| Stop to sockets closed | ≤ 1 s |
| Connect-time attempt timeout | InitialRto × 3 + 1 s |
| MTU per-try timeout | max(300 ms, 3 × idle RTT) |
| Failed handshakes per IP | 5 / minute |

## P-14 Golden-frame tests (PRP 06)

- `tests/NetworkTester.Protocol.Tests/GoldenFrames/*.bin` hold one framed envelope per message type, and
  `Probe_Echo_Small.bin`, `Probe_Echo_Large.bin`, `Probe_Mtu.bin`, `Probe_MtuAck.bin`. Each `.bin` has a
  `.json` twin with the decoded value, pretty-printed, for review.
- Tests: `FrameCodec_GoldenHello_RoundTripsByteForByte`, `MessageSerializer_EveryType_MatchesGolden`,
  `ProbeCodec_GoldenEcho_DecodesAllOffsets`, `ProbeMac_KnownKeyAndHeader_MatchesVector` (fixed key
  `00 01 … 1F`, fixed header → fixed 8-byte MACs, written once, reviewed by hand, then frozen).
- Golden files are regenerated ONLY by an explicit, opt-in test (`[Fact(Skip = …)]` toggled locally) and a
  regenerated file is a protocol change that needs a version decision.
- Fixed inputs: GUIDs, nonces and tokens in goldens are constants (`11111111-…`), never random; padding in
  golden probes is `0xA5` repeated.
- Parser hardening (MVP): truncated frames, over-length frames, wrong types for fields, unknown fields,
  negative lengths in nested arrays — each a named test. Fuzzing is Phase 2.
