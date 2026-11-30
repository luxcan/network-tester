# Spike report — platform proofs (PRP 01)

Date 2026-11-29 · spike built 2026-11-28 UTC (Release, `spike/NetworkTester.Spike`, no commit: the repository is not a
git repository yet) · CPace draft **draft-irtf-cfrg-cpace-21** (23 April 2026)

Every number below comes from `spike-results/DevPC-<proof>.json` written beside the spike exe by
`NetworkTester.Spike all --label DevPC` (and `pacing --label DevPC`). Nothing here names a host, user, domain or
address (G16): the report writer redacts them, and CNG key file names show `<machine-guid>` for the PC's MachineGuid.

## Environments

| Label | Edition | Build.UBR | CPU | Cores | Power plan | Power | NIC | Display language | Elevated |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| DevPC | Windows 11 Pro 26H2 (Professional, Client) | 10.0.26300.10075 | Intel Core Ultra 9 185H | 22 logical | Balanced | AC (laptop, battery present) | Ethernet 10 Gbit/s (virtual adapters) ×8, Wi-Fi 2.9 Gbit/s ×6 | en-GB | no |

.NET 10.0.15 runtime, SDK 10.0.404. Only one PC was available, and the spike has no two-PC mode (its TLS, TTL and TCP_INFO proofs
bind loopback only): every cross-machine row says **Not run**, and that evidence moves to PRP 07, 09 and 10. Single-PC
runs on other builds have a command in § *Commands to run on builds not yet covered*.

## 1. Timing (pacing, tcp-stream)

`pacing`: loopback UDP echo, 72-byte probes, send / receive / echo on their own threads at `ThreadPriority.Highest`,
high-resolution waitable timer (`CREATE_WAITABLE_TIMER_HIGH_RESOLUTION`) then a spin on `Stopwatch`, 30 s per row,
`SustainedLowLatency` on unless stated. "Spin" = the FEATURES 2.3.0 rule min(1 ms, 20 % of the interval) unless the row
says "1 ms spin" (spin = min(1 ms, interval)). Send error = actual send − intended slot. Timer lateness = how long after
the requested wake the timer actually returned.

Two full runs on the same build the same evening; run 2 is `spike-results/DevPC-pacing.json`, run 1's send-error p99
is in brackets where it differs by more than 50 µs.

| Window state | pps | Spin | Send error p50 / p99 [run 1] / max µs | Timer lateness p50 / p99 µs | RTT p50 / p99 µs | Drift flags | Pacing-thread CPU |
| --- | --- | --- | --- | --- | --- | --- | --- |
| foreground | 50 | rule (1 ms) | 1.2 / 8.5 [127.5] / 550 | 346 / 770 | 140 / 267 | 0 | 3.4 % |
| foreground | 1,000 | rule (0.2 ms) | 178 / **540** / 1,798 | 377 / 738 | 58 / 187 | 24 | 4.6 % |
| foreground | 5,000 | rule (40 µs) | 188 / 513 / 3,094 | 390 / 595 | 49 / 113 | 172 | 8.9 % |
| minimised | 50 | rule | 1.3 / 69.1 [**289.7**] / 5,751 | 341 / 901 | 164 / 281 | 2 | 3.0 % |
| minimised | 1,000 | rule | 184 / 568 / 1,995 | 384 / 761 | 65 / 145 | 51 | 5.5 % |
| minimised | 5,000 | rule | 221 / 583 / 2,301 | 423 / 718 | 52 / 148 | 302 | 12.1 % |
| minimised + opt-out | 50 | rule | 1.1 / 31.7 / 469 | 319 / 620 | 161 / 296 | 0 | 4.2 % |
| minimised + opt-out | 1,000 | rule | 174 / **502** / 1,612 | 374 / 700 | 65 / 166 | 27 | 4.7 % |
| minimised + opt-out | 5,000 | rule | 206 / 539 / 2,574 | 405 / 624 | 55 / 175 | 280 | 11.5 % |
| foreground, SustainedLowLatency **off** | 1,000 | rule | 171 / 504 / 9,034 | 370 / 694 | 62 / 197 | 37 | 5.8 % |
| foreground | 1,000 | **1 ms** (pure spin) | 0.4 / **4.9** / 1,742 | — (not armed) | 48 / 1,290 | 12 | 99.1 % |
| foreground | 5,000 | **1 ms** (pure spin) | 0.4 / 1.9 [24.0] / 1,998 | — | 25 / 157 | 47 | 98.7 % |
| minimised + opt-out | 1,000 | **1 ms** (pure spin) | 0.4 / **14.1** / 2,134 | — | 63 / 251 | 4 | 98.4 % |

