---
id: 21-portable-packaging
title: Portable packaging and Remove.cmd
status: done
depends_on: [19-link-detail-activity-export, 20-settings-firewall-remove]
milestone: mvp
confidence: 7/10
---

# PRP 21 — Portable packaging and Remove.cmd

## 1. Goal

Make the MVP shippable as one portable folder (FEATURES 2.8 *Packaging*, CLAUDE.md § Portable publish).
At the end of this PRP, `pwsh scripts/package.ps1` on the development PC publishes a self-contained win-x64
**folder** (not single-file, not trimmed), adds `packaging/Remove.cmd`, and writes
`artifacts/NetworkTester-<version>-win-x64.zip` (+ a `.sha256`) without touching `<Version>`;
`packaging/Remove.cmd` self-elevates once and deletes every Windows Firewall rule whose program is the
`NetworkTester.exe` beside it — the **same rule set** PRP 20's in-app remover deletes — then verifies none
remain and needs nothing else in the folder. **Before it elevates** (so it acts as the signed-in user, even when
an administrator approves the UAC prompt with other credentials) and only when no `NetworkTester.exe` is running,
it also deletes any leftover TLS key whose name starts with `NetworkTester-` from that user's Microsoft Software
Key Storage Provider (the temporary key file in `%APPDATA%\Microsoft\Crypto\Keys` accepted by the user on
29 Nov 2026, PRP 01 §8 Q1; contracts.md `ICertificateLoader`), and says how many it removed; `scripts/verify-portable.ps1` proves on a real extract that the
app creates `data\` on first start, writes nothing outside its folder, and survives an upgrade (replace the
app files, keep `data\`) with its identity and history intact; and `docs/deploy.md` tells a site engineer
how to deploy, upgrade, hand the ports to IT and remove the app. No installer, no MSIX, no shortcut.

**Definition of done**
- [x] `pwsh scripts/package.ps1` exits 0 and produces `artifacts/NetworkTester-<Version>-win-x64.zip` whose
      single top-level folder `NetworkTester\` holds `NetworkTester.exe`, its runtime files and `Remove.cmd`
      — and **no** `data\`, `*.db`, `identity.key`, `appsettings*.json`, Spike files or XML doc files.
- [x] `<Version>` in `Directory.Build.props` is byte-identical before and after packaging (the script reads
      it with `dotnet msbuild -getProperty:Version`; it never writes it).
- [x] The published folder contains no single-file bundle and the app never extracts to `%TEMP%\.net`
      (verified by the trace in `verify-portable.ps1`).
- [x] `packaging/Remove.cmd` is ASCII, CRLF, deletes only, derives the exe path from `%~dp0`, prompts UAC
      once, verifies none remain, and works when `NetworkTester.exe` itself is absent (folder copied back).
- [x] The rule set and command in `Remove.cmd` are the ones in PRP 20's Windows remover
      (`RemoveCmd_DeleteArguments_MatchPlatformRemover` green) and in `docs/spike-report.md` § 8.
- [x] `scripts/verify-portable.ps1` passes on the dev PC: first start creates `data\networktester.db`,
      `-wal`/`-shm` and `data\identity.key` only; after close, the trace shows **no attributed app write**
      outside the extract folder (registry, `%LocalAppData%`, `%AppData%`, `%ProgramData%`, `%TEMP%`,
      Startup, Start Menu, Event Log, key stores) apart from firewall rules Windows created from its own
      prompt, which `Remove.cmd` then deletes; after a forced kill of the app, the one `NetworkTester-` key
      file left in `%APPDATA%\Microsoft\Crypto\Keys` is removed by `Remove.cmd` (and by the next start); the upgrade run keeps `identity.key` byte-identical and the
      database file's creation time unchanged.
- [x] `docs/deploy.md` exists, uses placeholders only (`HQ`, `Branch-02`, `C:\Tools\NetworkTester`,
      `10.20.0.5`), and covers build, deploy, first start, Ports to open (for IT), upgrade, remove, and what
      Windows itself records.
- [x] `PackagingScanTests` (App.Tests) green; full `dotnet test NetworkTester.sln -c Release` green.

## 2. Why

- The MVP's "done means" (FEATURES § 3) is reached at PRP 19; this PRP makes it something a site can
  receive: one zip, unzip to a writable local folder, run, no admin (FEATURES 2.8 *Packaging*).
- "No trace" is a promise the product makes to each site's IT (FEATURES 2.8 *Portable folder*, 2.7.7
  *Remove from this PC*). It has to be proven on the **published** build, because the publish mode itself
  (single-file extraction) is one of the ways to break it.
- `Remove.cmd` is the fallback when the app will not start, and the only clean-up for a folder that was
  deleted without Remove (FEATURES 2.7.7 *Pitfalls*).
- Last PRP on the critical path (PRPs/README.md). Nothing depends on it.
- Design reference: the Settings mockup's Remove line ("Remove from this PC deletes any Windows Firewall
  rules that point at this NetworkTester.exe, including ones Windows created from its own prompt (asks for
  administrator approval once). After that, deleting this folder leaves nothing behind.",
  `design/mockups/Settings.dc.html`) — `Remove.cmd` must keep that promise in words and behaviour.

## 3. Scope

**In scope**
- `scripts/package.ps1`, `packaging/Remove.cmd`, `scripts/verify-portable.ps1`, `docs/deploy.md`.
- Publish-only properties in `src/NetworkTester.App/NetworkTester.App.csproj` (no doc XML in publish).
- `tests/NetworkTester.App.Tests/Packaging/PackagingScanTests.cs` (PRP 22 stage-B row "Packaging text scans").
- Reuse of `scripts/trace-snapshot.ps1` (PRP 01) — extended only if PRP 21 needs a location it lacks.

**Explicitly out of scope** (owner in brackets)
- In-app "Remove from this PC…" flow, `IFirewallRuleRemover`, `IRemoveFromPcService`, the Settings wording
  [20]. This PRP mirrors its rule set; it does not change it.
- The "Ports to open (for IT)" sheet inside the app [20]; `docs/deploy.md` describes the hand-off only.
- Choosing or changing the version number [the user — never this PRP].
- Code signing, SmartScreen reputation, an installer, MSIX, Start-menu or desktop shortcuts, auto-update
  across the link [not in the MVP; FEATURES 2.7.10 says no auto-update, ever].
- QoS policy removal in `Remove.cmd` [Later — DSCP check, FEATURES 2.3.10]; the script leaves a comment where
  it would go.
- A Linux package [Later].

## 4. Context

### Design references
| What | Where |
| --- | --- |
| Packaging decision | `docs/FEATURES.md` 2.8 *Packaging*, *Portable folder*, *Single instance* |
| Remove from this PC / Remove.cmd behaviour and pitfalls | FEATURES 2.7.7 *Firewall detection* + *Remove from this PC* |
| Publish command and zip name | `CLAUDE.md` § Portable publish |
| "No trace" list | `CLAUDE.md` § Portability |
| Ports and their defaults | `PRPs/ai_docs/protocol.md` P-1; FEATURES Q17 |
| Data files | `PRPs/ai_docs/contracts.md` § 2 |
| Remove wording on screen | `design/mockups/Settings.dc.html` (Self-test and storage section) |
| Spike decisions (removal command, verification, prompt behaviour, OS run records) | `docs/spike-report.md` § 8, § 9 and the Proven table rows for 20/21 and 05/21 |

### Existing code to read first
| File | Why |
| --- | --- |
| `docs/spike-report.md` | **Read first.** The removal command, how "none remain" is verified, whether port rules suppress the prompt, which OS run records to ignore. A "not proven" row → record in *Deviations*. |
| `src/NetworkTester.Platform.Windows/Firewall/*` (PRP 20) | The Windows `IFirewallRuleRemover`: the exact delete arguments and matching rule this PRP copies into `Remove.cmd`. |
| `src/NetworkTester.Engine/Maintenance/RemoveFromPcService.cs` (PRP 20) | The final wording ("Nothing of Network Tester remains outside this folder. Close the app, then delete the folder.") — `Remove.cmd` prints the same facts. |
| `scripts/trace-snapshot.ps1` (PRP 01) | The before/after snapshot `verify-portable.ps1` calls. |
| `src/NetworkTester.App/NetworkTester.App.csproj` | `AssemblyName` `NetworkTester`, `AssemblyTitle` "Network Tester" (PRP 00 G17). |
| `src/NetworkTester.Engine/Hosting/AppPaths.cs` (PRP 05) | The only files the app writes: `data\networktester.db` (+ `-wal`, `-shm`), `data\identity.key`, `data\startup-error.txt`. |

### Library / API notes
- `dotnet publish … -r win-x64 --self-contained true -p:PublishSingleFile=false -p:PublishTrimmed=false`
  (CLAUDE.md, verbatim). A RID-specific restore downloads `Microsoft.NETCore.App.Runtime.win-x64` and
  `Microsoft.WindowsDesktop.App.Runtime.win-x64` once (network on the dev PC only).
- `dotnet msbuild <proj> -getProperty:Version -p:Configuration=Release` prints the evaluated `Version`
  (SDK 8+). Do **not** use `FileVersionInfo.ProductVersion`: with SourceLink/git it gains a `+<sha>` suffix.
- `[System.IO.Compression.ZipFile]::CreateFromDirectory(src, zip, [CompressionLevel]::Optimal, $true)` —
  `includeBaseDirectory = $true` gives one top-level `NetworkTester\` folder.
- `Get-FileHash -Algorithm SHA256`.
- `netsh advfirewall firewall delete rule name=all program="<path>"` (deletes matching rules in both
  directions); NetSecurity `Get-NetFirewallApplicationFilter -All [-PolicyStore ActiveStore]` →
  `Get-NetFirewallRule` for verification — **use exactly what the Spike proved** (spike report § 8).
- `fltmc` exits non-zero when not elevated (works on every Windows 10/11/Server build; no Server service
  needed, unlike `net session`).
- Self-elevation from a `.cmd`: `powershell.exe -NoProfile -NonInteractive -Command "Start-Process -FilePath
  $env:NT_SELF -ArgumentList '/elevated' -Verb RunAs"` — passing the path through an **environment variable**
  avoids every quoting problem with spaces, `&`, `'` and parentheses in the folder path.

### Known gotchas
| # | What bites | Fix |
| --- | --- | --- |
| G1 | `PublishSingleFile=true` (or `IncludeNativeLibrariesForSelfExtract`) unpacks native parts to `%TEMP%\.net\<app>\…` at first run — residue outside the folder (FEATURES 2.8). | Never set them; `AppProject_DoesNotEnableSingleFileOrTrimming` scans the csproj and Directory.Build.props; the trace watches `%TEMP%`. |
| G2 | WPF does not support trimming (`NETSDK1168`); `PublishTrimmed=true` fails the publish. | Keep `-p:PublishTrimmed=false` explicit, as CLAUDE.md does. |
| G3 | Publishing into a folder that still holds a previous publish leaves stale DLLs from removed packages; a developer who ran the exe **from** `artifacts/publish/NetworkTester` left a `data\` there that would ship their identity and database. | `package.ps1` deletes the publish folder first, refuses to continue if a `NetworkTester` process runs from it, and fails if `data\`, `*.db` or `identity.key` exists after publish. |
| G4 | `GenerateDocumentationFile=true` (PRP 00) makes referenced projects' `*.xml` doc files land in the publish folder. | `<PublishDocumentationFile>false</PublishDocumentationFile>` and `<PublishReferencesDocumentationFiles>false</PublishReferencesDocumentationFiles>` in the App csproj (verify: no `NetworkTester.*.xml` in the zip). |
| G5 | A `.cmd` saved with a **BOM** runs its first line as garbage (`'ï»¿@echo' is not recognized`); one saved with **LF** endings mis-parses labels/`goto` in cmd.exe. Non-ASCII characters (`…`, `—`, `↔`) print as mojibake in the console code page. | `Remove.cmd` is ASCII-only, CRLF; `RemoveCmd_IsAsciiWithCrlf` enforces it. Write "..." not "…". |
| G6 | `%~dp0` ends with `\`; folder paths may contain spaces, `&`, `(`, `)`, `'`. A path with `)` inside an `if (...)` block closes the block early. | Quote every use (`"%NT_EXE%"`), never expand `%NT_EXE%` inside a parenthesised block, pass it to PowerShell via the environment (`$env:NT_EXE`), use `goto` labels instead of blocks. Test with `C:\Tools\Net (Test) & Co\NetworkTester\`. |
| G7 | The elevated instance starts in `C:\Windows\System32` and its window closes at once. | Everything is relative to `%~dp0`; when started with `/elevated` it ends with `pause` so the user reads the result. |
| G8 | Declining UAC makes `Start-Process -Verb RunAs` throw; mapped network drives are invisible to the elevated token. | Catch → print "Administrator approval was not given. Nothing was removed." and exit 1. A network-share folder cannot be an app folder (PRP 05 refuses it), so the mapped-drive case only affects a mis-copied `Remove.cmd`: say so and exit 3. |
| G9 | Rules can store the program as `%SystemDrive%\Tools\…`, in a different case, or come from **Group Policy** (not deletable locally); the label text of `netsh … show rule` is **localised**. | Follow the Spike's proven matching (case-insensitive, environment variables expanded) and verification (never parse a label). Count GPO rules separately and say they are IT's ("set by IT policy"), as FEATURES 2.7.7 says for third-party firewalls. |
| G10 | `netsh` returns exit code 1 for "No rules match the specified criteria." — the same code as a real failure. | Never trust the delete's exit code; the verification count decides success. |
| G11 | Windows PowerShell 5.1 reads BOM-less UTF-8 `.ps1` files as the ANSI code page; `pwsh` 7 reads UTF-8. `package.ps1`/`verify-portable.ps1` run under `pwsh` (CLAUDE.md), but a site engineer might use 5.1. | Keep both scripts ASCII-only (`Scripts_AreAscii`). |
| G12 | PowerShell in **Constrained Language Mode** (AppLocker/WDAC at some sites) blocks most .NET method calls (`[Environment]::…`). | `Remove.cmd`'s PowerShell lines use only cmdlets, `-ieq`/`-replace` and `$env:` — no `[Type]::Method()`. Verify on a CLM session if the Spike had one; otherwise record as unverified. |
| G13 | A zip copied from e-mail, Teams or a browser carries **Mark of the Web**; extracted files inherit it and SmartScreen warns on the unsigned exe ("Windows protected your PC"). | `docs/deploy.md`: unblock the zip (Properties → Unblock, or `Unblock-File`) **before** extracting. Signing is out of scope (§8 Q2). |
| G14 | The first listen on a LAN address shows the Windows Defender Firewall prompt, and the answer (Allow, or Cancel) creates rules for the exe — on the **dev PC** during `verify-portable.ps1` too. | Expected: the verify script ends by running the extracted `Remove.cmd` (one UAC, by the user) and the trace then confirms the rules are gone. This doubles as the end-to-end test of `Remove.cmd`. |
| G15 | Windows records that any exe ran (Prefetch, AppCompat/BAM, MuiCache, UserAssist, SRUM) — outside the app's control. | Listed by `trace-snapshot.ps1` as "OS run records", not failures (spike report § 9). `docs/deploy.md` states it plainly. |
| G16 | A crash during the smoke run writes `.NET Runtime` / `Application Error` events and possibly a WER report in `%ProgramData%\Microsoft\Windows\WER`. | Treated as a **failure** of the smoke run (it means the app crashed), not as residue to ignore. |
| G17 | Replacing "the app files" by extracting the new zip over the old folder leaves files the new build no longer ships. Harmless for .NET (deps.json decides what loads) but untidy. | `docs/deploy.md` upgrade: close the app, delete everything in the folder **except `data\`**, then extract. `verify-portable.ps1` does exactly that. |
| G18 | FAT32 drives cannot hold a database over 4 GB (the disk budget is 5 GB, FEATURES 2.5). | `docs/deploy.md` says NTFS or exFAT for USB use, citing the spike report. |
| G19 | Same version, rebuilt: the zip name repeats. | Overwrite the zip and its `.sha256`, print a one-line note "artifacts/… already existed and was replaced"; never invent a suffix or bump the version. |

```
# Verify in Spike / on site (do not assume):
#   - the exact delete + verify commands (spike report § 8) and their behaviour with %SystemDrive% paths and GPO rules
#   - Remove.cmd under Constrained Language Mode (G12)
#   - endpoint-protection products' reaction to a self-elevating .cmd (record which product, if any, blocked it)
```

## 5. Implementation blueprint

### Data model / contracts
No C# types. One shared constant is cross-checked by a test:

```csharp
// Owned by PRP 20: NetworkTester.Platform.Windows.Firewall.NetshFirewallRuleRemover.DeleteRuleArgumentsFormat
// (contracts § 5.1). This PRP only READS it in a test.
public const string DeleteRuleArgumentsFormat = "advfirewall firewall delete rule name=all program=\"{0}\"";
```

### The rule set (identical in `Remove.cmd` and PRP 20's remover)
**RS-1.** Delete every **local** Windows Defender Firewall rule (all profiles, both directions, any action,
including the Allow/Block rules Windows creates from its first-listen prompt, whoever created them) whose
program path — environment variables expanded, compared case-insensitively — equals the full path of the
`NetworkTester.exe` in this folder. **RS-2.** Never add, enable, disable or modify any rule. **RS-3.** Rules
from Group Policy are counted and reported, never touched. **RS-4.** Success = after the delete, a fresh
non-elevated query finds **zero** local rules for that path. **RS-5.** Nothing else on the PC is touched
(QoS policies join here only when the DSCP check exists, Later).

### `packaging/Remove.cmd` (ASCII, CRLF; adjust the two commands to the Spike's proven ones)
```bat
@echo off
rem Network Tester - Remove.cmd
rem Deletes every Windows Firewall rule whose program is the NetworkTester.exe in this folder.
rem It never adds or changes a rule and touches nothing else. Needs administrator approval once.
setlocal EnableExtensions DisableDelayedExpansion
set "NT_EXE=%~dp0NetworkTester.exe"
set "NT_SELF=%~f0"
set "NT_ELEVATED=%~1"

fltmc >nul 2>&1
if errorlevel 1 goto elevate

echo Network Tester - removing Windows Firewall rules for:
echo   "%NT_EXE%"
if not exist "%NT_EXE%" echo   NetworkTester.exe is not in this folder - rules that point at this path are still removed.

rem RS-1: delete by program path (both directions, all profiles). Exit code is not trusted (netsh returns 1 for "no match").
netsh advfirewall firewall delete rule name=all program="%NT_EXE%" >nul 2>&1

rem RS-4: count what remains, locally and from Group Policy, without parsing localised text.
powershell.exe -NoProfile -NonInteractive -Command "$p=$env:NT_EXE; $m=@(Get-NetFirewallApplicationFilter -All | Where-Object { ($_.Program -replace '^%%SystemDrive%%', $env:SystemDrive) -ieq $p }); exit $m.Count"
set "NT_LEFT=%errorlevel%"
powershell.exe -NoProfile -NonInteractive -Command "$p=$env:NT_EXE; $m=@(Get-NetFirewallApplicationFilter -PolicyStore ActiveStore | Where-Object { ($_.Program -replace '^%%SystemDrive%%', $env:SystemDrive) -ieq $p } | Get-NetFirewallRule | Where-Object { $_.PolicyStoreSourceType -eq 'GroupPolicy' }); exit $m.Count"
set "NT_GPO=%errorlevel%"

if not "%NT_LEFT%"=="0" goto left
echo Done. No Windows Firewall rule for this NetworkTester.exe remains.
if not "%NT_GPO%"=="0" echo %NT_GPO% rules for it come from IT policy (Group Policy); they are IT's to remove.
echo If another firewall product manages this PC, Network Tester added nothing there; any entry for it in IT's policy is IT's to remove.
echo Nothing of Network Tester remains outside this folder. You can now delete the folder.
set "NT_RC=0"
goto finish

:left
echo %NT_LEFT% rules for this NetworkTester.exe could not be removed. Open Windows Defender Firewall with Advanced Security to remove them.
set "NT_RC=2"
goto finish

:elevate
echo Network Tester needs administrator approval once to delete its Windows Firewall rules.
powershell.exe -NoProfile -NonInteractive -Command "try { Start-Process -FilePath $env:NT_SELF -ArgumentList '/elevated' -Verb RunAs -ErrorAction Stop } catch { exit 1 }"
if errorlevel 1 goto declined
exit /b 0

:declined
echo Administrator approval was not given. Nothing was removed.
exit /b 1

:finish
rem QoS policies would be removed here once the DSCP check exists (Later, FEATURES 2.3.10).
if /i "%NT_ELEVATED%"=="/elevated" pause
exit /b %NT_RC%
```
Notes: `%%SystemDrive%%` is deliberate — cmd turns `%%` into `%`, so PowerShell receives the literal
`%SystemDrive%` that Windows stores in some rules' program paths; a single `%` would be expanded by cmd
first and the regex would never match (`RemoveCmd_SystemDriveLiteral_IsEscaped`). No echoed text uses
parentheses (G6). The PowerShell queries are read-only and work
without elevation (spike report § 8); if the Spike proved COM or netsh-based verification instead, use that
and keep RS-4's meaning.

### `scripts/package.ps1` (ASCII; run with `pwsh`)
```powershell
#Requires -Version 7
[CmdletBinding()] param()
$ErrorActionPreference = 'Stop'; Set-StrictMode -Version Latest
$root    = Split-Path -Parent $PSScriptRoot                                  # scripts\.. = repository root (derived, never hard-coded)
$proj    = Join-Path $root 'src/NetworkTester.App/NetworkTester.App.csproj'
$publish = Join-Path $root 'artifacts/publish/NetworkTester'
$removeCmd = Join-Path $root 'packaging/Remove.cmd'

# G3: nothing may run from the publish folder; start clean.
Get-Process NetworkTester -ErrorAction SilentlyContinue | Where-Object { $_.Path -and $_.Path.StartsWith($publish, 'OrdinalIgnoreCase') } |
    ForEach-Object { throw "NetworkTester is running from $publish. Close it first." }
if (Test-Path $publish) { Remove-Item -LiteralPath $publish -Recurse -Force }

$versionBefore = (Get-FileHash (Join-Path $root 'Directory.Build.props')).Hash
dotnet publish $proj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=false -p:PublishTrimmed=false -o $publish
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed ($LASTEXITCODE)" }
$version = (dotnet msbuild $proj -getProperty:Version -p:Configuration=Release).Trim()
if ($version -notmatch '^\d+\.\d+\.\d+([-+].+)?$') { throw "Unexpected Version '$version'" }

Copy-Item -LiteralPath $removeCmd -Destination $publish

# Content checks (fail loudly, never fix silently).
$must    = @('NetworkTester.exe', 'NetworkTester.dll', 'NetworkTester.runtimeconfig.json', 'Remove.cmd')
$mustNot = @('data', '*.db', '*.db-wal', '*.db-shm', 'identity.key', 'startup-error.txt', 'appsettings*.json', 'NetworkTester.Spike*', 'NetworkTester.*.xml')
...assert each $must exists, each $mustNot pattern has no match (Get-ChildItem -Recurse -Filter)...
...assert the runtimeconfig has no "includedFrameworks" missing (self-contained) and no *.bundle / single-file host...

$zip = Join-Path $root "artifacts/NetworkTester-$version-win-x64.zip"
if (Test-Path $zip) { Remove-Item -LiteralPath $zip; Write-Host "$zip already existed and was replaced." }   # G19
Add-Type -AssemblyName System.IO.Compression.FileSystem
[System.IO.Compression.ZipFile]::CreateFromDirectory($publish, $zip, [System.IO.Compression.CompressionLevel]::Optimal, $true)
(Get-FileHash -Algorithm SHA256 $zip).Hash.ToLowerInvariant() + "  " + (Split-Path -Leaf $zip) | Set-Content -LiteralPath "$zip.sha256" -Encoding ascii

if ((Get-FileHash (Join-Path $root 'Directory.Build.props')).Hash -ne $versionBefore) { throw 'Directory.Build.props changed during packaging' }
Write-Host "Packaged $zip (version $version, $([math]::Round((Get-Item $zip).Length / 1MB)) MB)"
```

### `scripts/verify-portable.ps1` (ASCII; interactive — the user handles the firewall prompt and UAC)
```text
param([string]$Zip = newest artifacts/NetworkTester-*-win-x64.zip, [switch]$Keep)
1. $work = <repo>/artifacts/verify/<UTC yyyyMMdd-HHmmss>   (local NTFS, inside the repo's ignored artifacts — never %TEMP%)
2. trace-snapshot.ps1 -Save $work/before.json
3. Extract $Zip into $work  → $app = $work/NetworkTester ; assert no data\ yet.
4. FIRST START: Start-Process $app/NetworkTester.exe; wait (≤ 60 s, polling 500 ms) until data\networktester.db and data\identity.key exist
   and the process has a MainWindowHandle. Tell the user: "If Windows Defender Firewall asks, answer either way; Remove.cmd cleans it up."
   Assert data\ holds only: networktester.db, networktester.db-wal, networktester.db-shm, identity.key (startup-error.txt = FAIL).
5. Close: $proc.CloseMainWindow(); wait ≤ 15 s for exit (no peers ⇒ no close prompt, U-13). Exit code 0 required.
6. Record: $keyHash = SHA-256(identity.key); $dbCreated = (Get-Item db).CreationTimeUtc; $dbLength.
7. UPGRADE: delete everything in $app except data\ (G17), extract the zip again (or -UpgradeZip if given) over $app,
   start again, wait as in 4, close as in 5.
   Assert identity.key hash unchanged, db CreationTimeUtc unchanged, db length ≥ before, no startup-error.txt.
8. REMOVE: tell the user to approve UAC; run $app/Remove.cmd (cmd /c, wait). Exit code 0 required.
9. trace-snapshot.ps1 -Compare $work/before.json -Program $app/NetworkTester.exe -Out $work/diff.json
   FAIL on any ATTRIBUTED add/change outside $work (registry, %LOCALAPPDATA%, %APPDATA%, %PROGRAMDATA%, %TEMP% incl. %TEMP%\.net,
   Startup, Start Menu, Run keys, key stores, Event Log entries naming the program, firewall rules for $app\NetworkTester.exe).
   Print "OS run records (not app residue)" separately (G15). Any .NET Runtime / Application Error event in the window = FAIL (G16).
10. Print PASS/FAIL per step; delete $work unless -Keep or a step failed.
```

### Task list — in order
1. **READ** `docs/spike-report.md` § 8–9 and the Proven table; read PRP 20's `NetshFirewallRuleRemover` (and whether the Spike selected PRP 07's CNG-key fallback). Write any
   "not proven" item into *Deviations* before going on.
2. **MODIFY** `src/NetworkTester.App/NetworkTester.App.csproj` — add to its `PropertyGroup`:
   `<PublishDocumentationFile>false</PublishDocumentationFile>` and
   `<PublishReferencesDocumentationFiles>false</PublishReferencesDocumentationFiles>` (G4). Nothing else —
   in particular **no** `<Version>`, no `RuntimeIdentifier`, no `SelfContained` (the command owns them).
3. **CREATE** `packaging/Remove.cmd` (ASCII, CRLF — write it with a CRLF-aware tool and check with
   `file packaging/Remove.cmd` or a hex dump). **CONDITIONAL** — only if `docs/spike-report.md` selects PRP 07's
   CNG-key fallback (07 G1): add the step that deletes this user's key containers named `NetworkTester-*` (and nothing
   else) under `%APPDATA%\Microsoft\Crypto\Keys`, matching PRP 20's `RemoveFromPcService_CngFallbackActive_DeletesNamedKey`.
4. **CREATE** `scripts/package.ps1`.
5. **MODIFY** `scripts/trace-snapshot.ps1` only if `verify-portable.ps1` needs a location PRP 01 did not
   watch (`%TEMP%\.net` must be covered; Start Menu; Run keys; `%APPDATA%\Microsoft\Crypto\Keys`, so a leftover CNG key
   from PRP 07's fallback is caught). Keep it generic.
6. **CREATE** `scripts/verify-portable.ps1`.
7. **CREATE** `tests/NetworkTester.App.Tests/Packaging/PackagingScanTests.cs` (§6) and tick PRP 22's stage-B
   row "Packaging text scans".
8. **CREATE** `docs/deploy.md` (outline below).
9. **RUN** §6 Levels 1–3.

### `docs/deploy.md` outline (short; placeholders only)
```markdown
# Deploying Network Tester
## What you get            one zip, NetworkTester-<version>-win-x64.zip (+ .sha256); one folder inside; no installer
## Build it (development PC)   pwsh scripts/package.ps1 ; the version is whatever Directory.Build.props says
## Deploy to a site PC     check the hash; unblock the zip (G13); extract to a writable LOCAL folder, e.g. C:\Tools\NetworkTester
                           (not C:\Program Files, not a network share, NTFS/exFAT if USB — FAT32 caps the database at 4 GB);
                           run NetworkTester.exe (no admin). First start creates data\ (database + identity key) beside the exe.
                           One copy per PC. Leave it open on PCs that other devices test (a closed app answers nothing).
## Ports to open (for IT)  only on devices that OTHER devices test: TCP 47200 inbound (control), TCP 47201 and UDP 47201 inbound (data),
                           for program <folder>\NetworkTester.exe; configured values are on Settings > Firewall > Ports to open.
                           A device that only starts tests needs nothing opened. Network Tester never adds or changes firewall rules.
## Upgrade                 close the app; delete everything in the folder EXCEPT data\; extract the new zip into the same folder; start.
                           Identity, pairings and history are kept. Never copy data\ to another PC or user: the key will not open there
                           and the copy becomes a new device that must be paired.
## Remove                  Settings > Remove from this PC... (one administrator approval), close, delete the folder.
                           If the app will not start: run Remove.cmd in the folder. Folder already deleted? Copy it back to the SAME path, run Remove.cmd.
## What Windows itself records   Prefetch, recently-run lists and similar OS records exist for every program you run; they are not
                           Network Tester's and are not removed. Third-party firewall entries and Group Policy rules are IT's.
```

### Integration points
| Concern | Change |
| --- | --- |
| App csproj | Two publish-only properties (task 2) |
| Scripts | `scripts/package.ps1`, `scripts/verify-portable.ps1` (new); `scripts/trace-snapshot.ps1` (PRP 01, maybe extended) |
| Packaging | `packaging/Remove.cmd` (new) |
| Docs | `docs/deploy.md` (new) |
| Tests | `PackagingScanTests` in App.Tests (PRP 22 stage B) |
| Version | **read only** |

## 6. Validation loop

### Level 1 — build & style
```bash
dotnet build NetworkTester.sln -warnaserror
dotnet format NetworkTester.sln --verify-no-changes
```

### Level 2 — tests
`tests/NetworkTester.App.Tests/Packaging/PackagingScanTests.cs` (uses PRP 22's `RepositoryRootLocator`):

| Test | Asserts |
| --- | --- |
| `RemoveCmd_IsAsciiWithCrlf` | Every byte < 0x80, no BOM, every `\n` preceded by `\r` (G5). |
| `RemoveCmd_OnlyDeletes_NeverAddsOrChangesRules` | No `add rule`, `set rule`, `set allprofiles`, `New-NetFirewallRule`, `Set-NetFirewall`, `Enable-NetFirewall`, `Disable-NetFirewall`, `Copy-NetFirewall` (case-insensitive) — RS-2. |
| `RemoveCmd_DerivesExePathFromItsOwnFolder` | Contains `%~dp0NetworkTester.exe`; no drive-letter path literal (`[A-Za-z]:\\`) and no UNC literal. |
| `RemoveCmd_SystemDriveLiteral_IsEscaped` | Every `SystemDrive` inside a PowerShell argument appears as `%%SystemDrive%%` or `$env:SystemDrive`. |
| `RemoveCmd_NeverExpandsExePathInsideParenthesisedBlock` | No `%NT_EXE%` between a `(` that opens an `if`/`for` block and its `)` (G6). |
| `RemoveCmd_UsesNoDotNetMethodCalls` | No `[` + type + `]::` in its PowerShell lines (G12). |
| `RemoveCmd_DeleteArguments_MatchPlatformRemover` | The netsh argument text in `Remove.cmd` equals `NetshFirewallRuleRemover.DeleteRuleArgumentsFormat` (PRP 20) with the path placeholder — one rule set (RS-1). Negative case: every `delete rule` line carries `program=` with `%~dp0NetworkTester.exe`; no `name=all` without `program=`, no other program path. |
| `RemoveCmd_CngFallback_DeletesOnlyNetworkTesterKeys` (only if the fallback was selected) | The key-deletion step filters on the `NetworkTester-` prefix and touches nothing else under `Crypto\Keys`. |
| `RemoveCmd_FinalMessage_MatchesInAppWording` | Prints "Nothing of Network Tester remains outside this folder." (the in-app final line, FEATURES 2.7.7), adapted for a script ("You can now delete the folder."). |
| `PackageScript_NeverWritesVersion` | `scripts/package.ps1` has no `-p:Version`, `/p:Version`, `<Version>` write, and no `Set-Content`/`Out-File` targeting `*.props`/`*.csproj`. |
| `PackageScript_UsesPortablePublishFlags` | Contains `-r win-x64`, `--self-contained true`, `-p:PublishSingleFile=false`, `-p:PublishTrimmed=false`; publishes **only** `src/NetworkTester.App/NetworkTester.App.csproj`. |
| `AppProject_DoesNotEnableSingleFileOrTrimming` | Neither the App csproj nor `Directory.Build.props` sets `PublishSingleFile`, `PublishTrimmed`, `IncludeNativeLibrariesForSelfExtract`, `IncludeAllContentForSelfExtract` to true (G1, G2). |
| `Scripts_AreAscii` | `scripts/*.ps1` and `packaging/*` are ASCII (G11). |
| `DeployDoc_UsesPlaceholdersOnly` | Every IPv4 literal in `docs/deploy.md` is in 10.0.0.0/8, 192.0.2.0/24, 198.51.100.0/24, 203.0.113.0/24 or 127.0.0.0/8; host names end in `.example.lan`/`.example`; device names are `HQ`/`Branch-NN`/`DR-Site` (CLAUDE.md § Conventions). |

```bash
dotnet test tests/NetworkTester.App.Tests/NetworkTester.App.Tests.csproj -c Release --filter "FullyQualifiedName~Packaging"
dotnet test NetworkTester.sln -c Release
```

### Level 3 — run it (on the development PC; the user approves UAC and answers the firewall prompt)
```bash
pwsh scripts/package.ps1
pwsh scripts/verify-portable.ps1
```
- [x] The zip opens to one `NetworkTester\` folder; `Remove.cmd` and `NetworkTester.exe` are at its top level.
- [x] `verify-portable.ps1` prints PASS for: first start, data\ contents, clean close, upgrade keeps identity
      and history, Remove.cmd, trace (no attributed app write outside the folder).
- [x] Run `Remove.cmd` from a copy of the folder whose path contains spaces, `&` and parentheses
      (`artifacts\verify\Net (Test) & Co\NetworkTester\`): it elevates, reports, pauses, exits 0.
- [ ] Decline the UAC prompt once: "Administrator approval was not given. Nothing was removed.", exit 1.
- [ ] Copy only `Remove.cmd` into an empty folder at the original path: it still removes rules for that path.
- [ ] Extract the zip to a FAT32/exFAT USB stick if available and start the app once (spike report § 9 is the
      reference); note the result in *Deviations* if it differs.
- [x] `Directory.Build.props` unchanged (compare its hash before/after).

## 7. Anti-patterns

- ❌ Don't change `<Version>` — read it. Don't add a version suffix to make the zip name unique.
- ❌ Don't use single-file publish, trimming or self-extraction; don't add an installer, MSIX or shortcut.
- ❌ Don't let `Remove.cmd` add, enable, disable or change any rule, or touch anything but firewall rules for its exe path.
- ❌ Don't hard-code a path anywhere (`C:\Tools\…` appears only as an example in docs); derive from `%~dp0` / `$PSScriptRoot`.
- ❌ Don't trust `netsh`'s exit code or parse localised `netsh`/`w32tm` labels.
- ❌ Don't write the verify run's working folder to `%TEMP%`; use `artifacts/verify/` (ignored).
- ❌ Don't ship anything from a developer's run (`data\`, a database, an identity key).
- ❌ Don't approve UAC or answer the firewall prompt on the user's behalf — the script asks the user.
- ❌ Don't put real site names, addresses or users in `docs/deploy.md`.
- ❌ Don't fork the rule set: `Remove.cmd` and PRP 20's remover delete the same rules (RS-1…RS-5).

## 8. Open questions

| # | Question | Blocking? | Default if unanswered |
| --- | --- | --- | --- |
| 1 | Ship `.pdb` files in the zip? | no | **Yes** (a few MB; they make a crash report readable; they are not secrets). |
| 2 | Code-sign the exe to avoid SmartScreen and endpoint-protection blocks? | no | **No** in the MVP; `docs/deploy.md` explains Unblock (G13). The user decides later. |
| 3 | `PublishReadyToRun` for faster start? | no | **No** (bigger zip, no measured need); revisit if start-up is slow on site PCs. |
| 4 | Should `verify-portable.ps1` also run a two-device smoke (pair + Quick check) between two extracts? | no | **No**: single instance per PC forbids two copies on one PC (FEATURES 2.8); the two-PC check is PRP 18/19's Level 3. |
| 5 | Remove.cmd when the folder lives on a drive whose letter changed (USB moved) — rules point at the old path. | no | Documented in `docs/deploy.md`: run Remove.cmd from the original path (drive letter) or remove the rules in Windows Defender Firewall. |

## Deviations

Built 30 Nov 2026 on the development PC (Windows 11 26300, .NET 10.0.15, SDK 10.0.404, pwsh 7.6). **Safety:** no firewall
rule was added, changed or deleted, no UAC prompt was raised, nothing ran elevated, and no key this work did not
create was deleted. `Remove.cmd` was never run in a mode that could elevate or delete a key (items 9, 10).

**Spike items not proven (task 1, `docs/spike-report.md` § 8, § 9, Proven table)**
1. *Delete rules by program path via UAC from a `.cmd`, the first-listen prompt, IT port rules vs the prompt, Windows
   Server*: **not run** in the Spike and not here (they change this PC's firewall). `Remove.cmd`'s elevated half is built
   from `remove-prototype.cmd` and PRP 20's constant, unexercised with real rules.
2. *USB (FAT32 / exFAT / NTFS), real Program Files, UNC share, mapped drive, OneDrive*: not run (no stick, no admin copy).
   `docs/deploy.md` states the FAT32 4 GB cap from the spike report.
3. *CNG-key fallback*: **selected** (strategy e′, PRP 07 Deviation 1), so the conditional step of task 3 and
   `RemoveCmd_CngFallback_DeletesOnlyNetworkTesterKeys` are built (item 6).

**Design choices**
4. **Verification uses NetSecurity, not COM.** The Spike proved COM `HNetCfg.FwPolicy2.Rules` (what PRP 20's reader uses),
   but `New-Object -ComObject` and `[Environment]::ExpandEnvironmentVariables` are not allowed under Constrained Language
   Mode (G12). `Remove.cmd` counts with `Get-NetFirewallApplicationFilter -All` (local store, RS-4) and, for Group Policy,
   `-PolicyStore ActiveStore | Get-NetFirewallRule` filtered by `PolicyStoreSourceType` — as § 5's template. Only
   `%SystemDrive%` is expanded (G9); the app's matcher also expands other variables and 8.3 names. Both queries work
   without admin here (674 filters, ~4 s). A query that fails exits 255 and is reported as "could not be read" (exit 2),
   never as zero rules: a CLM simulation showed the NetSecurity module failing to load, which the template would have
   reported as "Done".
5. **No UAC prompt when there is nothing to delete**: the non-elevated instance counts first and elevates only when a
   local rule points at the exe (as `RemoveFromPcService` skips the remover at zero). The elevated child is started as
   `cmd.exe /d /c ""<Remove.cmd>" /elevated <keys>"` (`Start-Process -Verb RunAs -Wait -PassThru`, the quote built with
   `[char]34`), not the `.cmd` itself: ShellExecute of a `.cmd` whose path holds `&` breaks cmd's quote stripping. The
   parent waits and returns the child's exit code (verify-portable needs it); the key result is passed as the second
   argument so the elevated window reports it. Exit codes: 0 done, 1 approval not given (any `Start-Process` failure,
   as G8 says; 1223 cannot be told apart reliably in Windows PowerShell 5.1), 2 something left, 3 network drive.
6. **Leftover keys** are listed and deleted with `certutil -user -csp "Microsoft Software Key Storage Provider" -key` /
   `-delkey <name>` (CLM-safe; the key files' names are hashes, so the folder cannot be filtered by name), only names
   matching `^NetworkTester-<GUID>$` (`WindowsCertificateLoader.KeyNamePrefix` + `DeviceId` "D" upper case), only when
   `Get-Process -Name NetworkTester` finds none, in the non-elevated instance before elevation. Proven on a throwaway key
   created for the purpose (created, listed, deleted, `CngKey.Exists` false).
7. **`pause` on every ending of the window the user sees** (not only `/elevated`): a double-clicked `Remove.cmd` that
   needs no elevation would otherwise close before its result can be read. Scripts run `Remove.cmd < nul`.
8. **`scripts/trace-snapshot.ps1` unchanged**: it already watches `%TEMP%` (depth 3, so `%TEMP%\.net\NetworkTester\…`),
   both Start Menu and Startup folders, HKCU Run/RunOnce and `%APPDATA%\Microsoft\Crypto\Keys` / `RSA`.
9. **`verify-portable.ps1 -NoListen`** (added; not in § 5): holds TCP 47200, TCP 47201 and UDP 47201 on 127.0.0.1 so the
   app's exclusive wildcard binds fail (checked: `AddressAlreadyInUse` for both), aborts if the app listens beyond
   loopback, runs `Remove.cmd` only while the app is open (key left to the app, no rule, so no elevation), runs a copy of
   `Remove.cmd` alone in `artifacts\verify\…\Net (Test) & Co\NetworkTester\`, and proves the kill's leftover key goes at
   the next start instead of by `Remove.cmd`. The default (interactive) mode follows § 5 step 8 and was **not run**.
10. `package.ps1` also checks `coreclr.dll`, `PresentationFramework.dll`, `e_sqlite3.dll`, `libSkiaSharp.dll`,
    `ScottPlot.WPF.dll`, `includedFrameworks` in the runtimeconfig, an apphost under 2 MB (not a bundle) and the zip's
    single top folder. § 8 defaults taken: Q1 (`.pdb` files ship), Q2 (no signing; Unblock in deploy.md), Q3 (no
    ReadyToRun), Q4 (no two-device smoke), Q5 (deploy.md: run from the original drive letter).
11. `docs/deploy.md` also names the KSP key exception and the folder dialog's ComDlg32 MRU entry (PRP 19 Deviation 12)
    under "What Windows itself records".

**Results on this PC**
12. Zip `artifacts/NetworkTester-1.0.0-win-x64.zip`, 317 files, 74.1 MB (170 MB unpacked), one `NetworkTester\` folder,
    no `data\`, `*.db`, `identity.key`, `appsettings*.json`, Spike or XML files; ScottPlot/SkiaSharp/HarfBuzz/OpenTK
    natives present; `Directory.Build.props` SHA-256 identical before and after.
13. `verify-portable.ps1 -NoListen`: 12 of 12 PASS (first start creates db, -wal, -shm, identity.key only; one KSP key
    while running, none after close; upgrade keeps identity.key byte-identical and the db creation time; kill leaves
    one key, next start removes it; both Remove.cmd runs exit 0; no `%TEMP%\.net`; no crash events). Trace: 0 attributed
    changes, 0 firewall rules, 0 events naming the program; OS run records MuiCache / UserAssist (Prefetch, BAM need admin).
14. CLM: the five PowerShell lines were run in a `ConstrainedLanguage` session (deletion swapped for listing): the
    language features pass; NetSecurity could not load in that self-restricted session (under real AppLocker/WDAC the
    signed system module is trusted). Real CLM: **not verified**.
15. **Found, not changed (other PRPs):** this user's key store already held 42 `NetworkTester-<GUID>` keys dated 29–30 Nov
    from earlier test or development runs. The real `Remove.cmd` would delete them all; it was not run, and they were left.

**Level 3 not run** (needs a person, UAC, a real rule or a USB stick): verify-portable's interactive mode, the elevated
deletion with real first-listen rules, declining UAC, `Remove.cmd` alone at the original path with rules present, an
endpoint-protection product's reaction to the self-elevating `.cmd`, USB/exFAT/FAT32.
