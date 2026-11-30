---
id: 22-testing-strategy
title: Testing strategy (living)
status: done
depends_on: [00-foundation-scaffold]
milestone: mvp
confidence: 8/10
---

# PRP 22 — Testing strategy (living)

## 1. Goal

Fix, once, how every Network Tester test is named, written, run and trusted, and build the shared harness
the other PRPs plug into so that nobody forks a second one. At the end of this PRP:

- this file is the policy every other PRP's §6 conforms to (FEATURES 2.8 *Testability*, ui-conventions U-14);
- the **stage-A harness** (everything that needs no product type) exists and is itself tested: the seeded
  UDP impairment proxy, port reservation, the golden-file helper, the throwaway sandbox folder, the source and
  XAML scanners, the off-screen WPF render helper, and the permanent scanning tests (U-14 rules, banned APIs
  on the measurement path, no known folders/registry/Event Log in shipping code);
- the **stage-B pieces** (loopback initiator+responder harness, clock helpers, platform fakes, the
  runtime "every written path is inside the app folder" test) are specified here to the signature, and each
  is built by the PRP that introduces the production type it needs — into the same `Support/` folders.

It owns **no production type**. It is "done" when stage A is built and green; it stays living: later PRPs
add cases and tick the stage-B rows in §5.

**Definition of done**
- [x] `tests/NetworkTester.Engine.Tests/Support/Impairment/ImpairmentProxy.cs` forwards UDP both ways on
      loopback and, with a fixed seed, drops/delays/jitters/reorders/duplicates/tampers/caps size
      **identically on every run** (`ImpairmentProxyTests` green).
- [x] `Support/Net/PortReservation.cs` returns a port free for **both** TCP and UDP.
- [x] `tests/*/Support/Golden.cs` (one copy in a shared linked file, §5) compares bytes with a hex-dump
      diff and never regenerates unless the opt-in test is un-skipped locally (protocol.md P-14).