Opt-out = `SetProcessInformation(ProcessPowerThrottling, ControlMask = EXECUTION_SPEED | IGNORE_TIMER_RESOLUTION,
StateMask = 0)`. The window is a WPF window owned by the spike process (G6), minimised with `WindowState.Minimized`.

- **Allocations**: 0 B/packet on the send, receive and echo threads in every row after 200 warm-up packets (one echo run
  showed a single 48-byte one-off allocation in ~10,000 packets: 0.005 B/packet average). Allocation-free calls: connected
  `Socket.Send(ReadOnlySpan<byte>)` / `Receive(Span<byte>)`; echo `ReceiveFrom(Span<byte>, SocketFlags, SocketAddress)` /
  `SendTo(ReadOnlySpan<byte>, SocketFlags, SocketAddress)`.
- **GC**: 0 gen-0/1/2 collections in every 30 s row, with and without `SustainedLowLatency` (there is nothing to collect).
- **The finding**: on this build the high-resolution waitable timer returns **0.32–0.43 ms late at p50 and 0.6–1.0 ms
  late at p99**. A spin window smaller than that cannot hide it, so the 20 %-of-interval rule fails the 0.2 ms bar at
  1,000 pps in every state (p99 0.50–0.57 ms) while its 1 ms window at 50 pps passes in the foreground (8.5–128 µs) and
  with the opt-out (19–32 µs). Minimised **without** the opt-out failed the bar at 50 pps in run 1 (290 µs) and passed
  in run 2 (69 µs); with the opt-out it passed in both: the opt-out stays mandatory. At ≥ 1,000 pps only a spin covering
  the whole interval meets the bar (p99 1.9–14 µs) at the cost of one logical core (98–99 %); the occasional ms-scale
  maximum (and the 1.3 ms RTT p99 in one pure-spin row) is the OS preempting the spinning thread.
- Battery runs: not run (the PC stayed on AC; a person unplugs it and re-runs `pacing`).
- **No batching**: the send loop waits once per packet at every rate; §5's "batching from 500 pps" (send every slot
  due by now + one timer tick in one wake) was not implemented, so the 5,000 pps rows are unbatched. PRP 09
  implements batching and measures it.

`tcp-stream` (loopback, 5 s per row; paced by a 2 ms token bucket on the waitable timer + spin):

| Streams | Unpaced (ceiling) | CPU (all cores) | Paced 100 Mbit/s: measured, error | Paced 500 Mbit/s: measured, error |
| --- | --- | --- | --- | --- |
| 1 | 14.7 Gbit/s | 4.6 % | 0.100 Gbit/s, +0.04 % (CPU 0.5 %) | 0.500 Gbit/s, +0.04 % (CPU 0.9 %) |
| 4 | 38.5 Gbit/s | 19.1 % | 0.100 Gbit/s, +0.04 % (CPU 1.7 %) | 0.500 Gbit/s, +0.03 % (CPU 1.8 %) |

## 2. TLS

Loopback mutual TLS, both sides pin the other's SHA-256 fingerprint, `ClientCertificateRequired = true`, revocation off,
certificates self-signed with EKU serverAuth + clientAuth and KeyUsage DigitalSignature (+ KeyEncipherment for RSA), G5.

| Pair | Key | `Tls13 \| Tls12` → protocol / suite | Forced `Tls12` → suite | Handshake median / max (20) | Both sides saw the pinned cert |
| --- | --- | --- | --- | --- | --- |
| DevPC ↔ DevPC (loopback) | ECDSA P-256 | Tls13 / TLS_AES_256_GCM_SHA384 | TLS_ECDHE_ECDSA_WITH_AES_256_GCM_SHA384 | 4.1 / 5.6 ms | yes / yes |
| DevPC ↔ DevPC (loopback) | RSA 2048 | Tls13 / TLS_AES_256_GCM_SHA384 | TLS_ECDHE_RSA_WITH_AES_256_GCM_SHA384 | 4.0 / 6.7 ms | yes / yes |
| Win 10 ↔ Win 11, Server builds | — | Not run (one PC) | — | — | — |

