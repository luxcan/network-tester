# Network Tester — portable link commissioning and monitoring (Windows, WPF)

A portable Windows desktop tool for commissioning and watching the links between the sites of a
multi-site link-up. The same folder is copied to one PC (a **device**) at every site. While the app is
open, each device is both a **Responder** (answers authenticated tests from its paired peers) and an
**Initiator** (runs tests against a peer on demand). It measures round-trip latency, loss, jitter, TCP
connect time, TCP throughput, latency under load and path MTU with its own UDP and TCP probes (never
ICMP ping), says how far to trust every number (trust badges), monitors latency continuously at a low
rate, keeps history and exports CSV.

**Sources of truth, highest first:** this file → `PRPs/ai_docs/contracts.md` → `PRPs/ai_docs/protocol.md`
· `PRPs/ai_docs/measurement.md` · `PRPs/ai_docs/ui-conventions.md` → `docs/FEATURES.md` (the product
catalogue; build its **[MVP]** scope only) → `design/mockups/*.dc.html` (approved screens and wording)
→ the individual PRPs. Where a PRP disagrees with `contracts.md`, the PRP is wrong. Cite section ids
(`FEATURES 2.3.1`, `protocol.md P-4`, `measurement.md M-6`) rather than copying a rule into a second
place where it will drift.

## Locked decisions

