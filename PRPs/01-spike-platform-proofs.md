---
id: 01-spike-platform-proofs
title: Spike — platform proofs and report
status: done
depends_on: [00-foundation-scaffold]
milestone: mvp
confidence: 6/10
---

# PRP 01 — Spike — platform proofs and report

## 1. Goal

Answer, with measured numbers on real Windows builds, every OS-dependent question the MVP rests on
(FEATURES § 3 *Spike* row), before any production code depends on the answer. At the end of this PRP
`spike/NetworkTester.Spike` is a console program with one sub-command per proof, and
`docs/spike-report.md` holds the measured numbers and a **proven / not proven** table whose rows are
exactly contracts.md § 8 — each with the decision the consuming PRP (05, 07, 09, 10, 12, 20, 21) must follow.
The output is **evidence and decisions only**: no type from this PRP is shipped, referenced, or copied into
`src/` unchanged.

**Definition of done**
- [x] `spike/NetworkTester.Spike` builds inside `NetworkTester.sln` with `-warnaserror`, references no
      `src` project, and nothing references it (PRP 00's `ArchitectureTests` stay green).
- [x] `NetworkTester.Spike <proof> [--label <name>]` exists for every proof in §5 (except `trace`, which is the
      `scripts/trace-snapshot.ps1` sequence around `all`, Deviation 11) and `all` runs the
      non-interactive ones in sequence; each writes `spike-results/<label>-<proof>.json` **beside the exe**
      and a Markdown block to stdout.
- [x] `docs/spike-report.md` exists with: the environment table (OS edition, build, UBR, CPU, power plan,
      NIC — **no hostnames, users or addresses**), one section per proof with the raw numbers, and the
      § *Proven / not proven* table with one row per contracts.md § 8 item plus the extra rows of §5.
- [x] Every row of that table says **Proven**, **Not proven** (with the measured reason) or **Not run on
      <build>**, and names the **decision** for its consumer, matching contracts.md § 8's "If NOT proven".
- [x] The CPace choice is recorded: implementation (library + version + licence, or "small
      implementation over <primitive>"), the CFRG draft revision, and **all** of that draft's
      CPACE-X25519-SHA512 test vectors passing (or the PRP 07 blocker raised).
- [x] The identity-key proof records exactly **where SChannel needed the key to be** and every file it
      wrote outside the spike folder (path pattern, lifetime, cleanup), and the decision for PRP 07.
- [x] The run on the development PC is complete. Runs on the site OS builds are either complete or listed in
      the report as "Not run on <build>" with the one-line command to run there. Cross-machine pairs have no
      command: the spike has no two-PC mode (Deviation 13).
- [x] Every change the spike made to this PC (firewall rules, a test user, key containers) was undone and
      the undo is recorded in the report — **except** 12 System event-log entries (Schannel 36869), left by decision
      and recorded as not undone (Deviation 2).

## 2. Why

- The MVP's timing foundation, its security model and its "no trace" promise each depend on Windows
  behaviour that documentation does not settle: SChannel and in-memory keys, TLS 1.3 per build, timer
  resolution with the window minimised, ancillary data on UDP receive, TCP_INFO, language-independent
  time status, the Security Center, and what the firewall prompt does. Finding out inside PRP 07 or 09
  would cost a rewrite; finding out here costs a console app.
- **CPace has no .NET built-in** (FEATURES § 3): PRP 07 is blocked until an implementation passes the
  draft's test vectors (contracts.md § 8: "there is no non-PAKE fallback").
- Unblocks: **07** (identity, TLS, CPace), **09** (pacing, TTL/TOS), **10** (TCP_INFO), **12** (time
  status, SNTP), **20/21** (firewall detection and removal), **05/21** (portable folder). Each reads
  `docs/spike-report.md` before it starts and records any "not proven" row in its *Deviations*
  (PRPs/README.md).
- Design handoff: none. The Settings mockup's "Measurement floor" and firewall wording are later fed by
  these numbers (`design/mockups/Settings.dc.html`, FEATURES 2.3.0, 2.7.7).

## 3. Scope

**In scope** — the proofs in §5, the report, and these spike-only files:
`spike/NetworkTester.Spike/**`, `docs/spike-report.md`, `scripts/trace-snapshot.ps1` (the before/after
"writes nothing outside the folder" snapshot, reused by PRP 21).

**Explicitly out of scope** (owner in brackets)
- Production `IKeyStore`, `ICertificateLoader`, `CPaceSession`, `ControlConnection` [07].
- Production `IPreciseWaiter`, `SendScheduler`, `UdpDataPort`, `IUdpSocketOptions` [09].
- Production `ITcpInfoReader`, token bucket [10]. `ITimeSyncStatusSource`, `SntpClient` [12].
- `IFirewallInfo`, `IFirewallRuleRemover`, `IReachabilityService` [20]; `Remove.cmd`, packaging [21].
- `IPortableLocationCheck` and its Windows implementation [05].
- Keep-awake (`SetThreadExecutionState`/`PowerSetRequest`) — not on the FEATURES Spike list; PRP 09 tests
  it on its own (its §4 says so).
- Traceroute / route-change TTL watch [Phase 2] — the TTL proof here only decides whether the probe's TTL
  byte can be filled (P-8).
- Linux equivalents [Later].

## 4. Context

### Design references
| What | Where |
| --- | --- |
| The Spike's scope and "done means" | `docs/FEATURES.md` § 3, *Spike* row |
| What each consumer does with each answer | `PRPs/ai_docs/contracts.md` § 8 |
| TLS rules, CPace inputs (PRS, CI, sid, ADa/ADb), probe TTL/TOS bytes | `PRPs/ai_docs/protocol.md` P-2, P-7, P-8 |
| Pacing defaults, minimised-window rule | FEATURES 2.3.0 |
| Key storage and the SChannel caveat | FEATURES 2.1 *First launch* (How it works), 2.7.8 |
| Clock check inputs | FEATURES 2.3.11; measurement.md M-19 |
| Firewall detection, Remove, first-listen prompt | FEATURES 2.7.7, *Remove from this PC* |
| Portable folder rules | FEATURES 2.8 *Portable folder*, *Packaging*; CLAUDE.md § Portability |
| Placeholder names for the report | CLAUDE.md § Conventions (`HQ`, `Branch-02`, `10.20.0.5` …) |

### Existing code to read first
| File | Why |
| --- | --- |
| `spike/NetworkTester.Spike/NetworkTester.Spike.csproj` (PRP 00) | `net10.0-windows`, `UseWPF` (a real window to minimise), `AllowUnsafeBlocks`; outside `/src/`, so `BannedSymbols.txt` does not apply (the spike deliberately touches the key store and `%TEMP%` comparisons). |
| `Directory.Packages.props` | `System.Security.Cryptography.ProtectedData`, `System.Management` are pinned; add the CPace candidate pins here with their licences. |

### Library / API notes
- **Pacing**: `CreateWaitableTimerExW(IntPtr.Zero, null, CREATE_WAITABLE_TIMER_HIGH_RESOLUTION /*0x2*/,
  TIMER_ALL_ACCESS /*0x1F0003*/)` (Windows 10 1803+), `SetWaitableTimerEx` with a negative relative due time
  in 100 ns units, `WaitForSingleObject`. Then spin on `Stopwatch.GetTimestamp()` for the last
  min(1 ms, 20 % of the interval) (FEATURES 2.3.0). `GCSettings.LatencyMode = SustainedLowLatency`.
  `SetProcessInformation(hProcess, ProcessPowerThrottling, PROCESS_POWER_THROTTLING_STATE{Version=1,
  ControlMask=EXECUTION_SPEED|IGNORE_TIMER_RESOLUTION, StateMask=0})` opts out (EcoQoS off; the timer-
  resolution flag is Windows 11).
- **Allocation-free UDP**: initiator = connected socket `Send(ReadOnlySpan<byte>)`/`Receive(Span<byte>)`;
  echo side = `ReceiveFrom(Span<byte>, SocketFlags, SocketAddress)` / `SendTo(ReadOnlySpan<byte>,
  SocketFlags, SocketAddress)` (.NET 8+). Measure with `GC.GetAllocatedBytesForCurrentThread()`.
- **TLS**: `SslStream.AuthenticateAsServerAsync(SslServerAuthenticationOptions{ ServerCertificateContext or
  ServerCertificate, ClientCertificateRequired = true, EnabledSslProtocols = Tls13|Tls12,
  CertificateRevocationCheckMode = NoCheck, RemoteCertificateValidationCallback })`; read
  `SslProtocol` and `NegotiatedCipherSuite` afterwards. `CipherSuitesPolicy` throws
  `PlatformNotSupportedException` on Windows — the suite restriction cannot be set per connection there
  (see G3).
- **Certificates**: `CertificateRequest(...).CreateSelfSigned(...)`, `X509CertificateLoader.LoadPkcs12(...)`
  / `LoadCertificate(...)` (.NET 9+; the `X509Certificate2(byte[])` constructors are obsolete,
  **SYSLIB0057**, an error under warnaserror), `ECDsa.ImportPkcs8PrivateKey`, `CopyWithPrivateKey`,
  `X509KeyStorageFlags.EphemeralKeySet`, `CngKey`/`CngKeyCreationParameters`.
- **DPAPI**: `ProtectedData.Protect(bytes, optionalEntropy, DataProtectionScope.CurrentUser)`.
- **Ancillary data**: `WSAIoctl(SIO_GET_EXTENSION_FUNCTION_POINTER, WSAID_WSARECVMSG)` → `WSARecvMsg`;
  `setsockopt` `IP_RECVTTL`, `IP_RECVTOS`, `IPV6_RECVHOPLIMIT` through `Socket.SetRawSocketOption`. .NET's
  own `ReceiveMessageFrom` parses only `IP_PKTINFO`, so a P/Invoke over `Socket.SafeHandle` is needed.
  Option numbers: take them from `ws2ipdef.h` of the installed Windows SDK and record them in the report
  (do not trust memory — **verify in Spike**).
- **TCP_INFO**: `WSAIoctl(SIO_TCP_INFO, version 1)` → `TCP_INFO_v1`; `SIO_IDEAL_SEND_BACKLOG_QUERY`.
  Record the control-code values and struct layout from `mstcpip.h`.
- **Time**: candidates for a language-independent Windows view — `W32TimeQueryNTPProviderStatus`
  (w32time.dll), the W32Time configuration under `HKLM\SYSTEM\CurrentControlSet\Services\W32Time`
  (read-only), Time-Service events in the System log (read-only), `GetSystemTimeAdjustmentPrecise`;
  `w32tm /query /status /verbose` text **only** as the comparison baseline. SNTP: RFC 4330 client on UDP
  123 to the server Windows is configured to use.
- **CPace**: CFRG draft `draft-irtf-cfrg-cpace` (record the revision), ciphersuite CPACE-X25519-SHA512
  (protocol.md P-7). .NET has **no** X25519 scalar-multiplication API in the BCL that takes an arbitrary
  point; candidates are listed in §5 proof `cpace`.
- **Firewall**: WMI `root\SecurityCenter2` → `FirewallProduct` (`displayName`, `productState`) via
  `System.Management`; Windows Firewall state via COM `HNetCfg.FwPolicy2` (`FirewallEnabled[profile]`,
  `CurrentProfileTypes`, `Rules`) and the `MpsSvc` service. Deletion candidates: `netsh advfirewall
  firewall delete rule name=all program="<exe>"` and the NetSecurity cmdlets
  (`Get-NetFirewallApplicationFilter` → `Remove-NetFirewallRule`).
- **Portable folder**: `DriveInfo.DriveType`, UNC detection, a write probe in `data\`, comparison of the exe
  folder with `Environment.GetFolderPath(SpecialFolder.ProgramFiles/ProgramFilesX86)` (read only).

### Known gotchas
| # | What bites | What the spike must do |
| --- | --- | --- |
| G1 | SChannel runs the TLS handshake in **LSASS**, out of process. A key that exists only in this process (an ephemeral CNG/`EphemeralKeySet` key) is invisible to it → `AuthenticationException` with inner `Win32Exception` "No credentials are available in the security package" (`SEC_E_NO_CREDENTIALS`, 0x8009030E) for the **server** side (FEATURES 2.1). Whether newer .NET/Windows builds work around it is **verify in Spike**. | Try, in order, and record the result and **every file written** for each: (a) `ECDsa` in memory + `CopyWithPrivateKey`; (b) PFX round trip with `EphemeralKeySet`; (c) `SslStreamCertificateContext.Create` over (a)/(b); (d) PFX import **without** `PersistKeySet` (key lands in the user key store under `%AppData%\Microsoft\Crypto\…` while the cert lives, removed on dispose); (e) a named CNG key in the Microsoft Software KSP created at start, deleted at exit and on next start. The first that works on every build in use is the decision; (d)/(e) write **outside the folder** and must be reported as an exception to "no trace" for the user to accept. |
| G2 | **DPAPI CurrentUser roams**: with a roaming profile or Credential Roaming, the same domain user on another PC can decrypt the blob, so "copy of the folder on another PC fails" (FEATURES 2.7.8) does not hold by DPAPI alone. | Test with and without `optionalEntropy` derived from a per-PC value (e.g. `HKLM\SOFTWARE\Microsoft\Cryptography\MachineGuid`, read-only). Record whether the entropy makes a copied folder fail cleanly on another PC; note that cloned VMs share `MachineGuid`. Decision for PRP 07: entropy yes/no (contract gap raised in this PRP's report). |
| G3 | `CipherSuitesPolicy` is not supported on Windows; TLS 1.2 suites come from the OS policy (`Get-TlsCipherSuite`, GPO). The protocol's "TLS 1.2 limited to ECDHE + AES-GCM" (P-2) can only be **checked after** the handshake. | Record which TLS 1.2 suites each build negotiates by default between two copies, and whether a non-ECDHE/non-GCM suite is ever chosen. Decision for 07: abort the connection when `NegotiatedCipherSuite` is not in the allowed list. |
| G4 | TLS 1.3 in SChannel: Windows 11 and Server 2022+ only. Windows 10 negotiates 1.2. Mutual TLS 1.3 in SChannel requests the client certificate **post-handshake** on some builds. | Run the tls proof between every pair of builds available; record protocol, suite, and that `RemoteCertificate` is the client's on both sides. |
| G5 | Self-signed certificates for SChannel: a missing Client-Authentication EKU or a `KeyUsage` without `DigitalSignature` can make SChannel refuse the client certificate. RSA vs ECDSA P-256 changes the suites available. | Build the cert with EKU serverAuth + clientAuth, KeyUsage DigitalSignature; test ECDSA P-256 first, RSA 2048 second; record which works on every build. |
| G6 | Windows 11 throttles timers of a **minimised or occluded** process (EcoQoS, and it can ignore its timer-resolution requests). A console app's window belongs to the terminal host, so minimising it proves nothing. | Open a small WPF window owned by the spike process and minimise **it** (`WindowState.Minimized`); measure foreground / minimised / minimised + opt-out, on AC and on battery where a laptop is available. |
| G7 | The first-listen firewall prompt appears when a process listens on a **non-loopback** address. Loopback-only proofs never see it; the listen proof on the dev PC creates real firewall rules (Allow or, on Cancel, Block) for the spike exe. | Run the listen proof only in the `firewall-*` proofs, record exactly which rules Windows created (direction, protocol, profile, action, program path, name = FileDescription) and delete them with the delete proof. |
| G8 | `netsh ... program=` matching: whether it is case-insensitive and whether it matches rules whose program is stored with an environment variable (`%SystemDrive%\…`) is **verify in Spike**. Group Policy rules cannot be deleted locally. | Create test rules with upper/lower case and `%SystemDrive%` forms (admin, by the user), run each deletion candidate, record what remains. Decision for 20/21: which command, and how "none remain" is verified (output of `show rule … verbose` is **localised** — match the path, never the label). |
| G9 | `Process.Start` with `Verb = "runas"` needs `UseShellExecute = true`, which means **no redirected output**: the elevated step reports only its exit code. Declining UAC throws `Win32Exception` (1223, `ERROR_CANCELLED`). | Record exit codes for "deleted some", "nothing to delete", "declined". Reading rules without elevation (COM `Rules` / `Get-NetFirewallRule`) must work for the "verify" half — record it. |
| G10 | `root\SecurityCenter2` exists only on client SKUs. On Windows 10/11, **Windows Defender Firewall is not listed as a `FirewallProduct`** — only third-party firewalls register there; Defender appears under `AntiVirusProduct`. | Record what `FirewallProduct` returns with only Defender, and the inference rule ("no enabled third-party product + MpsSvc running + profile enabled ⇒ Windows Defender Firewall"). `productState` bit decoding is undocumented — record observed values. |
| G11 | The text of `w32tm /query /status` depends on the **display language** (FEATURES 2.3.11). | Compare each candidate API with `w32tm` output on an English and (where available) a non-English display language; the decision must not parse text. |
| G12 | FAT32 USB drives cap files at 4 GB (the disk budget is 5 GB, FEATURES 2.5) and SQLite WAL needs shared memory (`-shm`) that works on local filesystems only. Mapped and UNC paths are network shares. | Run the location proof from NTFS, exFAT and FAT32 USB where available; record WAL behaviour and the 4 GB limit; detect network shares by `DriveType.Network` **and** UNC prefix. |
| G13 | OneDrive-synced folders (Desktop, Documents with Known Folder Move) are local paths that a sync engine locks and uploads; a database there is "outside the PC" in spirit. | Record what happens to `data\networktester.db`-like files in a OneDrive folder (lock, upload, conflicts). Raise as an open question (§8); do not decide. |
| G14 | Windows itself records that an exe ran (Prefetch, AppCompat/BAM, `MuiCache`, Explorer's UserAssist, SRUM) — outside the app's control and present for every program. | The before/after snapshot separates **app writes** from **OS run records**; the report lists the OS records as "not app residue" so PRP 21's check does not chase them. |
| G15 | Running a CPace implementation over `System.Numerics.BigInteger` is **not constant-time**; the generator depends on the code. | Record constant-time properties of each candidate; a non-constant-time field implementation is acceptable only with the risk written down (one guess per online attempt, local-timing attacker needed) and the user's attention drawn in §8. |
| G16 | Nothing in the report may identify a real site: no hostnames, user names, IP addresses, domain names, time-server names of the organisation. | `--label` is a placeholder (`DevPC`, `Branch-02-Win10`); the report writer replaces the machine name, user name and every IPv4/IPv6 literal that is not loopback with `<redacted>`. |

## 5. Implementation blueprint

### Layout
```
spike/NetworkTester.Spike/
  NetworkTester.Spike.csproj            (PRP 00; this PRP adds PackageReferences only)
  Program.cs                            argument parsing, dispatch, --label, --out
  Reporting/ProofResult.cs              record: Proof, Label, OsBuild, Proven (bool?), Measurements (name → value), Notes, FilesWrittenOutside
  Reporting/ResultWriter.cs             spike-results/<label>-<proof>.json beside the exe + Markdown to stdout; redaction (G16)
  Reporting/Environment.cs              OS edition/build/UBR, CPU model, logical cores, power plan GUID name, NIC speed — no names/addresses
  Interop/NativeMethods.cs              [LibraryImport] declarations (kernel32, ws2_32, w32time, iphlpapi)
  Proofs/IProof.cs                      internal interface { string Name; bool Interactive; Task<ProofResult> RunAsync(Options, CancellationToken) }
  Proofs/PacingProof.cs                 pacing
  Proofs/TcpStreamProof.cs              tcp-stream
  Proofs/TlsProof.cs                    tls
  Proofs/IdentityKeyProof.cs            identity
  Proofs/IdentityCopyProof.cs           identity-copy (interactive: other user / other PC)
  Proofs/RecvMsgProof.cs                recvmsg
  Proofs/TcpInfoProof.cs                tcpinfo
  Proofs/TimeSyncProof.cs               timesync
  Proofs/SntpProof.cs                   sntp
  Proofs/CPace/CPaceProof.cs            cpace
  Proofs/CPace/CPaceVectors.cs          the draft's CPACE-X25519-SHA512 vectors (with attribution, see §8 Q4)
  Proofs/CPace/<candidate>.cs           one adapter per candidate implementation
  Proofs/FirewallDetectProof.cs         firewall-detect
  Proofs/FirewallPromptProof.cs         firewall-prompt (interactive)
  Proofs/FirewallRemoveProof.cs         firewall-remove (interactive, UAC by the user)
  Proofs/LocationProof.cs               location
  MinimisedWindow.cs                    the small WPF window for pacing (G6)
scripts/trace-snapshot.ps1              before/after snapshot (reused by PRP 21)
docs/spike-report.md                    the deliverable
```
Internal types only; one type per file. Output folder `spike-results\` sits **beside the spike exe**
(`AppContext.BaseDirectory`), never in a known folder; it is in `.gitignore` (PRP 00).

### Proofs — what each measures, and the pass bar

| Proof (`<proof>`) | Method | Records | **Proven** when | Consumer / decision if not |
| --- | --- | --- | --- | --- |
| `pacing` | Loopback UDP echo (send + receive threads at `Highest`, echo thread separate) at 50, 1,000 and 5,000 pps for 30 s each, waitable timer + spin, batching from 500 pps; three window states (G6); `SustainedLowLatency` on/off | Send-time error (actual − intended) p50/p99/max in µs; RTT p50/p99/max; per-packet allocated bytes on each thread after 200 warm-up packets; GC collections during the run; CPU % of the pacing core; drift flags (> max(10 % interval, 1 ms)) | p99 send error ≤ **0.2 ms** at 50 and 1,000 pps foreground **and** minimised + opt-out; **0 B/packet** steady state; **0** gen-0 GCs in 30 s with `SustainedLowLatency` | **09**: record the floor; badges use the measured p99 (contracts.md § 8). If minimised without opt-out is worse, the opt-out is mandatory (it is already in FEATURES 2.3.0). |
| `tcp-stream` | Loopback TCP, 1 and 4 streams, 5 s, unpaced (ceiling) and paced at 100 / 500 Mbit/s by a 2 ms token bucket | Gbit/s per stream count; paced rate error %; CPU % | Paced error ≤ 2 % at 100 Mbit/s | **10**, **13** (self-test ceiling). |
| `tls` | Loopback and (where two PCs are available) cross-machine mutual TLS with pinned self-signed certs (G4, G5) | `SslProtocol`, `NegotiatedCipherSuite`, handshake ms, client cert seen by server, ECDSA vs RSA | TLS 1.3 negotiated on Win 11 / Server 2022 pairs; TLS 1.2 on others with an ECDHE + AES-GCM suite | **07**: on a build without 1.3, 1.2 ECDHE+AES-GCM only; abort on any other suite (G3). |
| `identity` | Create ECDSA P-256 key + self-signed cert, PKCS#8 → DPAPI CurrentUser (± entropy, G2) → `spike-results\identity.key`; load back; try SChannel server/client with each strategy (G1); snapshot key-store folders before/after | Strategy → works? per build; exact files written outside the spike folder and when they disappear; behaviour after a kill (`Environment.FailFast`) mid-run | A strategy works on every build **and** leaves nothing outside the folder after a normal exit **and** after a kill (or residue is cleaned at next start) | **07** must not start without a proven path (contracts.md § 8). If only (d)/(e) work: report as "writes outside the folder" and raise it to the user (§8 Q1). |
| `identity-copy` (interactive) | Same folder run by a **second Windows user** (the user creates and signs in to it — never the agent) and on a **second PC** | Exception type/message on decrypt (`CryptographicException`), with and without entropy | Clean, recognisable failure in both cases | **07**: maps to `KeyLoadResult.NotForThisUser` → "This copy's identity belongs to another PC or user". |
| `recvmsg` | `WSARecvMsg` with `IP_RECVTTL`, `IP_RECVTOS` (IPv4) and `IPV6_RECVHOPLIMIT` (IPv6) on loopback and cross-machine; allocation check | Values received, option numbers used, allocations/packet | Correct TTL/TOS (loopback TTL 128/64 as sent, TOS as set by sender) with 0 B/packet | **09**: fill P-8 TTL/TOS bytes, else leave 0xFF and omit the OS feature string. |
| `tcpinfo` | Reverse-mode shape: the **accepting** side sends on an accepted socket; read `SIO_TCP_INFO` v1 every second; also v0 | Fields (RTT µs, bytes retransmitted, cwnd, bytes out), versions accepted per build, `SIO_IDEAL_SEND_BACKLOG_QUERY` value | v1 readable on the sending accepted socket without admin | **10**: else omit sender stats, badge "TCP stats unavailable". |
| `timesync` | Each candidate API (Library notes) vs `w32tm` baseline, English and other display language (G11); a CMOS-only config (Hyper-V VM or a test PC with sync disabled, done by the user) | Source, last sync, error estimate, method used | Source + last sync time read without parsing localised text on every build | **12**: else Windows view = Unknown → status never better than "Unverified". |
| `sntp` | RFC 4330 query to the server Windows is configured to use (from the config read in `timesync`; domain DC when domain-joined) | Offset ms, round trip, ± bound, reachability (outbound UDP 123), stratum | A reply with a sane offset | **12**: unreachable ⇒ Amber "Unverified". |
| `cpace` | Run every CFRG CPACE-X25519-SHA512 vector through each candidate; then a full two-party exchange with the P-7 input layout (`PRS`, `CI` with two fingerprints, `sid`, `ADa`/`ADb`); a wrong code; low-order point inputs | Pass/fail per vector per candidate; licence; maintenance status; native files it adds to the folder; constant-time notes (G15); µs per exchange | **All** vectors pass, low-order points are rejected, a wrong code fails both tags | **07** is blocked otherwise (contracts.md § 8). |
| `firewall-detect` | WMI `FirewallProduct`, `AntiVirusProduct`; `MpsSvc`; `HNetCfg.FwPolicy2` profiles; NIC network category (Public/Private/Domain); on Windows Server the fallback path (G10) | Raw values per build; inferred "Managed by" text; time taken; admin needed? | "Managed by" correct on client and Server builds without admin | **20**: report per build what works. |
| `firewall-prompt` (interactive) | Listen on a LAN address (TCP 47200/47201, UDP 47201) from a fresh copy of the spike exe; the user answers the prompt (Allow / Cancel / as non-admin); repeat after IT-style **port** rules (no program) were added by the user | Prompt shown?, rules created (dir, protocol, profile, action, name, program path) per answer | Recorded for each case (no pass bar) | **20/21**: the wording of Firewall and Remove; FEATURES 2.7.7's open point "whether IT port rules suppress the prompt". |
| `firewall-remove` (interactive) | For the rules from `firewall-prompt` and the G8 test rules: delete by program path through one UAC prompt from the spike (`runas`, G9) **and** from a `.cmd` prototype that self-elevates; then verify none remain without elevation | Command used, exit codes, rules remaining, GPO rules seen, time, elevated output capture method | All local rules for the exe path gone with **one** UAC prompt, verified non-elevated | **20/21**: the command and verification method (the `.cmd` prototype becomes the starting point of `packaging/Remove.cmd`). |
| `location` | Run from: a local NTFS folder; NTFS/exFAT/FAT32 USB; `C:\Program Files\…` (copied there by the user); a UNC share and a mapped drive; a OneDrive folder (G12, G13); in each, a write probe and a SQLite file opened in WAL mode (`Microsoft.Data.Sqlite`, pinned `10.0.15` like EF Core) | Writable?, `DriveType`, UNC?, under Program Files?, WAL ok?, max file size | Program Files refused as "not writable" without virtualisation (manifest `asInvoker`), network shares detected by both rules | **05** (`IPortableLocationCheck`), **21**. |
| `trace` (with `scripts/trace-snapshot.ps1`) | Snapshot before; run `pacing`, `tls`, `identity`, `sntp`, `location` (local) ; snapshot after; diff | Every new/changed path under the watched locations, split into app writes vs OS run records (G14) | No app write outside the spike folder except those the `identity` row already lists | **05**, **21**. |

### `scripts/trace-snapshot.ps1` (reused by PRP 21 — keep it generic)
```powershell
# Usage: pwsh scripts/trace-snapshot.ps1 -Save <file.json>
#        pwsh scripts/trace-snapshot.ps1 -Compare <before.json> -Program <path-to-exe> [-Out <diff.json>]
# Watched (read-only): %LOCALAPPDATA%, %APPDATA%, %PROGRAMDATA%, %TEMP% (file list + LastWriteTimeUtc + length,
#   depth-limited, access-denied entries skipped and COUNTED), Startup folders (user + common), Start Menu Programs,
#   HKCU\Software and HKLM\SOFTWARE key names containing the program's file name or product name,
#   HKCU\...\Run and RunOnce values, firewall rules whose program path equals -Program (case-insensitive,
#   environment variables expanded), Application/System event-log entries whose provider or message names
#   the program, X509 stores CurrentUser\My and CurrentUser\Root, %APPDATA%\Microsoft\Crypto\Keys and \RSA (count + names).
# Output: added / changed / removed per location; a second list "OS run records" for Prefetch, AppCompat, BAM,
#   MuiCache, UserAssist matches (G14), which are reported but not failures.
# ASCII only, CRLF; no external modules; no admin needed (paths needing admin are reported as skipped).
```
Noise from other processes is expected in `%TEMP%`/`%LOCALAPPDATA%`: the diff marks an entry as **attributed**
only when its path or name contains the program's file name, product name, the spike's label, or it is a new
key container/cert created during the window; everything else is listed as "unattributed (review)".

### Task list — in order
1. **MODIFY** `Directory.Packages.props` — add `Microsoft.Data.Sqlite` `10.0.15` and pins for each CPace candidate you evaluate, with a licence
   comment (e.g. `<!-- MIT --> <PackageVersion Include="BouncyCastle.Cryptography" Version="…" />`). Only
   permissive licences (MIT, Apache-2.0, BSD, ISC). Verify the version with `dotnet package search`.
2. **MODIFY** `spike/NetworkTester.Spike/NetworkTester.Spike.csproj` — add `PackageReference`s
   (`System.Security.Cryptography.ProtectedData`, `System.Management`, `Microsoft.Data.Sqlite`, the CPace candidates). No
   `ProjectReference`.
3. **CREATE** `Reporting/*`, `Interop/NativeMethods.cs`, `Program.cs` (replacing PRP 00's stub),
   `Proofs/IProof.cs`, `MinimisedWindow.cs`.
4. **CREATE** the non-interactive proofs in the table order: `pacing`, `tcp-stream`, `tls`, `identity`,
   `recvmsg`, `tcpinfo`, `timesync`, `sntp`, `cpace`, `firewall-detect`, `location`.
5. **CREATE** `scripts/trace-snapshot.ps1`; run the `trace` sequence on the dev PC.
6. **CREATE** the interactive proofs: `identity-copy`, `firewall-prompt`, `firewall-remove` (with the
   `.cmd` prototype under `spike/NetworkTester.Spike/Proofs/remove-prototype.cmd`). They **print what the
   user must do** (create a second user, sign in, answer the prompt, approve UAC, add the IT port rules)
   and wait for Enter. The agent never performs those steps (no UAC approval, no credentials, no account
   creation on the user's behalf).
7. **PUBLISH** the spike for other PCs (never part of the product zip):
   `dotnet publish spike/NetworkTester.Spike -c Release -r win-x64 --self-contained true -p:PublishSingleFile=false -o artifacts/spike`.
   The user carries `artifacts/spike` to each site build and runs `NetworkTester.Spike all --label <Placeholder>`.
8. **CREATE** `docs/spike-report.md` (structure below) from the JSON results.
9. **UNDO** every change the spike made to this PC (rules, key containers, test user — the last two by the
   user) and record the undo in the report.

### `docs/spike-report.md` structure
```markdown
# Spike report — platform proofs (PRP 01)
Date · spike commit-less build id (UTC timestamp of the build) · CPace draft revision

## Environments            (label, edition, build.UBR, CPU, cores, power plan, NIC speed, display language — no names)
## 1. Timing (pacing, tcp-stream)            numbers table per label × window state × rate
## 2. TLS                                     protocol / suite / handshake per pair of labels
## 3. Identity key and SChannel               strategy × build matrix; files outside the folder; kill behaviour; entropy result
## 4. UDP ancillary data (TTL/TOS)            option numbers, values, allocations
## 5. TCP_INFO                                versions, fields, ideal send backlog
## 6. Clock                                   method chosen; w32tm comparison; SNTP results
## 7. CPace                                   candidates table (licence, maintenance, vectors passed, constant-time, native files); choice
## 8. Firewall                                detection per build; prompt behaviour per answer; removal command + verification
## 9. Portable folder and trace               location matrix; snapshot diff summary; OS run records list
## Proven / not proven
| contracts.md § 8 item | Consumer | Result per label | Status | Decision for the consumer |
|---|---|---|---|---|
| SChannel accepts the DPAPI-decrypted key without persisting it | 07 | … | Proven / Not proven / Not run on … | … |
| TLS 1.3 vs 1.2 negotiation per OS build | 07 | … | … | … |
| CPace library or implementation + test vectors | 07 | … | … | … |
| Waitable timer + spin pacing error p99, GC, minimised/throttled | 09 | … | … | floor = … |
| WSARecvMsg with IP_RECVTTL/IP_HOPLIMIT/IP_RECVTOS | 09 | … | … | … |
| SIO_TCP_INFO on the reverse-mode sender | 10 | … | … | … |
| Language-independent Windows time status + SNTP | 12 | … | … | … |
| Security Center FirewallProduct + Server fallback; delete rules by program path via UAC; IT port rules vs first-listen prompt | 20, 21 | … | … | … |
| Running from local folder / USB; refusing Program Files / network share; before/after "writes nothing outside" | 05, 21 | … | … | … |
| (extra) TLS 1.2 suite actually negotiated is ECDHE + AES-GCM | 07 | … | … | abort otherwise |
| (extra) DPAPI entropy makes a copied folder fail on another PC | 07 | … | … | … |
| (extra) OneDrive folder behaviour | 05 | … | … | open question |
## Changes made to this PC and their undo
## Commands to run on builds not yet covered
```

### Pseudocode for the non-obvious parts
```csharp
// pacing: one slot loop on a dedicated thread (ThreadPriority.Highest)
long intervalNs = 1_000_000_000L / pps;
long spinNs = Math.Min(1_000_000L, intervalNs / 5);
long next = NowNs() + intervalNs;
while (running)
{
    long wakeAt = next - spinNs;
    long remain = wakeAt - NowNs();
    if (remain > 0) { SetWaitableTimerEx(timer, -(remain / 100), …); WaitForSingleObject(timer, INFINITE); }
    while (NowNs() < next) { Thread.SpinWait(20); }          // spin to the slot
    long sendAt = NowNs();
    Stamp(buffer, seq, sendAt); socket.Send(buffer);           // span overload, no allocation
    errors[i++] = sendAt - next;                               // pre-allocated long[]
    next += intervalNs;                                        // batching ≥ 500 pps: send every slot ≤ now + tick in one wake
}
// NowNs() = Stopwatch.GetTimestamp() scaled to ns with 128-bit math (Math.BigMul) — never double.
```
```csharp
// identity strategy (d) — how to see what it writes:
before = ListKeyContainers();                 // %APPDATA%\Microsoft\Crypto\Keys and \RSA\<SID>, names + times
using var cert = X509CertificateLoader.LoadPkcs12(pfx, password: null, X509KeyStorageFlags.UserKeySet);   // no PersistKeySet
RunSslServerOnce(cert);
during = ListKeyContainers();                 // expect one new container
cert.Dispose();
after = ListKeyContainers();                  // expect it gone; then repeat with Environment.FailFast before Dispose (child process)
```
```text
cpace: candidates (record each; pick the first that passes everything, prefer fewer moving parts)
  A. BouncyCastle.Cryptography (MIT): X25519 scalar multiplication on an arbitrary u-coordinate
     (Org.BouncyCastle.Math.EC.Rfc7748.X25519) + a small Elligator2 map and the CPace glue written here.
     Verify the API names on the chosen version.
  B. BCL only: ECDiffieHellman over curve25519 (Windows CNG) with DeriveRawSecretAgreement (.NET 8+), treating the
     generator g as the "peer public key" for Ya = ya·g and K = ya·Yb. Verify CNG accepts an arbitrary u and an
     imported private scalar; Elligator2 + glue written here.
  C. A libsodium-based package (native libsodium.dll in the app folder — no extraction): crypto_scalarmult.
     Record maintenance and licence (ISC) of the .NET wrapper.
  D. A self-contained managed Curve25519 field implementation (constant-time) — only if A–C fail; highest review cost.
Glue per the draft: generator_string(DSI, PRS, zero_bytes, CI, sid) → SHA-512 → element → Elligator2 → g;
scalar sampling, Ya = ya·g, K = ya·Yb with the low-order / identity check (abort), ISK = SHA-512(…), the draft's
explicit key-confirmation tags. Every intermediate (g, ya, Ya, yb, Yb, K, ISK, tags) compared against the vectors.
```

### Integration points
| Concern | Change |
| --- | --- |
| Solution | none (PRP 00 added the spike project) |
| Packages | CPace candidate pins in `Directory.Packages.props`; spike-only `PackageReference`s |
| Scripts | `scripts/trace-snapshot.ps1` (new; PRP 21 reuses it) |
| Docs | `docs/spike-report.md` (new) |
| Production code | **none** |

## 6. Validation loop

### Level 1 — build & style
```bash
dotnet build NetworkTester.sln -warnaserror
dotnet format NetworkTester.sln --verify-no-changes
```

### Level 2 — tests
The spike has no unit-test project (it is evidence, not product). Its self-checks are built in and must
print `PASS`/`FAIL` with numbers:

| Check (inside the proof) | Asserts |
| --- | --- |
| `cpace` → `Vectors_AllCPaceX25519Sha512_Match` | Every intermediate of every vector equals the draft's bytes. |
| `cpace` → `Exchange_WrongCode_BothTagsFail` | Different PRS on each side → tag mismatch, no ISK used. |
| `cpace` → `Exchange_LowOrderPoint_Aborts` | Each low-order u from the draft (or RFC 7748) as Yb → abort. |
| `cpace` → `Exchange_DifferentFingerprintsInCI_Fails` | A MITM that changes one fingerprint in CI breaks the exchange (P-7 binding). |
| `identity` → `Roundtrip_DpapiCurrentUser_DecryptsSameBytes` | Blob decrypts to the same PKCS#8. |
| `pacing` → `Allocation_SteadyState_ZeroBytesPerPacket` | 0 B per packet on send and receive threads. |
| `recvmsg` → `Ttl_LoopbackSentWithTtl42_Receives42` | Sender sets TTL 42 → receiver reads 42. |
| `tcpinfo` → `Read_OnAcceptedSendingSocket_ReturnsV1` | Struct size and RTT > 0 after 1 s of sending. |

And the repo-wide tests stay green:
```bash
dotnet test NetworkTester.sln -c Release
```

### Level 3 — run it
```bash
dotnet run --project spike/NetworkTester.Spike -c Release -- all --label DevPC
pwsh scripts/trace-snapshot.ps1 -Save artifacts/trace-before.json
dotnet run --project spike/NetworkTester.Spike -c Release -- identity --label DevPC
pwsh scripts/trace-snapshot.ps1 -Compare artifacts/trace-before.json -Program spike/NetworkTester.Spike/bin/Release/net10.0-windows/NetworkTester.Spike.exe
```
- [ ] `pacing` foreground and minimised + opt-out meet the bar on the dev PC; numbers in the report. — **Not met with the
      20 %-of-interval spin rule at 1,000 pps** (timer wakes 0.3-0.4 ms late); met with spin = min(1 ms, interval). Numbers
      and the decision for PRP 09 are in the report (Deviation 3).
- [x] `identity` names one working strategy and its outside-the-folder footprint (or "none").
- [x] `cpace` prints PASS for every vector with the chosen candidate.
- [ ] The interactive proofs were run **by the user** for the UAC, prompt and second-user steps; results in the report.
      — **Not run**: they need a person (UAC, the firewall prompt, a second Windows user); the spike prints the steps and
      the report lists the commands (Deviation 6).
- [x] `docs/spike-report.md` contains no hostname, user name, organisation domain or non-loopback address (search it).
- [ ] Every firewall rule and key container the spike created is gone (`trace-snapshot -Compare` clean apart from OS run records).
      — Rules and key containers: **gone** (0 attributed changes, 0 rules). Not fully clean: 12 System events (Schannel 36869)
      written by LSASS for the failed in-memory strategies (Deviation 2).

## 7. Anti-patterns

- ❌ Don't copy spike code into `src/` as-is; the consuming PRP re-implements to its contracts and tests.
- ❌ Don't reference `src` projects from the spike or the spike from anything.
- ❌ Don't decide a "not proven" item silently: write the measured reason and the consumer's decision.
- ❌ Don't parse localised `w32tm` (or `netsh … show`) **labels** as the production method.
- ❌ Don't approve UAC, create Windows users, or type credentials — print the step for the user.
- ❌ Don't leave firewall rules, key containers or certificates behind on the dev PC.
- ❌ Don't write real hostnames, IPs, users or domains into `docs/spike-report.md` or committed JSON.
- ❌ Don't pick a CPace implementation that fails any vector, or one with a non-permissive licence.
- ❌ Don't measure timing in Debug: proofs run `-c Release`.

## 8. Open questions

| # | Question | Blocking? | Default if unanswered |
| --- | --- | --- | --- |
| 1 | If SChannel needs the key **persisted** (strategies d/e), may the app keep a temporary key container in the user profile (deleted at exit and cleaned at next start)? That is a write outside the folder. | **Decided** | **Decided by the user, 29 Nov 2026: use Windows TLS (SChannel) with strategy (e′)** — one named Microsoft Software KSP key file in `%APPDATA%\Microsoft\Crypto\Keys` while the app runs, deleted on release, at the next start and by `Remove.cmd` (PRP 21). BouncyCastle was considered and rejected. |
| 2 | Add per-PC entropy (`MachineGuid`) to the DPAPI blob so a roaming profile cannot reuse the identity on another PC? | no | **Yes** if the proof shows roaming defeats CurrentUser alone; contracts.md § 2's `identity.key` row gains "entropy: per-PC value" (raised to the orchestrator; PRP 07 applies it). |
| 3 | Refuse or warn when the folder is inside a OneDrive-synced location? | no | **Warn** in Settings (not refuse); decision recorded for PRP 05/20. |
| 4 | Can the draft's test vectors be copied into the spike? | no | Yes, with attribution to the IETF draft (IETF Trust; code components under the Revised BSD licence); the vectors are data, not prose. |
| 5 | A non-constant-time field implementation for CPace (G15)? | no | Acceptable only if A–C fail, with the risk recorded and flagged to the user. |
| 6 | Which site OS builds exist? (FEATURES Q3) | no | Dev PC only until the user runs the published spike on site builds; rows say "Not run on <build>". |

## Deviations

1. **SChannel refuses every in-memory key on this build** (contracts.md § 8 row 1 Not proven): strategies (a), (b), (c)
   fail with `SEC_E_NO_CREDENTIALS` / `SEC_E_UNKNOWN_CREDENTIALS`. The spike added strategy **(e′)** — the decrypted PKCS#8
   imported into a NAMED Microsoft Software KSP key with `NCryptImportKey` — because (e) as written creates a fresh key and
   cannot carry `identity.key`'s key. (e′) works and is cleaned on release and by name at the next start, but writes one key
   file per key in `%APPDATA%\Microsoft\Crypto\Keys` while the app runs. **§8 Q1 was decided by the user on 29 Nov 2026:
   accepted** — PRP 07 uses (e′); `Remove.cmd` (PRP 21) also deletes a leftover key.
   **Contract change**: `ICertificateLoader` (contracts.md § 5.1) gains `void RemoveLeftoverKey()` and a comment saying how
   the Windows implementation holds the key; contracts.md § 8 gains a results paragraph.
2. **Trace not fully clean**: each failed in-memory TLS attempt makes LSASS log System event Schannel 36869. They were not
   cleared (clearing the System log is not the spike's to do). Decision for PRP 07: never try an in-memory key. PRP 21's
   check must treat Schannel events naming the exe as app residue.
3. **Pacing bar** (§5 `pacing`): the FEATURES 2.3.0 spin window min(1 ms, 20 % of the interval) misses p99 <= 0.2 ms at
   1,000 pps in every window state because the high-resolution timer returns 0.32-0.43 ms late (p50); the spike added a
   timer-lateness measurement and a fixed 1 ms spin-window variant, which meets the bar (p99 <= 14 µs) at ~one core.
   FEATURES 2.3.0 is not edited here; PRP 09 owns the pacing rule and takes spin = min(1 ms, interval) from the report.
   The allocation check counts "below 1 B/packet averaged" as zero per packet (one 48-byte one-off in ~10,000 packets was seen).
4. **Kill test** uses `TerminateProcess` (`Process.Kill`) instead of `Environment.FailFast`, which writes a WER record and an
   Application event — residue that would contaminate the trace.
5. **CPace candidates**: B (BCL CNG curve25519) is unusable (`CryptographicException` "The requested operation is not
   supported" on key import); C and D were not evaluated because A passed every vector (§5 "pick the first that passes").
   The draft has no vectors for the § 10.4 key-confirmation tags; they are proven only by the two-party exchanges.
6. **Not run on this PC (need a person or a second machine)**: `identity-copy` with a second user / PC, `firewall-prompt`,
   `firewall-remove` (UAC), cross-machine TLS / TTL / TCP_INFO, Win 10 and Server builds, battery, a non-English display
   language, a CMOS-only clock, USB sticks, a real Program Files copy, UNC / mapped shares, OneDrive. The "Windows Defender
   only" firewall inference is implemented but not exercised (a third-party firewall is registered on this PC). Each except the
   cross-machine runs (Deviation 13) has a command in the report's last section; the published spike is in `artifacts/spike`.
7. **Small layout changes from §5**: `Reporting/Environment.cs` is `Reporting/EnvironmentInfo.cs` (a class named
   `Environment` would shadow `System.Environment`); helpers live in `Measurement/` (monotonic ns, percentiles, thread CPU,
   waitable-timer waiter, key-store snapshot) and the proofs share `CertificateFactory`, `StrategyCertificate`,
   `TlsHandshake`, `FirewallRules`, `TimeConfiguration`, `HumanStep`. Options `--target`/`--seconds` (1–3600)/`--out` added
   (a `--strategy` option was added and then removed in review: no proof read it).
8. **Packages**: `System.Security.Cryptography.ProtectedData` is not referenced by the spike — it ships in the
   WindowsDesktop framework (`UseWPF`) and the explicit reference fails restore with NU1510 under warnaserror. Added pins:
   `Microsoft.Data.Sqlite` 10.0.15 (MIT) and `BouncyCastle.Cryptography` 2.6.2 (MIT).
9. **trace-snapshot.ps1** defaults to depth 3 (the dev PC's `%TEMP%` alone holds ~340,000 top-level entries; a snapshot is
   ~1.5 M entries, ~3.5 min each way). Its diff JSON contains real local paths and stays under git-ignored `artifacts/`.
10. **§8 defaults taken**: Q2 (entropy) — not decided by measurement (no roaming test possible); recommended yes, left to
    PRP 07 with `identity-copy` as the check. Q3 (OneDrive) — warn, not refuse (`LocationProof.Classify` warns).
    Q4 — vectors copied with attribution. Q5 — not needed (A is constant-time). Q6 — dev PC only; site rows say Not run.
11. **`trace` is not a sub-command**: §5 lists it as a proof, but it is the script sequence `trace-snapshot.ps1 -Save`,
    `NetworkTester.Spike all`, `trace-snapshot.ps1 -Compare` (§6 Level 3), run that way on the dev PC (report § 9). A
    snapshot takes ~3.5 min and runs in PowerShell, so wrapping it in the exe would add nothing PRP 21 reuses.
12. **Pacing has no batching**: §5 asks for "batching from 500 pps" (every slot due by now + one timer tick sent in one
    wake); the send loop waits once per packet at every rate, so the 5,000 pps rows are unbatched. Not re-measured here
    (the 1,000 pps decision does not depend on it); PRP 09 implements batching and measures it.
13. **No cross-machine mode**: `tls`, `recvmsg` and `tcpinfo` bind loopback only and take no peer address, so G4's
    "every pair of builds" and §5's cross-machine runs cannot be made with this spike. That evidence moves to PRP 07
    (TLS 1.3/1.2 between builds, post-handshake client certificate), PRP 09 (TTL across a router) and PRP 10 (TCP_INFO
    across a link); the report says so instead of giving a command.
14. **Review fixes after the first report** (not re-run where noted): `sntp` now gives ± as round trip / 2 (M-19) and
    counts a reply only after the RFC 4330 checks (re-run, report § 6); the `tls` verdict is build-aware (TLS 1.2
    ECDHE + AES-GCM is Proven on builds before 20348) and a post-handshake failure is recorded per strategy instead of
    crashing the proof; failed timed handshakes are counted, not timed as 0 ms (`tls`/`identity` not re-run: each run
    of the failing in-memory strategies adds Schannel events); `timesync` redacts any w32tm source that is not the
    Windows default or a local clock; `location` probes under the classified folder (re-run); `remove-prototype.cmd`
    maps netsh exit 1 to success only when no rule for the exe is left, and only ERROR_CANCELLED to 1223.