- [x] `tests/Shared/SandboxFolder.cs` (linked into every test project) gives each test an `app\` folder under
      the test binaries (never `%TEMP%`) and deletes it, releasing registered handles first.
- [x] `SourceScanner` + `XamlScanner` exist in App.Tests and are proven by self-tests on in-memory samples
      (a scanner that finds nothing is never trusted).
- [x] The permanent scanning tests in §6 pass on the PRP 00 scaffold — and fail on the deliberate
      violations listed in §6 Level 3.
- [x] `tests/NetworkTester.App.Tests/Support/Wpf/OffscreenRenderer.cs` renders a `FrameworkElement` at
      1280 × 800 on one shared STA thread and reports elements outside the bounds; proven on PRP 00's
      `MainWindow` content.
- [x] `dotnet test NetworkTester.sln -c Release` green; `--filter "Category!=Timing"` runs in under 60 s.
- [x] §5 *Stage B* table lists, for each deferred piece, the owning PRP and its exact path and signature.

## 2. Why

- Network measurements are only as good as the tests that prove them, and wall-clock tests on a busy PC lie.
  The rule "correctness from fakes and the impairment proxy, timing with generous bounds" (CLAUDE.md
  § Validation commands, FEATURES 2.8) has to be a harness, not a wish.
- WPF bindings fail silently and the house style is enforced by convention (U-5, U-14): only text-scanning
  tests make those rules real.
- "No trace" (CLAUDE.md § Portability) is the product's promise; PRP 00 bans the APIs at compile time and
  this PRP adds the source scan and the runtime containment test pattern that PRP 05 and PRP 21 finish.
- Unblocks: every PRP's §6. In particular 06 (golden frames), 08 (loopback harness), 09–11 (impairment
  proxy), 05 (sandbox folder), 15–20 (scanners, renderer).

## 3. Scope

**In scope**
- The policy (§4 *Policy*): naming, libraries, traits, configurations, determinism, golden files, fakes,
  what a "pass" means.
- Stage-A harness and its self-tests (§5).
- Permanent scanning tests (§6) in App.Tests and Engine.Tests.
- The stage-B specifications (§5) — signatures, behaviour, owning PRP.

**Explicitly out of scope** (owner in brackets)
- Any production type, including `IMonotonicClock` [09], `IAppPaths` [05], `ITestRunner` [08].
- The loopback two-engine harness implementation [08, to the spec here], monotonic-clock helpers and
  `FakePreciseWaiter` [09], each platform-port fake [the PRP that owns the port], the runtime containment
  test over `AppPaths` and the database [05], `Xaml_NoBrandingHeaderRow` [15, with this PRP's scanner].
- Golden files themselves: frames and probes [06], CSV exports [19].
- Fuzzing of control and probe parsers [Phase 2, FEATURES 2.8].
- The zip-level portability check [21].
- clumsy/WinDivert manual end-to-end checks — documented as Level 3 tooling, never in the automated suite.

## 4. Context

### Design references
| What | Where |
| --- | --- |
| Testability requirements | `docs/FEATURES.md` 2.8 *Testability*, *Self-test and instrument floor* |
| UI testing rules and the scan list | `PRPs/ai_docs/ui-conventions.md` U-5, U-11, U-14 |
| Golden-frame rules | `PRPs/ai_docs/protocol.md` P-14 |
| Measurement-path bans | `CLAUDE.md` § Measurement; FEATURES 2.3.0 |
| Data folder, the only writable place | `PRPs/ai_docs/contracts.md` § 2; `CLAUDE.md` § Portability |
| Support folder ownership | `PRPs/ai_docs/contracts.md` § 1 (`tests/NetworkTester.*.Tests` row) |
| What PRP 09 expects from the proxy | `PRPs/09-timing-udp-echo-connect.md` § 6 (drop lists per direction, delay of chosen probes, capture, byte tamper) |

### Existing code to read first
| File | Why |
| --- | --- |
| `Directory.Build.props`, `Directory.Packages.props` | Test packages are centrally pinned; CA1707 is muted in `*.Tests` only. |
| `BannedSymbols.txt` | Compile-time half of the "no trace" rule; the source scan here is the second half. |
| `tests/Shared/RepositoryRootLocator.cs` | PRP 00's repo-root finder, already linked into App.Tests. **Reuse it**; this PRP links `tests/Shared/*.cs` into the other four test projects. |
| `tests/NetworkTester.App.Tests/Architecture/ArchitectureTests.cs` | Style reference; do not duplicate its checks. |
| `src/NetworkTester.App/Shell/MainWindow.xaml` | The first real input for the XAML scanners and the renderer. |

### Policy (normative for every PRP's §6)

**T-1 Names.** `Method_Condition_Expectation` (e.g. `Grant_RateAboveLinkSpeed_ClampsToLinkSpeed`). The
class is `<TypeUnderTest>Tests`; scenario classes that span types are `<Scenario>Tests`
(`UdpEchoLoopbackTests`). Folders mirror the production namespace (`tests/NetworkTester.Domain.Tests/Latency/`).
One test asserts one behaviour; several `Should()` calls on one result are fine.

**T-2 Libraries.** xUnit **2.9.3** (`[Fact]`, `[Theory]` + `[InlineData]`/`[MemberData]`) and FluentAssertions
**7.2.2** only. No Moq/NSubstitute: fakes are hand-written classes in `Support/Fakes/` (small, explicit,
debuggable). No `xunit.v3`, no FluentAssertions 8.x, no AutoFixture, no Verify/snapshot packages (the golden
helper here covers it). A new test dependency needs a line in the PRP justifying it.

**T-3 Configuration.** The suite of record is `dotnet test NetworkTester.sln -c Release`. Timing assertions
are calibrated for an optimised build; a Debug failure of a `Timing` test is not a bug report.

**T-4 Traits.**
| Trait | Meaning | Rules |
| --- | --- | --- |
| `[Trait("Category", "Timing")]` | Asserts wall-clock time, pacing error, drift or per-packet allocation | Bounds ≥ 5× the Spike's measured value (docs/spike-report.md) or the FEATURES default, whichever is larger; never asserts correctness that a fake could prove instead |
| `[Trait("Category", "Platform")]` | Calls a real Windows API through Platform.Windows (DPAPI, waitable timer, IP Helper) | Must pass on any Windows 10/11 dev PC without admin; skip with a reason (`Skip = "…"` via a `[PlatformFact]` helper) when an OS feature the Spike marked "not proven" is absent |
| *(none)* | Everything else | Deterministic: no sleeps, no real time, no randomness without a fixed seed |

There is **no** `Interactive`/`Admin` category: anything needing UAC, a second Windows user, a second PC or
a firewall prompt is a Level 3 manual step, never an automated test.

**T-5 Determinism.** Correctness comes from **fakes and the impairment proxy**, never from timing. Every
random source in a test takes an explicit seed (`new Random(1234)`), and the seed is printed in the failure
message. A functional test that fails once is a **race** (CLAUDE.md): fix it, never retry it. Time is
`FakeTimeProvider` (and, from PRP 09, `TimeProviderMonotonicClock` over it). A test never calls
`Thread.Sleep`/`Task.Delay` to "wait for" something; it awaits a `TaskCompletionSource`, a channel or an
event with a **timeout** (`await task.WaitAsync(TimeSpan.FromSeconds(10))`), so a hang fails in 10 s
instead of wedging the run.

**T-6 Isolation.** Tests run in parallel (xUnit default: classes in parallel, methods in a class serial).
- Sockets bind port **0** or use `PortReservation` (§5); never a fixed port, never 47200/47201.
- Files go to a `SandboxFolder` under the test binaries, never `%TEMP%`, never the repo outside `bin/`.
- SQLite: a test releases **its own** pool (`SqliteConnection.ClearPool(connection)`), registered with the
  sandbox; **never** `SqliteConnection.ClearAllPools()` (it races with every other test class).
- WPF: all WPF objects live on the one `WpfThread` (§5); tests that use it join
  `[Collection(WpfCollection.Name)]`.
- No test writes to the registry, a known folder, the Event Log or the firewall, and none needs admin.

**T-7 Layers.**
| Project | Tests | Allowed real I/O |
| --- | --- | --- |
| Domain.Tests | Pure: hand-built sample arrays (all lost, zero samples, seq wrap, duplicate first packet, reorder, late, in flight at stop, the spike-in-the-last-second jitter case) | none |
| Protocol.Tests | Codecs, golden frames, parser hardening | read golden files |
| Engine.Tests | Engine logic with fakes; loopback sockets; impairment proxy; Platform.Windows implementations (`Platform` trait) | loopback sockets, sandbox files |
| Storage.Tests | Stores, migrations, retention, disk gate, path containment | sandbox folder + SQLite in it |
| App.Tests | View models (fake engine seams), architecture, scanning, off-screen render | read source files, WPF on `WpfThread` |

**T-8 Golden files.**
- Location: `tests/<Project>/Golden/<Area>/<Name>.<ext>` — except Protocol.Tests, whose frames live in
  `GoldenFrames/` exactly as protocol.md P-14 says. Copied to output by
  `<None Update="Golden\**;GoldenFrames\**" CopyToOutputDirectory="PreserveNewest" />`.
- Binary goldens (`.bin`) have a pretty-printed `.json` twin for review (P-14). Text goldens (`.csv`,
  `.txt`) are compared **byte for byte, CRLF included**; `.gitattributes` marks `*.csv -text` (PRP 00).
- Inputs are fixed: GUIDs `11111111-1111-1111-1111-111111111111` style, nonces/tokens constant, padding
  `0xA5`, times `2026-01-15T09:12:00Z`, device names `HQ` / `Branch-02` — never a real site detail.
- Regeneration is ONLY by the opt-in test `Golden_Regenerate_<Area>` marked
  `[Fact(Skip = "Opt-in: un-skip locally to rewrite goldens")]`, which writes into the **source** folder
  (`RepositoryRootLocator.Path/tests/...`). A regenerated protocol golden is a protocol change and needs a version
  decision (P-14); a regenerated CSV golden is a documented-format change (PRP 19).

**T-9 Fakes.** One fake per port, in `tests/<Project>/Support/Fakes/Fake<PortWithoutI>.cs`
(`FakeKeyStore : IKeyStore`), created by the PRP that creates the port, recording calls in public lists and
configured through public properties. A second fake of the same port is a bug: extend the first.

**T-10 What counts as covered.** Every PRP's §6 names its tests; a PRP is done only when every named test
exists and passes. Untested behaviour named in a PRP's §1 is not done.

### Library / API notes
- `Microsoft.Extensions.TimeProvider.Testing` 10.11.1: `FakeTimeProvider(DateTimeOffset start)`,
  `Advance(TimeSpan)`, `SetUtcNow`, `AutoAdvanceAmount`; `GetTimestamp()` returns ticks of its UtcNow and
  `TimestampFrequency` is `TimeSpan.TicksPerSecond` (10 MHz) — **not** `Stopwatch.Frequency`.
- `System.Windows.Media.Imaging.RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32)`; an
  element must be `Measure`d and `Arrange`d first or it renders empty.
- `System.Xml.Linq.XDocument.Load(path, LoadOptions.SetLineInfo)` for XAML: line numbers in failures.
- Sockets on loopback: `Socket.SendTo(ReadOnlySpan<byte>, SocketFlags, SocketAddress)` and
  `ReceiveFrom(Span<byte>, SocketFlags, SocketAddress)` (.NET 8+) — the proxy uses them too, so it does not
  add GC noise to zero-allocation tests running beside it.

### Known gotchas
| # | What bites | Fix |
| --- | --- | --- |
| G1 | `FakeTimeProvider.TimestampFrequency` is 10 MHz; code that reads `Stopwatch.Frequency` directly is wrong under the fake (and on a VM). | Convert through `IMonotonicClock` only (PRP 09); scan rule `Code_EngineNeverReadsStopwatchDirectly` (stage B, added by 09). |
| G2 | `FakeTimeProvider` starts at 2000-01-01 by default; tests that print "today" look odd and DST-free assumptions slip in. | Always construct with `new FakeTimeProvider(TestTimes.Start)` (`2026-01-15T09:12:00Z`). |
| G3 | Timers created from `FakeTimeProvider.CreateTimer` fire **synchronously on the thread that calls `Advance`**. A callback that blocks on the test thread deadlocks it. | Callbacks only set state or complete a TCS; assert after `Advance` returns. |
| G4 | "Find a free port, release it, let the engine bind it" races with parallel tests. | `PortReservation` keeps the sockets until `Release()`; the engine's bind retries up to 3 times in the harness only. Prefer binding port 0 and reading the port back. |
| G5 | The data port must be free for **both** TCP and UDP with the same number (protocol.md P-1). Port 0 on UDP may give a number already used by TCP. | `PortReservation.ReserveTcpAndUdp()` loops: UDP bind 0 → TCP bind same → retry on conflict (max 50). |
| G6 | Only **one** `System.Windows.Application` per AppDomain, bound to the thread that created it. Creating windows on different STA threads per test then reading `Application.Current.Resources` throws cross-thread. | One long-lived `WpfThread` (STA + its own `Dispatcher`) for the whole test assembly; every WPF test runs through `WpfThread.InvokeAsync`. |
| G7 | `pack://application:,,,/Theme/Tokens.xaml` needs `Application.ResourceAssembly` = the app assembly; under testhost it is the test assembly. | Use component URIs with the assembly name: `/NetworkTester;component/Theme/Tokens.xaml` (assembly name is `NetworkTester`, PRP 00). |
| G8 | `RenderTargetBitmap` of an element not hosted in a `Window` renders blank unless measured/arranged; a `Window` itself cannot be rendered without showing. | Render the window's **Content** (or a view `UserControl`) inside a `Border` sized 1280 × 800, `Measure`, `Arrange`, `UpdateLayout`, then render. Never show a window in a test. |
| G9 | A regex for hex colours also matches XML character references (`&#x2194;`, the ↔ in "HQ ↔ Branch-02") and `#` in text. | Pattern `(?<![&\w])#(?:[0-9A-Fa-f]{8}|[0-9A-Fa-f]{6}|[0-9A-Fa-f]{4}|[0-9A-Fa-f]{3})\b`, applied to **attribute values and element text only** (XDocument), not raw lines. |
| G10 | A scanner that matches nothing passes forever — e.g. because the glob is wrong or the folder moved. | Every scanner has a self-test on an in-memory sample that MUST be found, and every scan asserts it visited ≥ 1 file. Scans of namespaces that do not exist yet (`Engine.Timing` before PRP 09) assert ≥ 1 **project** file visited, not ≥ 1 namespace file. |
| G11 | `{Binding}` with `ElementName`, `RelativeSource`, `Source`, or inside a `ControlTemplate` (TemplatedParent) is not resolved against the view model. | `XamlScanner.Bindings()` classifies and skips those; only path bindings in a data context scope are checked. |
| G12 | A `DataTemplate` inside an `ItemsControl` changes the data context; without `DataType` the scanner cannot know the item type. | Rule: every `DataTemplate` that contains a path binding declares `DataType="{x:Type …}"` (or `d:DataType`); the scan fails with "declare DataType" otherwise. |
| G13 | Deleting the sandbox folder fails while SQLite (pooled), a `FileStream` or a socket still holds a handle. | `SandboxFolder.RegisterCleanup(Action)` runs owner cleanups (e.g. `SqliteConnection.ClearPool`) **before** delete; delete retries 5 × 100 ms via a `SpinWait`-free loop using `Task.Delay` (allowed in tests), then fails loudly naming the folder. |
| G14 | The UDP proxy must not itself drop packets under load (socket buffer overrun at 1,000 pps on a busy test run would look like "loss"). | `ReceiveBufferSize = 4 MiB` on both proxy sockets (FEATURES 2.3.1 default), dedicated receive threads, and the proxy counts its own **unintended** drops in `Stats.InternalDrops`; tests assert it is 0. |
| G15 | Loopback has no MTU limit and does not honour DF; "packet too big" can't happen naturally. | `ImpairmentProfile.SizeCapBytes` drops silently (blackhole). The ICMP/WSAEMSGSIZE case is faked at the socket seam by PRP 11, not by the proxy. |

## 5. Implementation blueprint

### Layout (stage A — built by this PRP)
```
tests/
  Shared/                                     linked into every test project (Compile Include … Link=…)
    RepositoryRootLocator.cs                  created by PRP 00 (namespace NetworkTester.Tests.Shared)
    SandboxFolder.cs                          throwaway app folder (Storage.Tests and Engine.Tests both need it)
    Golden.cs                                 golden-file compare + hex diff
    TestTimes.cs                              fixed instants (Start = 2026-01-15T09:12:00Z) and FakeTimeProvider factory
    AsyncAssert.cs                            WaitAsync helpers with a default 10 s timeout
    SourceScanner.cs  SourceMatch.cs          C# source scanner (moved here from App.Tests: Engine.Tests needs it too, see Deviations)
  NetworkTester.Engine.Tests/Support/
    Impairment/ImpairmentProxy.cs
    Impairment/ImpairmentProfile.cs
    Impairment/ImpairmentDirection.cs
    Impairment/ImpairmentStats.cs
    Impairment/CapturedDatagram.cs
    Net/PortReservation.cs
    Fakes/                                    (empty until stage B)
  NetworkTester.Engine.Tests/Support/ImpairmentProxyTests.cs
  NetworkTester.Engine.Tests/Support/PortReservationTests.cs
  NetworkTester.Engine.Tests/Scanning/BannedApiScanTests.cs
  NetworkTester.Storage.Tests/Support/SandboxFolderTests.cs
  NetworkTester.App.Tests/Support/Scanning/XamlScanner.cs
  NetworkTester.App.Tests/Support/Scanning/XamlBinding.cs
  NetworkTester.App.Tests/Support/Scanning/ScannerSelfTests.cs
  NetworkTester.App.Tests/Support/Wpf/WpfThread.cs
  NetworkTester.App.Tests/Support/Wpf/WpfCollection.cs
  NetworkTester.App.Tests/Support/Wpf/OffscreenRenderer.cs
  NetworkTester.App.Tests/Support/Wpf/RenderResult.cs
  NetworkTester.App.Tests/Scanning/XamlRulesTests.cs
  NetworkTester.App.Tests/Scanning/CodeRulesTests.cs
  NetworkTester.App.Tests/Scanning/PortabilityScanTests.cs
  NetworkTester.App.Tests/Shell/MainWindowRenderTests.cs
```
`tests/Shared/` is not a project; each test csproj adds
`<Compile Include="..\Shared\*.cs" Link="Shared\%(Filename)%(Extension)" />`. This is the one place shared
helpers live — no "TestUtilities" project (an extra project adds nothing a linked file cannot do).
All helpers are `internal` (one type per file; the file name is the type name).

### Data model / contracts (stage A)
```csharp
// ---------- tests/Shared ----------
namespace NetworkTester.Tests.Shared;

internal static class RepositoryRootLocator { public static string Path { get; } }            // walks up to NetworkTester.sln

internal static class Golden
{
    // Resolves AppContext.BaseDirectory/<relativePath>; fails with "golden missing: <path>" if absent.
    public static byte[] ReadBytes(string relativePath);
    public static string ReadText(string relativePath);                                        // UTF-8, no BOM, CRLF kept
    // Byte-for-byte; on mismatch throws with the first differing offset and a 16-byte hex window of both sides.
    public static void AssertMatches(string relativePath, ReadOnlySpan<byte> actual);
    public static void AssertMatchesText(string relativePath, string actual);                  // compares UTF-8 bytes
    // Opt-in regeneration only: writes into RepositoryRootLocator.Path/<sourceRelativePath>.
    public static void Write(string sourceRelativePath, ReadOnlySpan<byte> content);
}

internal static class TestTimes
{
    public static DateTimeOffset Start { get; }                                                // 2026-01-15T09:12:00Z
    public static FakeTimeProvider NewFakeTime();                                              // new FakeTimeProvider(Start)
}

internal static class AsyncAssert
{
    public static readonly TimeSpan DefaultTimeout;                                            // 10 s
    public static Task<T> CompletesAsync<T>(Task<T> task, TimeSpan? timeout = null);           // throws TimeoutException naming the caller
    public static Task CompletesAsync(Task task, TimeSpan? timeout = null);
}

// ---------- Engine.Tests/Support/Impairment ----------
namespace NetworkTester.Engine.Tests.Support.Impairment;

internal enum ImpairmentDirection { Forward, Reverse }                  // Forward = initiator → responder

internal sealed record ImpairmentProfile
{
    public double DropProbability { get; init; }                        // 0..1, seeded
    public IReadOnlySet<int> DropIndexes { get; init; } = new HashSet<int>();   // 0-based datagram index in this direction: exact loss lists
    public TimeSpan Delay { get; init; }                                // added to every datagram
    public TimeSpan Jitter { get; init; }                               // uniform ±Jitter added on top (seeded); never negative total
    public IReadOnlyDictionary<int, TimeSpan> DelayIndexes { get; init; } = new Dictionary<int, TimeSpan>(); // e.g. 3.5 s on five chosen probes (late)
    public double ReorderProbability { get; init; }                     // hold one datagram and release it after the next
    public double DuplicateProbability { get; init; }                   // send twice, second copy 1 ms later
    public int? SizeCapBytes { get; init; }                             // datagrams larger than this vanish (tunnel blackhole)
    public Func<int, byte[], byte[]?>? Mutate { get; init; }            // (index, bytes) → replacement, or null to drop; e.g. flip a byte in [40..48)
    public static ImpairmentProfile Clean { get; }
}

internal sealed record CapturedDatagram(ImpairmentDirection Direction, int Index, long ReceivedTicks, byte[] Bytes, bool Delivered);

internal sealed record ImpairmentStats(int ForwardSeen, int ForwardDelivered, int ReverseSeen, int ReverseDelivered,
    IReadOnlyList<int> ForwardDropped, IReadOnlyList<int> ReverseDropped, int Duplicated, int Reordered, int InternalDrops);

/// <summary>
/// In-process UDP impairment proxy on 127.0.0.1. The initiator sends to <see cref="ListenEndPoint"/>; the proxy
/// forwards to the responder's endpoint from its own socket and relays replies back to the last initiator endpoint.
/// Decisions are made per datagram index with one seeded Random per direction, so a given seed and profile give
/// the same drops on every run regardless of timing.
/// </summary>
internal sealed class ImpairmentProxy : IAsyncDisposable
{
    public ImpairmentProxy(IPEndPoint responder, ImpairmentProfile forward, ImpairmentProfile reverse, int seed, bool capture = false);
    public IPEndPoint ListenEndPoint { get; }                           // what the initiator dials (ITestSession.PeerDataPort in 08+)
    public ImpairmentStats Stats { get; }                               // snapshot
    public IReadOnlyList<CapturedDatagram> Captured { get; }            // when capture = true (padding-randomness tests, PRP 09)
    public void Update(ImpairmentDirection direction, ImpairmentProfile profile);   // e.g. start an outage mid-run (PRP 14)
    public ValueTask DisposeAsync();                                    // stops threads, closes sockets, ≤ 1 s
}

// ---------- Engine.Tests/Support/Net ----------
namespace NetworkTester.Engine.Tests.Support.Net;

internal sealed class PortReservation : IDisposable
{
    public static PortReservation ReserveTcp();                         // listener on 127.0.0.1:0
    public static PortReservation ReserveTcpAndUdp();                   // same number free for both (G5)
    public int Port { get; }
    public void Release();                                              // close the sockets just before the engine binds
    public void Dispose();
}

// ---------- tests/Shared ----------
namespace NetworkTester.Tests.Shared;

/// <summary>A throwaway "app folder" under the test binaries: <c>bin/.../sandbox/&lt;guid&gt;/app/</c>.</summary>
internal sealed class SandboxFolder : IDisposable
{
    public SandboxFolder();
    public string Root { get; }                                         // bin/.../sandbox/<guid>
    public string AppDirectory { get; }                                 // Root/app  (what AppPaths(appDirectory) receives in PRP 05)
    public void RegisterCleanup(Action cleanup);                        // run before delete (SQLite ClearPool, stream dispose)
    public IReadOnlyList<string> FilesOutsideAppDirectory();            // everything under Root not under AppDirectory (should be empty)
    public IReadOnlyList<string> AllFiles();                            // relative to AppDirectory
    public void Dispose();                                              // cleanups, then delete with retry (G13)
}

// ---------- tests/Shared (built here; see Deviations) ----------
namespace NetworkTester.Tests.Shared;

internal sealed record SourceMatch(string RelativePath, int Line, string Text);

internal static class SourceScanner
{
    // Every *.cs under src/<project>/ (bin/obj excluded), optionally only files whose namespace starts with a prefix.
    public static IReadOnlyList<string> Files(string project, string? namespacePrefix = null);
    // Regex matches outside comments and string literals (a small lexer strips //, /* */, "…", @"…", $"…", """…""").
    public static IReadOnlyList<SourceMatch> Find(IEnumerable<string> files, Regex pattern);
    public static IReadOnlyList<SourceMatch> FindInText(string relativePath, string source, Regex pattern);   // for self-tests
}

