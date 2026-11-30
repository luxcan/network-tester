---
id: 00-foundation-scaffold
title: Foundation & solution scaffold
status: done
depends_on: []
milestone: mvp
confidence: 9/10
---

# PRP 00 — Foundation & solution scaffold

## 1. Goal

Turn a repository that holds **only** `CLAUDE.md`, `docs/`, `design/` and `PRPs/` into a buildable .NET 10
solution: the six `src` projects, `spike/NetworkTester.Spike` and the five test projects of `CLAUDE.md`
§ Solution layout, wired in the locked direction `Domain ← Protocol ← Engine ← {Platform.Windows, Storage} ←
App`, with central package pins, solution-wide compiler and style policy, a compile-time ban on the APIs
that would leave a trace outside the app folder, a WPF app that starts under an **empty** Generic Host and
shows a blank 1280 × 800 window titled "Network Tester", and `ArchitectureTests` that keep the direction
true forever. When this PRP is done, the three `CLAUDE.md` validation commands pass on a repo that still
contains **no product types and no real UI**.

**Definition of done**
- [x] `NetworkTester.sln` exists at the repo root (classic `.sln`, **not** `.slnx`) and contains all 12
      projects (6 src, 1 spike, 5 tests) in solution folders `src`, `spike`, `tests`.
- [x] `dotnet build NetworkTester.sln -warnaserror` → `0 Warning(s) 0 Error(s)`.
- [x] `dotnet format NetworkTester.sln --verify-no-changes` → no output, exit 0.
- [x] `dotnet test NetworkTester.sln -c Release` → every test in §6 passes; projects with no tests yet print
      "No test is available" and still exit 0 (verified on SDK 10.0.404).
