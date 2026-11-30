---
id: 20-settings-firewall-remove
title: Settings — This device, limits, clock, firewall detection, Remove from this PC
status: done
depends_on: [12-clock-check, 13-host-metrics-self-test, 15-app-shell-design-system, 16-first-launch-pairing-ui]
milestone: mvp
confidence: 7/10
---

# PRP 20 — Settings — This device, limits, clock, firewall detection, Remove from this PC

## 1. Goal

Build the Settings tab exactly as `design/mockups/Settings.dc.html`: six cards in a three-column grid — **This
device**, **Pairing**, **Clock**, **Limits for tests against this device**, **Firewall**, **Self-test and storage** —
with one **Save** on the tab strip. Behind it, `Engine.Maintenance` gains `ILocalDeviceSettings` (device name that
starts as the hostname and travels to peers, advertised address with an FQDN suggestion and local IPv4s, interface
picker, control/data ports checked by binding with inline "in use" / "reserved by Windows (excluded range)" and a
suggested free port, limits saved with one "Limits changed" Activity row per change), `IReachabilityService`
("Yes · Branch-02 reached ports 47200–47201 at 09:31", Check reachability through a peer that can dial this one),
`IFirewallInfo` (read-only: Security Center product, Server fallback, Public-profile hint), the read-only
**Ports to open (for IT)** sheet, and `IFirewallRuleRemover` + `IRemoveFromPcService` ("Remove from this PC…": one
UAC prompt, deletes every Windows Firewall rule whose program is this exe, verifies none remain, ends with
"Nothing of Network Tester remains outside this folder. Close the app, then delete the folder."). The app never
adds or changes a firewall rule.

**Definition of done**
- [x] The Settings tab renders the six cards with the mockup's labels, values and captions at **1280 × 800**, no card
      or the Save button clipped (`SettingsView_DefaultWindowSize_AllCardsAndSaveInsideWindow`).
- [x] Every inline field message in §5 *Field rules* is produced by `LocalDeviceSettings` and shown under its field;
      Save is disabled while any field is invalid and shows why in a hint.
- [x] A port held by another program gives "Port 47200 is in use by another program. 47202 is free." with a
      "Use 47202" link; a port in a Windows excluded range gives "Port 47200 is reserved by Windows (excluded range).
      50000 is free."; suggestions never fall inside an excluded range and actually bind.
- [x] Save persists to the Settings table and the local device row, applies without restart
      (`IEngineHost.ApplySettingsAsync`), writes one `LimitsChanged` Activity row per changed limit
      ("Heavy tests per hour 4 → 6", "Saved") and one `SettingsChanged` row for This device changes.
- [x] The Pairing card opens PRP 16's Pair device modal on the Show a code or Enter a code tab.
- [x] The Clock card shows PRP 12's status and details; Check now runs a check and updates in place.
- [x] The Firewall card shows Managed by (Security Center, or the firewall service on Windows Server), Reachable
      from the last real inbound contact, the never-adds-rules sentence, the Public hint when it applies, Check
      reachability with an inline result, and Ports to open (for IT) in a centred modal with the exe path and the
      configured ports.
- [x] Self-test and storage shows the floor, "This PC can send …", last self-test, "data\networktester.db, next to
      the app", disk used of budget, Run self-test, and the red-outline Remove from this PC… with an inline
      confirmation panel; Remove produces the exact report texts of §5 for: rules removed, none found, UAC
      cancelled, rules remaining, third-party firewall.