// ---------- App.Tests/Support/Scanning ----------
namespace NetworkTester.App.Tests.Support.Scanning;

internal sealed record XamlBinding(string RelativePath, int Line, string Element, string Attribute, string Path,
    Type? DataContextType, XamlBindingKind Kind);
internal enum XamlBindingKind { DataContextPath, ElementName, RelativeSource, Source, TemplateBinding, NoPath }

internal static class XamlScanner
{
    public static IReadOnlyList<string> Files();                                         // src/NetworkTester.App/**/*.xaml
    public static XDocument Load(string relativePath);                                   // LoadOptions.SetLineInfo
    public static IReadOnlyList<(string RelativePath, int Line, string Value)> HexColourLiterals(string relativePath);   // G9
    public static IReadOnlyList<XamlBinding> Bindings(string relativePath, Assembly appAssembly);   // G11, G12
    public static IReadOnlyList<(string RelativePath, int Line, string Element, string StyleKey, XName ElementName)> StyleUsages(string relativePath);
    public static IReadOnlyDictionary<string, XName> KeyedStyleTargetTypes();           // x:Key → TargetType (xmlns-qualified), over Theme/*.xaml
    public static Type? ResolveTypeName(XName name, Assembly appAssembly);               // through the xmlns, never by simple name
    // In-memory variants for self-tests:
    public static IReadOnlyList<XamlBinding> BindingsInText(string xaml, Assembly appAssembly);
}