- `new CipherSuitesPolicy(...)` throws `PlatformNotSupportedException` on Windows (G3): the TLS 1.2 suite list cannot be
  set per connection; the negotiated suite is checked after the handshake.
- After one byte each way, the server's `RemoteCertificate` is the client's certificate and the client's is the
  server's (G4: no missing client certificate on this build).
- Both ECDSA P-256 and RSA 2048 work; ECDSA first (G5).

## 3. Identity key and SChannel

ECDSA P-256 key + self-signed certificate; PKCS#8 (138 B) protected with DPAPI **CurrentUser** (358 B blob, with and
without entropy) in `spike-results\identity.key` / `identity-entropy.key`, decrypted back byte-for-byte, imported with
`ECDsa.ImportPkcs8PrivateKey` and verified against the certificate. Each strategy below ran SChannel as **server and
client** on loopback; the key folders (`%APPDATA%\Microsoft\Crypto\Keys`, `\RSA`, `\Protect`, `%LOCALAPPDATA%\Microsoft\Crypto`,
`%PROGRAMDATA%\Microsoft\Crypto\Keys` and `\RSA\MachineKeys`) and `CurrentUser\My` were listed before, during and after.

| Strategy (G1) | SChannel | Written outside the folder while alive | After dispose | After the process is killed mid-run |
| --- | --- | --- | --- | --- |
| (a) key in memory + `CopyWithPrivateKey` | **fails**: server `AuthenticationException` "the platform does not support ephemeral keys", inner `SEC_E_NO_CREDENTIALS` 0x8009030E | none | none | — |
| (b) PFX round trip, `EphemeralKeySet` | **fails**: same as (a) | none | none | — |
| (c) `SslStreamCertificateContext.Create` over (a) or (b) | **fails**: client `SEC_E_UNKNOWN_CREDENTIALS` 0x8009030D | none | none | — |
| (d) PFX import, `UserKeySet`, no `PersistKeySet` | works (TLS 1.3) | one file per key in `%APPDATA%\Microsoft\Crypto\Keys\<hash>_<machine-guid>` (random container name) | removed | **left behind**; removable only if its random container name was recorded |
| (e) named key created in the Microsoft Software KSP | works (TLS 1.3) | one file per key, same folder | removed (`CngKey.Delete`) | left behind; **deleted at next start by its known name** |
| (e′) the PKCS#8 from `identity.key` imported into a **named** KSP key (`NCryptImportKey`, `NCRYPTBUFFER_PKCS_KEY_NAME`), certificate bound with `CopyWithPrivateKey` | works (TLS 1.3) | one file per key, same folder | removed | left behind; deleted at next start by its known name (verified: 0 left) |