- [x] No code path creates, enables or modifies a firewall rule (PRP 22's `PortabilityScanTests.Code_NoFirewallRuleAdded_InShippingCode`, whose pattern list this PRP extends with `set rule`).
- [x] Remove from this PC deletes ONLY rules whose program is this exe: `FirewallRulePathMatcher_OtherExeSiblingFolderOrPrefix_DoesNotMatch`, `RemoveFromPcService_RulesForOtherPrograms_NeverPassedToRemover`.
- [x] U-14 scanning tests pass on every new XAML file; view-model tests cover every state; `dotnet build … -warnaserror`,
      `dotnet format … --verify-no-changes`, `dotnet test … -c Release` pass.

## 2. Why

- FEATURES 2.1 *First launch, and This device in Settings*: "Everything about the local device lives in Settings >
  This device", and Settings opens first when the Responder cannot start — this screen is where the operator fixes
  it. The status line "exists so that a remote engineer can confirm 'it's listening' over the phone".
- FEATURES 2.7.2: limits are set **on this device, in its own Settings** (no remote control, 2.7.11).
- FEATURES 2.7.7: the firewall is detect-only; IT gets a ports sheet; Remove from this PC is the only clean-up path
  for the rules Windows creates from its first-listen prompt — the "no trace" promise (FEATURES 2.8) depends on it.
- Consumes PRP 12 (clock), PRP 13 (self-test, floor), PRP 15 (shell, tokens, modal host), PRP 16 (Pair device modal);
  PRP 21's `Remove.cmd` reuses this PRP's exact deletion command.
- Design references: `design/mockups/Settings.dc.html` (whole screen), `FirstLaunch.dc.html` ("· Change in Settings"
  link lands here), `Activity.dc.html` ("Limits changed … Heavy tests per hour 4 → 6 … Saved").

## 3. Scope

**In scope**
- `Engine.Maintenance`: `ILocalDeviceSettings`, `LocalDeviceSettings`, `LocalDeviceEdit`, `SaveOutcome`,
  `IRemoveFromPcService`, `RemoveFromPcService`, `RemoveFromPcResult`; internal `LocalDeviceValidator`,
  `SettingsActivityText`, `PortsSheetBuilder`, `RemoveReportText`.
- `Engine.Peers`: `IReachabilityService`, `ReachabilityInfo`, `ReachabilityService` (+ the peer-side handler that
  answers a `ReachabilityRequest` by dialling back).
- Platform ports `IFirewallInfo`, `FirewallStatus`, `IFirewallRuleRemover`, `RemovalReport` + Windows
  implementations `WindowsFirewallInfo`, `NetshFirewallRuleRemover`.
- App: `Features/Settings/` — `SettingsViewModel`, section view models, `SettingsView.xaml`, section views,
  `PortsSheetViewModel` + view (modal), the inline Remove panel, toolbar Save.
- Tests: view models, engine services with fake ports, Windows smoke tests, U-14 scanning and the render test.

**Explicitly out of scope** (owner in brackets)
- Shell, tab strip, toolbar slot, status strip ("Settings › This device" link), modal host, tokens, implicit styles,
  the Settings-first start and the portable-location error panel — **PRP 15**.
- The Pair device modal itself — **PRP 16** (this PRP only opens it).
- Clock maths, SNTP, the status rules — **PRP 12**; self-test runners, floor maths — **PRP 13**.
- Disk budget, retention, `IStorageMaintenance` — **PRP 05** (read only here).
- Port binding classification and suggestion (`PortAvailability`), `ApplySettingsAsync`, peer-link recycle and
  `AddressAnnounce` — **PRP 08** (reused).
- Per-peer link speed, monitoring, allow throughput, metered, Revoke — **PRP 17** (Edit device).
- `Remove.cmd` and packaging — **PRP 21** (it copies §5's command).
- QoS policy removal — **Later** (DSCP check, FEATURES 2.3.10); there are none in the MVP.
- Address allow-lists, "May test me" — **Phase 2**.

## 4. Context

### Design references
| What | Where |
| --- | --- |
| Screen | `design/mockups/Settings.dc.html` — 3-column card grid, gap 10, padding 12; cards white, border #E0E0E0, radius 6, padding 12, heading 14 px |
| Shell rules | `PRPs/ai_docs/ui-conventions.md` U-3 (Save on the tab strip), U-4 tokens, U-5 implicit styles + `Button.DangerOutline`, U-7 modals, U-8 inline notices / danger panel / status line, U-11 MVVM, U-12 formats, U-14 tests |
| Seams | `PRPs/ai_docs/contracts.md` § 5.1 (`IFirewallInfo`, `IFirewallRuleRemover`, `ILocalSystemInfo`), § 5.2 (`ISettingsStore`, `SettingKeys`, `IStorageMaintenance`), § 5.3 (`.Maintenance`, `IReachabilityService` rows), § 7 (`SettingsViewModel` row) |
| Product | `docs/FEATURES.md` 2.1 (This device), 2.3.0 (floor), 2.3.11 (Clock), 2.5 (storage), 2.7.2 (limits), 2.7.7 (Firewall detection, Remove from this PC), 2.7.9 (Activity), 2.8 (Portable folder) |
| Spike | `docs/spike-report.md` — Security Center + Server fallback per OS build; deleting rules by program path via UAC from the app and from a `.cmd`; whether IT port rules suppress the first-listen prompt |

### Mockup text (word for word)
| Card | Text |
| --- | --- |
| This device | heading "This device"; labels "Device name (starts as this PC's name, HQ-PC01; rename if you like)" (HQ-PC01 = `ILocalSystemInfo.Hostname`), "Address other devices use (an FQDN is best)", "Answer on interface" (item "Ethernet · 10.1.2.3 · 1 Gbit/s"), "Control port (TCP)", "Data port (TCP + UDP)"; status line "Responder listening on 10.1.2.3:47200 since 08:02"; caption "Other devices can test this one only while Network Tester is open here." |
| Pairing | "Pairing is off. It opens for 10 minutes only when someone shows a code, and closes after 5 wrong tries."; status line "Listening on ports 47200–47201"; buttons "Show a code", "Enter a code"; caption "The same Pair device button is on the Devices tab." |
| Clock | status "Synced ±0.8 ms"; rows "Windows source" time.example.lan · "Last sync" 09:31 (6 min ago) · "App's own check" +0.3 ms ±0.5 ms at 09:30 · "Cross-check with peers" Consistent with 2 of 2 reachable devices; field "Time server to check against" (value "time.example.lan (from Windows)"); button "Check now" |
| Limits | heading "Limits for tests against this device"; fields "Max throughput rate" (value "Up to the link speed (100 Mbit/s if not set)"), "Max duration per direction" ("1 hour"), "Max streams" ("4"), "Heavy tests per hour" ("6"); caption "This device enforces these limits itself. Each device's link speed and Allow throughput tests are in its Edit." (§8 Q10 — differs from the mockup on purpose) |
| Firewall | rows "Managed by" Windows Defender Firewall · "Reachable" Yes · Branch-02 reached ports 47200–47201 at 09:31; caption "Network Tester never adds or changes firewall rules. If other devices cannot reach this one, send the ports list to your IT team. When a product such as Symantec Endpoint Protection manages the firewall, it is named here."; buttons "Check reachability", "Ports to open (for IT)" |
| Self-test and storage | rows "Instrument floor" RTT ±0.05 ms · scheduling p99 0.08 ms · "This PC can send" 2.3 Gbit/s (upper bound) · "Last self-test" Today 08:03 · all green · "Data" data\networktester.db, next to the app · "Disk used" 312 MB of 5 GB budget; buttons "Run self-test", "Remove from this PC…" (red outline); caption "Remove from this PC deletes any Windows Firewall rules that point at this NetworkTester.exe, including ones Windows created from its own prompt (asks for administrator approval once). After that, deleting this folder leaves nothing behind." |
| Tab strip | "Save" (the only primary on the screen) |

**Known discrepancy.** FEATURES 2.1 puts "Remove from this PC…" "at the end of Settings > This device"; the approved
mockup puts it last in **Self-test and storage**. It is last on the page either way — follow the mockup.

### Files to read first
| File | Why |
| --- | --- |
| `src/NetworkTester.App/Shell/*`, `Navigation/*`, `Dialogs/*`, `Theme/*`, `Controls/*`, `Infrastructure/IUiDispatcher.cs` (PRP 15) | Toolbar slot, `IDialogService`, `ModalViewModel<TResult>`, tokens, `Card`, `KeyValueGrid`, `InlineNotice`, `StatusDot` — reuse, never restyle |
| `src/NetworkTester.App/Features/Pairing/*` (PRP 16) | How to open the Pair device modal on a given tab |
| `src/NetworkTester.Engine/Hosting/IEngineHost.cs`, `ResponderStatus.cs`, `PortAvailability.cs` (PRP 08) | `ApplySettingsAsync`, status, bind checks |
| `src/NetworkTester.Engine/Clock/IClockCheckService.cs`, `ClockCheckDetails.cs` (PRP 12) | Clock card data and Check now |
| `src/NetworkTester.Engine/SelfTest/ISelfTestService.cs`, `SelfTestResult.cs` (PRP 13) | Floor, can-send, last run, Run self-test |
| `src/NetworkTester.Engine/Peers/PeerLinkManager.cs`, `Sessions/SessionTable.cs`, `Control/ControlListener.cs` (PRPs 07/08) | `InboundContact`, `AuthenticatedConnectionAccepted`, `RequestAsync`, `IPeerLinkMessageHandler`, the `reachability` handler from PRP 07 |
| `src/NetworkTester.Domain/Limits/DeviceLimits.cs`, `NetworkTesterDefaults.cs`, `Formatting/DisplayText.cs`, `Profiles/RunTestValidator.cs` (PRP 02) | Limit ranges, duration units, all formatting |
| `tests/NetworkTester.App.Tests/Support/` (PRP 22) | XAML scanning helpers, off-screen render helper (1280 × 800, STA) |

### Library / API notes
- `System.Management` 10.0.x (WMI; pinned by PRP 09 §8 Q5 — reuse the pin): `new ManagementObjectSearcher(@"root\SecurityCenter2",
  "SELECT displayName, productState FROM FirewallProduct")`. Absent namespace on Windows Server →
  `ManagementException` with `ManagementStatus.InvalidNamespace`.
- Windows Firewall COM (read-only, no admin): ProgID `HNetCfg.FwPolicy2` → `INetFwPolicy2.CurrentProfileTypes`
  (Domain 1, Private 2, Public 4), `FirewallEnabled[profile]`, `Rules` (enumerate `INetFwRule.Name`,
  `ApplicationName`, `Direction`). Declare the interfaces `[ComImport, InterfaceType(ComInterfaceType.InterfaceIsIDispatch)]`
  with only the members used — late-bound dispatch avoids vtable-order bugs (verify in Spike).
- Deletion: `netsh.exe advfirewall firewall delete rule name=all program="<full exe path>"`, started with
  `ProcessStartInfo { FileName = Path.Combine(Environment.SystemDirectory, "netsh.exe"), Arguments = …,
  UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden }` — one UAC prompt.
- Service state for the Server fallback: `System.ServiceProcess.ServiceController("mpssvc")` (package
  `System.ServiceProcess.ServiceController` 10.0.x, Platform.Windows only) — or read `FirewallEnabled` from COM and
  skip the package (§8 Q6).
- `System.Net.NetworkInformation.IPGlobalProperties.GetIPGlobalProperties().DomainName` for the FQDN suggestion
  (BCL, cross-platform — fine in Engine).

### Known gotchas
| # | What bites | Fix |
| --- | --- | --- |
| G1 | `root\SecurityCenter2` `FirewallProduct` lists **third-party** firewalls only; with Windows Defender Firewall alone it is usually empty (verify in Spike). | Empty result + `FirewallEnabled` true for the current profiles → "Windows Defender Firewall". A listed product whose state decodes as enabled → its `displayName`, `IsWindowsFirewall = false`. |
| G2 | `productState` is an undocumented bit field; the commonly used decode is `(state >> 12) & 0xF` = 1 → on (verify in Spike against the site builds). | Isolate the decode in one internal `ProductStateDecoder` with a table-driven test of the values the Spike recorded; unknown → treat as on (naming a product that is off is less harmful than hiding one). |
| G3 | `Process.Start` with `Verb = "runas"` throws `Win32Exception` with `NativeErrorCode == 1223` (`ERROR_CANCELLED`) when the user says No to UAC. | Map to `RemovalReport.Cancelled` → "Administrator approval was not given, so nothing was removed." Never retry automatically. |
| G4 | `UseShellExecute = true` (required for `runas`) forbids `RedirectStandardOutput`; netsh's exit code is not reliable (it returns non-zero when no rule matched). | Never trust the exit code or output: count matching rules (non-elevated COM read) **before** and **after**; the report is built from the counts. |
| G5 | Rule `ApplicationName` may be stored with environment variables (`%USERPROFILE%\…`), different case, or 8.3 short names; netsh's `program=` match may not normalise the same way (verify in Spike). | Match in the app with `Environment.ExpandEnvironmentVariables` + `Path.GetFullPath` + `StringComparison.OrdinalIgnoreCase`. Rules the app counts as matching but netsh left behind are reported by name with the "remove them in Windows Defender Firewall" text. |
| G6 | Building the netsh argument string: the exe path comes from `IAppPaths.ExecutablePath`; a path cannot contain `"` on Windows, but it can contain spaces, `&`, `%`. | No `cmd.exe` in between (no `%`/`&` interpretation); quote the path once: `program="<path>"`. Reject (and report) a path containing `"`. |
| G7 | The deletion is the **only** change the app ever makes outside its folder (Windows Firewall policy, stored by the firewall service under HKLM). | It is deletion-only, filtered by this exe's path, behind an inline confirmation and UAC. Call it out in the Activity row and the confirmation panel. If PRP 07 had to use the CNG-key fallback (its G1), delete that key here too and say so in the report. |
| G8 | Port checks race: a port free at check time can be taken before `ApplySettingsAsync` rebinds. | `SaveOutcome` carries the post-apply `ResponderStatus`; a failed rebind turns into the same inline port message with a fresh suggestion, and the saved value stays (the Responder reports the failure). |
| G9 | The current, already-bound ports read as "in use" when checked by binding. | `LocalDeviceSettings` skips the bind check when a port equals the one the Responder holds now (`ResponderStatus.Endpoint`). |
| G10 | WPF `TextBox` bound to an `int` property swallows bad input silently (binding error, old value kept). | Every numeric field is bound as **text** (`string`) and validated by `LocalDeviceValidator`; no `int` binding, no `ValidationRule`s in XAML. |
| G11 | A three-column grid of auto-height cards at 1280 × 800 is close to the content height (698 px minus padding); the inline Remove panel and long error texts push it further. | The card grid sits in a `ScrollViewer` (vertical only); the render test checks the default state fits without scrolling and that the expanded Remove panel is reachable by scrolling (bounds inside the scroll extent). |
| G12 | Settings is a Singleton screen (U-11); leaving and returning must not lose unsaved edits nor show stale engine values. | Edits live in the view model until Save (§8 Q8); engine-driven rows (status line, clock, reachability, self-test, disk) refresh on events through `IUiDispatcher` and on `LoadAsync`. |

## 5. Implementation blueprint

### Data model / contracts

```csharp
// ---------- Engine/Platform (contracts § 5.1; records one file each beside their interface) ----------
namespace NetworkTester.Engine.Platform;

public interface IFirewallInfo { Task<FirewallStatus> GetStatusAsync(CancellationToken ct); }                 // (contracts)
public interface IFirewallRuleRemover { Task<RemovalReport> RemoveRulesForProgramAsync(string exePath, CancellationToken ct); } // (contracts)
public interface IFirewallRuleReader { int CountRulesForProgram(string exePath, out IReadOnlyList<string> names); } // gap: read half, used before/after

public sealed record FirewallStatus(
    string ManagedBy,                      // "Windows Defender Firewall" | "Symantec Endpoint Protection" | "Unknown"
    bool IsWindowsFirewall,
    string Source,                         // "SecurityCenter" | "FirewallService"
    IReadOnlyList<string> ActiveProfiles,  // "Domain", "Private", "Public" — current profile types
    bool PublicProfileActive);
public sealed record RemovalReport(int FoundBefore, int RemainingAfter, IReadOnlyList<string> RemainingNames,
    bool Cancelled, bool NeededElevation, string? Error);

// ---------- Engine/Peers (contracts § 5.3, owner 20) ----------
namespace NetworkTester.Engine.Peers;

public interface IReachabilityService
{
    ReachabilityInfo Current { get; }
    event EventHandler? Changed;                         // engine thread
    Task<ReachabilityInfo> CheckAsync(CancellationToken ct);   // "Check reachability"
}
public sealed record ReachabilityInfo(
    Level Level,                                         // Green reached, Amber partial/never, Red check failed
    string Text,                                         // "Yes · Branch-02 reached ports 47200–47201 at 09:31"
    string? CheckText,                                   // last Check reachability result line, or null
    DateTimeOffset? LastContactUtc,
    bool CanCheck, string? CannotCheckReason);

// ---------- Engine/Maintenance (contracts § 5.3, owner 20) ----------
namespace NetworkTester.Engine.Maintenance;

public sealed record LocalDeviceEdit(
    string DeviceName, string AdvertisedAddress, string? InterfaceAddress,     // null = all interfaces
    string ControlPortText, string DataPortText,
    string MaxThroughputText,                                                 // "" = follow link speed
    string MaxDurationValueText, DurationUnit MaxDurationUnit,                // the unit enum RunTestInput uses (PRP 02)
    string MaxStreamsText, string HeavyTestsPerHourText,
    string TimeServerOverrideText);                                           // "" = from Windows

public sealed record SaveOutcome(
    bool Saved,
    IReadOnlyList<ValidationMessage> Errors,              // Field = nameof(LocalDeviceEdit.X); Text = exact wording below
    int? SuggestedControlPort, int? SuggestedDataPort,
    IReadOnlyList<string> ChangeLines,                    // "Heavy tests per hour 4 → 6" …
    ResponderStatus Responder);

public interface ILocalDeviceSettings
{
    Task<LocalDeviceEdit> LoadAsync(CancellationToken ct);
    IReadOnlyList<LocalAddress> Interfaces();             // ILocalSystemInfo.LocalIPv4Addresses()
    IReadOnlyList<string> AddressSuggestions();           // FQDN first (hostname + domain, when domain-joined), then local IPv4s
    IReadOnlyList<ValidationMessage> Validate(LocalDeviceEdit edit);   // pure field rules, instant (no binding)
    Task<SaveOutcome> SaveAsync(LocalDeviceEdit edit, string savedBy, CancellationToken ct);  // + port bind checks
}

public sealed record RemoveFromPcResult(bool Succeeded, bool Cancelled, Level Level, IReadOnlyList<string> Lines, bool ShowClose);
public interface IRemoveFromPcService
{
    string ConfirmationText { get; }                       // panel body, §5 texts
    Task<RemoveFromPcResult> RemoveAsync(string requestedBy, CancellationToken ct);
}
```

App (`src/NetworkTester.App/Features/Settings/`, namespace `NetworkTester.App.Features.Settings`):
`SettingsViewModel` (screen, Singleton; owns `SaveCommand`, `IsDirty`, `SaveHint`, the toolbar
contribution PRP 15 defines), `ThisDeviceSectionViewModel`, `PairingSectionViewModel`, `ClockSectionViewModel`,
`LimitsSectionViewModel`, `FirewallSectionViewModel`, `SelfTestStorageSectionViewModel`, `RemoveFromPcPanelViewModel`,
`PortsSheetViewModel` (modal, Transient, `ModalViewModel<bool>`); views `SettingsView.xaml` (+ one `UserControl` per
card: `ThisDeviceCard.xaml`, `PairingCard.xaml`, `ClockCard.xaml`, `LimitsCard.xaml`, `FirewallCard.xaml`,
`SelfTestStorageCard.xaml`), `PortsSheetView.xaml`. Every view declares `d:DataContext="{d:DesignInstance …}"`.

### Field rules (exact wording; produced by `LocalDeviceValidator` / `LocalDeviceSettings`, never in XAML)
| Field | Rule | Message |
| --- | --- | --- |
| Device name | 1–63 chars after trim, no control characters | "Enter a name of 1 to 63 characters." |
| Address | host name (RFC 1123 labels, ≤ 253) or IPv4 literal; no port, no scheme | "Enter a name such as hq.example.lan or an IPv4 address." |
| Address (hint, amber, not an error) | an IPv4 literal while a domain is known | "An FQDN such as hq-pc01.example.lan keeps working when this PC's IP address changes." |
| Control / data port | integer 1024–65535 | "Enter a port from 1024 to 65535." |
| Data port | ≠ control port | "The data port must differ from the control port." |
| Port bound by another program (Save) | `PortCheck.PortInUse` | "Port 47200 is in use by another program. 47202 is free." + link "Use 47202" |
| Port in an excluded range (Save) | `PortCheck.ExcludedRange` | "Port 47200 is reserved by Windows (excluded range). 50000 is free." + link "Use 50000" |
| Interface no longer present | `PortCheck.AddressUnavailable` | "10.1.2.3 is no longer on this PC. Choose another interface." |
| Max throughput rate | blank, or integer 1–10,000 | "Enter 1 to 10,000 Mbit/s, or leave it blank to follow each link's speed." (blank shows the placeholder "Up to the link speed (100 Mbit/s if not set)") |
| Max duration per direction | 5 s – 1 h (number + seconds/minutes/hours) | "Enter 5 seconds to 1 hour." (same as Run test, FEATURES 2.4) |
| Max streams | integer 1–16 | "Enter 1 to 16 streams." |
| Heavy tests per hour | integer 0–60 | "Enter 0 to 60. 0 refuses every heavy test." |
| Time server | blank, or host name / IPv4 | "Enter a time server name or address, or leave it blank to use Windows' server." (blank shows "<server> (from Windows)") |
| Save hint (footer of the tab strip area) | any error | "Fix the fields marked in red to save." |

Port numbers in messages are the typed ones; suggestions come from PRP 08's `PortAvailability.SuggestFree`, which
skips every range in `ILocalSystemInfo.ExcludedPortRanges()` and test-binds TCP (and UDP for the data port).

### Status lines and texts
| Where | State | Text |
| --- | --- | --- |
| This device status line (green dot) | listening | "Responder listening on 10.1.2.3:47200 since 08:02" |
| (red dot) | `PortInUse` / `ExcludedRange` / `AddressUnavailable` | "Responder not listening: port 47200 is in use by another program." / "…: port 47200 is reserved by Windows (excluded range)." / "…: 10.1.2.3 is no longer on this PC." |
| Pairing card | window Off | "Pairing is off. It opens for 10 minutes only when someone shows a code, and closes after 5 wrong tries." |
| | window Waiting/Contact/WrongTry | "Pairing is on: the code expires in 9:42." (countdown from `PairingCode.ExpiresUtc`) |
| | Responder down | status line (red) "Not listening: fix the ports in This device" |
| Firewall Reachable | contact on control + data | "Yes · Branch-02 reached ports 47200–47201 at 09:31" (Green) |
| | control only | "Partly · Branch-02 reached port 47200 at 09:31; the data port 47201 has not been reached yet" (Amber) |
| | none since start | "Not yet: no paired device has reached this one since Network Tester started" (Amber) |
| Check reachability result | all ok | "Branch-02 reached ports 47200–47201 just now." |
| | data blocked | "Branch-02 reached port 47200 but not 47201 (TCP and UDP): ask IT to open the data port." |
| | control refused / timed out | "Branch-02 could not reach port 47200: ask IT to open it, or check the line under Managed by." |
| | no peer can dial | "No paired device that can reach this one is online. Check reachability needs one." (button disabled with that tooltip) |
| Firewall Public hint (amber line) | Public profile active | "The network is Public: other devices may not reach this one." |
| Self-test | never run | "Not run yet" ; running: "Running · 0:07 of about 0:16" (button reads "Stop self-test") |

### Remove from this PC (inline danger panel under the button, U-7/U-8)
- Panel title: "Remove Network Tester from this PC?"
- Body (`IRemoveFromPcService.ConfirmationText`): "This deletes every Windows Firewall rule whose program is this
  NetworkTester.exe, including the ones Windows created from its own prompt. Windows asks for administrator approval
  once. The data in this folder (data\networktester.db and identity.key) is not touched, and nothing is added."
- Buttons: "Keep" (secondary, default, Esc) · "Remove from this PC" (`Button.Danger`).
- While running: "Waiting for administrator approval…" then "Removing rules…"; Save and the rest of the page stay usable.
- Result lines (`RemoveReportText`, in order, each only when it applies):
  1. Removed: "Removed 2 Windows Firewall rules that pointed at this NetworkTester.exe." (1 → "Removed 1 Windows Firewall rule …")
  2. None found (no UAC shown): "No Windows Firewall rules pointed at this NetworkTester.exe."
  3. Third-party firewall: "Symantec Endpoint Protection manages the firewall on this PC. Network Tester added nothing there; any entry for it in IT's policy is IT's to remove."
  4. Cancelled UAC: "Administrator approval was not given, so nothing was removed." (Amber, no Close)
  5. Remaining: "2 rules could not be removed: <name>, <name>. Remove them in Windows Defender Firewall (Advanced settings › Inbound Rules)." (Red, no final line)
  6. Final, only when nothing remains: **"Nothing of Network Tester remains outside this folder. Close the app, then delete the folder."** + button "Close"
- "Close" calls `IEngineHost.StopAsync(AppClosing)` and shuts the app down **without** the Close Network Tester? prompt
  (the operator has just decided to remove the app — §8 Q3).
- One `RemoveFromPc` Activity row: EventText "Remove from this PC", DevicesText "<this device>", StartedByText the
  Windows user, GrantedText "Deleted 2 firewall rules", OutcomeText "Nothing remains outside the folder" / "Cancelled"
  / "2 rules remain".

### Ports to open (for IT) — centred modal (U-7), width 560, `PortsSheetBuilder` lines
```
Network Tester on HQ (hq.example.lan)
Program        C:\Tools\NetworkTester\NetworkTester.exe          ← IAppPaths.ExecutablePath, never a literal
Inbound TCP    47200    control channel (TLS)
Inbound TCP    47201    data (connect time, throughput)
Inbound UDP    47201    data (latency probes, Find MTU)
From           the other Network Tester devices: Branch-02 (10.20.0.5), Branch-03 (10.30.0.8)
Outbound       nothing to open: a device that only starts tests needs no inbound rule.
```
Footer: "Copy" (secondary; `IClipboardService`) · "Close" (primary). Read-only; no rule is ever created from it.

### Task list — in order
1. **READ** `docs/spike-report.md` rows for Security Center / Server fallback, rule deletion by program path (app
   and `.cmd`), and the first-listen prompt; copy *not proven* items to *Deviations*.
2. **CREATE** `Engine/Platform/IFirewallInfo.cs`, `FirewallStatus.cs`, `IFirewallRuleRemover.cs`, `RemovalReport.cs`,
   `IFirewallRuleReader.cs`.
3. **CREATE** `Platform.Windows/Firewall/WindowsFirewallInfo.cs`, `WindowsFirewallRuleReader.cs`,
   `NetshFirewallRuleRemover.cs`, internal `ProductStateDecoder.cs`, `FirewallRulePathMatcher.cs`,
   `NetshCommand.cs` (builds the argument string; G6), `Interop/NetFwPolicy2.cs` (COM declarations).
   `NetshFirewallRuleRemover` carries
   `public const string DeleteRuleArgumentsFormat = "advfirewall firewall delete rule name=all program=\"{0}\"";` and
   builds the netsh arguments ONLY from it (PRP 21's `Remove.cmd` test reads the same constant; contracts § 5.1).
   `name=all` is never sent without `program=`. **MODIFY**
   `AddNetworkTesterWindowsPlatform()` to register them; **MODIFY** `Directory.Packages.props` only if §8 Q6 needs
   ServiceController.
4. **CREATE** `Engine/Peers/IReachabilityService.cs`, `ReachabilityInfo.cs`, `ReachabilityService.cs` (subscribes to
   `ControlListener.AuthenticatedConnectionAccepted` and `SessionTable.InboundContact`; keeps the last contact per
   transport in memory; `CheckAsync` picks a peer whose `DialDirections` include `PeerToThis` and whose link is up,
   sends `ReachabilityRequest{controlPort, dataPort}` via `PeerLinkManager.RequestAsync` and waits ≤ 20 s for
   `ReachabilityReport`), internal `ReachabilityRequestHandler.cs` (`IPeerLinkMessageHandler` on the **asked** side:
   dial back with purpose `reachability`, then on that connection `TestRequest{tcpConnect, attempts: 1}` and
   `TestRequest{udpEcho, 3 probes at 5 pps}`, run with the keyed runners, reply `ReachabilityReport`), and **MODIFY**
   PRP 07's `ReachabilityDialBackHandler` so a pinned peer's `reachability` connection serves those two requests
   through `ResponderSessionHost.HandleRequestAsync` **without** run or Activity records. Add `Capabilities.Reachability`.
   (Gap list: protocol.md must say how the dial-back gets an armed session.)
5. **CONDITIONAL** — only if `docs/spike-report.md` selects PRP 07's CNG-key fallback (07 G1): `RemoveFromPcService`
   also deletes the named key `NetworkTester-<DeviceId>` (and only keys with that prefix) through a Platform.Windows
   helper, and reports it as its own line ("Deleted the temporary key NetworkTester-… from this user's key store.").
   Test `RemoveFromPcService_CngFallbackActive_DeletesNamedKey`. If the in-memory path was proven, skip this task.
   **CREATE** `Engine/Maintenance/LocalDeviceEdit.cs`, `SaveOutcome.cs`, `ILocalDeviceSettings.cs`,
   `LocalDeviceSettings.cs`, `RemoveFromPcResult.cs`, `IRemoveFromPcService.cs`, `RemoveFromPcService.cs`, internal
   `LocalDeviceValidator.cs`, `SettingsActivityText.cs`, `PortsSheetBuilder.cs`, `RemoveReportText.cs`.
   `SaveAsync`: validate → bind-check changed ports (G9) → `ISettingsStore.SetAsync` per changed `SettingKeys` value
   (invariant culture) → `IDeviceStore.SaveLocalAsync` (name, address, interface, ports) → Activity rows →
   `IEngineHost.ApplySettingsAsync` → outcome with the new `ResponderStatus` (G8).
6. **MODIFY** `Engine/Hosting/EngineServiceCollectionExtensions.cs`: `ILocalDeviceSettings`, `IRemoveFromPcService`,
   `IReachabilityService` (singletons), the reachability peer-link handler.
7. **CREATE** the App files under `Features/Settings/` (above). Layout: `ScrollViewer` → `Grid` with three `*` columns
   and two `Auto` rows, `Margin` from spacing tokens (gap 10); each card a PRP 15 `Card`; label/value rows with
   `KeyValueGrid`; status lines with `StatusDot` + text; inline messages with PRP 15's field-error template; the
   Remove panel with `InlineNotice` (danger) — **no new styles**, no hex, no keyed style on basic controls except the
   U-5 variants (`Button.DangerOutline` for "Remove from this PC…", `Button.Danger` for the panel's confirm,
   `Button.Link` for "Use 47202").
8. **MODIFY** `src/NetworkTester.App/Shell/ViewTemplates.xaml` (PRP 15) — `DataTemplate` for `SettingsViewModel` and
   `PortsSheetViewModel`; **MODIFY** `Composition/AppServiceCollectionExtensions.cs` — register the view models
   (screen Singleton, modal Transient); replace PRP 15's Settings placeholder.
9. **MODIFY** `src/NetworkTester.App/Features/Pairing/…` only through its public opening API (PRP 16) — add nothing there
   except, if PRP 16 left it to this PRP, the "Settings > Pairing" entry point (contracts U-1).
10. **CREATE** tests (§6).
11. Run §6; verify at 1280 × 800; tick §1; `status: done`.

### Pseudocode for the non-obvious parts

**Firewall status (`WindowsFirewallInfo.GetStatusAsync`, runs on a background thread — WMI and COM are slow).**
```
try   products = WMI root\SecurityCenter2 FirewallProduct; source = "SecurityCenter"
catch ManagementException(InvalidNamespace) → products = []; source = "FirewallService"     // Windows Server
policy = HNetCfg.FwPolicy2 ; profiles = CurrentProfileTypes ; enabled = FirewallEnabled[each current profile]
third  = products.FirstOrDefault(p => ProductStateDecoder.IsOn(p.productState) && !IsMicrosoft(p.displayName))
managedBy = third?.displayName ?? (enabled.Any() ? "Windows Defender Firewall" : "No firewall is on")
return new FirewallStatus(managedBy, third is null, source, Names(profiles), profiles.HasFlag(Public))
```

**Remove (`RemoveFromPcService.RemoveAsync`).**
```
exe = paths.ExecutablePath
before = reader.CountRulesForProgram(exe, out _)
status = await firewall.GetStatusAsync(ct)
report = before == 0 ? new RemovalReport(0, 0, [], false, false, null)        // no UAC when nothing to delete
                     : await remover.RemoveRulesForProgramAsync(exe, ct)        // one runas netsh; then counts again
lines  = RemoveReportText.Build(report, status)                                // order of §5
await activity.AppendAsync(SettingsActivityText.RemoveFromPc(report, requestedBy), ct)
return new RemoveFromPcResult(Succeeded: !report.Cancelled && report.RemainingAfter == 0, …, ShowClose: same)
```

### Integration points
| Concern | Change |
| --- | --- |
| DI | Engine (task 6), Windows platform (task 3), App view models and templates (task 8) |
| Navigation | Settings tab content = `SettingsViewModel`; status strip "Settings › This device" scrolls to the This device card (`NavTarget.Settings`, PRP 15) |
| Storage | No new table or column. Settings keys used: `Device.Name`, `Device.AdvertisedAddress`, `Device.InterfaceAddress`, `Ports.Control`, `Ports.Data`, `Limits.MaxThroughputMbps`, `Limits.MaxDurationPerDirectionSeconds`, `Limits.MaxStreams`, `Limits.MaxHeavyTestsPerHour`, `Clock.TimeServerOverride` |
| Activity | `LimitsChanged` (one per change: Devices "HQ", Started by "a.lee", Granted "Heavy tests per hour 4 → 6", Outcome "Saved"), `SettingsChanged` (Granted "Device name HQ-PC01 → HQ · Control port 47200 → 47300"), `RemoveFromPc` |
| Writes outside the folder | **Only** the deletion of Windows Firewall rules whose program is this exe (elevated netsh, after inline confirmation + UAC) — G7. Nothing is ever added. |
| PRP 21 | `Remove.cmd` runs the same deletion: `netsh advfirewall firewall delete rule name=all program="%~dp0NetworkTester.exe"` after self-elevating |

## 6. Validation loop

### Level 1 — build & style
```bash
dotnet build NetworkTester.sln -warnaserror
dotnet format NetworkTester.sln --verify-no-changes
```

### Level 2 — tests
Fakes for `ILocalSystemInfo` (hostname "HQ-PC01", addresses, excluded ranges), `IFirewallInfo`, `IFirewallRuleReader`,
`IFirewallRuleRemover`, `IEngineHost`, `IClockCheckService`, `ISelfTestService`, `IStorageMaintenance`,
`IPairingService`, `IReachabilityService`, `IDialogService` (PRP 22 Support; add missing fakes there).

| Test | Asserts |
| --- | --- |
| `LocalDeviceValidator_EveryFieldRule_ReturnsExactMessage` | Theory over the *Field rules* table |
| `LocalDeviceSettings_Load_DefaultsNameToHostname` | Empty Settings → "HQ-PC01" |
| `LocalDeviceSettings_AddressSuggestions_FqdnFirstThenLocalIPv4s` | Domain "example.lan" → "hq-pc01.example.lan", then "10.1.2.3" |
| `LocalDeviceSettings_PortHeldByOtherSocket_InUseMessageWithBindableSuggestion` | Real socket holds the port; suggestion binds TCP + UDP |
| `LocalDeviceSettings_PortInExcludedRange_ReservedMessageAndSuggestionOutsideAllRanges` | Fake ranges 47200–47299, 50000–50059 → suggestion 50060 not inside any range |
| `LocalDeviceSettings_PortsUnchanged_NoBindCheck` | G9 |
| `LocalDeviceSettings_Save_PersistsKeysAppliesAndLogsOneRowPerLimit` | Two limits changed → two `LimitsChanged` rows; `ApplySettingsAsync` called once |
| `LocalDeviceSettings_RebindFailsAfterSave_OutcomeCarriesPortMessage` | G8 |
| `LocalDeviceSettings_InvalidEdit_NothingPersisted` | — |
| `ReachabilityService_ControlAndDataContact_YesTextWithPortsAndTime` | "Yes · Branch-02 reached ports 47200–47201 at 09:31" |
| `ReachabilityService_ControlOnly_PartlyText` · `_NoContact_NotYetText` | — |
| `ReachabilityService_NoDialablePeerOnline_CannotCheckWithReason` | — |
| `ReachabilityService_CheckViaLoopbackPeer_ReportsAllOk` | Two engines on loopback (PRP 22 harness) — full dial-back incl. TCP connect and UDP echo |
| `ReachabilityService_PeerReportsDataBlocked_DataBlockedText` | Fake report |
| `ReachabilityDialBack_ServesRequests_WithoutRunOrActivityRows` | — |
| `ProductStateDecoder_SpikeRecordedValues_DecodeOnOff` | Table from the Spike report |
| `WindowsFirewallInfo_OnThisPc_ReturnsManagedByWithoutThrowing` | Smoke, Windows only |
| `FirewallRulePathMatcher_EnvVarsCaseAndShortNames_Match` | G5 |
| `FirewallRulePathMatcher_OtherExeSiblingFolderOrPrefix_DoesNotMatch` (theory) | exe `C:\Tools\NetworkTester\NetworkTester.exe` does NOT match `C:\Tools\Other\Other.exe`, the sibling copy `C:\Tools\NetworkTester2\NetworkTester.exe`, the prefix `C:\Tools\NetworkTester\NetworkTester.exe.bak`, or a rule with no program |
| `RemoveFromPcService_RulesForOtherPrograms_NeverPassedToRemover` | fake `IFirewallRuleRemover` records its arguments: only this exe's path, and the netsh arguments never contain `name=all` without `program=` |
| `NetshCommand_PathWithSpaces_QuotedOnce` · `_PathWithQuote_Rejected` | G6 |
| `RemoveFromPcService_RulesRemoved_RemovedAndFinalLine` | Exact lines 1 and 6, `ShowClose` |
| `RemoveFromPcService_NoRules_NoElevationAndFinalLine` | Remover never called |
| `RemoveFromPcService_UacCancelled_CancelledTextNoClose` | Fake remover throws/returns cancelled |
| `RemoveFromPcService_RulesRemain_NamesThemAndNoFinalLine` | — |
| `RemoveFromPcService_ThirdPartyFirewall_AddsItsSentence` | "Symantec Endpoint Protection manages the firewall on this PC. …" |
| `RemoveFromPcService_Always_WritesOneActivityRow` | — |
| `PortsSheetBuilder_ConfiguredPortsAndExePath_NoLiterals` | Ports 47300/47301 and a throwaway exe path appear; 47200 does not |
| `SettingsViewModel_Load_FillsEveryCardFromFakes` | Mockup values from fakes: "Synced ±0.8 ms", "312 MB of 5 GB budget", "data\networktester.db, next to the app", "RTT ±0.05 ms · scheduling p99 0.08 ms", Limits caption "This device enforces these limits itself. Each device's link speed and Allow throughput tests are in its Edit." (§8 Q10) |
| `SettingsViewModel_FieldInvalid_SaveDisabledWithHint` | "Fix the fields marked in red to save." |
| `SettingsViewModel_UseSuggestedPort_FillsFieldAndClearsError` | — |
| `SettingsViewModel_ResponderStatusChanged_UpdatesStatusLineViaDispatcher` | Fake `IUiDispatcher` |
| `PairingSectionViewModel_ShowACode_OpensPairModalOnShowTab` · `_EnterACode_OpensOnEnterTab` | Fake `IDialogService` |
| `PairingSectionViewModel_WindowOpen_CountdownText` | "Pairing is on: the code expires in 9:42." |
| `ClockSectionViewModel_CheckNow_CallsServiceAndRefreshes` | — |
| `FirewallSectionViewModel_PublicProfile_ShowsPublicHint` | — |
| `RemoveFromPcPanelViewModel_Keep_ClosesPanelWithoutCallingService` · `_Remove_ShowsResultLines` · `_Close_StopsEngineWithoutClosePrompt` | — |
| `SelfTestStorageSectionViewModel_Running_ShowsProgressAndStop` | — |
| `Xaml_SettingsViews_PassU14Scans` | The PRP 22 scanning tests include every new `.xaml` (no hex, no keyed house style, binding paths exist on the `d:DataContext` types, style target types) |
| `SettingsView_DefaultWindowSize_AllCardsAndSaveInsideWindow` | PRP 22 off-screen render at 1280 × 800 (STA): six card headings and Save inside the window bounds, nothing painted over the status strip |
| `SettingsView_RemovePanelOpen_PanelReachableInScrollExtent` | G11 |
| `PortsSheetView_DefaultWindowSize_ModalCentredAndInside` | — |

```bash
dotnet test tests/NetworkTester.App.Tests/NetworkTester.App.Tests.csproj -c Release --filter "FullyQualifiedName~Settings|FullyQualifiedName~Xaml"
dotnet test tests/NetworkTester.Engine.Tests/NetworkTester.Engine.Tests.csproj -c Release --filter "FullyQualifiedName~Maintenance|FullyQualifiedName~Reachability|FullyQualifiedName~Firewall"
dotnet test NetworkTester.sln -c Release
```

### Level 3 — run it
```bash
dotnet run --project src/NetworkTester.App -c Release
```
At the **default window size (1280 × 800), not maximised**:
- [ ] Settings matches `Settings.dc.html` card for card; labels and captions word for word.
- [ ] Type 80 in Control port → "Enter a port from 1024 to 65535." under the field, Save disabled with the hint.
- [ ] Hold a port with another program (`python -m http.server 47300`) and save 47300 → the in-use message and a
      working "Use …" link. With an excluded range (`netsh int ipv4 show excludedportrange protocol=tcp`), pick a
      port inside it → the reserved message, suggestion outside it.
- [ ] Change Heavy tests per hour 6 → 4 and Save → Activity shows "Limits changed … Heavy tests per hour 6 → 4 … Saved";
      a peer's heavy test is refused after the 4th in an hour.
- [ ] Rename the device → the peer's Devices table shows the new name within a minute.
- [ ] Check reachability with a paired peer online → the inline result; block UDP 47201 on this PC → the data-blocked text.
- [ ] Ports to open (for IT) → modal with this exe's real path and configured ports; Copy puts the same text on the clipboard.
- [ ] Let Windows create its first-listen rules (answer its prompt), then Remove from this PC… → Keep does nothing;
      Remove → one UAC prompt → "Removed N Windows Firewall rules …" and the final sentence; `wf.msc` shows no rule
      for the exe. Say No to UAC once → the cancelled text.
- [ ] Nothing outside the folder was added at any point (the only outside change is the rule deletion).

## 7. Anti-patterns

- ❌ Don't add, enable, disable or edit any firewall rule or profile — detect and delete only (CLAUDE.md § Security).
- ❌ Don't elevate the app or run anything elevated except the single deletion; don't ask for admin at start.
- ❌ Don't trust netsh's exit code or output (G4); don't go through `cmd.exe` (G6).
- ❌ Don't hard-code 47200/47201 or an exe path in any text — `EngineOptions`, `IAppPaths`.
- ❌ Don't let a peer change these settings (FEATURES 2.7.11) — there is no message for it.
- ❌ Don't show a MessageBox for anything here, including Remove; confirmations are inline (U-7).
- ❌ Don't bind numeric fields as numbers (G10); don't compose user-visible text in XAML or with ad-hoc format
  strings — view models and `DisplayText`.
- ❌ Don't add a keyed style for a card, label or button look — implicit styles and U-5's variants only.
- ❌ Don't make "Remove from this PC…" delete the data folder or anything inside it.
- ❌ Don't add a second Pair modal or a Settings-only pairing flow — open PRP 16's (one modal per concept).

## 8. Open questions

| # | Question | Blocking? | Default if unanswered |
| --- | --- | --- | --- |
| 1 | `IClipboardService` ownership. | — | Closed: PRP 16 owns it (contracts § 7); the Ports sheet's Copy reuses it. |
| 2 | Inline field messages for ports/limits are not in the mockup. | no | The *Field rules* table above. |
| 3 | Should "Close" after Remove show the Close Network Tester? prompt? | no | No — the operator chose to remove the app; stop the engine (Bye to peers) and exit. |
| 4 | Where does the "Partly" / "Not yet" Reachable state come from after a restart? | no | In memory only (FEATURES: "from the most recent real inbound contact"); after a restart it reads "Not yet…" until a peer connects. |
| 5 | Max probe rate (FEATURES 2.7.2) is not in the mockup's Limits card. | no | Keep it out of the UI; it stays at its default (1,000 pps) in the Settings table. |
| 6 | Server fallback: ServiceController package vs. COM only. | no | COM only (`FirewallEnabled` per profile) — no new package; `Source = "FirewallService"`. |
| 7 | How does a device rename reach peers (P-4 has no name field outside Hello/HelloAck/PairIdentity)? | no | `ApplySettingsAsync` recycles peer links so the next `Hello`/`HelloAck` carries it (PRP 08); propose an optional `deviceName` in `PeerStatus`. |
| 8 | "Discard changes" — the mockup has only Save. | no | No discard button in the MVP; unsaved edits persist while the app runs and a dirty dot shows on the Save button's automation name ("Save, unsaved changes"). |
| 9 | Show the "Responder could not start" reason when Settings opens first (U-2 step 5). | no | The This device status line (red) + the field error on the failing port, with the suggestion; PRP 15 navigates here. |
| 10 | The Settings mockup caption "Per-device throughput limits are in each device's Edit." promises a control the MVP does not have: FEATURES 2.7.2 puts only the link speed (which the rate limit follows) and "Allow throughput tests" in Edit device; a per-device maximum throughput override is Phase 2 (Certify link). | no | Caption "This device enforces these limits itself. Each device's link speed and Allow throughput tests are in its Edit." Flag it to the user as a mockup-vs-FEATURES conflict; `SettingsViewModel_Load_FillsEveryCardFromFakes` asserts this caption. |
| 11 | FEATURES 2.5 *Result storage and retention* asks Settings to show "the estimated MB per pair per month" next to the disk budget; the Settings mockup shows only "Disk used 312 MB of 5 GB budget". | no | Follow the mockup (no per-pair estimate in Settings; the Edit device monitoring line already says "about 5 GB a month"). Flag it to the user. If wanted: a secondary line under Disk used, "≈ N MB per pair per month", computed from `MonitoringRatePps` and the PRP 02 constants. |

## Deviations

Built 30 Nov 2026. `contracts.md` § 1 (test fakes), § 3.1 (`NetworkTesterDefaults` reachability constants, `DisplayText.MsFine` /
`VolumeShort` / `PortPair`, `RunTestValidator.DurationPerDirectionRangeMessage`), § 5.1 (the firewall ports as built), § 5.3 (the
reachability, `.Maintenance` and Remove rows) and § 7 (`IAppExit`, `DevicesViewModel`, `SettingsViewModel`, tokens) and `protocol.md`
P-4 (how the dial-back gets armed sessions — the gap task 4 named) were updated in the same piece of work.

**Safety (this PRP was built on the developer's own PC).** No firewall rule was added, changed or deleted, no UAC prompt was raised and
nothing ran elevated: `NetshFirewallRuleRemover` is never executed by a test (only its argument builder `NetshCommand` is); the remove
flow is tested through `FakeFirewallRuleReader` / `FakeFirewallRuleRemover`; the only real firewall code run is the read-only
`WindowsFirewallInfo_OnThisPc_ReturnsManagedByWithoutThrowing` (Security Center + `HNetCfg.FwPolicy2` reads).

1. **Spike (task 1).** `docs/spike-report.md` § 8: detection without admin is proven on one client build (a third-party product
   registered, `productState` 0x041000; Defender antivirus 0x060100). **Not proven / not run**: the Windows-Defender-only inference, the
   Windows Server fallback, the first-listen prompt, rule deletion via UAC from the app and from a `.cmd`, and whether IT port rules
   suppress the prompt. The decoder test uses the two recorded values plus synthetic ones.
2. **`IFirewallRuleReader` keeps the contract's shape** (`int CountRulesForProgram(exePath)`), not the PRP's `out names`: the contract
   ranks higher, and the remover reports the remaining names itself (`RemovalReport.RemainingNames`). `FirewallStatus` gained its
   constants and `Unknown`; `RemovalReport` gained `NothingFound` and `Removed`.
3. **COM is late-bound** (`Type.InvokeMember` over IDispatch, as the Spike proved) in an internal `Firewall/FirewallPolicy`, instead of
   `Interop/NetFwPolicy2.cs` declarations; every COM object is released. 8.3 names are resolved by an internal `LongPath`
   (`GetLongPathNameW`). § 8 Q6 default: COM only, no ServiceController package; no current profile enabled reads "No firewall is on".
4. **Reachability as built.** `ReachabilityInfo` gained init `CheckLevel` (the result line's colour) and `IsChecking`.
   `ReachabilityService` is also engine component 320 (nothing to start) so it is created, and subscribed to the contacts, at engine start —
   the first loopback run showed a lazily created service missing the peer-link contact. A missing report reads "Branch-02 did not answer
   the check. Try again in a minute." (not worded by § 5). Ports that do not follow each other read "47300 and 47201" (`DisplayText.PortPair`;
   `PortRange` throws on a backward range, which the random loopback ports exposed). The asked side runs connect and echo as two phases
   with a `Start` each (a TestRequest for another phase drops pending sessions, PRP 08 G4), profile QuickCheck; a dial that fails on TLS or
   identity sends no report. `reachability-v1` is advertised but not checked before asking (every peer runs this build).
5. **Field rules.** Heavy tests per hour is **0–6** with "Enter 0 to 6. 0 refuses every heavy test.", not 0–60: `DeviceLimits` enforces
   the P-9.1 cap of 6 (contracts § 3.1 ranks higher). A blank address is allowed (the local row may have none yet). The address
   suggestions are "Use: hq-pc01.example.lan · 10.1.2.3" links under the field (the house ComboBox has no editable template). Interface
   items read "Ethernet · 10.1.2.3" without the link speed (`LocalAddress` carries none), after "All interfaces". The duration limit is a
   number plus the Run test unit drop-down, not the mockup's single "1 hour" text. The rate placeholder is clipped in its 190 px field at
   1280 × 800 (as in the mockup); its tooltip shows it whole.
6. **Save.** `LocalDeviceSettings` writes only the changed keys and does not call `IDeviceStore.SaveLocalAsync`: `ApplySettingsAsync`
   already updates the local row from the reloaded options. A time-server change is a line of the `SettingsChanged` row. Save stays enabled
   while every field is valid (also with nothing changed, as the mockup shows it); a save-time port message does not disable it (the other
   program may have gone). `ILocalDeviceSettings` gained `AddressHint`, `ResponderErrors()` (§ 8 Q9: the failing port's message and "Use …"
   when Settings opens) and `PortsSheetAsync` with the public `PortsSheet` / `PortsSheetLine` records (the App needs the sheet;
   `PortsSheetBuilder` stays internal).
7. **Remove from this PC.** Only "Waiting for administrator approval…" is shown while it runs: the remover has no signal between the
   approval and the deletion, so "Removing rules…" is not shown. Task 5 (the KSP fallback IS selected): the named key is **not** deleted
   by Remove — the running TLS listener still uses it; the report adds "The app's temporary key in this user's key store is deleted when the
   app closes." before the final line (`IdentityProvider` deletes it on dispose, and `Remove.cmd` deletes a leftover one, PRP 21). A removal
   that cannot run reads "The rules could not be removed: …"; a cancelled one's Activity grant is "Nothing deleted". Close goes through a new
   `IAppExit` implemented by `ShellViewModel` (engine stop within the 2 s budget, then `ExitRequested`, which `MainWindow` turns into a
   shutdown without the prompt).
8. **Self-test.** `ISelfTestService` has no Stop: "Stop self-test" cancels a self-test started from Settings; one the Devices toolbar
   started disables the button with "A self-test is running; it ends within about 16 s." "about 0:16" = 10 s echo + 5 s TCP + 1 s. The
   last self-test line is coloured only when it is not all green (the mockup shows it plain).
9. **Navigation.** `NavTarget.Settings(Section)` does not scroll: the six cards fit at 1280 × 800, so "this-device" and "self-test" are
   on screen on arrival. PRP 15's `PlaceholderScreenViewModel` / view are deleted (nothing else used them). The status strip still says
   "Not listening: the chosen address is not on this PC" (PRP 15 Deviation 5); Settings' This device line names the vanished address.
10. **Devices line.** `DevicesViewModel` takes `IFirewallInfo` (a required parameter, not PRP 16's optional one) and appends
    " · firewall: <ManagedBy>" verbatim once known (PRP 16 § 8 Q11: "Windows Defender Firewall", not the mockup's "Windows Defender").
11. **Tokens** (no literal in views): `Padding.SettingsCard` (12), `Size.Grid.Gap` (a `GridLength` 10: a `sys:Double` cannot set a grid
    size), `Size.Modal.PortsSheet` (560). No new style; `Button.DangerOutline` / `Button.Danger` / `Button.Link` reused.
12. **Tests.** `PortsSheetBuilder_ConfiguredPortsAndExePath_NoLiterals` is in `LocalDeviceSettingsTests`;
    `ReachabilityService_ControlAndDataContact_YesTextWithPortsAndTime` is folded into `ReachabilityService_CheckViaLoopbackPeer_ReportsAllOk`
    (the check's own connect and echo are the data contacts); `Xaml_SettingsViews_PassU14Scans` is the existing `XamlRulesTests`, which scan
    every XAML file. The excluded-range example suggests 47300 (the walk starts at the typed port); an adjacent-ranges test gives 50060. The
    8.3 case reads the short name through `Scripting.FileSystemObject` (read-only). Added beyond § 6: validator duration/format cases, the
    Responder-failed-at-start message, leave-and-return keeps edits, every engine message under its field, Check reachability disabled
    without a peer, the ports sheet's Copy, cancelled removal, `ShellViewModel.ExitWithoutPromptAsync`, a self-test started elsewhere, the
    firewall segment unreadable, `WindowsFirewallInfo.Decide` cases, the error render (`Settings-Errors`). New support: Engine.Tests
    `FakeFirewallInfo`, `FakeFirewallRuleReader`, `FakeFirewallRuleRemover`, `RecordingEngineHost`; App.Tests `FakeLocalDeviceSettings`,
    `FakeReachabilityService`, `FakeRemoveFromPcService`, `FakeAppExit`, `SettingsRig`; `FakeSelfTestService` gained a settable `Last` and
    `RaiseChanged`; `ShellHarness.Firewall`.
13. **§ 8 defaults taken:** Q1, Q2 (the table, amended by item 5), Q3, Q4, Q5 (max probe rate stays out of the UI), Q6, Q7 (rename via
    the link recycle; no `deviceName` was added to `PeerStatus`), Q8 (no Discard; Save's automation name "Save, unsaved changes"), Q9.
    **Flagged for the owner:** Q10 (the Limits caption differs from the mockup on purpose: a per-device throughput limit is Phase 2) and
    Q11 (no "≈ N MB per pair per month" under Disk used, following the mockup).
14. **Level 3 not run** (needs a person, UAC and a second PC): Settings card for card against the mockup in a shown window, port 80 typed,
    a port held by another program and one in an excluded range, Heavy tests per hour 6 → 4 refusing a peer's 5th heavy test, a rename
    reaching the peer, Check reachability with a peer online and with UDP 47201 blocked, Ports to open's real exe path and Copy, the
    first-listen rules then Remove → one UAC prompt → `wf.msc` empty, saying No to UAC, and the "nothing added outside the folder" check.
    None of these may run on the development PC (they change its firewall); run them on the site PCs with PRP 21's checks.