// ---------- App.Tests/Support/Wpf ----------
namespace NetworkTester.App.Tests.Support.Wpf;

internal static class WpfThread                                         // ONE STA thread + Dispatcher for the whole assembly (G6)
{
    public static Task InvokeAsync(Action action);
    public static Task<T> InvokeAsync<T>(Func<T> func);
    public static void EnsureApplicationResources(params string[] componentUris);  // creates the single Application, merges dictionaries (G7)
}

[CollectionDefinition(WpfCollection.Name, DisableParallelization = true)]
public sealed class WpfCollection { public const string Name = "Wpf"; }   // public: xUnit requires collection definitions to be public

internal sealed record RenderResult(int Width, int Height, IReadOnlyList<string> OutOfBounds, IReadOnlyList<string> Missing, string? SavedPngPath);

internal static class OffscreenRenderer
{
    public const int DefaultWidth = 1280;                                // ui-conventions U-2: the default window size
    public const int DefaultHeight = 800;
    // Builds the element on WpfThread, hosts it in a Border of width × height, Measure/Arrange/UpdateLayout,
    // renders to RenderTargetBitmap (96 dpi), and checks every named element: present (else Missing), visible,
    // and its bounds inside the host (else OutOfBounds). Names = AutomationProperties.AutomationId or x:Name.
    public static Task<RenderResult> RenderAsync(Func<FrameworkElement> create, IReadOnlyCollection<string> mustBeInside,
        int width = DefaultWidth, int height = DefaultHeight, string? saveAs = null);
}
```
`saveAs` writes `bin/.../renders/<saveAs>.png` (inside the test output, never elsewhere) so a human can look
at the default-size render after a UI PRP (ui-conventions U-14: "verify visually at 1280 × 800").

### Pseudocode for the non-obvious parts

```csharp
// ImpairmentProxy: one thread per direction, plus one release thread for delayed datagrams.
// Forward thread:
while (!stopping)
{
    int n = _front.ReceiveFrom(_buffer, SocketFlags.None, _fromAddress);     // allocation-free overload
    if (n <= 0) continue;
    _lastInitiator = copy of _fromAddress (only when it changed: avoid per-packet allocation);
    int index = _forwardIndex++;                                             // decisions keyed by index, not time
    var p = _forwardProfile;                                                 // volatile read; Update() swaps it
    bool drop = p.DropIndexes.Contains(index) || _forwardRng.NextDouble() < p.DropProbability
                || (p.SizeCapBytes is int cap && n > cap);
    // ALWAYS draw the same number of random values per datagram, even when an earlier rule decided,
    // so a profile change in one field does not shift the random stream of the others (determinism).
    double jitterDraw = _forwardRng.NextDouble(), reorderDraw = _forwardRng.NextDouble(), dupDraw = _forwardRng.NextDouble();
    byte[]? bytes = n bytes copied;                                          // the proxy may allocate: it is test code
    if (p.Mutate is not null) bytes = p.Mutate(index, bytes);                 // null = drop
    record capture/stats; if (drop || bytes is null) continue;
    var due = now + p.Delay + jitter(jitterDraw, p.Jitter) + p.DelayIndexes.GetValueOrDefault(index);
    if (reorderDraw < p.ReorderProbability) hold it until the next datagram of this direction has been sent;
    enqueue (due, bytes) → release thread sends via _back.SendTo(bytes, responderAddress); duplicate if dupDraw < p.DuplicateProbability.
}
// Reverse thread: same, receiving on _back and sending to _lastInitiator.
// Delays use the real clock (Stopwatch) — the proxy is a test fixture; tests assert ORDER and COUNTS, not times,
// except where the test is itself Timing-trait (e.g. "late after 3.5 s").
```

```csharp
// XamlScanner.Bindings — scope rules (G11, G12):
// walk the XDocument; the data-context type in scope is, innermost first:
//   DataTemplate[@DataType or @d:DataType]  →  that type
//   any element with d:DataContext="{d:DesignInstance Type=x:T}" → T
// resolve xmlns "clr-namespace:NS;assembly=A" (assembly omitted = the App assembly "NetworkTester") to a Type by reflection.
// For "{Binding A.B[0].C, ...}" / "{Binding Path=A.B}": skip if ElementName/RelativeSource/Source present (Kind ≠ DataContextPath);
// resolve segment by segment with public instance properties (indexers: take the element type of IEnumerable<T>/IList<T>).
// Unresolvable → reported by the test with file:line and the type it looked on.
```

```csharp
// SandboxFolder root: Path.Combine(AppContext.BaseDirectory, "sandbox", Guid.NewGuid().ToString("N")) — never %TEMP%.
```

### Task list — in order
1. **MODIFY** the four test csproj files that do not yet link `tests/Shared` (Domain, Protocol, Engine,
   Storage; App.Tests already does, PRP 00): add `<Compile Include="..\Shared\*.cs" Link="Shared\%(Filename)%(Extension)" />`, and
   `<PackageReference Include="Microsoft.Extensions.TimeProvider.Testing" />` to every test project that
   lacks it (`TestTimes` needs it). Add `<None Update="Golden\**" CopyToOutputDirectory="PreserveNewest" />`
   to each (Protocol.Tests also `GoldenFrames\**`).
2. **CREATE** `tests/Shared/Golden.cs`, `TestTimes.cs`, `AsyncAssert.cs`, `SandboxFolder.cs`.
3. **CREATE** the impairment proxy files and `PortReservation.cs` (Engine.Tests/Support).
4. **CREATE** the scanners, `WpfThread`, `WpfCollection`, `OffscreenRenderer`, `RenderResult` (App.Tests/Support).
5. **CREATE** the self-tests (`ImpairmentProxyTests`, `PortReservationTests`, `SandboxFolderTests`,
   `ScannerSelfTests`, `GoldenTests` in App.Tests) and the permanent scanning tests (`XamlRulesTests`,
   `CodeRulesTests`, `PortabilityScanTests`, `BannedApiScanTests`) and `MainWindowRenderTests` (§6).
6. **RUN** §6 Level 1–2; then §6 Level 3's deliberate violations, one at a time, confirming each test turns
   red, and revert each.
7. **MODIFY** `PRPs/ai_docs/contracts.md` § 1 test row only if a path here differs from what it says (it
   should not); record any change in *Deviations*.

### Stage B — built by the owning PRP, to this spec, in these folders
Each owner ticks its row in this table (edit this file) in the same piece of work.

| Done | Piece | Path | Signature / behaviour | Owner |
| --- | --- | --- | --- | --- |
| [x] | Runtime path containment (the FEATURES 2.8 test) | `tests/NetworkTester.Storage.Tests/Portability/PathContainmentTests.cs` | `AppPaths_EveryPath_ResolvesInsideAppDirectory` (every `IAppPaths` path starts with `AppDirectory` + separator after `Path.GetFullPath`); `Initialize_AndLog_WritesOnlyInsideDataFolder` (open + migrate DB, write 1,000 log rows, set settings in a `SandboxFolder` → `FilesOutsideAppDirectory()` empty and every file under `app\data\`) | 05 |
| [x] | SQLite cleanup hook | `SandboxFolder.RegisterCleanup` call sites | Every Storage test that opens a connection registers `SqliteConnection.ClearPool(conn)` — done once in `tests/NetworkTester.Storage.Tests/Support/TestDatabase.cs`, which every Storage test uses | 05 |
| [ ] | Identity-key containment | `tests/NetworkTester.Engine.Tests/Security/IdentityProviderTests.cs` | `LoadOrCreate_FreshFolder_WritesOnlyIdentityKeyInDataFolder` with `FakeKeyStore` writing to the sandbox | 07 |
| [ ] | Platform-port fakes | `tests/NetworkTester.Engine.Tests/Support/Fakes/Fake<Port>.cs` | One per port in contracts.md § 5.1, created with the port (T-9). 05's two are built: `FakePortableLocationCheck`, `FakeLocalSystemInfo` | 05, 07, 09–14, 20 |
| [x] | Store fakes (in-memory) | `tests/NetworkTester.Engine.Tests/Support/Fakes/InMemory<Store>.cs` | One per store port in contracts.md § 5.2, for engine tests that must not need SQLite. Built by 08: `InMemoryRunStore`, `InMemorySettingsStore`, `InMemoryRollupStore`, `InMemoryGapStore`, `InMemoryTimelineNoteStore`, `InMemoryRawSampleGate`, `InMemoryStorageMaintenance`; PRP 07's `FakeDeviceStore` / `FakeActivityLog` are the device store and activity log (T-9: not duplicated) | 08 (all of them at once) |
| [ ] | Monotonic clock helpers | `tests/NetworkTester.Engine.Tests/Support/Timing/FakeClock.cs`, `FakePreciseWaiter.cs` (one public type per file) | `FakeClock(FakeTimeProvider)` → `IMonotonicClock` = `new TimeProviderMonotonicClock(fake)` plus `AdvanceNs(long)`; `FakePreciseWaiter : IPreciseWaiter` that advances the fake to the target instead of blocking | 09 |
| [x] | Loopback harness | `tests/NetworkTester.Engine.Tests/Support/Loopback/LoopbackPair.cs` | `static Task<LoopbackPair> StartAsync(LoopbackOptions? options = null)`: two engines (`Initiator`, `Responder`), each with its own `ServiceProvider` (`AddNetworkTesterEngine()` + in-memory stores + platform fakes or real Windows impls per option), already paired by writing pins directly (no CPace), on `127.0.0.1` with `PortReservation` ports; optional `ImpairmentProxy` inserted on the UDP data path (`options.Udp = (forward, reverse, seed)`); `RunAsync(RunRequest)`; `DisposeAsync` stops both within 2 s. Built by 08 with `LoopbackEngine` (one side) and `LoopbackOptions` (time, fakes, names, dial directions, settings, `StartEngines`); `RunAsync`, `Request(profile)`, `WaitForPeerLinkAsync`, `WaitForStatusAsync`. The `options.Udp` impairment slot is added by PRP 09 with the data ports it sits in front of | 08 |
| [x] | Fake runner/responder pair | `tests/NetworkTester.Engine.Tests/Support/Fakes/FakeTestRunner.cs`, `FakeTestResponder.cs` | Keyed by a `TestKind`; scripted samples and outcomes, used by 08's coordinator tests | 08 |
| [ ] | Platform skip helper (T-4) | `tests/Shared/PlatformFactAttribute.cs` | `internal sealed class PlatformFactAttribute : FactAttribute` with `PlatformFactAttribute(string feature)`: sets `Skip = "<feature> not proven on this PC (docs/spike-report.md)"` when the feature is absent; also applies `[Trait("Category", "Platform")]` via an `ITraitAttribute` discoverer or the test carries the trait itself | 05 or 07, whichever writes the first `Platform`-trait test |
| [ ] | Measurement-path scan visits files (G10) | `BannedApiScanTests` | Once `Engine.Timing` exists: `SourceScanner.Files("NetworkTester.Engine").Should().NotBeEmpty()` and `MeasurementPathFiles().Should().NotBeEmpty()` in both measurement-path scans | 09 |
| [ ] | Stopwatch scan | `BannedApiScanTests.Code_EngineNeverReadsStopwatchDirectly` | No `Stopwatch.` in Engine outside `Timing/TimeProviderMonotonicClock.cs` (G1) | 09 |
| [ ] | Shell structure scan | `XamlRulesTests.Xaml_NoBrandingHeaderRow` | `Shell/MainWindow.xaml` root grid has exactly four rows: title bar, tab strip, content, status strip (U-3) | 15 |
| [ ] | View-model fakes for the engine seams | `tests/NetworkTester.App.Tests/Support/Fakes/Fake<Seam>.cs` | `IRunCoordinator`, `IRunSession`, `IRunQueries`, `IPairingService`, `IPeerDirectory`, `IMonitoringService`, … one each | 15–20 (first user creates) |
| [ ] | Render test per screen | `tests/NetworkTester.App.Tests/Features/<Area>/<View>RenderTests.cs` | `RenderAsync` at 1280 × 800, key element names inside, `saveAs` set | 15–20 |
| [ ] | CSV golden files | `tests/NetworkTester.Engine.Tests/Golden/Export/*.csv` | T-8 rules | 19 |
| [x] | Packaging text scans | `tests/NetworkTester.App.Tests/Packaging/PackagingScanTests.cs` | `Remove.cmd` CRLF/ASCII/delete-only, `package.ps1` never writes `<Version>` | 21 |

### Integration points
| Concern | Change |
| --- | --- |
| Test csproj | Linked `tests/Shared/*.cs`; `Golden\**` copied to output; TimeProvider.Testing in all |
| Production code | **none** |
| CI-like local run | `dotnet test NetworkTester.sln -c Release` (all), `--filter "Category!=Timing"` (fast loop) |

## 6. Validation loop

### Level 1 — build & style
```bash
dotnet build NetworkTester.sln -warnaserror
dotnet format NetworkTester.sln --verify-no-changes
```

### Level 2 — unit tests
**Harness self-tests**

| Test | Asserts |
| --- | --- |
| `ImpairmentProxyTests.Forward_CleanProfile_DeliversEveryDatagramInOrder` | 1,000 datagrams → 1,000 received in order; `InternalDrops == 0`. |
| `ImpairmentProxyTests.Forward_DropIndexes_DropsExactlyThose` | Indexes {3, 10, 999} absent, all others present; `Stats.ForwardDropped` equals the set. |
| `ImpairmentProxyTests.Forward_SameSeedTwice_DropsIdenticalIndexes` | `DropProbability 0.1`, seed 42, two proxies → identical drop lists (determinism). |
| `ImpairmentProxyTests.Forward_ChangingDuplicateProbability_DoesNotShiftDropDecisions` | Same seed, drop 0.1 with and without dup 0.05 → identical drop list (constant draws per datagram). |
| `ImpairmentProxyTests.Reverse_DropIndexes_ForwardUntouched` | Direction independence (loss-direction tests in PRP 09 rely on it). |
| `ImpairmentProxyTests.Forward_Reorder_SwapsHeldDatagramWithNext` | Receive order shows the swap; count unchanged; `Reordered` counted. |
| `ImpairmentProxyTests.Forward_ReorderOddCount_ReleasesLastHeldDatagram` | 9 datagrams, reorder 1.0 → the last held one still arrives (hold limit); `InternalDrops == 0`. |
| `ImpairmentProxyTests.Forward_Duplicate_DeliversTwoCopies` | The indexes received twice equal the set recomputed independently from `new Random(42)` (4th draw per datagram). |
| `ImpairmentProxyTests.Forward_SizeCap1400_DropsLargerDeliversSmaller` | 1,400 B delivered, 1,401 B never arrives (G15). |
| `ImpairmentProxyTests.Reverse_Mutate_ReplacesBytes` | Flipped byte visible at the initiator. |
| `ImpairmentProxyTests.Forward_DelayIndexes_DeliversAfterOthers` | Index 2 delayed 30 s: every later index arrives while it is still in flight (order assertion, no clock dependency). |
| `ImpairmentProxyTests.Update_MidStream_TakesEffectForLaterIndexes` | Outage simulation for PRP 14. |
| `ImpairmentProxyTests.Mutate_Throws_FailsWaitersAndDispose_NotTheTestHost` | A throwing `Mutate` faults `WhenSeenAsync` and `DisposeAsync` with it instead of killing the test host. |
| `ImpairmentProxyTests.DisposeAsync_StopsWithinOneSecond` | `[Trait("Category","Timing")]`, bound 1 s. |
| `PortReservationTests.ReserveTcpAndUdp_PortIsFreeForBothUntilReleased` | Second bind of either protocol fails while held; both succeed after `Release`. |
| `SandboxFolderTests.Dispose_RemovesRootAfterCleanups` | Cleanup ran before delete; folder gone. |
| `SandboxFolderTests.AppDirectory_IsUnderTestBinaries_NotTemp` | Starts with `AppContext.BaseDirectory`; does not start with the user temp folder (read via environment variable `TEMP`, comparison only). |
| `SandboxFolderTests.FilesOutsideAppDirectory_FileWrittenBesideApp_IsReported` | The containment primitive works. |
| `GoldenTests.AssertMatches_OneByteDiffers_MessageNamesOffsetAndHex` | Diff message shape. |
| `GoldenTests.AssertMatchesText_LfVersusCrlf_Fails` | CRLF is significant (T-8). |
| `ScannerSelfTests.SourceScanner_FindsBannedCall_InSampleSource` | `Task.Delay(5)` in a sample is found at the right line. |
| `ScannerSelfTests.SourceScanner_IgnoresCommentsAndStrings` | `// Task.Delay`, `"Thread.Sleep"`, `@"…"`, `"""…"""` are not matches. |
| `ScannerSelfTests.SourceScanner_NamespaceFilter_SelectsByFileScopedNamespace` | `namespace NetworkTester.Engine.Runners.UdpEcho;` selected by prefix `NetworkTester.Engine.Runners`. |
| `ScannerSelfTests.XamlScanner_HexLiteral_FoundButCharacterReferenceIgnored` | `Background="#FF0000"` found; `Text="HQ &#x2194; B"` not (G9). |
| `ScannerSelfTests.XamlScanner_BindingToMissingProperty_Reported` | Sample with `d:DataContext` of a test type and `{Binding Nope}` → unresolved. |
| `ScannerSelfTests.XamlScanner_ElementNameAndRelativeSourceBindings_Skipped` | Kinds classified (G11). |
| `ScannerSelfTests.XamlScanner_DataTemplateWithoutDataType_Reported` | G12. |
| `ScannerSelfTests.XamlScanner_DataTemplateDataType_ScopesItemBindings` | Item bindings resolved against the template's type. |
| `MainWindowRenderTests.MainWindowContent_At1280x800_RendersWithoutMissingElements` | PRP 00's window content renders; `OutOfBounds` empty; `saveAs: "MainWindow"`. PRP 15 extends it with the shell's element names. |

**Permanent scanning tests** (they run on every build from now on)

| Test | Asserts |
| --- | --- |
| `XamlRulesTests.Xaml_NoHexColourLiterals_OutsideTokens` | U-14: no hex colour in `src/NetworkTester.App/**/*.xaml` except `Theme/Tokens.xaml`. |
| `XamlRulesTests.Xaml_BasicControls_HaveNoKeyedHouseStyle` | U-5/U-14: `Style=` on `Button`/`TextBox`/`ComboBox`/`CheckBox`/`RadioButton`/`DataGrid` only with keys from the U-5 list (`Button.Primary`, `Button.DangerOutline`, `Button.Danger`, `Button.Large`, `Button.Caption`, `Button.Link`, `TextBox.Code`) and `Text.*` on `TextBlock`. |
| `XamlRulesTests.Xaml_EveryBindingPath_ExistsOnItsViewModel` | U-14: every `DataContextPath` binding resolves; every XAML file with a path binding declares `d:DataContext` or sits in a `DataType` template. |
| `XamlRulesTests.Xaml_StyleTargetType_MatchesElement` | U-14: a keyed style's `TargetType` is the element's type or a base of it. |
| `XamlRulesTests.Xaml_NoStartupUri` | App windows come from DI (PRP 00); `App.xaml` has no `StartupUri`. |
| `CodeRulesTests.Code_NoMessageBox_ExceptStartupCrash` | U-14: `MessageBox.` appears only in `src/NetworkTester.App/App.xaml.cs`. |
| `CodeRulesTests.Code_ViewModels_ExposeNoWpfTypes` | U-11: no public property/method on a type named `*ViewModel` in the App assembly returns or takes a type from `System.Windows*` (`Brush`, `Visibility`, `Dispatcher` …). Reflection, not text. |
| `CodeRulesTests.Code_NoDateTimeNow_InSource` | Belt and braces to `BannedSymbols.txt`: no `DateTime.Now`/`UtcNow`/`DateTimeOffset.Now`/`UtcNow` text in `src/**/*.cs`. |
| `PortabilityScanTests.Code_NoKnownFoldersRegistryWritesOrEventLog_InShippingCode` | FEATURES 2.8: no `Environment.GetFolderPath`, `SpecialFolder.`, `GetTempPath`, `GetTempFileName`, `CreateTempSubdirectory`, `Registry.SetValue`, `.CreateSubKey(`, `.DeleteSubKey`, `.DeleteValue(`, `EventLog`, `IsolatedStorage` in `src/**/*.cs` — except lines **between** a `#pragma warning disable RS0030 // <reason>` and its matching `#pragma warning restore RS0030` (PRP 00; the call sits on the line after the pragma, so exempting only the pragma line is not enough). |
| `PortabilityScanTests.Code_NoHardcodedAbsolutePath_InShippingCode` | No string literal matching `^[A-Za-z]:\\` or `^\\\\` in `src/**/*.cs` (no hardcoded path, no fallback path — CLAUDE.md). |
| `PortabilityScanTests.Code_NoFirewallRuleAdded_InShippingCode` | No `add rule`, `set rule`, `New-NetFirewallRule`, `INetFwRules.Add` / `.Rules.Add(` in `src/**` (firewall is detect-only; delete-only remover in PRP 20, which added `set rule` to this list instead of a second scan). |
| `BannedApiScanTests.Code_MeasurementPath_HasNoBannedTimingOrAllocatingCalls` | CLAUDE.md § Measurement: files in Engine whose namespace starts with `NetworkTester.Engine.Timing` or `NetworkTester.Engine.Runners` contain no `Task.Delay`, `Thread.Sleep`, `System.Threading.Timer`/`new Timer(`, `System.Timers`, `timeBeginPeriod`, `PeriodicTimer`, `.SendTo(` with a `byte[]`/`EndPoint` argument shape, `ReceiveFrom(` with `ref`. Vacuous until PRP 09; its G10 guard until then is `SourceScanner.ProjectDirectory` throwing when `src/NetworkTester.Engine/NetworkTester.Engine.csproj` is missing. PRP 09 adds the ≥ 1-file asserts (Stage B). |
| `BannedApiScanTests.Code_MeasurementPath_HasNoLoggerCallOnHotPath` | No `_logger.Log` / `Log*(` call inside a method whose name ends `SendLoop`/`ReceiveLoop`/`EchoLoop` (logging belongs to once-per-second summaries). |

```bash
dotnet test NetworkTester.sln -c Release
dotnet test NetworkTester.sln -c Release --filter "Category!=Timing"
```

### Level 3 — prove the scanners bite (then revert each)
- [x] Add `Background="#FF0000"` to `MainWindow.xaml` → `Xaml_NoHexColourLiterals_OutsideTokens` fails at that line.
- [x] Change `{Binding Title}` to `{Binding Titel}` → `Xaml_EveryBindingPath_ExistsOnItsViewModel` fails naming `ShellViewModel`.
- [x] Add `System.Windows.MessageBox.Show("x");` in `ShellViewModel` → build fails `RS0030` **and** `Code_NoMessageBox_ExceptStartupCrash` fails (after suppressing RS0030 to see it).
- [x] Add `var p = @"C:\Tools\x";` in Engine → `Code_NoHardcodedAbsolutePath_InShippingCode` fails.
- [x] Create `src/NetworkTester.Engine/Timing/Probe.cs` with `namespace NetworkTester.Engine.Timing;` and a `Thread.Sleep(1)` → `Code_MeasurementPath_HasNoBannedTimingOrAllocatingCalls` fails.
- [x] Open `bin/Release/net10.0-windows/renders/MainWindow.png` and look at it: 1280 × 800, blank window content, nothing clipped.

## 7. Anti-patterns

- ❌ Don't write a second impairment proxy, harness, golden helper or fake for a port that already has one — extend it (T-9).
- ❌ Don't use `Thread.Sleep`/`Task.Delay` to wait for a condition in a test; await with a timeout (T-5).
- ❌ Don't assert correctness with wall-clock time; use the fake clock or the proxy's index-based decisions.
- ❌ Don't put a `Timing` bound tighter than 5× the Spike's measurement.
- ❌ Don't add Moq/NSubstitute/Verify/AutoFixture, FluentAssertions 8.x or `xunit.v3`.
- ❌ Don't write test files to `%TEMP%`, the repo outside `bin/`, or any known folder.
- ❌ Don't call `SqliteConnection.ClearAllPools()`.
- ❌ Don't create WPF objects off `WpfThread`, and never `Show()` a window in a test.
- ❌ Don't regenerate a golden file to make a test pass; a changed golden is a protocol/format decision.
- ❌ Don't trust a scan that found nothing — every scanner has a self-test and a "visited ≥ 1 file" check.
- ❌ Don't put real site names, IPs or users in fixtures; use `HQ`, `Branch-02`, `10.20.0.5`, `a.lee`.

## 8. Open questions

| # | Question | Blocking? | Default if unanswered |
| --- | --- | --- | --- |
| 1 | Should shared helpers be a `NetworkTester.TestSupport` project instead of linked files? | no | **Linked files** in `tests/Shared/` (no 13th project, no extra reference graph); revisit only if a helper needs its own dependencies. |
| 2 | Coverage floor for Domain (as the user's other project uses)? | no | **None in the MVP**; `coverlet.collector` is present so `--collect:"XPlat Code Coverage"` works when wanted. |
| 3 | Run `Timing` tests by default? | no | **Yes** in the full suite of record; developers use `--filter "Category!=Timing"` for the fast loop. |
| 4 | Should the impairment proxy also cover TCP (rate limit, RST injection)? | no | **No** for stage A; PRP 10 adds a TCP mode to the same proxy class if its tests need one. |

## Deviations

Built 2026-11-28. Every stage-A file of §5 exists and every §6 Level 2 test is green.

1. **`SourceScanner` and `SourceMatch` live in `tests/Shared/`** (namespace `NetworkTester.Tests.Shared`), not in
   `App.Tests/Support/Scanning/`: `BannedApiScanTests` sits in Engine.Tests (§5 layout) and needs the same scanner, and
   `tests/Shared/` is the one place for cross-project helpers. §5's layout and signature block now say so;
   `contracts.md` § 1 test row names them.
2. **`System.IO` is a global using in App.Tests** (`<Using Include="System.IO" />`), and `using System.IO;` was removed
   from `tests/Shared/RepositoryRootLocator.cs` and `ArchitectureTests.cs`. `UseWPF` drops `System.IO` from the implicit
   usings, so a linked shared file either fails with CS0246 in App.Tests or with IDE0005 in the four non-WPF projects.
   Shared files never write `using System.IO;`.
3. **Signatures extended, none changed.** `SourceScanner`: `ProjectDirectory(project)` (throws when `src/<p>/<p>.csproj`
   is missing: the G10 guard while Engine has no `.cs` file), `AllShippingFiles(pattern)`, `IsInNamespace(source,
   prefix)`, `Find(..., skipRs0030Regions)`, `FindIncludingStrings` (comments stripped, strings kept; non-C# files raw),
   `StringLiterals` (raw literal content, for the hardcoded-path rule), `FindInMethods` (hot-loop logger rule), `Calls`
   (arguments of `.SendTo(`), each with an `…InText` twin for self-tests. `XamlScanner`: `HexColourLiteralsInText`,
   `StyleUsagesInText`, `TryResolvePath(type, path, out error)`, `ResolveTypeName(XName, appAssembly)`. `XamlBindingKind`
   has its own file. `ImpairmentProxy.WhenSeenAsync(direction, count)` completes a `TaskCompletionSource` once that many
   datagrams have been decided, so tests read `Stats` without sleeping (T-5); `ImpairmentProfile.Validate()` rejects
   out-of-range probabilities and negative delays. `AsyncAssert.CompletesAsync` takes a trailing
   `[CallerMemberName] string caller` to name the caller in its `TimeoutException`.
4. **Allocating `SendTo` is detected by argument shape**: on the measurement path a `.SendTo(` call passes only with
   exactly three arguments whose third names an address (contains `address`, not `EndPoint`), i.e.
   `SendTo(span, flags, _peerAddress)`. **PRP 09: name the `SocketAddress` argument accordingly.** `ReceiveFrom(` with
   `ref` and the timer/sleep list are regex rules. Both scans are vacuous until PRP 09 creates `Engine.Timing` /
   `Engine.Runners.*`.
5. Proxy semantics fixed while building: reorder holds one datagram and releases it right after the next delivered one
   of the same direction (a held datagram's own duplicate decision is kept); `Delivered` counts originals handed to the
   socket (duplicates are in `Duplicated`); a reply arriving before any initiator has sent counts as an `InternalDrop`.
   Both proxy sockets disable `SIO_UDP_CONNRESET` so an ICMP port-unreachable cannot end a receive loop.
6. Rule details the PRP left open: `Xaml_BasicControls_HaveNoKeyedHouseStyle` also requires a basic control's key to
   carry its own prefix (`Button.*` on `Button`, `TextBox.Code` on `TextBox`) and a styled `TextBlock` to use `Text.*`;
   `Code_NoFirewallRuleAdded_InShippingCode` scans every file under `src/` (comments stripped in `.cs` only);
   `Xaml_StyleTargetType_MatchesElement` resolves both the element and the style's `TargetType` through their xmlns
   (`ResolveTypeName(XName, …)`; see 11). It and `KeyedStyleTargetTypes()` are vacuous until PRP 15 adds `Theme/*.xaml`.
7. `WpfCollection` carries `[SuppressMessage("Naming", "CA1711")]`: the name is this PRP's contract and CA1711 forbids the
   `Collection` suffix.
8. Extra self-tests beyond §6 (a harness piece that is not itself tested is not trusted): `OffscreenRendererTests`
   (out of bounds, not visible, missing, one `Application`), `AsyncAssertTests`, `TestTimesTests` (Storage.Tests),
   `PortReservationTests.ReserveTcp_PortIsHeldUntilReleased`, `ImpairmentProxyTests.Constructor_ProbabilityAboveOne_Throws`,
   `SandboxFolderTests.Dispose_CleanupThrows_StillDeletesAndRethrows`, four `BannedApiScanTests` sample tests, and
   `ScannerSelfTests` for literals, RS0030 regions, indexer paths, style usages and an unknown project. Harness goldens
   are `tests/NetworkTester.App.Tests/Golden/Harness/Sample.bin` / `Sample.txt`, regenerated only by the skipped
   `GoldenTests.Golden_Regenerate_Harness` (the one skipped test in the totals).
9. Level 3 was run on this PC, one violation at a time, each reverted byte for byte: hex colour → fails at
   `MainWindow.xaml:12`; `{Binding Titel}` → fails naming `ShellViewModel`; `MessageBox.Show` in `ShellViewModel` →
   build fails `RS0030`, and with RS0030 suppressed `Code_NoMessageBox_ExceptStartupCrash` fails; hardcoded path →
   fails (probe was a `const string` in a temporary `src/NetworkTester.Engine/Probe.cs`, since Engine has no source file
   yet and `var p` is CS0219 under warnings-as-errors); `Thread.Sleep` in `Engine/Timing/Probe.cs` → fails. The render
   `bin/Release/net10.0-windows/renders/MainWindow.png` was opened: 1280 × 800, blank (PRP 00's empty `Grid`), nothing
   clipped. Nothing here needs a second PC.
10. The empty `bin/.../sandbox/` parent folder stays after a run (each test's `<guid>` folder is deleted).
11. **Review fixes (2026-11-28).** Proxy: a datagram held for reordering is released 200 ms after its own due time if no
    later datagram of its direction releases it first (not counted as `Reordered`), so the last datagram of a stream is
    never silently lost; a throwing `Mutate` callback no longer escapes the receive thread (which would end the test
    host) — the proxy stops deciding, faults every `WhenSeenAsync` and returns the exception (wrapped in
    `InvalidOperationException`) from `DisposeAsync`; `CapturedDatagram.Delivered` means "scheduled for delivery"
    (false also when a reply had no initiator to go to). Scanners: code inside an interpolation hole (`$"{Thread.Sleep(1)}"`)
    is now scanned as code (raw interpolated strings are still treated as text); `StyleUsages` carries the element's
    `XName` and `KeyedStyleTargetTypes()` returns xmlns-qualified `XName`s, so two App types with the same simple name in
    different namespaces can no longer crash or mis-resolve `Xaml_StyleTargetType_MatchesElement`;
    `Code_ViewModels_ExposeNoWpfTypes` also sees generic view models and public events. `MainWindowRenderTests` reads
    the PNG on `WpfThread` (T-6). `PortReservation.ReserveTcpAndUdp` disposes the UDP socket on any TCP failure. The
    harness golden `Sample.bin` has its `.json` twin (T-8), checked by `GoldenTests.JsonTwin_DescribesTheBinaryGolden`.
    The `[PlatformFact]` helper of T-4 and the measurement-path ≥ 1-file asserts are Stage B rows (no Platform test and
    no `Engine.Timing` file exist yet).