- Every failed in-memory attempt (a, b, c) also makes **LSASS write a System event-log entry, Schannel id 36869** ("The
  TLS server credential's certificate does not have a private key information property attached to it"). That is a
  trace outside the folder caused by trying, so PRP 07 must never try an in-memory key with SChannel.
- Kill test: a child process held the key in SChannel and was terminated with `TerminateProcess` (not
  `Environment.FailFast`, which itself writes a Windows Error Reporting record and an Application event).
- **Decision for PRP 07**: strategy (e′). `ICertificateLoader` (Platform.Windows) imports the decrypted PKCS#8 into a
  named key in the Microsoft Software KSP whose name is fixed for the data folder (derived from the device id), binds
  the certificate to it, deletes the key when the certificate is released, and deletes a left-over key of that name at
  start (`RemoveLeftoverKey`, contracts.md § 5.1). Footprint: **one file per key in `%APPDATA%\Microsoft\Crypto\Keys`
  while the app runs**, protected by the user's DPAPI master key, gone after a normal exit and at the next start after a
  crash. `%APPDATA%` is the *roaming* profile: with roaming profiles a crashed run's key file can roam until the next
  start deletes it. This is an exception to "no trace" — **accepted by the user on 29 Nov 2026** (PRP 01 §8 Q1): use
  Windows TLS, not BouncyCastle. The key name starts with `NetworkTester-` so `Remove.cmd` (PRP 21) can also delete a
  leftover key.
- **DPAPI entropy (G2)**: a blob protected with per-PC entropy (SHA-256 of a constant and `MachineGuid`) fails cleanly
  under another entropy: `CryptographicException` HResult 0x8007000D "The data is invalid". Whether CurrentUser alone
  roams (domain roaming profile / Credential Roaming) needs a second domain PC: Not run. Cloned VMs share MachineGuid,
  so entropy does not separate them.

## 4. UDP ancillary data (TTL/TOS)

`WSARecvMsg` loaded through `SIO_GET_EXTENSION_FUNCTION_POINTER` (0xC8000006, `WSAID_WSARECVMSG`), called on
`Socket.Handle` with pinned native buffers.

| Item | Value (ws2ipdef.h, Windows SDK 10.0.19041.0) |
| --- | --- |
| Options set on the receiver | IPv4 `IP_RECVTTL` = 21, `IP_RECVTOS` = 40 (level 0); IPv6 `IPV6_HOPLIMIT` = 21, `IPV6_RECVTCLASS` = 40 (level 41) |
| Control messages received | IPv4 level 0 **type `IP_TTL` = 4** value 42, **type `IP_TOS` = 3** value 0x28; IPv6 level 41 type `IPV6_HOPLIMIT` = 21 value 42, **type `IPV6_TCLASS` = 39** value 0x28 |
| Sender | `Socket.Ttl = 42`; `IP_TOS` / `IPV6_TCLASS` = 0x28 (DSCP AF11) set without admin |
| Allocations | 0 B/packet over 2,000 packets (IPv4 and IPv6) |

The control-message *type* is the send-side option number (4, 3, 39), not the receive-side one (21, 40): PRP 09 must
match on both. TOS set by an unprivileged sender arrived unchanged **on loopback**; on a real path Windows QoS policy
or a router may rewrite it — cross-machine run: Not run.

## 5. TCP_INFO

Reverse-mode shape: the **accepting** socket sends, the connecting one drains; read every second for 3 s, not elevated.

| Item | Value |
| --- | --- |
| `SIO_TCP_INFO` | `_WSAIORW(IOC_VENDOR, 39)` = 0xD8000027; input = DWORD version |
| Versions accepted | v0 (88 B) and v1 (136 B, x64 managed layout = `mstcpip.h`) |
| Sample (t = 3 s) | RTT 55 µs, min RTT 15 µs, cwnd 654,950, in flight 65,536, bytes out 4.98 GB, retransmitted 0, timeouts 0, SndLim Rwin / Cwnd / Snd 219 / 0 / 2,796 ms |
| `SIO_IDEAL_SEND_BACKLOG_QUERY` | `_IOR('t', 123, ULONG)` = 0x4004747B → 262,144 B on loopback |

## 6. Clock

| Candidate (G11) | Result on DevPC (en-GB) | Needs text parsing? |
| --- | --- | --- |
| Registry `W32Time\Parameters` (read-only) | `Type` = NTP, `NtpServer` = the Windows default with flags 0x9, 1 entry | no |
| `W32TimeQueryNTPProviderStatus(null, 0, "NtpClient")` | works without admin; provider struct 24 B as expected; 1 peer, **peer struct 56 B matches**; stratum 4, reachability 0x07, last successful sync (FILETIME) = the same instant `w32tm` shows | no |
| System log, provider Microsoft-Windows-Time-Service | readable without admin; event ids 37 (receiving valid data) and 134 (unreachable) with insertion strings | no (ids + insertion strings, never the message) |
| `GetSystemTimeAdjustmentPrecise` (exported by **KernelBase**, not kernel32) | adjustment 10,000,235 ×100 ns per 10,000,000 increment, adjustment enabled (the clock is being slewed) | no |
| `w32tm /query /status /verbose` (baseline only) | source and last-sync lines agree with the API | yes — comparison only |

SNTP (RFC 4330, UDP 123, to the configured server, no admin): 4 of 4 replies, stratum 4, offset −77 ms ± 2–6 ms (round
trip 4.7–12.9 ms); an earlier run the same evening read −145 ms ± 3 ms. A re-run after the reply checks were added
(the next day): 4 of 4 valid, offset −51 to −52 ms ± 2.3–3.6 ms (round trip 4.6–7.3 ms). The ± bound is half the
round trip (measurement.md M-19); the RFC 4330 delay (server time removed) is recorded beside it and differs by
< 0.01 ms. A reply counts only with mode 4, LI ≠ 3, stratum 1–15, the request's transmit timestamp echoed as
originate, a non-zero transmit timestamp and |offset| ≤ 1 day. A non-English display language and a CMOS-only
PC (sync disabled): Not run.

## 7. CPace

Ciphersuite CPACE-X25519-SHA512 of **draft-irtf-cfrg-cpace-21**. Vectors copied as data with attribution (IETF Trust;
code components under the Revised BSD licence), `Proofs/CPace/CPaceVectors.cs`.

| Candidate | Licence | Maintenance | Native files | Constant-time | Vectors | µs / exchange |
| --- | --- | --- | --- | --- | --- | --- |
| **A. BouncyCastle.Cryptography 2.6.2** — `X25519.ScalarMult` (RFC 7748 ladder on any u) + Elligator2 written over `X25519Field` | MIT | active (2.6.2, 2.7.0 on nuget.org) | none (managed, ~4.9 MB dll) | ladder and field are constant-time; the Elligator2 glue is a fixed sequence of field operations with a public-exponent Legendre power | **all pass** | 921 (both sides) |
| B. BCL `ECDiffieHellman` over CNG curve25519 + `DeriveRawSecretAgreement` | MIT (.NET) | ships with .NET / Windows | none | n/a | **unusable**: importing a curve25519 key throws `CryptographicException` "The requested operation is not supported" in both byte orders | — |
| C. libsodium wrapper | ISC | — | `libsodium.dll` | — | not evaluated: A passed with fewer moving parts | — |
| D. own managed field | — | — | — | — | not needed | — |

Checks (all PASS with A): Appendix A string utilities 17/17 (`prepend_len`, `lv_cat`, `o_cat`, lexicographic order,
`transcript_ir`, `transcript_oc`); B.1.1–B.1.7 17/17 (ZPAD 109, generator string, its hash, decoded field element,
generator g — also cross-checked with a BigInteger transcription of the draft's Sage Elligator2 —, Ya, Yb, K both ways,
transcript_ir, ISK input and ISK (initiator/responder), transcript_oc and ISK (parallel), sid_output ir and oc); B.1.10
low-order and non-canonical u0…ub → q0…qb 12/12; `Exchange_RightCode_SameIskAndTags`; `Exchange_WrongCode_BothTagsFail`;
`Exchange_DifferentFingerprintsInCI_Fails` (a man in the middle changes the initiator fingerprint the responder sees);
`Exchange_LowOrderPoint_Aborts` (u0, u1, u2, u3, u4, u5, u7 as Yb → the initiator aborts on K = I).

Exchange used the protocol.md P-7 layout: PRS = 8 ASCII digits, CI = "NetworkTester-pair-v1" ‖ lv(fpInit) ‖ lv(fpResp),
sid = 32 bytes (two nonces), ADa/ADb = lv(deviceId) ‖ lv(fp), initiator/responder transcript, key confirmation per the
draft's § 10.4: mac_key = SHA-512("CPaceMac" ‖ sid ‖ ISK), Ta/Tb = HMAC-SHA512(mac_key, lv_cat(Y, AD)) — 64 bytes, matching
P-7's `tagA`/`tagB`. The draft publishes **no vectors for the § 10.4 tags**; they are proven by the exchanges only.

**Choice for PRP 07: candidate A**, BouncyCastle.Cryptography 2.6.2 (MIT) — X25519 from the library, Elligator2 and the
CPace glue in `Engine.Security.CPaceSession` re-implemented from the spike's construction and re-tested against the same
vectors (the spike code is not copied as-is).

## 8. Firewall

`firewall-detect` (no admin, 3.3 s, most of it WMI):

| Source | DevPC |
| --- | --- |
| `root\SecurityCenter2` `FirewallProduct` | a third-party security suite, `productState` 0x041000 (4 identical registrations) |
| `AntiVirusProduct` | the same suite 0x041000 and Windows Defender 0x060100 |
| `MpsSvc` | Running, Auto |
| `HNetCfg.FwPolicy2` | Domain / Private / Public all enabled, inbound default Block; current profile Public |
| `MSFT_NetConnectionProfile` | NetworkCategory 0 (Public) |
| Inferred "Managed by" | the third-party suite (Security Center) |

The "Windows Defender Firewall only" inference (no third-party `FirewallProduct` + MpsSvc running + current profile
enabled) is implemented but **not exercised** here because a third-party firewall is registered; Windows Server
(no SecurityCenter2): Not run.

`firewall-prompt` and `firewall-remove` are interactive (a person answers the prompt and approves UAC, G7–G9): **Not run**
— the spike prints the steps and stops when no person is at the console. With a third-party firewall registered, the
first-listen prompt on this PC may come from that suite rather than Windows. The removal prototype is
`spike/NetworkTester.Spike/Proofs/remove-prototype.cmd` (self-elevates once; `netsh advfirewall firewall delete rule
name=all program="<exe beside it>"`; exit 0 = deleted or nothing matched, 1223 = UAC declined, 2 = elevation could
not start; netsh's exit 1 counts as "nothing matched" only when the read-only check finds no rule for the exe left,
since netsh also returns 1 for every other failure); the verify half (COM
`Rules`, matched by `ApplicationName` with environment variables expanded, case-insensitive, never by the localised
name) works without elevation (0 rules for the spike exe before and after this run).

## 9. Portable folder and trace

| Location | DriveType / FS | Classification | Write probe | SQLite WAL |
| --- | --- | --- | --- | --- |
| Local folder (the spike's bin) | Fixed / NTFS | ok | ok | `journal_mode` = wal; `-wal` and `-shm` created, removed on close |
| `C:\Program Files\NetworkTester` (path rule only) | — | refuse: under Program Files | not attempted | — |
| `\\fileserver.example.lan\share\…` (path rule only) | — | refuse: network share (UNC) | not attempted | — |
| Mapped drive | none on this PC | rule not exercised | — | — |
| NTFS / exFAT / FAT32 USB, real Program Files copy, UNC share, OneDrive folder | — | **Not run** (needs the person to copy the folder there) | — | — |

FAT32 caps a file at 4 GiB − 1 B (below the 5 GB disk budget): the location proof reports it when run from FAT32.

**Trace** (`scripts/trace-snapshot.ps1`, depth 3, 1.49 M entries, ~3.5 min each way): snapshot before; `all --label
DevPC` (pacing, tcp-stream, tls, identity incl. kill tests, recvmsg, tcpinfo, timesync, sntp, cpace, firewall-detect,
location); snapshot after; compare with `-Program` = the spike exe.

| Result | Count | Notes |
| --- | --- | --- |
| Attributed file / registry / certificate / key-container changes | **0** | every CNG key the spike created was deleted (normal dispose and next-start cleanup after the kills) |
| Firewall rules for the exe | 0 | loopback-only proofs never trigger the first-listen prompt (G7) |
| Event-log entries naming the program | **12** | System, Schannel id 36869, from the failed in-memory strategies (a–c) — see § 3 |
| OS run records (not app residue, G14) | MuiCache (FriendlyAppName, ApplicationCompany), UserAssist | Prefetch and BAM need admin: skipped |
| Unattributed changes (other processes) | 47 | the .NET SDK's `Microsoft.NET.Workload_*.log` in `%TEMP%` (from `dotnet run`, not the exe), other apps' logs/caches, `%TEMP%\<guid>.tmp` files |

## Proven / not proven

| contracts.md § 8 item | Consumer | Result per label | Status | Decision for the consumer |
|---|---|---|---|---|
| SChannel accepts the DPAPI-decrypted key without persisting it | 07 | DevPC: in-memory keys refused (0x8009030E / 0x8009030D) and each refusal writes Schannel event 36869; named KSP key (e′) works and is cleaned | **Not proven** (fallback proven) | Use (e′): import the PKCS#8 into a named Microsoft Software KSP key fixed per data folder, delete on release and at next start; one key file in `%APPDATA%\Microsoft\Crypto\Keys` while running — user to accept (§8 Q1). Never try an in-memory key. |
| TLS 1.3 vs 1.2 negotiation per OS build | 07 | DevPC (Win 11 26300): TLS 1.3, TLS_AES_256_GCM_SHA384 (ECDSA and RSA) | **Proven** on Win 11; Not run on Win 10 / Server | Offer Tls13 \| Tls12; ECDSA P-256 certificates; after every handshake check `NegotiatedCipherSuite` against the allowed list and abort otherwise. |
| CPace library or implementation + test vectors | 07 | DevPC: candidate A passes every draft-21 vector | **Proven** | BouncyCastle.Cryptography 2.6.2 (MIT) X25519 + Elligator2 over `X25519Field`; draft-irtf-cfrg-cpace-21; tags per draft § 10.4 (HMAC-SHA512). |
| Waitable timer + spin pacing error p99, GC, minimised/throttled | 09 | DevPC (2 runs): timer 0.32–0.43 ms late at p50, 0.6–1.0 ms at p99; rule spin p99: 50 pps 8.5–128 µs fg, 19–32 µs opt-out, 69–290 µs minimised without opt-out, 0.50–0.57 ms at 1,000 pps; 1 ms spin: p99 ≤ 14 µs at 1,000 pps (98–99 % of a core); 0 B/packet; 0 GCs | **Not proven** for the 20 % rule; proven with a full-interval spin | Floor on this build: **a 0.2 ms p99 needs a spin window ≥ ~1 ms** (the timer's p99 lateness). Use spin = min(1 ms, interval) plus the throttling opt-out (mandatory). Badges use each run's measured send-error p99. A ≥ 1,000 pps test costs about one core while it runs. |
| WSARecvMsg with IP_RECVTTL / IP_HOPLIMIT / IP_RECVTOS | 09 | DevPC loopback: TTL 42 / hop limit 42 / TOS 0x28 received, 0 B/packet | **Proven** on loopback; cross-machine Not run | Fill P-8 TTL and TOS bytes from the control messages (types 4/3 for IPv4, 21/39 for IPv6); 0xFF when absent. |
| SIO_TCP_INFO on the reverse-mode sender | 10 | DevPC: v0 and v1 on the accepted sending socket, no admin | **Proven** | Report sender stats both directions from TCP_INFO_v1; ideal send backlog via `SIO_IDEAL_SEND_BACKLOG_QUERY`. |
| Language-independent Windows time status + SNTP | 12 | DevPC (en-GB): registry Type + `W32TimeQueryNTPProviderStatus` (stratum, reachability, last sync) + Time-Service event ids; SNTP 4/4 replies | **Proven** on en-GB; non-English and CMOS-only Not run | Windows view = registry `Type` + `W32TimeQueryNTPProviderStatus` (check the struct sizes 24/56 first) with Time-Service event ids 35/37 as the fallback; never parse `w32tm`. SNTP cross-check to the configured server. |
| Security Center FirewallProduct + Server fallback; delete rules by program path via UAC; IT port rules vs first-listen prompt | 20, 21 | DevPC: detection works without admin (third-party product); Defender-only inference not exercised; prompt / removal need a person | **Partly proven** (detection); prompt, removal, Server: **Not run** | Detection: SecurityCenter2 first, then MpsSvc + FwPolicy2; record productState raw. Removal: `remove-prototype.cmd` is PRP 21's starting point; verify with COM `Rules` by expanded path, non-elevated. Wording of Firewall / Remove waits for the interactive runs. |
| Running from local folder / USB; refusing Program Files / network share; before/after "writes nothing outside" | 05, 21 | DevPC: local NTFS + WAL ok; path rules refuse Program Files and UNC; trace: 0 app writes outside the folder, 12 Schannel events from the failed strategies | **Proven** for the local folder and the path rules; USB / real Program Files / shares Not run | `IPortableLocationCheck`: refuse UNC (`\\` prefix) and `DriveType.Network`, refuse under ProgramFiles / ProgramFilesX86, warn inside OneDrive (env `OneDrive*`). PRP 21 reuses `trace-snapshot.ps1` and lists MuiCache / UserAssist / Prefetch / BAM as OS records. |
| (extra) TLS 1.2 suite actually negotiated is ECDHE + AES-GCM | 07 | DevPC: TLS_ECDHE_ECDSA_WITH_AES_256_GCM_SHA384 / TLS_ECDHE_RSA_WITH_AES_256_GCM_SHA384 | **Proven** on Win 11; Win 10 Not run | Abort when `NegotiatedCipherSuite` is outside the allowed list. |
| (extra) DPAPI entropy makes a copied folder fail on another PC | 07 | DevPC: wrong entropy → `CryptographicException` 0x8007000D; real copy Not run | **Not run** on a second PC / user | Default (§8 Q2): add MachineGuid-derived entropy (it fails cleanly, costs nothing); confirm with `identity-copy` on a second PC. |
| (extra) OneDrive folder behaviour | 05 | — | **Not run** | Open question §8 Q3, default: warn, do not refuse. |

## Changes made to this PC and their undo

| Change | When | Undo |
| --- | --- | --- |
| CNG user key files in `%APPDATA%\Microsoft\Crypto\Keys` (strategies d, e, e′ and their kill tests) | during `tls` / `identity` | deleted by the proofs (dispose and name-based cleanup); the trace diff shows 0 left |
| 12 System event-log entries, Schannel id 36869 | failed strategies a–c | **not undone**: clearing the System log is not the spike's to do and would erase other evidence; they age out with the log |
| MuiCache / UserAssist entries for `NetworkTester.Spike.exe` | Windows, when the exe ran | not undone (OS run records, G14) |
| Firewall rules, test user, port rules | — | none created: the interactive proofs were not run |
| `artifacts/trace-before.json`, `artifacts/trace-diff.json`, `artifacts/*.log`, `artifacts/spike` | in the repo folder | git-ignored (`/artifacts/`); the trace JSON holds real local paths (not redacted) and must never be committed; delete the folder when no longer needed |

## Commands to run on builds not yet covered

The published spike is `artifacts/spike` (self-contained win-x64, not single-file). Copy the folder to the PC and run
from a local writable folder, as the signed-in user, without admin unless the step says so. Labels are placeholders.

| Build / case | Command | What a person must do |
| --- | --- | --- |
| Any site build (Win 10, other Win 11, Server 2019/2022/2025) | `NetworkTester.Spike all --label Branch-02-Win10` | nothing; send back `spike-results\*.json` |
| Cross-machine TLS / TTL / TCP_INFO | **none**: the spike has no two-PC mode (`tls`, `recvmsg`, `tcpinfo` bind loopback only); this evidence moves to PRP 07 (TLS between builds), PRP 09 (TTL across a router) and PRP 10 (TCP_INFO across a link) | — |
| Laptop on battery | `NetworkTester.Spike pacing --label DevPC-Battery` | unplug the charger first |
| Second Windows user / second PC (G2) | on the original: `identity`; copy the whole folder; there: `NetworkTester.Spike identity-copy --label DevPC-OtherUser` | create and sign in to the second user |
| First-listen prompt (G7) | fresh copy of `artifacts/spike`: `NetworkTester.Spike firewall-prompt --label DevPC` | answer the prompt (Allow / Cancel / as non-admin); repeat after adding IT port rules |
| Rule removal (G8, G9) | `NetworkTester.Spike firewall-remove --label DevPC`, then `remove-prototype.cmd` with rules present and with none | add the three test rules it prints (admin), approve or decline UAC |
| Non-English display language (G11) | `NetworkTester.Spike timesync --label DevPC-de` | switch the display language |
| CMOS-only clock | `NetworkTester.Spike timesync --label Lab-NoSync` and `sntp` | a PC or VM with time sync disabled |
| USB sticks, Program Files, UNC share, mapped drive, OneDrive (G12, G13) | copy the folder there, run `NetworkTester.Spike location --label DevPC-Usb-exFAT` (etc.) | copy the folder; Program Files needs admin to copy |