| Decision | Value | Notes |
| --- | --- | --- |
| Target framework | `net10.0` (libraries) · `net10.0-windows` (App, Platform.Windows, their tests) | SDK pinned by `global.json` to the installed 10.0.404 band, `rollForward: latestFeature` |
| UI | **WPF**, MVVM with **CommunityToolkit.Mvvm 8.4.x** (partial-property `[ObservableProperty]`) | One window; modals are in-window overlays (`ui-conventions.md` U-7) |
| Host | **Microsoft.Extensions.Hosting** (Generic Host) inside the WPF process | The engine starts with the app and stops when it closes. **No Windows service, no background process, no scheduled task** (FEATURES 2.8) |
| Database | **EF Core 10 + SQLite** (`Microsoft.EntityFrameworkCore.Sqlite`), WAL mode, ONE file `data\networktester.db` | Every `Microsoft.Extensions.*` / EF Core pin is the 10.0.x patch matching the installed runtime and **never below 10.0.13** (dotnet/efcore#39008, a pooled connection disposed mid-open) |
| Migrations | **Only** `dotnet tool run dotnet-ef migrations add <Name> -p src/NetworkTester.Storage -s src/NetworkTester.App -o Migrations` (local tool from `.config/dotnet-tools.json`, PRP 05) | Never hand-write a migration or its designer file: a migration without its `.Designer.cs` is invisible to `MigrateAsync` |
| Charts | **ScottPlot.WPF 5.x** | 100k+ points; per-second RTT and throughput charts, sparklines are plain WPF `Polyline` |
| Tests | **xUnit 2.9.x** + **FluentAssertions 7.2.2** (Apache-2.0) + `Microsoft.Extensions.TimeProvider.Testing` | **Never FluentAssertions 8.x** (Xceed licence). Never `xunit.v3` |
| Crypto | BCL only for TLS (`SslStream`), HMAC-SHA256, AES, DPAPI (`System.Security.Cryptography.ProtectedData`). **CPace** library or implementation chosen by the Spike (PRP 01) | No home-made crypto beyond the CPace construction the Spike validates against the draft's test vectors |
| Platform | **Windows first.** Every OS-specific call sits behind an interface in `NetworkTester.Engine.Platform`, implemented only in `NetworkTester.Platform.Windows` | A Linux console host comes Later and must be able to reuse Engine, Protocol and Storage unchanged |

### Portability — "no trace" (FEATURES 2.5, 2.8)

- Every location is derived from the exe's own folder: `AppContext.BaseDirectory` → `data\` beside it.
  `IAppPaths` (PRP 05) is the only type that composes a path. **No hardcoded path, no fallback path.**
- The app writes ONLY inside its folder: `data\networktester.db` (+ `-wal`, `-shm`), `data\identity.key`,
  and, only if the database cannot be opened at all, a one-line `data\startup-error.txt`.
- **Never**: an installer, Start-menu shortcut, Startup entry, registry write, Windows Event Log source,
  `%LocalAppData%`, `%ProgramData%`, `%TEMP%` residue, text log files, or a firewall rule.
- **One accepted exception** (user, 29 Nov 2026, PRP 01 §8 Q1): Windows TLS (SChannel) refuses in-memory keys, so
  while the app runs its TLS key sits as one named `NetworkTester-…` key in the user's Microsoft Software KSP
  (`%APPDATA%\Microsoft\Crypto\Keys`). It is deleted on close, at the next start after a crash, and by `Remove.cmd`.
  Never try an in-memory key first (each refusal writes Schannel event 36869). Not BouncyCastle.
- **Not .NET single-file publish** — it can unpack native parts into `%TEMP%\.net`. Publish is a
  self-contained folder (see *Portable publish*).
- Refuse to run from a folder that is not writable by the user (`C:\Program Files`) or is on a network
  share (SQLite locking over SMB), saying why (PRP 05 / PRP 20).
- Single instance per PC: a named mutex; a second launch brings the first window forward and exits.
- Logging is `Microsoft.Extensions.Logging` into the capped `Logs` table. The only MessageBox in the
  codebase is the last-resort startup crash handler in `App.xaml.cs`.

### Security (FEATURES 2.1, 2.7)

- Identity = a device GUID + a self-signed key pair. The private key lives in `data\identity.key`,
  encrypted with **DPAPI CurrentUser** (never LocalMachine), decrypted only in memory.
- Pairing = a one-time **8-digit code** (10 min, single use, 5 wrong tries close the window), verified with
  **CPace** (balanced PAKE) inside TLS and bound to both certificates. **Never** a plain hash or HMAC of the
  code. Then both sides pin each other's certificate fingerprint; every later connection is **mutual TLS
  against the pins**. Peers are never validated against the Windows CA store.
- `SslProtocols.Tls13 | SslProtocols.Tls12`; TLS 1.2 limited to ECDHE + AES-GCM suites.
- A connection from an unpaired or revoked identity is dropped silently: no reply, no error frame.
- Data ports answer nothing until an authenticated `TestRequest` arms a session (session token + per-session
  MAC key, bound to the initiator's source IP). Echo size equals probe size (amplification ≤ 1).
- **The responder decides**: every cap is clamped at negotiation AND enforced at the socket (token bucket,
  stream count, dead-man timer). One heavy lease per device. No remote control: a peer can never change
  this device's settings or limits.
- Pairing codes, session tokens and MAC keys never reach disk, logs or command lines.
- **Firewall is detect-only.** The app never adds or changes a rule. "Remove from this PC…" and `Remove.cmd`
  only DELETE Windows Firewall rules whose program path is this exe (one UAC prompt) and nothing else.

### Measurement (FEATURES 2.3, `PRPs/ai_docs/measurement.md`)

- Intervals are measured with `Stopwatch` through `IMonotonicClock`, converted to **nanoseconds** before they
  leave a machine. Raw ticks from two machines are never mixed. Wall clock is a label only.
- **Banned on the measurement path** (`NetworkTester.Engine.Timing` and `NetworkTester.Engine.Runners.*`):
  `Task.Delay`, `Thread.Sleep`, `System.Threading.Timer`, `System.Timers.Timer`, `timeBeginPeriod`,
  allocating `SendTo(byte[], EndPoint)` / `ReceiveFrom(ref EndPoint)`. Pacing = high-resolution waitable
  timer + spin (PRP 09). A text-scanning test enforces it (PRP 22).
- Send and receive run on dedicated threads at `ThreadPriority.Highest`, never the UI thread; zero
  allocations per packet.
- Percentiles are nearest-rank exact on stored samples; mergeable log-bucket histograms for rollups.
  **Percentiles are never averaged.** Headline latency statistics use **small probes only**.
- Values and verdicts are stored with the run and never recomputed with later thresholds.
- Throughput and loss are always labelled with device names (`HQ → Branch-02`), never upload/download.

## Solution layout

```
NetworkTester.sln                      classic .sln (dotnet new sln -f sln), NOT .slnx
global.json  Directory.Build.props  Directory.Packages.props  NuGet.config  .editorconfig  .gitignore
.gitattributes                         CRLF / binary rules (PRP 00)
BannedSymbols.txt                      BannedApiAnalyzers list applied to src/** only (PRP 00)
.config/dotnet-tools.json              local tool manifest: dotnet-ef 10.0.15 (PRP 05)
src/
  NetworkTester.Domain/                net10.0          pure: specs, profiles, limits, validators, statistics,
                                                        verdicts, badges, findings, display text — references NOTHING
  NetworkTester.Protocol/              net10.0          wire framing, control messages (STJ source-gen), UDP probe codec,
                                                        MACs, CPace message shapes — references Domain
  NetworkTester.Engine/                net10.0          sockets, timing, TLS control channel, pairing, responder,
                                                        sessions/caps/leases, runners, run coordinator, monitoring,
                                                        clock check, host-metric sampling, PORTS (platform + store
                                                        interfaces) — references Protocol, Domain. NO WPF, NO EF Core
  NetworkTester.Platform.Windows/      net10.0-windows  Windows implementations of Engine.Platform interfaces
                                                        (P/Invoke, DPAPI, WMI, IP Helper, Security Center, UAC) — references Engine
  NetworkTester.Storage/               net10.0          EF Core SQLite: DbContext, migrations, store implementations,
                                                        Logs provider, retention, disk guard — references Engine, Domain
  NetworkTester.App/                   net10.0-windows  WPF shell, screens, view models, composition root — references all
spike/
  NetworkTester.Spike/                 net10.0-windows  WPF exe, PRP 01 proofs; in the .sln; published only to
                                                        artifacts/spike for site PCs, never in the product zip or referenced
tests/
  NetworkTester.Domain.Tests/          net10.0
  NetworkTester.Protocol.Tests/        net10.0          includes golden frames under GoldenFrames/
  NetworkTester.Engine.Tests/          net10.0-windows  loopback initiator+responder, UDP impairment proxy, fakes
  NetworkTester.Storage.Tests/         net10.0          throwaway data folder per test
  NetworkTester.App.Tests/             net10.0-windows  view models, XAML text-scanning tests, architecture tests
  Shared/                              test helpers linked into each test project as files, not a project (PRP 00)
packaging/
  Remove.cmd                           shipped in the zip (PRP 21)
scripts/
  package.ps1                          builds the portable zip on the development PC (PRP 21)
  trace-snapshot.ps1                   before/after snapshot of places outside the folder (PRP 01, reused by 21)
  verify-portable.ps1                  "nothing written outside the folder" check on a real run (PRP 21)
PRPs/                                  Product Requirement Prompts — see PRPs/README.md
docs/                                  FEATURES.md, reviews, the Spike report (docs/spike-report.md, PRP 01),
                                       deploy.md (PRP 21)
design/mockups/                        approved HTML mockups (reference only, never shipped)
```

**Dependency direction** (enforced by `ArchitectureTests` in App.Tests, PRP 00):

```
Domain ← Protocol ← Engine ← Platform.Windows
                      ↑  ↖
                   Storage  App (composition root references everything)
```

- Domain references no project and no package.
- Protocol references Domain only. Engine references Protocol and Domain only (no `PresentationFramework`,
  no `Microsoft.EntityFrameworkCore`, no `Microsoft.Win32.Registry`).
- Storage and Platform.Windows implement Engine's ports; neither references the other or App.
- Only `NetworkTester.App/Composition/` names concrete Storage and Platform.Windows types.
- Why Engine owns the store ports (`IRunStore`, …) rather than Domain: they are async I/O seams, Domain stays
  pure computation; and Storage referencing Engine keeps Engine free of EF Core so a Linux console host can
  reuse both.

## Conventions

- **Smallest clean change.** Search the codebase before adding any reusable type, helper or abstraction
  (`contracts.md` lists every planned one — reuse it). Do not invent an abstraction before a second use.
- **Feature/domain folders and one public type per file from the start**; file name = type name; namespaces
  mirror folders.
- Microsoft C# naming: PascalCase types/members, camelCase locals/parameters, `_camelCase` private fields,
  `s_camelCase` private statics, `I` prefix on interfaces, `Async` suffix on async methods, no Hungarian
  notation, C# aliases (`int`, `string`). `var` when the type is obvious.
- Nullable reference types **enabled**; **warnings as errors** solution-wide (`Directory.Build.props`).
- Logging: `[LoggerMessage]` source-generated partial methods only (CA1848/CA1873 are errors); never a plain
  `logger.LogX(...)` call.
- A banned API (`BannedSymbols.txt`) that a reviewed line genuinely needs sits between
  `#pragma warning disable RS0030 // <reason>` and `#pragma warning restore RS0030`, nothing else.
- Validate input at every boundary: public engine methods, control-message handlers (a frame from the wire is
  hostile), UI fields. Handle errors explicitly; never swallow an exception silently.
- Times: `DateTimeOffset` UTC in memory; stored as **UTC ticks (`long`)** or ISO-8601 text, never a SQLite
  `DateTimeOffset` column (SQLite cannot ORDER BY it). Intervals as `long` nanoseconds. Never `DateTime.Now`
  — inject `TimeProvider` (wall clock) or `IMonotonicClock` (intervals).
- Every user-visible string follows the mockups and FEATURES wording exactly; display formatting goes through
  `NetworkTester.Domain.Formatting.DisplayText` (PRP 02), never ad-hoc format strings in views.
- **UI rules** (`ui-conventions.md`): compact, no branding header rows, hairline row separators; house style by
  **implicit styles** only (never a keyed style a screen must remember to ask for); every record list is a
  table with an Edit action opening a centred modal; **one modal per concept** (create = edit); never a
  MessageBox (except the last-resort startup crash); verify UI at the **default window size (1280 × 800)**,
  not maximised; WPF bindings fail silently, so XAML rules get **text-scanning tests**.
- Files: **CRLF** line endings, **UTF-8 without BOM** (`dotnet format` enforces both). Multi-line edits by
  script must be CRLF-aware.
- Never write real household or site details into the repo (names, IPs, shares, towns). Use placeholders:
  `HQ`, `Branch-02`, `DR-Site`, `branch02.example.lan`, `10.20.0.5`, `203.0.113.7`, `a.lee`, `r.singh`.
- The user controls version numbers: never bump `<Version>`. One commit per piece of work, and only when the
  user asks. The repository is public at `github.com/luxcan/network-tester` (branch `main`): never commit
  anything personal, secret or site-specific.

## Validation commands

Run from the repository root. A PRP is not done until all three pass.

```bash
dotnet build NetworkTester.sln -warnaserror
dotnet format NetworkTester.sln --verify-no-changes
dotnet test NetworkTester.sln -c Release
```

`-c Release` matters: timing assertions (pacing error, per-packet allocation) are calibrated for an optimised
build. Wall-clock tests carry `[Trait("Category", "Timing")]` and use generous bounds; correctness comes from
the impairment proxy and fakes (PRP 22). A functional test that fails once is a race, not the machine.

## Portable publish

```bash
dotnet publish src/NetworkTester.App/NetworkTester.App.csproj -c Release -r win-x64 --self-contained true \
  -p:PublishSingleFile=false -p:PublishTrimmed=false -o artifacts/publish/NetworkTester
pwsh scripts/package.ps1      # adds packaging/Remove.cmd and zips artifacts/NetworkTester-<version>-win-x64.zip
```

The zip holds the app, its runtime files and `Remove.cmd`; `data\` is created on first start. Deploy = unzip
to a writable local folder and run `NetworkTester.exe` (no admin). Upgrade = replace the app files, keep
`data\`. There is no auto-update across the link.

## Working with PRPs

Read `PRPs/README.md` first. Execute PRPs in the order of its dependency graph; never start a PRP whose
`depends_on` are not `done`. Read the PRP top to bottom, then every file its §4 lists, follow §5 in order,
run §6 until it passes, tick §1's boxes, set `status: done`. A PRP that needs a product decision lists it in
§8 with a default: proceed on the default and flag it. When implementation forces a change to a contract,
update `PRPs/ai_docs/contracts.md` in the same piece of work and record it in the PRP's *Deviations* section.