- [x] `dotnet run --project src/NetworkTester.App` opens a blank window titled "Network Tester", 1280 × 800,
      centred, and closes cleanly; **nothing** is created outside the repo (no `%LocalAppData%`, no Event
      Log entry, no `data\` folder yet — that is PRP 05).
- [x] `global.json` pins SDK `10.0.404`, `rollForward: latestFeature`.
- [x] `Directory.Packages.props` sets `ManagePackageVersionsCentrally=true`; **no** `.csproj` carries a
      `Version=` on a `PackageReference`; every `Microsoft.Extensions.*` / EF Core pin is `10.0.15`
      (≥ 10.0.13, matching the installed runtime).
- [x] `src/NetworkTester.App/app.manifest` declares PerMonitorV2 DPI awareness and `asInvoker`, and is
      referenced by `<ApplicationManifest>`. The app's output is `NetworkTester.exe`.
- [x] `BannedSymbols.txt` is applied to every `src/` project (not tests, not the spike) and a throwaway call
      to `Environment.GetFolderPath(...)` in `NetworkTester.Engine` fails the build with `RS0030` (checked,
      then deleted).
- [x] `ArchitectureTests` (App.Tests) prove the negative directions by assembly metadata **and** by
      `.csproj` text: Domain references nothing; Engine has no WPF, EF Core or Registry reference.
- [x] `.gitignore` and `.gitattributes` exist and are inert; **`git init` was not run**.
- [x] §4 *Known gotchas* G1–G12 were each met and handled; any new one is added to that table.

## 2. Why

- Nothing else can start: every PRP depends on `00` transitively (`PRPs/README.md` § Dependency graph). The
  critical path begins `00 → 02 → 05 → …`, and `22` and `01` hang directly off this PRP.
- The build policy fixed here (`TreatWarningsAsErrors`, `EnforceCodeStyleInBuild`, nullable, central pins,
  the analyzer exceptions) is what stops 22 downstream PRPs from each inventing their own. Getting the SDK-10
  analyzer and template traps right **once, here** is the difference between a clean one-pass build in PRP 02
  and an afternoon of red errors.
- The locked dependency direction (`CLAUDE.md` § Solution layout) and the portability rule ("writes ONLY
  inside its folder", `CLAUDE.md` § Portability) become executable checks instead of paragraphs:
  `ArchitectureTests` and `BannedSymbols.txt`.
- Design handoff: no screen. The window this PRP shows is a placeholder whose body PRP 15 replaces
  (`ui-conventions.md` U-1, U-3).

## 3. Scope

**In scope**
- Repo-root files: `global.json`, `Directory.Build.props`, `Directory.Packages.props`, `NuGet.config`,
  `.editorconfig`, `.gitignore`, `.gitattributes`, `BannedSymbols.txt`.
- `NetworkTester.sln` + the 12 projects of `CLAUDE.md` § Solution layout, with their project references.
- `NetworkTester.Domain.AssemblyMarker` (the only type in Domain after this PRP; contracts.md § 3.1).
- App: `NetworkTester.App.csproj` (`AssemblyName` `NetworkTester`), `app.manifest`, `AssemblyInfo.cs`,
  `App.xaml` / `App.xaml.cs` with an **empty** Generic Host, `Composition/AppServiceCollectionExtensions.cs`,
  and **creates** `Shell/MainWindow.xaml(.cs)` + `Shell/ShellViewModel.cs` whose bodies PRP 15 replaces in
  place (contracts.md § 7). The `MainWindow(ShellViewModel)` constructor and the two Singleton registrations
  are the contract `App.OnStartup` relies on and survive that replacement.
- Spike project shell: `spike/NetworkTester.Spike/NetworkTester.Spike.csproj` + a `Program.cs` that prints
  usage. The proofs are PRP 01.
- Tests: `ArchitectureTests`, `CompositionTests` (App.Tests), `AssemblyMarkerTests` (Domain.Tests), and the
  internal test helper `tests/Shared/RepositoryRootLocator.cs` (linked into App.Tests) that PRP 22 reuses.

**Explicitly out of scope** (owner in brackets)
- Every Domain type except `AssemblyMarker`, incl. `NetworkTesterDefaults` — **PRP 02**.
- `IAppPaths`/`AppPaths`, `DbContext`, migrations, `DbLoggerProvider`, `AddNetworkTesterStorage` — **PRP 05**.
  This PRP leaves `ANCHOR PRP-05` comments where they plug in.
- `AddNetworkTesterEngine` — **PRP 07** creates it (its first registrations; contracts.md § 5.3); `EngineHost` —
  **PRP 08**. `ANCHOR PRP-08`.
- `AddNetworkTesterWindowsPlatform` (`Platform.Windows/WindowsPlatformServiceCollectionExtensions.cs`) — **PRP 05**
  creates it (`IPortableLocationCheck`, `ILocalSystemInfo`; contracts.md § 5.3); 07, 09–14, 20 extend it. `ANCHOR` comment only.
- Startup order (single instance, location check, DB open, the last-resort MessageBox), tokens, implicit
  styles, the real shell, navigation, dialogs — **PRP 15**. This PRP ships **no** colour, **no** style,
  **no** MessageBox.
- The test harness (impairment proxy, loopback harness, XAML scanning, render helper, banned-API namespace
  scan) — **PRP 22**.
- Spike proofs and `docs/spike-report.md` — **PRP 01**.
- Publish, `package.ps1`, `Remove.cmd` — **PRP 21**.
- Choosing the product version number — **the user** (§8 Q1). This PRP writes the one `<Version>` knob with
  the SDK's own default and never changes it again.

## 4. Context

### Design references
| What | Where |
| --- | --- |
| Locked stack, solution layout, portability, conventions, validation commands | `CLAUDE.md` |
| Namespace roots, `AssemblyMarker`, `App`/`AppServiceCollectionExtensions`/`MainWindow`/`ShellViewModel` ownership | `PRPs/ai_docs/contracts.md` § 1, § 3.1, § 7 |
| Window default size 1280 × 800, min 1024 × 680; startup order this skeleton prepares for | `PRPs/ai_docs/ui-conventions.md` U-2, U-3 |
| "No trace" rule the banned list enforces | `docs/FEATURES.md` 2.8 *Portable folder*, *Logging*; `CLAUDE.md` § Portability |
| Section shape | `PRPs/templates/prp_base.md` |

### Existing code to read first
There is no source code. `src/`, `spike/`, `tests/` do not exist. Read `CLAUDE.md` and contracts.md § 1
and § 7 — the project names, TFMs, `AssemblyName` and commands below are literal requirements.

### Environment — verified on this PC, 2026-11-28
```
dotnet --list-sdks      9.0.321, 10.0.404
runtimes                Microsoft.NETCore.App 10.0.15, Microsoft.WindowsDesktop.App 10.0.15
git                     the repository is NOT a git repository (do not run git)
```

### Library / API notes — pinned versions
Resolved against nuget.org on 2026-11-28 with `dotnet package search <id> --exact-match`. Re-check before
committing `Directory.Packages.props`; if a pin no longer resolves, take the nearest higher patch of the
**same minor**, never a new major, and record it in *Deviations*.

| Package | Pin | Why / first referenced by |
| --- | --- | --- |
| `CommunityToolkit.Mvvm` | **8.4.2** | CLAUDE.md locks 8.4.x (partial-property `[ObservableProperty]`). App, now. |
| `Microsoft.Extensions.Hosting` | **10.0.15** | Generic Host in App, now. Matches runtime 10.0.15. |
| `Microsoft.Extensions.Hosting.Abstractions` | **10.0.15** | `IHostedService` in Engine (PRP 08). |
| `Microsoft.Extensions.DependencyInjection` | **10.0.15** | Test containers. |
| `Microsoft.Extensions.DependencyInjection.Abstractions` | **10.0.15** | `IServiceCollection` extensions in Engine/Storage/Platform.Windows. |
| `Microsoft.Extensions.Logging.Abstractions` | **10.0.15** | `ILogger<T>` everywhere below App. |
| `Microsoft.Extensions.Options` | **10.0.15** | `IValidateOptions<EngineOptions>` (PRP 08). |
| `Microsoft.EntityFrameworkCore.Sqlite` | **10.0.15** | PRP 05. Never below 10.0.13 (dotnet/efcore#39008). |
| `Microsoft.EntityFrameworkCore.Design` | **10.0.15** | PRP 05 (`dotnet ef`; referenced by the startup project App with `PrivateAssets=all`). |
| `System.Security.Cryptography.ProtectedData` | **10.0.15** | DPAPI in Platform.Windows (PRP 07) and the Spike. |
| `System.Management` | **10.0.15** | WMI (Security Center, adapters) in Platform.Windows (PRPs 13, 20) and the Spike. |
| `ScottPlot.WPF` | **5.1.59** | Charts, PRP 18. Latest 5.x on 2026-11-28. |
| `Microsoft.CodeAnalysis.BannedApiAnalyzers` | **5.6.0** | `BannedSymbols.txt`, now. Verified on SDK 10.0.404 (G11). |
| `Microsoft.NET.Test.Sdk` | **17.14.1** | Exactly what the 10.0.404 `dotnet new xunit` template emits. 18.x exists; do not take it blindly. |
| `xunit` | **2.9.3** | Template-blessed v2. **Never** `xunit.v3` (CLAUDE.md). |
| `xunit.runner.visualstudio` | **3.1.4** | Template-blessed pairing for 2.9.3. 4.x is untested with v2. |
| `FluentAssertions` | **7.2.2** | Last Apache-2.0 release. **Never 8.x** (Xceed licence). |
| `Microsoft.Extensions.TimeProvider.Testing` | **10.11.1** | `FakeTimeProvider` (PRP 22 onwards). The 10.x line of dotnet/extensions; 11.x targets .NET 11. |
| `coverlet.collector` | **6.0.4** | Template default; keeps `--collect:"XPlat Code Coverage"` working. |

### Known gotchas
Rows marked **R** were reproduced on this PC with SDK 10.0.404 while writing this PRP; the others were
observed on SDK 10.0.303 in another project and are expected to hold.

| # | What bites | Fix |
| --- | --- | --- |
| **G1** R | `dotnet new sln` defaults to **`.slnx`** on SDK 10 (`X.slnx` was created). Every CLAUDE.md command names `NetworkTester.sln` → `MSB1009`. | `dotnet new sln -n NetworkTester -f sln`. |
| **G2** R | `dotnet new xunit -f net10.0-windows` exits **127** (invalid choice): the template's framework list stops at `net10.0`. `dotnet new wpf -f net10.0` is right — that template writes `net10.0-windows` itself. | Create Engine.Tests and App.Tests with `-f net10.0`, then rewrite the csproj (G3) with `net10.0-windows` (+ `UseWPF` for App.Tests). |
| **G3** R | Templates hard-code `Version=` on every `PackageReference` (xunit template: coverlet 6.0.4, Test.Sdk 17.14.1, xunit 2.9.3, runner 3.1.4). Under central package management that is **NU1008**. | Rewrite every `.csproj` wholesale from §5. Never patch attribute by attribute. |
| **G4** R | `dotnet new` writes **UTF-8 with BOM** (`UnitTest1.cs`, `App.xaml.cs`, `MainWindow.xaml` all start `EF BB BF`); `charset = utf-8` means *no* BOM to `dotnet format` → `CHARSET` on every templated file. A file written with LF → `ENDOFLINE` against `end_of_line = crlf`. | Run `dotnet format NetworkTester.sln` in **fix mode once** before the first `--verify-no-changes`. Write every new file CRLF, no BOM. |
| **G5** R | `AnalysisLevel=latest-recommended` + warnings-as-errors: **CA1707** (no underscores) kills `Method_Condition_Expectation` test names. | `NoWarn CA1707` in `*.Tests` only (Directory.Build.props condition). |
| **G6** R | **CA1848** (use LoggerMessage delegates) and **CA1873** (argument evaluated although logging is off) fire on every plain `logger.LogInformation("…{Port}", port)` — CA1873 even for a cheap field argument. | House style: **`[LoggerMessage]` source-generated partial methods** (`private partial void LogListening(int port);` on a `partial` class, primary-constructor `ILogger<T>` works). Verified: builds clean with both rules on. **Do not** `NoWarn` CA1848/CA1873 — the measurement threads must never format a log string that nobody reads. |
| **G7** | `dotnet_diagnostic.IDE0005.severity = error` needs `GenerateDocumentationFile=true` (roslyn#41640), which then makes **CS1591** an error on every public type. | Ship **both**: `GenerateDocumentationFile=true` **and** `NoWarn CS1591`. |
| **G8** R | The WPF template's `AssemblyInfo.cs` carries trailing block comments inside `[assembly:ThemeInfo(` that fail **IDE0055**. | Replace with the 3-line version in §5. |
| **G9** R | Naming rules: Roslyn takes the **first** matching rule. With const → PascalCase first, then private **static** → `s_camelCase`, then private → `_camelCase`, the sample `private const int MaxRetries`, `private static readonly string[] s_names`, `private readonly int _count` all build clean. Reorder them and `static readonly` fields demand `_`, which `dotnet format` reports as unfixable IDE1006. | Keep the order in §5 exactly. |
| **G10** | `Assembly.GetReferencedAssemblies()` **elides** a project reference the compiler never used: in this empty scaffold, Engine's metadata does not list Protocol. A *positive* assertion ("Engine references Protocol") fails today. | Assert only **negative** directions on metadata; assert the positive graph on the `.csproj` text (`ProjectReferences_MatchLockedDirection`). |
| **G11** R | `BannedApiAnalyzers` 5.6.0 matches **exact documentation IDs**: `M:System.Environment.GetFolderPath` without a parameter list banned **nothing**; `M:System.Environment.GetFolderPath(System.Environment.SpecialFolder)` and `T:Microsoft.Win32.Registry` did (`RS0030`). | List every overload with its full parameter list (§5). A banned type that does not resolve in a project (e.g. `System.Windows.MessageBox` in Engine) is silently ignored — that is fine. |
| **G12** | `Host.CreateApplicationBuilder()` / `CreateDefaultBuilder()` on Windows add the **EventLog** logging provider (Warning+ goes to the Windows Application log — residue outside the folder, FEATURES 2.8), plus Console/Debug providers, `appsettings*.json` from the current directory and environment-variable config. | Use `Host.CreateEmptyApplicationBuilder(...)` and assert in a test that no `ILoggerProvider` type name contains `EventLog` (`CreateHostBuilder_Default_HasNoEventLogProvider`). |
| **G13** R | `dotnet test` on a test project with **zero** tests prints "No test is available" and exits **0** (VSTest, xunit 2.9.3). | Do not add placeholder tests to Protocol/Engine/Storage.Tests; PRP 22 and the layer PRPs add real ones. |
| **G14** | `UseWPF=true` removes `System.IO` from the implicit usings (`<Using Remove="System.IO" />` in the WPF props): `Path`/`File` → CS0103 in App and App.Tests. | Add `using System.IO;` in WPF-project files that need it. |
| **G15** | **CA1416** (platform compatibility) fires in any `net10.0` project that calls a Windows-only API (seen with `Registry.CurrentUser` in a `net10.0` classlib). | Intended: it is a second guard that Engine/Storage/Domain/Protocol stay OS-neutral. Windows calls go in Platform.Windows (`net10.0-windows`). Never `NoWarn` CA1416. |
| **G16** | Without `requestedExecutionLevel`, a process writing under `C:\Program Files` can be **virtualised** to `%LocalAppData%\VirtualStore` (residue, and the "not writable" check sees success). | `app.manifest` declares `asInvoker` with `uiAccess="false"`, which turns virtualisation off. |
| **G17** | The firewall's first-listen prompt and the rules Windows creates from it are named after the exe's **FileDescription** (`AssemblyTitle`). | `<AssemblyTitle>Network Tester</AssemblyTitle>` so operators recognise it (and PRP 20/21 can say so). |
| **G18** R | **CA1861** (constant array argument) is on under `latest-recommended` in test projects too: `new[] { "src", "spike", "tests" }.Select(...)` failed the build. Collection-expression arguments (`NotIntersectWith([A, B])`) did not trip it. | Hoist the array into a `private static readonly string[] s_…` field. |

```
# NOT problems — checked, so don't defend against them:
#   - x:Name does NOT trip CS8618 in .NET 10 WPF. No <NoWarn>CS8618</NoWarn>, ever.
#   - [ObservableProperty] on a partial property compiles clean under warnaserror (CommunityToolkit 8.4.2).
#   - The 10.0.404 templates already write CRLF; only the BOM needs fixing (G4).
```

## 5. Implementation blueprint

### Data model / contracts
```csharp
// src/NetworkTester.Domain/AssemblyMarker.cs
namespace NetworkTester.Domain;

/// <summary>Reflection anchor for architecture tests. Carries no behaviour.</summary>
public static class AssemblyMarker
{
}

// src/NetworkTester.App/Composition/AppServiceCollectionExtensions.cs
namespace NetworkTester.App.Composition;
public static class AppServiceCollectionExtensions
{
    public static IServiceCollection AddNetworkTesterApp(this IServiceCollection services);
}

// src/NetworkTester.App/App.xaml.cs
public partial class App : Application
{
    internal static HostApplicationBuilder CreateHostBuilder();   // testable composition (InternalsVisibleTo App.Tests)
    protected override void OnStartup(StartupEventArgs e);
    protected override void OnExit(ExitEventArgs e);
}

// src/NetworkTester.App/Shell/ShellViewModel.cs, Shell/MainWindow.xaml.cs
public sealed partial class ShellViewModel : ObservableObject { public partial string Title { get; set; } }
public partial class MainWindow : Window { public MainWindow(ShellViewModel viewModel); }
```

### Task list — in order
Run every command from the **repository root** (the folder holding `CLAUDE.md`). Shell examples are bash
(Git Bash); PowerShell equivalents are fine.

1. **CREATE** `global.json`, `NuGet.config`, `Directory.Build.props`, `Directory.Packages.props`,
   `.editorconfig`, `BannedSymbols.txt`, `.gitattributes` — full content below.
2. **CREATE** `.gitignore`: `dotnet new gitignore`, then append the *NetworkTester* block below. The repo is
   **not** a git repository; the file is inert. **Do not run `git init`** (CLAUDE.md).
3. **CREATE** the solution and projects (note `-f sln`, `-f net10.0`, `--no-restore`):
   ```bash
   dotnet new sln -n NetworkTester -f sln
   dotnet new classlib -n NetworkTester.Domain           -o src/NetworkTester.Domain           -f net10.0 --no-restore
   dotnet new classlib -n NetworkTester.Protocol         -o src/NetworkTester.Protocol         -f net10.0 --no-restore
   dotnet new classlib -n NetworkTester.Engine           -o src/NetworkTester.Engine           -f net10.0 --no-restore
   dotnet new classlib -n NetworkTester.Platform.Windows -o src/NetworkTester.Platform.Windows -f net10.0 --no-restore
   dotnet new classlib -n NetworkTester.Storage          -o src/NetworkTester.Storage          -f net10.0 --no-restore
   dotnet new wpf      -n NetworkTester.App              -o src/NetworkTester.App              -f net10.0 --no-restore
   dotnet new console  -n NetworkTester.Spike            -o spike/NetworkTester.Spike          -f net10.0 --no-restore
   for t in Domain Protocol Engine Storage App; do
     dotnet new xunit -n NetworkTester.$t.Tests -o tests/NetworkTester.$t.Tests -f net10.0 --no-restore
   done
   dotnet sln NetworkTester.sln add --solution-folder src   src/*/*.csproj
   dotnet sln NetworkTester.sln add --solution-folder spike spike/NetworkTester.Spike/NetworkTester.Spike.csproj
   dotnet sln NetworkTester.sln add --solution-folder tests tests/*/*.csproj
   ```
   (`classlib` for Platform.Windows is rewritten to `net10.0-windows` in step 5; `console` for the Spike is
   rewritten to `net10.0-windows` + `UseWPF` in step 5 — PRP 01 needs a real window to minimise.)
4. **DELETE** template leftovers: `Class1.cs` in the five classlibs; `src/NetworkTester.App/MainWindow.xaml`
   and `MainWindow.xaml.cs` (MainWindow moves to `Shell/`); `UnitTest1.cs` in all five test projects;
   `spike/NetworkTester.Spike/Program.cs` (rewritten in step 9).
5. **REWRITE** all 12 `.csproj` files from the listings below (this also strips G3's `Version=` attributes).
6. **CREATE** `src/NetworkTester.Domain/AssemblyMarker.cs`.
7. **CREATE** App files: `app.manifest`, `AssemblyInfo.cs` (replace), `App.xaml` (replace: no
   `StartupUri`), `App.xaml.cs` (replace), `Composition/AppServiceCollectionExtensions.cs`,
   `Shell/MainWindow.xaml`, `Shell/MainWindow.xaml.cs`, `Shell/ShellViewModel.cs`.
   These are **all** the App files. Do not create `Infrastructure/`, `Theme/`, `Navigation/` or any
   `Features/` folder — PRP 15 owns them.
8. **CREATE** nothing in Protocol, Engine, Platform.Windows, Storage. Empty projects compile to empty
   assemblies; that is correct. (Optional `ANCHOR` comments belong in App only.)
9. **CREATE** `spike/NetworkTester.Spike/Program.cs` — prints
   `"NetworkTester.Spike: proofs arrive with PRP 01. Usage: NetworkTester.Spike <proof> [--label <name>]"`
   and returns 0. No other spike file.
10. **CREATE** tests: `tests/Shared/RepositoryRootLocator.cs` (linked into App.Tests),
    `tests/NetworkTester.App.Tests/Architecture/ArchitectureTests.cs`,
    `tests/NetworkTester.App.Tests/Composition/CompositionTests.cs`,
    `tests/NetworkTester.Domain.Tests/AssemblyMarkerTests.cs`.
11. **NORMALISE, then validate** — the order is load-bearing (G4):
    ```bash
    dotnet format NetworkTester.sln                     # FIX mode, once
    dotnet build  NetworkTester.sln -warnaserror
    dotnet test   NetworkTester.sln -c Release
    dotnet format NetworkTester.sln --verify-no-changes
    ```
12. **PROVE the ban** (then revert): add `public static class BanProbe { public static string P() =>
    System.Environment.GetFolderPath(System.Environment.SpecialFolder.LocalApplicationData); }` to
    `src/NetworkTester.Engine/BanProbe.cs`, build, see `RS0030`, delete the file, build green again.
13. **RUN** the app once (`dotnet run --project src/NetworkTester.App`), close it, and check that no
    `data\` folder, no `%LocalAppData%\NetworkTester*` and no new Application event-log entry from the app
    exist (`Get-WinEvent -LogName Application -MaxEvents 20` before/after).

---

### `global.json`
```json
{
  "sdk": {
    "version": "10.0.404",
    "rollForward": "latestFeature"
  }
}
```

### `NuGet.config`
```xml
<?xml version="1.0" encoding="utf-8"?>
<configuration>
  <packageSources>
    <clear />
    <add key="nuget.org" value="https://api.nuget.org/v3/index.json" protocolVersion="3" />
  </packageSources>
</configuration>
```

### `Directory.Build.props`
```xml
<Project>

  <!-- ===== Product identity. The version is THE USER'S knob: agents never change <Version> (CLAUDE.md). ===== -->
  <PropertyGroup>
    <Version>1.0.0</Version>
    <Product>Network Tester</Product>
    <Company>Network Tester</Company>
  </PropertyGroup>

  <PropertyGroup>
    <LangVersion>latest</LangVersion>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
    <TreatWarningsAsErrors>true</TreatWarningsAsErrors>
    <EnforceCodeStyleInBuild>true</EnforceCodeStyleInBuild>
    <AnalysisLevel>latest-recommended</AnalysisLevel>
    <!-- IDE0005=error needs the documentation file (roslyn#41640); CS1591 must then be muted. -->
    <GenerateDocumentationFile>true</GenerateDocumentationFile>
    <NoWarn>$(NoWarn);CS1591</NoWarn>
    <Deterministic>true</Deterministic>
    <SatelliteResourceLanguages>en</SatelliteResourceLanguages>
  </PropertyGroup>

  <PropertyGroup Condition="$(MSBuildProjectName.EndsWith('.Tests'))">
    <IsPackable>false</IsPackable>
    <IsTestProject>true</IsTestProject>
    <!-- CA1707 forbids underscores; the house test name is Method_Condition_Expectation (PRP 22). -->
    <NoWarn>$(NoWarn);CA1707</NoWarn>
  </PropertyGroup>

  <!-- "No trace" + "never DateTime.Now", enforced at compile time for shipping code only (CLAUDE.md § Portability). -->
  <PropertyGroup>
    <!-- Anchored to this file's folder, so a "src" segment above the repo root never counts. -->
    <IsShippingProject Condition="$([MSBuild]::EnsureTrailingSlash('$(MSBuildProjectDirectory)').StartsWith('$(MSBuildThisFileDirectory)src\', StringComparison.OrdinalIgnoreCase))">true</IsShippingProject>
  </PropertyGroup>
  <ItemGroup Condition="'$(IsShippingProject)' == 'true'">
    <PackageReference Include="Microsoft.CodeAnalysis.BannedApiAnalyzers" PrivateAssets="all" />
    <AdditionalFiles Include="$(MSBuildThisFileDirectory)BannedSymbols.txt" />
  </ItemGroup>

</Project>
```
CA1848 and CA1873 stay **on** (G6). There is no solution-wide `NoWarn` beyond CS1591.

### `Directory.Packages.props`
```xml
<Project>

  <PropertyGroup>
    <ManagePackageVersionsCentrally>true</ManagePackageVersionsCentrally>
    <CentralPackageTransitivePinningEnabled>true</CentralPackageTransitivePinningEnabled>
  </PropertyGroup>

  <ItemGroup>
    <!-- MVVM -->
    <PackageVersion Include="CommunityToolkit.Mvvm" Version="8.4.2" />

    <!-- Hosting / DI / options / logging. NEVER below 10.0.13 (dotnet/efcore#39008); match the installed runtime. -->
    <PackageVersion Include="Microsoft.Extensions.Hosting" Version="10.0.15" />
    <PackageVersion Include="Microsoft.Extensions.Hosting.Abstractions" Version="10.0.15" />
    <PackageVersion Include="Microsoft.Extensions.DependencyInjection" Version="10.0.15" />
    <PackageVersion Include="Microsoft.Extensions.DependencyInjection.Abstractions" Version="10.0.15" />
    <PackageVersion Include="Microsoft.Extensions.Logging.Abstractions" Version="10.0.15" />
    <PackageVersion Include="Microsoft.Extensions.Options" Version="10.0.15" />

    <!-- Persistence — first referenced by PRP 05 -->
    <PackageVersion Include="Microsoft.EntityFrameworkCore.Sqlite" Version="10.0.15" />
    <PackageVersion Include="Microsoft.EntityFrameworkCore.Design" Version="10.0.15" />

    <!-- Windows platform — first referenced by PRPs 01/07 (DPAPI) and 01/13/20 (WMI) -->
    <PackageVersion Include="System.Security.Cryptography.ProtectedData" Version="10.0.15" />
    <PackageVersion Include="System.Management" Version="10.0.15" />

    <!-- Charts — first referenced by PRP 18 -->
    <PackageVersion Include="ScottPlot.WPF" Version="5.1.59" />

    <!-- Analyzers -->
    <PackageVersion Include="Microsoft.CodeAnalysis.BannedApiAnalyzers" Version="5.6.0" />

    <!-- Test stack. FluentAssertions stays on 7.x (Apache-2.0); 8.x is Xceed-licensed. Never xunit.v3. -->
    <PackageVersion Include="Microsoft.NET.Test.Sdk" Version="17.14.1" />
    <PackageVersion Include="xunit" Version="2.9.3" />
    <PackageVersion Include="xunit.runner.visualstudio" Version="3.1.4" />
    <PackageVersion Include="FluentAssertions" Version="7.2.2" />
    <PackageVersion Include="Microsoft.Extensions.TimeProvider.Testing" Version="10.11.1" />
    <PackageVersion Include="coverlet.collector" Version="6.0.4" />
  </ItemGroup>

</Project>
```
PRP 01 adds the pin for its chosen CPace dependency here (if any), with its licence in a comment.

### `BannedSymbols.txt`
Documentation IDs must be exact (G11). Each line: `ID;reason`. A later PRP may **add** a line; removing one
is a contract change (contracts.md + Deviations).
```text
P:System.DateTime.Now;Inject TimeProvider (CLAUDE.md Conventions)
P:System.DateTime.UtcNow;Inject TimeProvider (CLAUDE.md Conventions)
P:System.DateTime.Today;Inject TimeProvider (CLAUDE.md Conventions)
P:System.DateTimeOffset.Now;Inject TimeProvider (CLAUDE.md Conventions)
P:System.DateTimeOffset.UtcNow;Inject TimeProvider (CLAUDE.md Conventions)
M:System.Environment.GetFolderPath(System.Environment.SpecialFolder);No known folders: every path comes from IAppPaths (FEATURES 2.8)
M:System.Environment.GetFolderPath(System.Environment.SpecialFolder,System.Environment.SpecialFolderOption);No known folders: every path comes from IAppPaths (FEATURES 2.8)
M:System.Environment.SetEnvironmentVariable(System.String,System.String,System.EnvironmentVariableTarget);User/Machine targets write the registry (FEATURES 2.8)
M:System.IO.Path.GetTempPath;No %TEMP% residue (FEATURES 2.8)
M:System.IO.Path.GetTempFileName;No %TEMP% residue (FEATURES 2.8)
M:System.IO.Directory.CreateTempSubdirectory(System.String);No %TEMP% residue (FEATURES 2.8)
M:Microsoft.Win32.Registry.SetValue(System.String,System.String,System.Object);No registry writes (FEATURES 2.8)
M:Microsoft.Win32.Registry.SetValue(System.String,System.String,System.Object,Microsoft.Win32.RegistryValueKind);No registry writes (FEATURES 2.8)
M:Microsoft.Win32.RegistryKey.SetValue(System.String,System.Object);No registry writes (FEATURES 2.8)
M:Microsoft.Win32.RegistryKey.SetValue(System.String,System.Object,Microsoft.Win32.RegistryValueKind);No registry writes (FEATURES 2.8)
M:Microsoft.Win32.RegistryKey.CreateSubKey(System.String);No registry writes (FEATURES 2.8)
M:Microsoft.Win32.RegistryKey.CreateSubKey(System.String,System.Boolean);No registry writes (FEATURES 2.8)
M:Microsoft.Win32.RegistryKey.CreateSubKey(System.String,System.Boolean,Microsoft.Win32.RegistryOptions);No registry writes (FEATURES 2.8)
M:Microsoft.Win32.RegistryKey.CreateSubKey(System.String,Microsoft.Win32.RegistryKeyPermissionCheck);No registry writes (FEATURES 2.8)
M:Microsoft.Win32.RegistryKey.CreateSubKey(System.String,Microsoft.Win32.RegistryKeyPermissionCheck,Microsoft.Win32.RegistryOptions);No registry writes (FEATURES 2.8)
M:Microsoft.Win32.RegistryKey.DeleteValue(System.String);No registry writes (FEATURES 2.8)
M:Microsoft.Win32.RegistryKey.DeleteValue(System.String,System.Boolean);No registry writes (FEATURES 2.8)
M:Microsoft.Win32.RegistryKey.DeleteSubKey(System.String);No registry writes (FEATURES 2.8)
M:Microsoft.Win32.RegistryKey.DeleteSubKey(System.String,System.Boolean);No registry writes (FEATURES 2.8)
M:Microsoft.Win32.RegistryKey.DeleteSubKeyTree(System.String);No registry writes (FEATURES 2.8)
M:Microsoft.Win32.RegistryKey.DeleteSubKeyTree(System.String,System.Boolean);No registry writes (FEATURES 2.8)
T:System.Diagnostics.EventLog;No Windows Event Log source or entry (FEATURES 2.7.9, 2.8)
T:System.Windows.MessageBox;Only the last-resort startup crash in App.xaml.cs may use it (ui-conventions U-2) - suppress RS0030 there with a comment
```
Reading the registry stays legal (PRP 07 reads `MachineGuid` if the Spike chooses it, PRP 12 reads the
W32Time configuration). A legitimate **read** of a known folder (PRP 05's `ProgramFiles` comparison in
`IPortableLocationCheck`) uses `#pragma warning disable RS0030 // read-only: refuse to run from here` around
that one line — the pragma is the audit trail.

### `.editorconfig`
```ini
root = true

[*]
charset = utf-8
end_of_line = crlf
indent_style = space
indent_size = 4
insert_final_newline = true
trim_trailing_whitespace = true

[*.{xml,xaml,csproj,props,targets,config,manifest,resx,json,yml,yaml}]
indent_size = 2

[*.md]
indent_size = 2
trim_trailing_whitespace = false

[*.{cmd,bat,ps1}]
# ASCII only in these (PRP 21): cmd.exe misreads a BOM; Windows PowerShell 5.1 misreads BOM-less UTF-8.
end_of_line = crlf

[*.cs]
csharp_style_namespace_declarations = file_scoped:error
csharp_using_directive_placement = outside_namespace:error
dotnet_sort_system_directives_first = true
dotnet_separate_import_directive_groups = false
csharp_new_line_before_open_brace = all
csharp_prefer_braces = true:silent
csharp_style_var_for_built_in_types = true:suggestion
csharp_style_var_when_type_is_apparent = true:suggestion
csharp_style_var_elsewhere = false:silent
csharp_style_expression_bodied_methods = when_on_single_line:suggestion
csharp_style_prefer_primary_constructors = true:suggestion
dotnet_style_prefer_collection_expression = true:suggestion
dotnet_style_predefined_type_for_locals_parameters_members = true:error
dotnet_style_predefined_type_for_member_access = true:error
dotnet_style_qualification_for_field = false:error
dotnet_style_qualification_for_property = false:error
dotnet_style_qualification_for_method = false:error
dotnet_style_readonly_field = true:suggestion

dotnet_diagnostic.IDE0005.severity = error
dotnet_diagnostic.IDE0055.severity = error
dotnet_diagnostic.IDE0161.severity = error

# ---- Naming. ORDER MATTERS (G9): Roslyn takes the FIRST matching rule. ----
dotnet_naming_style.pascal.capitalization = pascal_case
dotnet_naming_style.s_camel.required_prefix = s_
dotnet_naming_style.s_camel.capitalization = camel_case
dotnet_naming_style.underscore_camel.required_prefix = _
dotnet_naming_style.underscore_camel.capitalization = camel_case
dotnet_naming_style.i_pascal.required_prefix = I
dotnet_naming_style.i_pascal.capitalization = pascal_case

dotnet_naming_rule.interfaces_i.severity = error
dotnet_naming_rule.interfaces_i.symbols = interfaces
dotnet_naming_rule.interfaces_i.style = i_pascal
dotnet_naming_symbols.interfaces.applicable_kinds = interface
dotnet_naming_symbols.interfaces.applicable_accessibilities = *

dotnet_naming_rule.const_fields_pascal.severity = error
dotnet_naming_rule.const_fields_pascal.symbols = const_fields
dotnet_naming_rule.const_fields_pascal.style = pascal
dotnet_naming_symbols.const_fields.applicable_kinds = field
dotnet_naming_symbols.const_fields.applicable_accessibilities = *
dotnet_naming_symbols.const_fields.required_modifiers = const

dotnet_naming_rule.private_static_fields_s.severity = error
dotnet_naming_rule.private_static_fields_s.symbols = private_static_fields
dotnet_naming_rule.private_static_fields_s.style = s_camel
dotnet_naming_symbols.private_static_fields.applicable_kinds = field
dotnet_naming_symbols.private_static_fields.applicable_accessibilities = private
dotnet_naming_symbols.private_static_fields.required_modifiers = static

dotnet_naming_rule.private_fields_underscore.severity = error
dotnet_naming_rule.private_fields_underscore.symbols = private_fields
dotnet_naming_rule.private_fields_underscore.style = underscore_camel
dotnet_naming_symbols.private_fields.applicable_kinds = field
dotnet_naming_symbols.private_fields.applicable_accessibilities = private

# EF Core scaffolds Migrations/*.cs and the model snapshot (PRP 05). Present now so PRP 05 does not fight warnaserror.
[**/Migrations/*.cs]
generated_code = true
dotnet_analyzer_diagnostic.severity = none
dotnet_diagnostic.IDE0055.severity = none
```
There is deliberately no PascalCase rule for methods: `pascal_case` would reject the house test names
(`Method_Condition_Expectation`, PRP 22). Method/type casing is left to review and CA1707 (src only).

### `.gitignore` appendix (after `dotnet new gitignore`)
```gitignore

# NetworkTester
/artifacts/
*.db
*.db-shm
*.db-wal
spike-results/
```
A developer's own run creates `data\` under `bin\` or `artifacts\`, both already ignored. Do **not** add a
`data/` pattern: with `core.ignorecase` it would also hide any `Data/` source folder.

### `.gitattributes` (inert until someone runs `git init`)
```gitattributes
* text=auto eol=crlf
*.bin binary
*.png binary
*.csv -text
```
`*.csv -text`: CSV golden files (PRP 19) are compared byte for byte, CRLF included (PRP 22 golden rules).

### Project files

`src/NetworkTester.Domain/NetworkTester.Domain.csproj` — deliberately no `ItemGroup` (the banned-API
analyzer arrives through Directory.Build.props and is an analyzer, not a reference):
```xml
<Project Sdk="Microsoft.NET.Sdk">

  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <RootNamespace>NetworkTester.Domain</RootNamespace>
  </PropertyGroup>

</Project>
```

`src/NetworkTester.Protocol/NetworkTester.Protocol.csproj`:
```xml
<Project Sdk="Microsoft.NET.Sdk">

  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <RootNamespace>NetworkTester.Protocol</RootNamespace>
  </PropertyGroup>

  <ItemGroup>
    <ProjectReference Include="..\NetworkTester.Domain\NetworkTester.Domain.csproj" />
  </ItemGroup>

</Project>
```

`src/NetworkTester.Engine/NetworkTester.Engine.csproj`:
```xml
<Project Sdk="Microsoft.NET.Sdk">

  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <RootNamespace>NetworkTester.Engine</RootNamespace>
  </PropertyGroup>

  <ItemGroup>
    <PackageReference Include="Microsoft.Extensions.DependencyInjection.Abstractions" />
    <PackageReference Include="Microsoft.Extensions.Hosting.Abstractions" />
    <PackageReference Include="Microsoft.Extensions.Logging.Abstractions" />
    <PackageReference Include="Microsoft.Extensions.Options" />
  </ItemGroup>

  <ItemGroup>
    <ProjectReference Include="..\NetworkTester.Protocol\NetworkTester.Protocol.csproj" />
    <ProjectReference Include="..\NetworkTester.Domain\NetworkTester.Domain.csproj" />
  </ItemGroup>

  <ItemGroup>
    <InternalsVisibleTo Include="NetworkTester.Engine.Tests" />
  </ItemGroup>

</Project>
```
**Never** add `UseWPF`, `Microsoft.EntityFrameworkCore*`, or a `-windows` TFM here (`ArchitectureTests`).

`src/NetworkTester.Platform.Windows/NetworkTester.Platform.Windows.csproj`:
```xml
<Project Sdk="Microsoft.NET.Sdk">

  <PropertyGroup>
    <TargetFramework>net10.0-windows</TargetFramework>
    <RootNamespace>NetworkTester.Platform.Windows</RootNamespace>
    <!-- [LibraryImport] source-generated P/Invoke needs it (PRPs 07, 09-14, 20). -->
    <AllowUnsafeBlocks>true</AllowUnsafeBlocks>
  </PropertyGroup>

  <ItemGroup>
    <PackageReference Include="Microsoft.Extensions.DependencyInjection.Abstractions" />
    <PackageReference Include="Microsoft.Extensions.Logging.Abstractions" />
    <!-- PRP 07 adds System.Security.Cryptography.ProtectedData; PRPs 13/20 add System.Management. -->
  </ItemGroup>

  <ItemGroup>
    <ProjectReference Include="..\NetworkTester.Engine\NetworkTester.Engine.csproj" />
  </ItemGroup>

  <ItemGroup>
    <InternalsVisibleTo Include="NetworkTester.Engine.Tests" />
  </ItemGroup>

</Project>
```

`src/NetworkTester.Storage/NetworkTester.Storage.csproj`:
```xml
<Project Sdk="Microsoft.NET.Sdk">

  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <RootNamespace>NetworkTester.Storage</RootNamespace>
  </PropertyGroup>

  <ItemGroup>
    <PackageReference Include="Microsoft.Extensions.DependencyInjection.Abstractions" />
    <PackageReference Include="Microsoft.Extensions.Logging.Abstractions" />
    <!-- PRP 05 adds Microsoft.EntityFrameworkCore.Sqlite here. -->
  </ItemGroup>

  <ItemGroup>
    <ProjectReference Include="..\NetworkTester.Engine\NetworkTester.Engine.csproj" />
    <ProjectReference Include="..\NetworkTester.Domain\NetworkTester.Domain.csproj" />
  </ItemGroup>

  <ItemGroup>
    <InternalsVisibleTo Include="NetworkTester.Storage.Tests" />
  </ItemGroup>

</Project>
```

`src/NetworkTester.App/NetworkTester.App.csproj`:
```xml
<Project Sdk="Microsoft.NET.Sdk">

  <PropertyGroup>
    <OutputType>WinExe</OutputType>
    <TargetFramework>net10.0-windows</TargetFramework>
    <UseWPF>true</UseWPF>
    <RootNamespace>NetworkTester.App</RootNamespace>
    <AssemblyName>NetworkTester</AssemblyName>
    <AssemblyTitle>Network Tester</AssemblyTitle>
    <ApplicationManifest>app.manifest</ApplicationManifest>
  </PropertyGroup>

  <ItemGroup>
    <PackageReference Include="CommunityToolkit.Mvvm" />
    <PackageReference Include="Microsoft.Extensions.Hosting" />
    <!-- PRP 05 adds Microsoft.EntityFrameworkCore.Design (PrivateAssets=all); PRP 18 adds ScottPlot.WPF. -->
  </ItemGroup>

  <ItemGroup>
    <ProjectReference Include="..\NetworkTester.Domain\NetworkTester.Domain.csproj" />
    <ProjectReference Include="..\NetworkTester.Protocol\NetworkTester.Protocol.csproj" />
    <ProjectReference Include="..\NetworkTester.Engine\NetworkTester.Engine.csproj" />
    <ProjectReference Include="..\NetworkTester.Platform.Windows\NetworkTester.Platform.Windows.csproj" />
    <ProjectReference Include="..\NetworkTester.Storage\NetworkTester.Storage.csproj" />
  </ItemGroup>

  <ItemGroup>
    <InternalsVisibleTo Include="NetworkTester.App.Tests" />
  </ItemGroup>

</Project>
```

`spike/NetworkTester.Spike/NetworkTester.Spike.csproj` — references **no** `src` project and is referenced by
nothing; it is outside `/src/`, so the banned-API list does not apply (PRP 01 deliberately touches
`%AppData%\Microsoft\Crypto`, the firewall and `%TEMP%` comparisons):
```xml
<Project Sdk="Microsoft.NET.Sdk">

  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>net10.0-windows</TargetFramework>
    <!-- A real window is needed to prove timing with the window minimised (PRP 01). -->
    <UseWPF>true</UseWPF>
    <AllowUnsafeBlocks>true</AllowUnsafeBlocks>
    <RootNamespace>NetworkTester.Spike</RootNamespace>
    <IsPublishable>true</IsPublishable>
  </PropertyGroup>

</Project>
```

`tests/NetworkTester.Domain.Tests/NetworkTester.Domain.Tests.csproj` (template for all five):
```xml
<Project Sdk="Microsoft.NET.Sdk">

  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <RootNamespace>NetworkTester.Domain.Tests</RootNamespace>
  </PropertyGroup>

  <ItemGroup>
    <PackageReference Include="coverlet.collector" />
    <PackageReference Include="FluentAssertions" />
    <PackageReference Include="Microsoft.NET.Test.Sdk" />
    <PackageReference Include="xunit" />
    <PackageReference Include="xunit.runner.visualstudio" />
  </ItemGroup>

  <ItemGroup>
    <ProjectReference Include="..\..\src\NetworkTester.Domain\NetworkTester.Domain.csproj" />
  </ItemGroup>

  <ItemGroup>
    <Using Include="Xunit" />
    <Using Include="FluentAssertions" />
  </ItemGroup>

</Project>
```
Substitutions:
- **Protocol.Tests** — reference `src/NetworkTester.Protocol`. `net10.0`.
- **Engine.Tests** — `net10.0-windows`; reference `src/NetworkTester.Engine` **and**
  `src/NetworkTester.Platform.Windows` (Windows implementations are tested here, CLAUDE.md layout); add
  `<PackageReference Include="Microsoft.Extensions.TimeProvider.Testing" />` and
  `<PackageReference Include="Microsoft.Extensions.DependencyInjection" />`.
- **Storage.Tests** — reference `src/NetworkTester.Storage`; add `Microsoft.Extensions.DependencyInjection`.
  `net10.0`.
- **App.Tests** — `net10.0-windows`, `<UseWPF>true</UseWPF>`; reference `src/NetworkTester.App`; add
  `Microsoft.Extensions.DependencyInjection`, and
  `<Compile Include="..\Shared\*.cs" Link="Shared\%(Filename)%(Extension)" />` (`tests/Shared/` is not a
  project; PRP 22 links it into the other four).

### `src/NetworkTester.App/app.manifest`
```xml
<?xml version="1.0" encoding="utf-8"?>
<assembly manifestVersion="1.0" xmlns="urn:schemas-microsoft-com:asm.v1">

  <assemblyIdentity version="1.0.0.0" name="NetworkTester.app" />

  <trustInfo xmlns="urn:schemas-microsoft-com:asm.v2">
    <security>
      <requestedPrivileges xmlns="urn:schemas-microsoft-com:asm.v3">
        <!-- No admin, ever (FEATURES 2.8). Declaring it also disables file/registry virtualisation (G16). -->
        <requestedExecutionLevel level="asInvoker" uiAccess="false" />
      </requestedPrivileges>
    </security>
  </trustInfo>

  <compatibility xmlns="urn:schemas-microsoft-com:compatibility.v1">
    <application>
      <!-- Windows 10 / 11 / Server 2016+ -->
      <supportedOS Id="{8e0f7a12-bfb3-4fe8-b9a5-48fd50a15a9a}" />
    </application>
  </compatibility>

  <application xmlns="urn:schemas-microsoft-com:asm.v3">
    <windowsSettings>
      <dpiAware xmlns="http://schemas.microsoft.com/SMI/2005/WindowsSettings">true/pm</dpiAware>
      <dpiAwareness xmlns="http://schemas.microsoft.com/SMI/2016/WindowsSettings">PerMonitorV2</dpiAwareness>
    </windowsSettings>
  </application>

</assembly>
```
The `assemblyIdentity version` is a manifest formality, not the product version; leave it.

### `src/NetworkTester.App/AssemblyInfo.cs` (G8)
```csharp
using System.Windows;

[assembly: ThemeInfo(ResourceDictionaryLocation.None, ResourceDictionaryLocation.SourceAssembly)]
```

### `src/NetworkTester.App/App.xaml`
```xml
<Application x:Class="NetworkTester.App.App"
             xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
             xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
  <Application.Resources>
    <!-- ANCHOR PRP-15: merge Theme/Tokens.xaml, Theme/Typography.xaml, Theme/Controls.xaml, Shell/ViewTemplates.xaml. -->
  </Application.Resources>
</Application>
```
No `StartupUri`: the window comes from DI.

### `src/NetworkTester.App/App.xaml.cs`
```csharp
using System.Windows;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using NetworkTester.App.Composition;
using NetworkTester.App.Shell;

namespace NetworkTester.App;

/// <summary>Composition root. PRP 15 completes the startup order of ui-conventions U-2.</summary>
public partial class App : Application
{
    private static readonly TimeSpan s_stopTimeout = TimeSpan.FromSeconds(2);
    private IHost? _host;

    /// <summary>
    /// An EMPTY host: no appsettings.json, no environment configuration, no Console/Debug/EventLog logging
    /// providers (G12). Everything the app needs comes from data\networktester.db (FEATURES 2.8 Config).
    /// </summary>
    internal static HostApplicationBuilder CreateHostBuilder()
    {
        var builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings
        {
            ApplicationName = "NetworkTester",
            ContentRootPath = AppContext.BaseDirectory,
        });

        // ANCHOR PRP-05: builder.Logging.AddProvider(DbLoggerProvider) once the database is open.
        builder.Services.AddNetworkTesterApp();
        return builder;
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // ANCHOR PRP-15: U-2 steps 1-3 (SingleInstanceGuard, AppPaths + IPortableLocationCheck,
        // open/migrate the database) run here, BEFORE the host is built.
        _host = CreateHostBuilder().Build();
        _host.Start();

        var window = _host.Services.GetRequiredService<MainWindow>();
        window.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        // ANCHOR PRP-15: the close prompt (U-13) calls IEngineHost.StopAsync(AppClosing) before this point.
        if (_host is not null)
        {
            _host.StopAsync(s_stopTimeout).GetAwaiter().GetResult();
            _host.Dispose();
        }

        base.OnExit(e);
    }
}
```
`OnExit` blocks the UI thread on `StopAsync`; that is safe only while hosted services never post back to the
UI thread. PRP 08 must use `ConfigureAwait(false)` throughout Engine for this reason (it is noted in its
Context); PRP 15 moves the real stop into the close flow.

### `src/NetworkTester.App/Composition/AppServiceCollectionExtensions.cs`
```csharp
using Microsoft.Extensions.DependencyInjection;
using NetworkTester.App.Shell;

namespace NetworkTester.App.Composition;

/// <summary>The ONE place that names concrete Storage and Platform.Windows types (CLAUDE.md § Solution layout).</summary>
public static class AppServiceCollectionExtensions
{
    public static IServiceCollection AddNetworkTesterApp(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        // ANCHOR PRP-05: services.AddNetworkTesterStorage();
        // ANCHOR PRP-05: services.AddNetworkTesterWindowsPlatform();
        // ANCHOR PRP-08: services.AddNetworkTesterEngine();

        services.AddSingleton<ShellViewModel>();
        services.AddSingleton<MainWindow>();
        return services;
    }
}
```

### `src/NetworkTester.App/Shell/ShellViewModel.cs`
```csharp
using CommunityToolkit.Mvvm.ComponentModel;

namespace NetworkTester.App.Shell;

/// <summary>Placeholder shell state. PRP 15 replaces the body (tabs, status strip, modal host).</summary>
public sealed partial class ShellViewModel : ObservableObject
{
    public ShellViewModel()
    {
        Title = "Network Tester";
    }

    [ObservableProperty]
    public partial string Title { get; set; }
}
```

### `src/NetworkTester.App/Shell/MainWindow.xaml`
```xml
<Window x:Class="NetworkTester.App.Shell.MainWindow"
        xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
        xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
        xmlns:d="http://schemas.microsoft.com/expression/blend/2008"
        xmlns:mc="http://schemas.openxmlformats.org/markup-compatibility/2006"
        xmlns:shell="clr-namespace:NetworkTester.App.Shell"
        mc:Ignorable="d"
        d:DataContext="{d:DesignInstance Type=shell:ShellViewModel}"
        Title="{Binding Title}"
        Width="1280" Height="800" MinWidth="1024" MinHeight="680"
        WindowStartupLocation="CenterScreen">
  <Grid />
</Window>
```
The `d:DataContext` is required from day one: PRP 22's `Xaml_EveryBindingPath_ExistsOnItsViewModel`
resolves `{Binding Title}` against it. The literal sizes move to tokens in PRP 15.

### `src/NetworkTester.App/Shell/MainWindow.xaml.cs`
```csharp
using System.Windows;

namespace NetworkTester.App.Shell;

public partial class MainWindow : Window
{
    public MainWindow(ShellViewModel viewModel)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        InitializeComponent();
        DataContext = viewModel;
    }
}
```

### `tests/Shared/RepositoryRootLocator.cs`
```csharp
using System.IO;

namespace NetworkTester.Tests.Shared;

/// <summary>Finds the folder holding NetworkTester.sln by walking up from the test binaries. PRP 22 links it into every test project.</summary>
internal static class RepositoryRootLocator
{
    public static string Path { get; } = Find();

    private static string Find()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(System.IO.Path.Combine(dir.FullName, "NetworkTester.sln")))
            {
                return dir.FullName;
            }
        }

        throw new InvalidOperationException("NetworkTester.sln not found above " + AppContext.BaseDirectory);
    }
}
```

### Pseudocode — `ArchitectureTests`
```csharp
// Metadata half (negative only — G10). Load by name: every src assembly is in App.Tests' output.
static readonly string[] s_wpf = ["PresentationFramework", "PresentationCore", "WindowsBase", "System.Xaml"];
static AssemblyName[] RefsOf(string name) => Assembly.Load(new AssemblyName(name)).GetReferencedAssemblies();

Domain:   every ref name starts with "System" or equals "netstandard"; none starts with "NetworkTester." or "Microsoft.".
Protocol: no ref named NetworkTester.{Engine,Storage,Platform.Windows,App}.
Engine:   no ref in s_wpf; none starts with "Microsoft.EntityFrameworkCore"; none equals "Microsoft.Win32.Registry";
          none named NetworkTester.{Storage,Platform.Windows,App}.
Storage:  none named NetworkTester.{Platform.Windows,App}; none in s_wpf.
Platform.Windows: none named NetworkTester.{Storage,App}; none in s_wpf.

// Project-file half (positive AND negative, immune to elision). Parse each csproj with XDocument.
ProjectReference file names per project must EQUAL:
  Domain → {}            Protocol → {Domain}              Engine → {Protocol, Domain}
  Platform.Windows → {Engine}     Storage → {Engine, Domain}
  App → {Domain, Protocol, Engine, Platform.Windows, Storage}
Engine csproj: TargetFramework == "net10.0"; no UseWPF; no PackageReference starting "Microsoft.EntityFrameworkCore".
Domain csproj: no PackageReference, no ProjectReference.
No csproj anywhere under src/, spike/, tests/ has a PackageReference with a Version attribute (NU1008 guard).
No csproj references spike/NetworkTester.Spike.
```

### Integration points
| Concern | Change |
| --- | --- |
| DI | `AddNetworkTesterApp()` registers `ShellViewModel` + `MainWindow` as Singletons; anchors for 05/08 |
| Host | `App.CreateHostBuilder()` → `Host.CreateEmptyApplicationBuilder` (no default providers, G12) |
| Logging | none yet (no providers ⇒ logs go nowhere); PRP 05 adds `DbLoggerProvider` |
| Migrations | none (PRP 05: `dotnet ef migrations add InitialCreate -p src/NetworkTester.Storage -s src/NetworkTester.App`) |
| Resources | none (PRP 15 merges Theme dictionaries into `App.xaml`) |
| Banned APIs | `BannedSymbols.txt` via Directory.Build.props for `src/**` |

## 6. Validation loop

### Level 1 — build & style
```bash
dotnet format NetworkTester.sln            # fix mode, ONCE, first time only (G4)
dotnet build NetworkTester.sln -warnaserror
dotnet format NetworkTester.sln --verify-no-changes
```

### Level 2 — unit tests
Conforms to PRP 22 (naming, FluentAssertions 7.2.2, `-c Release`).

| Test | Asserts |
| --- | --- |
| `ArchitectureTests.Domain_ReferencesNoProjectOrPackage` | Metadata refs of `typeof(AssemblyMarker).Assembly` are BCL only. |
| `ArchitectureTests.Protocol_DoesNotReferenceEngineStoragePlatformOrApp` | Negative metadata check. |
| `ArchitectureTests.Engine_HasNoWpfEfCoreOrRegistryReference` | No `PresentationFramework`/`PresentationCore`/`WindowsBase`/`System.Xaml`, no `Microsoft.EntityFrameworkCore*`, no `Microsoft.Win32.Registry`. |
| `ArchitectureTests.Engine_DoesNotReferenceStoragePlatformOrApp` | Negative metadata check. |
| `ArchitectureTests.StorageAndPlatform_DoNotReferenceEachOtherOrApp` | Negative metadata check, both ways. |
| `ArchitectureTests.ProjectReferences_MatchLockedDirection` | `.csproj` `ProjectReference` sets equal the table in §5 exactly. |
| `ArchitectureTests.EngineProject_IsPlainNet10WithoutWpfOrEfPackages` | TFM `net10.0`, no `UseWPF`, no EF package. |
| `ArchitectureTests.NoProjectFile_HasPackageVersionAttribute` | Central package management holds (NU1008 guard). |
| `ArchitectureTests.NoProject_ReferencesTheSpike` | The spike is never referenced. |
| `ArchitectureTests.Spike_ReferencesNoSourceProject` | The Spike's `.csproj` has no `ProjectReference` (§7). |
| `CompositionTests.AddNetworkTesterApp_RegistersShellAndWindow_AsSingletons` | `ServiceDescriptor` lifetimes for `ShellViewModel` and `MainWindow` are Singleton (no window is created: no STA needed). |
| `CompositionTests.CreateHostBuilder_Default_HasNoEventLogProvider` | Built host's `IEnumerable<ILoggerProvider>` has no type whose name contains `EventLog` (G12). **Permanent.** |
| `CompositionTests.CreateHostBuilder_Default_HasNoLoggingProviders` | Zero providers today. PRP 05 changes this test to "exactly `DbLoggerProvider`" in the same piece of work. |
| `CompositionTests.CreateHostBuilder_ContentRoot_IsAppBaseDirectory` | `IHostEnvironment.ContentRootPath` == `AppContext.BaseDirectory` (no current-directory dependence). |
| `CompositionTests.ShellViewModel_Title_IsNetworkTester` | Wording. |
| `AssemblyMarkerTests.AssemblyMarker_LivesInDomainRootNamespace` | `typeof(AssemblyMarker).Namespace == "NetworkTester.Domain"`. |

```bash
dotnet test NetworkTester.sln -c Release
```
Expected: 16 passed across Domain.Tests and App.Tests; Protocol/Engine/Storage.Tests report "No test is
available" with exit 0 (G13).

### Level 3 — run it
```bash
dotnet run --project src/NetworkTester.App
```
- [x] A blank window titled "Network Tester" opens centred at 1280 × 800 (check with the window's own
      size, **not maximised**); it cannot be resized below 1024 × 680.
- [x] Closing it ends the process within 2 s (`Get-Process NetworkTester` returns nothing).
- [x] `bin\Debug\net10.0-windows\` holds `NetworkTester.exe`; its Properties → Details → File description
      reads "Network Tester" (G17).
- [x] No `data\` folder anywhere, no `%LocalAppData%\NetworkTester*`, no new Application-log event from the
      app (§5 task 13).
- [x] Task 12's banned-API probe produced `RS0030` and was deleted.

## 7. Anti-patterns

- ❌ Don't create `NetworkTester.slnx` or let `dotnet new sln` choose the format (G1).
- ❌ Don't use `Host.CreateApplicationBuilder()` / `CreateDefaultBuilder()` — they bring the EventLog
  provider and `appsettings.json` (G12). There are no config files in this app (FEATURES 2.8 Config).
- ❌ Don't add `NoWarn` for CA1848, CA1873, CA1416 or CA1822 — fix the code (G6, G15).
- ❌ Don't add a `Version=` to any `PackageReference`, and don't take FluentAssertions 8.x or `xunit.v3`.
- ❌ Don't reference the Spike from anything, and don't reference `src` from the Spike.
- ❌ Don't put WPF, EF Core or `Microsoft.Win32.Registry` anywhere near Engine.
- ❌ Don't add placeholder tests to make empty test projects "green" (G13).
- ❌ Don't create `IAppPaths`, tokens, styles, a MessageBox, or any `Features/` folder here.
- ❌ Don't change `<Version>` after this PRP — ever. And don't run `git init`.
- ❌ Don't write files with a BOM or LF line endings.

## 8. Open questions

| # | Question | Blocking? | Default if unanswered |
| --- | --- | --- | --- |
| 1 | What is the product's starting version number? | no | `1.0.0` — the SDK's own default, and what the mockups show ("Paired with Branch-05 · v1.0.0"). Written once as the visible knob; the user changes it, agents never do. |
| 2 | NuGet lock files (`RestorePackagesWithLockFile`) with locked-mode restore for the zip build? | no | **Not in the MVP.** If wanted later: also add `<RuntimeIdentifiers>win-x64</RuntimeIdentifiers>` to the App csproj, or `--locked-mode` restore of the `-r win-x64` publish fails (NU1004). |
| 3 | Should `Microsoft.NET.Test.Sdk` move to 18.x? | no | Stay on the template-blessed 17.14.1 until a PRP needs something newer. |

## Deviations

Built 2026-11-28. No contract change: `contracts.md` is untouched.

- **Pins:** every pin in `Directory.Packages.props` resolved as written (restore clean, no NU1xxx); none moved.
- **Tests:** the pseudocode's "Domain csproj: no PackageReference, no ProjectReference" check lives inside
  `Domain_ReferencesNoProjectOrPackage` (its name already says it), so that check adds no test of its own.
  The metadata half of that test also asserts the reference list is non-empty,
  so it cannot pass vacuously.
- **New gotcha G18** (CA1861 in test code) added to §4 and handled.
- **Line endings:** every file this PRP created, including `NetworkTester.sln` and `.gitignore` (whose
  appended block was LF), was normalised to CRLF without BOM by script before the first `dotnet format`;
  the fix-mode `dotnet format` then changed nothing further.
- **Level 3** was checked by driving the running app with UI Automation (no screenshots): title
  "Network Tester"; window 1280 × 800 at 96 DPI, centred on the working area (offset 0, 0), state Normal;
  `TransformPattern.Resize(500, 400)` stopped at 1024 × 680; `WindowPattern.Close()` ended the process in
  140 ms; `NetworkTester.exe` FileDescription "Network Tester"; no new Application-log event, no
  `%LocalAppData%\NetworkTester*`, no `data\` folder. The `RS0030` probe in Engine failed the build as
  expected and was deleted; the build was green again afterwards. Nothing needed a second PC.
- The Spike shell (`dotnet run --project spike/NetworkTester.Spike`) prints the usage line and exits 0.
- **Review fixes:** `IsShippingProject` is now anchored to the repo root (`$(MSBuildThisFileDirectory)src\`)
  instead of matching `/src/` anywhere in the absolute path, so a clone under a folder such as `C:\src\` no
  longer bans APIs in the tests and the Spike (checked with a throwaway copy under a `src` parent). The §5
  listing shows the new condition. `ArchitectureTests.Spike_ReferencesNoSourceProject` was added for the §7
  rule "don't reference `src` from the Spike", so §6 now lists 16 tests (1 Domain.Tests + 15 App.Tests).
