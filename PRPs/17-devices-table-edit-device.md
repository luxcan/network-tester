---
id: 17-devices-table-edit-device
title: Devices table and Edit device modal
status: done
depends_on: [12-clock-check, 14-continuous-monitoring-reachability, 15-app-shell-design-system, 16-first-launch-pairing-ui]
milestone: mvp
confidence: 7/10
---

# PRP 17 — Devices table and Edit device modal

## 1. Goal

The Devices tab shows the table of `Main.dc.html` once at least one peer exists: the heading "Devices paired with
HQ", the caption "4 devices · measured from HQ · live values cover the last 5 minutes", ten columns (Name ·
Address · Version · Reachable · RTT p50 · Loss · Jitter · Last throughput (↑ / ↓) · Clock · Actions) with every
row state of FEATURES 2.2 (Up / Degraded / Unreachable / Not running hollow dot, stale values grey with their age,
"older than HQ", "via NAT · tests run from HQ", "address changed 09:14 (was 10.1.2.3)", revoked rows grey with
their date), the actions "Run test · Edit" with Run test greyed and its reason, and the footnote. **Edit** opens
the one **Edit <name>** modal of `DeviceModal.dc.html`: Connection (editable address; read-only name, paired,
version, who can start tests), Tests and monitoring (optional link speed with its help line, Continuous
monitoring with its volume, Allow throughput tests from <name>, Metered link), Save / Cancel, and the inline
**Revoke** panel with the type-the-name confirmation. The status strip also shows "Clock: synced ±0.8 ms".

**Definition of done**
- [x] With ≥ 1 peer, the Devices tab shows the table instead of PRP 16's placeholder; with none, PRP 16's empty
      state is unchanged.
- [x] Every row state in §5's mapping tables renders with the mockup wording and colours (U-9), and updates live
      from `IPeerDirectory.Changed` without the table flickering or losing keyboard focus.
- [x] Ages ("Up · 4 s ago") tick every second; values older than their update interval turn grey with their age
      and are never green.
- [x] Run test is greyed with its reason as a tooltip (also on the disabled element) and as the automation help
      text when the peer's app is closed, it is unreachable, or it can only test this device (one-way).
- [x] Clicking a name navigates to `NavTarget.LinkDetail(peer)`; **Run test** navigates to
      `NavTarget.RunTest(peer)`; **Edit** to `NavTarget.EditDevice(peer)` (opens the modal).
- [x] Edit device saves address and link settings through `IPeerDirectory`; invalid address or link speed keeps
      Save disabled with an inline field error; Cancel changes nothing.
- [x] Revoke… opens the inline panel; **Revoke <name>** is enabled only when the typed text equals the peer's
      name; revoking calls `IPeerDirectory.RevokeAsync` and the row turns grey with the date.
- [x] The status strip shows the local clock status from `IClockCheckService`.
- [x] View-model, scanning and 1280 × 800 render tests pass; the three validation commands pass.

## 2. Why

- The Devices table is the app's home: "the health of every device" at a glance (FEATURES 2.2, `Flow.dc.html`
  lane 2), and the only place the per-pair settings are changed (FEATURES 2.1 *Link speed and monitoring*,
  *Revoke*). Edit device is the second of the two per-peer modals (one modal per concept: Pair ≠ Edit).
- It shows the far side's app being closed as **Not running**, distinct from **Unreachable** (FEATURES 2.2
  *While the app is closed*) — the user-facing half of PRP 14's reachability state.
- Unblocks PRP 18 (Run test opened from a row), PRP 19 (name → Link detail; Edit device from Link detail).
- Design handoff: `Main.dc.html`, `DeviceModal.dc.html`; ui-conventions U-6, U-7, U-9.

## 3. Scope

**In scope**
- `Features/Devices/DevicesViewModel` — **extends** PRP 16's skeleton with the table; `DeviceRowViewModel`.
- `Features/Devices/DeviceRowMapper` (internal static, pure: `PeerView` + local facts + now → row texts/levels).
- `Features/EditDevice/EditDeviceViewModel` + `EditDeviceView`.
- `NavTarget.EditDevice(DeviceId PeerId)` — **extends** PRP 15's `NavTarget` (modal target, PRP 15 §8 Q3).
- `Theme/Converters/LevelToBrushConverter`, `ClockStatusKindToBrushConverter` (owner 17, contracts § 7; `Level` is PRP 02's Domain enum).
- Status strip clock slot (`StatusStripViewModel.ClockText`) from `IClockCheckService`.
- Run test **navigation** from a row (the modal itself is PRP 18).

**Explicitly out of scope** (owner)
- Reachability state, ages, staleness rules, `LiveLinkSummary`, `RunTestDisabledReason` text — **PRP 14** (and
  PRP 08's `PeerDirectory`); the clock status — **PRP 12**. This PRP **maps** them to cells; it never decides
  whether a peer is up.
- Run test modal — **PRP 18** (`NavTarget.RunTest`). Until PRP 18 registers it, the navigation logs a warning and
  nothing opens (PRP 15 behaviour).
- Link detail — **PRP 19**. Run self-test on the toolbar — **PRP 18**.
- A **Monitoring** column (FEATURES 2.2 lists it; `Main.dc.html` and U-6 do not — §8 Q1). Contract details of a
  link (carrier, circuit ID) — Certify link, Phase 2. Address allow-lists, "May test me" — Phase 2.
- Who **else** trusts a revoked peer beyond this device's own peers (no hub, no `GetSummary` in the MVP — §8 Q5).

## 4. Context

### Design references
| What | Where |
| --- | --- |
| Table, columns, widths, row examples, footnote | `design/mockups/Main.dc.html` (four example rows = four states) |
| Edit device modal + Revoke panel | `design/mockups/DeviceModal.dc.html` markup + `renderVals()` (type-to-confirm rule `typed.trim() === 'Branch-02'`) |
| Row behaviour, staleness | FEATURES 2.2 *Devices table with link health*, *While the app is closed* |
| Address changes, link speed, monitoring, revoke | FEATURES 2.1 *Peer address changes*, *Link speed and monitoring*, *Revoke or remove a peer* |
| Heartbeat states | protocol.md P-5; measurement.md M-22 |
| Clock status | measurement.md M-19 |
| Table rules | ui-conventions U-6 (hairlines, right-aligned numbers, "—" in `TextDisabled`, column %, min width 1100) |
| Modal rules | U-7 (Edit device width 560, max height 810, inline Revoke, Esc) |
| Dots | U-9 |
| Formats | U-12 |

### Files to read first
| File | Why |
| --- | --- |
| `src/NetworkTester.Engine/Peers/IPeerDirectory.cs`, `PeerView.cs`, `PeerStatus.cs`, `Reachability.cs` | The row source; PRP 14 completed `PeerStatus` |
| `src/NetworkTester.Engine/Peers/` `BusyInfo`, `LiveLinkSummary` (wherever PRP 08/14 put them) | Not listed in contracts.md — read the real shapes (§8 Q6) |
| `src/NetworkTester.Engine/Clock/IClockCheckService.cs` | Status-strip clock |
| `src/NetworkTester.Engine/Platform/ILocalSystemInfo.cs` | `UserName` for "revoked by" |
| `src/NetworkTester.App/Features/Devices/*` (PRP 16) | The skeleton this PRP extends |
| `src/NetworkTester.Domain/Formatting/DisplayText.cs` | Every format: `Ms`, `Percent`, `Mbps`, `RelativeTime`, wall time, `Pair`, `WhoCanStartTests` (PRP 16), `NameList` (PRP 15) |
| `src/NetworkTester.Domain/Devices/PeerAddress.cs` (PRP 07) | Address validation, shared with Pair device — reuse, never a second parser |
| `src/NetworkTester.Domain/NetworkTesterDefaults.cs` | Monitoring pps (10 / 1 metered), probe bytes, default link cap 100 Mbit/s |
| `src/NetworkTester.Domain/Devices/LinkSettings.cs` (`DefaultRateMbps`) | The "half of the link speed" rule — reuse, never re-derive (§8 Q4) |

### Library / API notes
- WPF `DataGrid` with `DataGridTemplateColumn`s (two-line cells, dots, links). Column widths `Width="12*"` etc.
  (star = the U-6 percentages). Implicit styles come from PRP 15 — set nothing visual on the grid but
  `MinWidth="1100"`.
- `ToolTipService.ShowOnDisabled="True"` is already in PRP 15's `Button` styles (G18 there) — verify for
  `Button.Link`.
- `System.Version.TryParse` for "older than HQ".

### Known gotchas

| # | What bites | Fix |
| --- | --- | --- |
| **G1** | Rebuilding the `ObservableCollection` on every `Changed` (heartbeat every 10 s × peers, plus monitoring) resets keyboard focus, the horizontal scroll offset and screen-reader position. | Diff by `PeerId`: update existing `DeviceRowViewModel`s in place (`Apply(PeerView, now)`), insert new, remove gone; keep order (non-revoked first by name, then revoked, as `IPeerDirectory.Peers` returns). |
| **G2** | Ages ("4 s ago") need a 1 s refresh; a timer per row is 28 timers. | One `ITimer` in `DevicesViewModel` from `TimeProvider.CreateTimer` (1 s), marshalled via `IUiDispatcher`, calling `row.Tick(now)` on each row; stopped in `Unload`, restarted in `LoadAsync`. |
| **G3** | `DataGrid` inside a horizontally scrolling `ScrollViewer` with infinite height disables row virtualisation and lets the grid grow past the window. | Outer `ScrollViewer HorizontalScrollBarVisibility="Auto" VerticalScrollBarVisibility="Disabled"`; the grid keeps its own vertical scrolling. At 1280 the card is ~1254 wide, so no horizontal bar appears at the default size. |
| **G4** | Star column widths with `MinWidth` on the grid: below 1100 px the stars shrink anyway unless the **grid** is held at 1100. | `DataGrid MinWidth="1100"`, columns star-sized, the outer ScrollViewer scrolls. |
| **G5** | A disabled `Button.Link` shows no tooltip and reads as nothing to a screen reader (U-5, U-15). | `IsEnabled` bound to `CanRunTest`; `ToolTip` and `AutomationProperties.HelpText` bound to `RunTestDisabledReason`. |
| **G6** | Clicking a row's `Button.Link` inside a `DataGrid` first selects the row; with `SelectionUnit=FullRow` the first click may only select. | PRP 15's `DataGridCell` style removes selection visuals; set `Focusable="False"` on `DataGridCell` is wrong (keyboard). Use `ClickMode="Press"` on `Button.Link` in cells only if Level 3 shows a double-click need; record it. |
| **G7** | Comparing `"0.9.2"` with `"1.0.0"` as strings is wrong ("0.10.0" < "0.9.2"). | `Version.TryParse` both; if either fails, no "older" flag. |
| **G8** | The type-to-confirm check with `Equals` on an untrimmed string fails on a trailing space; case-insensitive would accept "branch-02". | `typed.Trim() == peer.Name` (ordinal, case-sensitive) — exactly the mockup's rule. |
| **G9** | Save after the peer was revoked or changed elsewhere (the other device renamed itself) overwrites with a stale `LinkSettings`. | Edit works on the `PeerView` captured at open; `Save` rebuilds `LinkSettings` with `with { … }` from the **latest** `IPeerDirectory.Peers` entry for that id, changing only the four edited fields; if the peer is gone or revoked, show "Branch-02 was revoked or removed meanwhile. Nothing was saved." and close on the next Cancel. |
| **G10** | `IPeerDirectory.RevokeAsync` kills sessions at once; a run of this pair may be live. | Nothing extra here: PRP 08 ends the session; the Run detail screen shows the failure. Do not block revoke on runs. |
| **G11** | Link speed typed as "1,000" or "1 000" (thousands separator) fails `int.Parse`. | Strip spaces and `,` (invariant culture, U-12) before parsing; reject decimals. |
| **G12** | `IPeerDirectory.Changed` and `IClockCheckService` events arrive on engine threads. | `IUiDispatcher.Post` every time (U-11). |

## 5. Implementation blueprint

### Contracts (exact signatures)

```csharp
// src/NetworkTester.App/Navigation/NavTarget.cs — EXTEND (PRP 15 owns the file)
public sealed record EditDevice(DeviceId PeerId) : NavTarget { public override NavTarget OwningTab => new Devices(); }

// src/NetworkTester.App/Features/Devices/DeviceRowViewModel.cs
namespace NetworkTester.App.Features.Devices;
public sealed partial class DeviceRowViewModel : ObservableObject
{
    public DeviceId PeerId { get; }
    public string Name { get; }                      // link (SemiBold Text colour)
    public bool IsRevoked { get; }                   // whole row TextDisabled; no actions but Edit? (§8 Q3)
    public string AddressPrimary { get; }            // "branch02.example.lan"
    public string? AddressSecondary { get; }         // "10.20.0.5" / "via NAT · tests run from HQ" / "address changed 09:14 (was 10.1.2.3)"
    public string VersionText { get; }               // "1.0.0"
    public string? VersionNote { get; }              // "older than HQ"
    public bool IsVersionOlder { get; }              // Warn colour on both lines
    public Reachability Reachability { get; }        // dot colour via ReachabilityToBrushConverter
    public bool IsDotHollow { get; }                 // NotRunning
    public string ReachableText { get; }             // "Up · 4 s ago" / "Degraded · 60 s" / "Unreachable · 2 min" / "Not running"
    public string? ReachableNote { get; }            // "app closed since 08:40"
    public bool IsReachableStrong { get; }           // Unreachable → SemiBold
    public string RttText { get; } public string LossText { get; } public string JitterText { get; }   // "12.4 ms" · "0.00 %" · "0.9 ms" · "—"
    public Level? LossLevel { get; }                 // null = normal text; Amber/Red per §8 Q2
    public bool AreLiveValuesStale { get; }          // TextDisabled for RTT/Loss/Jitter, never green
    public string ThroughputText { get; }            // "482 / 471 Mbit/s" or "—"
    public string? ThroughputWhen { get; }           // "today 09:12" / "yesterday" / "3 days ago" / "12 Nov"
    public bool IsThroughputOld { get; }             // TextMuted when the row is not Up (mockup rows 3–4)
    public string ClockText { get; }                 // "±1.1 ms" / "Unverified" / "Out of sync" / "—"
    public ClockStatusKind? ClockKind { get; }       // Ok / Warn / Error / TextDisabled
    public bool CanRunTest { get; }
    public string? RunTestDisabledReason { get; }    // PeerStatus.RunTestDisabledReason verbatim
    public IRelayCommand OpenLinkDetailCommand { get; } public IRelayCommand RunTestCommand { get; } public IRelayCommand EditCommand { get; }
    internal void Apply(PeerView view, RowContext context, DateTimeOffset nowUtc);
    internal void Tick(DateTimeOffset nowUtc);       // ages only
}

// src/NetworkTester.App/Features/Devices/RowContext.cs (internal sealed record)
internal sealed record RowContext(string LocalName, Version? LocalVersion, TimeZoneInfo LocalZone);

// src/NetworkTester.App/Features/Devices/DeviceRowMapper.cs (internal static, pure — the unit under test)
internal static class DeviceRowMapper
{
    public static AddressCell Address(PeerDevice peer, string localName, DateTimeOffset nowUtc, TimeZoneInfo zone);
    public static VersionCell Version(string peerVersion, Version? localVersion, string localName);
    public static ReachableCell Reachable(PeerStatus status, DateTimeOffset nowUtc, TimeZoneInfo zone);
    public static LiveCells Live(LiveLinkSummary? live, PeerStatus status, DateTimeOffset nowUtc);
    public static ThroughputCell LastThroughput(LiveLinkSummary? live, DateTimeOffset nowUtc, TimeZoneInfo zone);
    public static ClockCell Clock(ClockStatus clock, Reachability reachability);
}
// AddressCell/VersionCell/ReachableCell/LiveCells/ThroughputCell/ClockCell: internal sealed records, one file each.

// src/NetworkTester.App/Features/Devices/DevicesViewModel.cs — EXTEND (PRP 16 created it)
//   + ObservableCollection<DeviceRowViewModel> Rows
//   + string HeadingText        "Devices paired with HQ"
//   + string CaptionText        "4 devices · measured from HQ · live values cover the last 5 minutes"
//   + string FootnoteText       "Click a name for its history. ↑ = HQ to the device, ↓ = the device to HQ. A hollow grey dot means the other device's app is closed, which never raises a link alert."
//   + ctor parameter: TimeProvider time (ages, local zone). The local version for RowContext comes from the entry assembly's
//     informational version (§8 Q7) — no new service.

// src/NetworkTester.App/Features/EditDevice/EditDeviceViewModel.cs
namespace NetworkTester.App.Features.EditDevice;
public sealed partial class EditDeviceViewModel : ModalViewModel<bool>     // true = saved or revoked
{
    public EditDeviceViewModel(IPeerDirectory peers, IDeviceStore devices, ILocalSystemInfo system, IUiDispatcher ui,
        TimeProvider time, ILogger<EditDeviceViewModel> logger);
    public override Task LoadAsync(NavTarget target, CancellationToken ct);   // target is NavTarget.EditDevice
    public override string Title { get; }                                     // "Edit Branch-02"

    // Connection
    [ObservableProperty, NotifyCanExecuteChangedFor(nameof(SaveCommand))] public partial string Address { get; set; }
    public string? AddressError { get; }             // "Enter a name or IPv4 address, optionally :port."
    public string NameText { get; }                  // "Branch-02 (PC name BRANCH02-PC) · renamed on that device in its Settings"
    public string PairedText { get; }                // "12 Nov 14:31 by a.lee · fingerprint " + FingerprintText (Consolas run)
    public string FingerprintText { get; }           // "9C11-07D2-A4E8"
    public string VersionText { get; }               // "1.0.0 · last resolved 10.20.0.5"
    public string WhoCanStartText { get; }           // DisplayText.WhoCanStartTests

    // Tests and monitoring
    [ObservableProperty, NotifyCanExecuteChangedFor(nameof(SaveCommand))] public partial string LinkSpeedText { get; set; }
    public string? LinkSpeedError { get; }           // "Enter 1 to 100,000 Mbit/s, or leave it blank." (§8 Q4)
    public string LinkSpeedHelp { get; }             // "Run test suggests half of it (400 Mbit/s) and warns above that. Left blank, tests are capped at 100 Mbit/s."
    [ObservableProperty] public partial bool MonitoringEnabled { get; set; }
    public string MonitoringLabel { get; }           // "Continuous monitoring (RTT, loss, jitter · about 5 GB a month)"
    [ObservableProperty] public partial bool AllowThroughput { get; set; }
    public string AllowThroughputLabel { get; }      // "Allow throughput tests from Branch-02"
    [ObservableProperty] public partial bool Metered { get; set; }
    public string MeteredLabel => "Metered link (4G/5G backup): slower monitoring and stronger warnings";
    public string? SaveErrorText { get; }
    [RelayCommand(CanExecute = nameof(CanSave))] Task SaveAsync(CancellationToken ct);
    [RelayCommand] void CancelEdit();                // Close(false)

    // Revoke
    public bool IsRevokePanelOpen { get; }
    public string RevokeTitle { get; }               // "Revoke Branch-02"
    public string RevokeText { get; }                // "HQ will refuse Branch-02 from now on and stop its monitoring. Pairing again needs a new code. Branch-03 and Branch-04 still trust Branch-02; revoke it there too if needed."
    public string ConfirmLabel { get; }              // "Type Branch-02 to confirm"
    [ObservableProperty, NotifyCanExecuteChangedFor(nameof(RevokeCommand))] public partial string ConfirmText { get; set; }
    public string KeepLabel { get; }                 // "Keep Branch-02"
    public string RevokeButtonLabel { get; }         // "Revoke Branch-02"
    [RelayCommand] void StartRevoke();               // "Revoke…" — opens panel, clears ConfirmText
    [RelayCommand] void KeepPeer();                  // closes panel
    [RelayCommand(CanExecute = nameof(CanRevoke))] Task RevokeAsync(CancellationToken ct); // IsCloseBlocked while running
    protected override bool CancelResult => false;   // Esc: if the panel is open → KeepPeer instead of closing (override Cancel path via IsRevokePanelOpen)
}

// src/NetworkTester.App/Theme/Converters/LevelToBrushConverter.cs
// Green → Brush.Ok, Amber → Brush.Warn, Red → Brush.Error; null → Brush.Text. Looked up by key (no colour literal).
// Also ClockStatusKindToBrushConverter: Synced → Ok, Unverified → Warn, OutOfSync → Error, Unknown → TextDisabled.
```

Esc with the Revoke panel open: `ModalViewModel<TResult>.Cancel` is sealed (PRP 15). Implement by setting
`IsCloseBlocked = true` while the panel is open and handling Esc through a `KeyBinding` on the panel bound to
`KeepPeerCommand` (focus is inside the panel's confirm box when it opens). Record if PRP 15's frame needs a hook.

### Cell mapping (pure, `DeviceRowMapper`) — the test table

Address (first match wins; `Main.dc.html` rows 1–4):

| Condition | Primary | Secondary |
| --- | --- | --- |
| `AddressChangedUtc` within 24 h (§8 Q8) | advertised address | "address changed 09:14 (was 10.1.2.3)" |
| `ViaNat` and `DialDirections == ThisToPeer` | advertised address | "via NAT · tests run from HQ" |
| `DialDirections == PeerToThis` | advertised address | "tests run from Branch-02 only" (FEATURES 2.1 *Pitfalls*) |
| advertised address is a name and `LastResolvedAddress` known | name | last resolved IP ("10.20.0.5") |
| otherwise | advertised address | — |

Version: equal or newer → `VersionText` only; older (parsed) → `Warn`, note "older than HQ".

Reachable (U-9; ages from `PeerStatus.LastHeardUtc`, `DisplayText.RelativeTime`):

| `Reachability` | Dot | Text | Note |
| --- | --- | --- | --- |
| Up | filled Ok | "Up · 4 s ago" | — |
| Degraded | filled Warn | "Degraded · 60 s" (time since last heard) | — |
| Unreachable | filled Error, SemiBold red text | "Unreachable · 2 min" | — |
| NotRunning | hollow TextDisabled, text TextMuted | "Not running" | "app closed since 08:40" (wall time of the `Bye`; "app closed since 12 Nov" when not today) |
| Unknown | hollow TextDisabled | "Not heard yet" (§8 Q9) | — |
| Revoked | none | "Revoked" | "12 Nov" (`RevokedUtc`) |

Live values (`LiveLinkSummary` over the last 5 minutes; PRP 14): RTT p50 `DisplayText.Ms`, Loss
`DisplayText.Percent` with 2 decimals ("0.00 %", "0.42 %"), Jitter `DisplayText.Ms` (RTT jitter mean). "—" in
`TextDisabled` when `live` is null, the peer is not Up/Degraded, or the summary has no samples. **Stale** = the
summary's as-of time older than 2 minutes (§8 Q10) → values in `TextDisabled`, `LossLevel` null (never coloured).
Loss level: 0 → none; > 0 and < 1 % → Amber SemiBold; ≥ 1 % → Red SemiBold (§8 Q2).

Last throughput: "482 / 471 Mbit/s" (forward = this → peer first, `DisplayText.Mbps` without the unit on the
first number); when line: today → "today 09:12", yesterday → "yesterday", 2–6 days → "3 days ago", older →
"12 Nov" / "12 Nov 2025" (§8 Q11); muted when the row is not Up. Never a measured value invented: "—" when no
throughput run exists.

Clock: Synced → "±1.1 ms" Ok; Unverified → "Unverified" Warn; OutOfSync → "Out of sync" Error; Unknown, or the
peer NotRunning/Unreachable/Revoked → "—" TextDisabled.

Actions: `CanRunTest = status.RunTestDisabledReason is null && !IsRevoked`. Busy is **not** a reason here
(FEATURES 2.4: busy disables only heavy profiles inside the modal; contracts' `RunTestDisabledReason` is null for
busy). Revoked rows: no Run test link; "Edit" stays (shows the read-only facts; §8 Q3).

Caption: "<n> devices" counts non-revoked peers ("1 device" singular); heading "Devices paired with <local name>".

### Edit device texts (`DeviceModal.dc.html`)

- Section headings `Text.SectionAccent` "Connection", "Tests and monitoring"; second section has a top
  `Brush.BorderRow` hairline, padding-top 12.
- Name: name ≠ hostname → "Branch-02 (PC name BRANCH02-PC) · renamed on that device in its Settings"; equal →
  "BRANCH02-PC · its PC name, renamed on that device in its Settings" (§8 Q12).
- Paired: "12 Nov 14:31 by a.lee · fingerprint 9C11-07D2-A4E8" (date "d MMM HH:mm", year added when not this
  year; `PairedBy`).
- Version: "1.0.0 · last resolved 10.20.0.5" (no "· last resolved" when unknown).
- Link speed: `TextBox` max width 120 + "Mbit/s"; help line: valid value N → "Run test suggests half of it (`link.DefaultRateMbps`
  Mbit/s) and warns above that. Left blank, tests are capped at 100 Mbit/s." (the half value from the same
  Domain helper Run test uses, §8 Q4); blank or invalid → "Run test suggests half of the link speed and warns
  above that. Left blank, tests are capped at 100 Mbit/s." (100 = `NetworkTesterDefaults`' blank-link cap).
- Monitoring volume: pps = `Metered ? 1 : 10` (`NetworkTesterDefaults`), bytes per month = pps × (probe 72 B + 28 B
  IP/UDP) × 2 directions × 30 days; ≥ 1 GB → "about <round> GB a month" (10 pps → "about 5 GB a month"), else
  "about <round to 10> MB a month" (1 pps → "about 520 MB a month") (§8 Q13). Updates live when Metered toggles.
- Revoke panel (`InlineNotice Kind=Danger` body): "<local> will refuse <peer> from now on and stop its monitoring.
  Pairing again needs a new code." + (other non-revoked peers exist) " <NameList(others)> still trust<s> <peer>;
  revoke it there too if needed." ("Branch-03 still trusts Branch-02" singular). Footer while open: **Keep
  Branch-02** left (secondary), **Revoke Branch-02** right (`Button.Danger`; disabled look until the name
  matches). Footer otherwise: **Revoke…** left (`Button.DangerOutline`), Cancel, **Save** (`Button.Primary`,
  `IsDefault`).

### Task list — in order

1. **READ** PRP 14's `PeerStatus`, `LiveLinkSummary`, `BusyInfo`, PRP 12's `IClockCheckService`; adapt §5 member
   names; note differences in *Deviations*.
2. **MODIFY** `src/NetworkTester.App/Navigation/NavTarget.cs` — add `EditDevice`.
3. **CREATE** `src/NetworkTester.App/Theme/Converters/LevelToBrushConverter.cs`,
   `ClockStatusKindToBrushConverter.cs`; register in `Controls.xaml`.
4. **CREATE** `src/NetworkTester.App/Features/Devices/RowContext.cs`, `AddressCell.cs`, `VersionCell.cs`,
   `ReachableCell.cs`, `LiveCells.cs`, `ThroughputCell.cs`, `ClockCell.cs`, `DeviceRowMapper.cs`,
   `DeviceRowViewModel.cs`.
5. **MODIFY** `src/NetworkTester.App/Features/Devices/DevicesViewModel.cs` — rows (diff, G1), timer (G2), heading,
   caption, footnote, commands; `LoadAsync` subscribes, `Unload` unsubscribes.
6. **MODIFY** `src/NetworkTester.App/Features/Devices/DevicesView.xaml` — replace PRP 16's placeholder with: heading
   row (`Text.Section` + `Text.Muted` caption, baseline-aligned, gap 12), white card (border `Brush.Border`,
   radius 6) holding the outer `ScrollViewer` + `DataGrid` (10 `DataGridTemplateColumn`s, star widths
   12/15/8/16/7/6/7/12/7/10, headers per `Main.dc.html`: "Name", "Address", "Version", "Reachable", "RTT p50"
   right, "Loss" right, "Jitter" right, "Last throughput (↑ / ↓)" with "(↑ / ↓)" Regular, "Clock", "Actions"),
   then the footnote `Text.Muted`. Second lines are 11 px `Text.Caption`. Actions cell: `Button.Link` "Run test",
   " · ", `Button.Link` "Edit". Each name link has `AutomationProperties.Name` "<name>, open history".
7. **CREATE** `src/NetworkTester.App/Features/EditDevice/EditDeviceViewModel.cs`, `EditDeviceView.xaml(.cs)` —
   `ModalFrame` width `Size.Modal.EditDevice`, `MaxHeight` `Size.Modal.EditDevice.MaxHeight`, body scrolls;
   fields max width 320; `KeyValueGrid` 12 px for the read-only facts (labels `TextMuted`).
8. **MODIFY** `src/NetworkTester.App/Shell/StatusStripViewModel.cs` — fill `ClockText` = "Clock: " +
   status text with its first letter lower-cased ("Clock: synced ±0.8 ms", "Clock: unverified", "Clock: out of
   sync"; §8 Q14), subscribe to the clock service's change event via `IUiDispatcher`.
9. **MODIFY** `src/NetworkTester.App/Shell/ViewTemplates.xaml` — `EditDeviceViewModel` → `EditDeviceView`.
10. **MODIFY** `src/NetworkTester.App/Composition/AppServiceCollectionExtensions.cs` —
    `AddKeyedTransient<ViewModelBase, EditDeviceViewModel>(typeof(NavTarget.EditDevice))`.
11. **CREATE** tests (§6); extend `FakePeerDirectory` (records `SaveLinkSettingsAsync`, `UpdateAddressAsync`,
    `RevokeAsync` calls; raises `Changed` on a pool thread on demand) and add `FakeClockCheckService`.
12. Run §6 until green.

### Pseudocode for the non-obvious parts

```csharp
// DevicesViewModel — diff rows (UI thread)
private void ApplyPeers(IReadOnlyList<PeerView> peers, DateTimeOffset now)
{
    var byId = Rows.ToDictionary(r => r.PeerId);
    for (int i = 0; i < peers.Count; i++)
    {
        var view = peers[i];
        if (!byId.Remove(view.Peer.Id, out var row)) { row = CreateRow(view.Peer.Id); Rows.Insert(Math.Min(i, Rows.Count), row); }
        else if (Rows.IndexOf(row) != i) Rows.Move(Rows.IndexOf(row), i);
        row.Apply(view, _context, now);
    }
    foreach (var gone in byId.Values) Rows.Remove(gone);
    HasPeers = peers.Count > 0;
    CaptionText = Caption(peers.Count(p => p.Status.Reachability != Reachability.Revoked), _context.LocalName);
}

// EditDeviceViewModel.SaveAsync
var latest = _peers.Peers.FirstOrDefault(p => p.Peer.Id == _peerId);
if (latest is null || latest.Status.Reachability == Reachability.Revoked) { SaveErrorText = $"{_name} was revoked or removed meanwhile. Nothing was saved."; return; }   // G9
if (!PeerAddress.TryParse(Address, NetworkTesterDefaults.ControlPort, out _)) return;           // CanSave already guards
var link = latest.Link with { LinkSpeedMbps = ParseLinkSpeed(LinkSpeedText), MonitoringEnabled = MonitoringEnabled,
                              AllowThroughputFromPeer = AllowThroughput, Metered = Metered };
await RunSafeAsync(async c =>
{
    if (!string.Equals(Address.Trim(), latest.Peer.AdvertisedAddress, StringComparison.OrdinalIgnoreCase))
        await _peers.UpdateAddressAsync(_peerId, Address.Trim(), c);
    await _peers.SaveLinkSettingsAsync(link, c);
    Close(true);
}, "Could not save", ct);
```

### Integration points
| Concern | Change |
| --- | --- |
| DI | keyed transient `EditDeviceViewModel` for `NavTarget.EditDevice`; `DevicesViewModel` already singleton (PRP 16) |
| Navigation | `NavTarget.EditDevice` added (contracts.md § 7 / U-11 list gains it); rows navigate to `LinkDetail` (PRP 19 placeholder until then) and `RunTest` (PRP 18) |
| Status strip | `ClockText` slot filled (contracts.md § 7 *StatusStripViewModel* extended by 17) |
| Converters | `LevelToBrushConverter`, `ClockStatusKindToBrushConverter` |
| Data written | `LinkSettings` and `Devices.AdvertisedAddress` through `IPeerDirectory` (PRP 08 → PRP 05 stores, inside `data\networktester.db`); revoke through `IPeerDirectory.RevokeAsync` (deny list, Activity row by PRP 07/08). Nothing outside the app folder. |

## 6. Validation loop

### Level 1 — build & style
```bash
dotnet format NetworkTester.sln
dotnet build NetworkTester.sln -warnaserror
dotnet format NetworkTester.sln --verify-no-changes
```

### Level 2 — tests (App.Tests; PRP 22 conventions; FakeTimeProvider with a fixed local zone)

| Test | Asserts |
| --- | --- |
| `DeviceRowMapperTests.Address_EachCase_MatchesMockup` (theory) | the five Address rows of §5, incl. "via NAT · tests run from HQ", "address changed 09:14 (was 10.1.2.3)", "tests run from Branch-02 only" |
| `DeviceRowMapperTests.Address_ChangedMoreThan24hAgo_ShowsResolvedIpInstead` | — |
| `DeviceRowMapperTests.Version_OlderNewerEqualUnparseable` (theory) | "0.9.2" vs "1.0.0" → older + "older than HQ"; "1.1.0" → none; "abc" → none |
| `DeviceRowMapperTests.Reachable_EachState_MatchesU9` (theory over all `Reachability`) | dot, hollow, text, note, strong per §5 table, e.g. NotRunning → "Not running" + "app closed since 08:40" |
| `DeviceRowMapperTests.Reachable_NotRunningSinceYesterday_ShowsDate` | "app closed since 27 Nov" |
| `DeviceRowMapperTests.Live_Fresh_FormatsValues` | "12.4 ms", "0.00 %", "0.9 ms" |
| `DeviceRowMapperTests.Live_Stale_GreyAndNeverColoured` | `AreLiveValuesStale`, `LossLevel` null even at 2 % loss |
| `DeviceRowMapperTests.Live_NotUp_ShowsDashes` | "—" ×3 |
| `DeviceRowMapperTests.Loss_Levels_Theory` | 0 → null; 0.42 % → Amber; 1.0 % → Red |
| `DeviceRowMapperTests.LastThroughput_WhenTexts_Theory` | today / yesterday / 3 days ago / 12 Nov / 12 Nov 2025; none → "—" |
| `DeviceRowMapperTests.Clock_EachKindAndPeerDown_Theory` | "±1.1 ms" Ok; "Unverified"; "Out of sync"; NotRunning → "—" |
| `DeviceRowViewModelTests.RunTest_DisabledReason_DisablesWithTooltip` | `CanRunTest` false, reason "DR-Site's app is closed" verbatim |
| `DeviceRowViewModelTests.RunTest_PeerBusy_StaysEnabled` | busy info set, reason null → enabled |
| `DeviceRowViewModelTests.Revoked_NoRunTestAndGreyWithDate` | `IsRevoked`, "Revoked", "12 Nov" |
| `DevicesViewModelTests.PeersChanged_OnEngineThread_UpdatesRowsInPlace` | same row instances after an update; order kept; via dispatcher (G1, G12) |
| `DevicesViewModelTests.PeersChanged_PeerRemoved_RemovesRow` / `PeerAdded_InsertsRow` | — |
| `DevicesViewModelTests.Tick_AdvanceOneSecond_UpdatesAges` | "Up · 4 s ago" → "Up · 5 s ago" with `FakeTimeProvider.Advance(1 s)` |
| `DevicesViewModelTests.Caption_CountsNonRevoked_Singular` | "1 device · measured from HQ · live values cover the last 5 minutes" |
| `DevicesViewModelTests.Heading_UsesLocalName` | "Devices paired with HQ" |
| `DevicesViewModelTests.RowCommands_Navigate` | name → `LinkDetail(id)`, Run test → `RunTest(id)` (registered by PRP 18; here assert the target passed to a recording `INavigationService`), Edit → `EditDevice(id)` |
| `EditDeviceViewModelTests.Load_ShowsConnectionFacts` | title "Edit Branch-02"; name, paired, version, who lines per §5 |
| `EditDeviceViewModelTests.Load_NameEqualsHostname_UsesPcNameWording` | §8 Q12 text |
| `EditDeviceViewModelTests.LinkSpeedHelp_ValueAndBlank` | 800 → "(400 Mbit/s)" sentence; blank → generic sentence |
| `EditDeviceViewModelTests.LinkSpeed_InvalidForms_DisableSave` (theory) | "0", "-5", "12.5", "abc", "100001" → error text, `SaveCommand.CanExecute` false; "1,000" → 1000 valid; "" → valid (null) |
| `EditDeviceViewModelTests.Address_Invalid_DisablesSaveWithError` | "Enter a name or IPv4 address, optionally :port." |
| `EditDeviceViewModelTests.MonitoringLabel_MeteredToggles_Volume` | "about 5 GB a month" ↔ "about 520 MB a month" |
| `EditDeviceViewModelTests.Save_ChangedFields_RoundTripsThroughDirectory` | `FakePeerDirectory` got one `SaveLinkSettingsAsync` with exactly the four fields changed and the rest equal to the latest `LinkSettings`; `UpdateAddressAsync` only when the address changed; completes true |
| `EditDeviceViewModelTests.Save_PeerRevokedMeanwhile_DoesNotSave` | G9 text, no calls |
| `EditDeviceViewModelTests.Save_DirectoryThrows_ShowsErrorKeepsModal` | `SaveErrorText` "Could not save: …", not completed |
| `EditDeviceViewModelTests.Cancel_ChangesNothing` | no directory calls, completes false |
| `EditDeviceViewModelTests.Revoke_PanelText_ListsOtherPeers` | "…Branch-03 and Branch-04 still trust Branch-02; revoke it there too if needed."; one other → "Branch-03 still trusts Branch-02…"; none → sentence omitted |
| `EditDeviceViewModelTests.Revoke_ConfirmGating_Theory` | "Branch-02" and " Branch-02 " enable; "branch-02", "Branch-0", "" do not (G8) |
| `EditDeviceViewModelTests.Revoke_Confirmed_CallsDirectoryWithLocalUser` | `RevokeAsync(id, "a.lee")`, `IsCloseBlocked` true while running, completes true |
| `EditDeviceViewModelTests.KeepPeer_ClosesPanelAndClearsText` | — |
| `StatusStripViewModelTests.Clock_Synced_ShowsLowerCasedStatus` | "Clock: synced ±0.8 ms"; Unverified → "Clock: unverified" |
| `XamlScanTests.DevicesView_HeadersMatchMockup` | the ten header texts in order |
| `XamlScanTests.DevicesView_ColumnStarWidths_MatchU6` | 12*,15*,8*,16*,7*,6*,7*,12*,7*,10* |
| PRP 22's U-14 tests | green |
| `DevicesRenderTests.Table_FourMockupRows_At1280x800_NoHorizontalScrollAndActionsVisible` (STA) | the four `Main.dc.html` rows render; the Actions column's links are inside the window; no horizontal scroll bar visible |
| `EditDeviceRenderTests.RevokePanelOpen_At1280x800_FooterInsideWindow` | modal height ≤ 800 − 48, footer buttons visible, body scrolls if needed |

```bash
dotnet test tests/NetworkTester.App.Tests -c Release
```

### Level 3 — run it (two throwaway copies, paired as in PRP 16's Level 3)
At 1280 × 800, not maximised:
- [ ] Row shows Up with a ticking age, RTT/Loss/Jitter after a few minutes of monitoring, Clock "±x ms".
- [ ] Close the other copy: the row turns hollow grey "Not running · app closed since hh:mm" within one
      heartbeat, Run test greyed with its tooltip (hover the disabled link).
- [ ] Pull the other PC's network cable: amber after ~60 s, red after ~2 min.
- [ ] Edit: change link speed to 800 → help shows "(400 Mbit/s)"; tick Metered → volume line changes; Save; reopen:
      values kept.
- [ ] Revoke: wrong case keeps the button disabled; exact name revokes; row grey with today's date.
- [ ] Narrow the window to 1024: the table scrolls horizontally inside its card; nothing else does.

## 7. Anti-patterns

- ❌ Never decide reachability, staleness or "app closed" in the view model from raw timestamps the engine did not
  label — map `PeerStatus` (PRP 14) only; the age text is the only thing computed here.
- ❌ Never colour a stale value green, never show "0.00 %" for a peer that is not measured ("—").
- ❌ No upload/download wording: arrows are defined by the footnote with device names.
- ❌ No second modal for revoke and no MessageBox confirmation — inline panel with type-the-name (U-7).
- ❌ No double-click-to-edit, no context menu, no hover-only glyph (U-6).
- ❌ Do not derive "half the link speed" locally if Domain has the rule — one rule, one place.
- ❌ No contract fields (carrier, circuit, link type) in Edit device — Phase 2 Certify link.

## 8. Open questions

| # | Question | Blocking? | Default if unanswered |
| --- | --- | --- | --- |
| 1 | FEATURES 2.2 lists a **Monitoring** column; `Main.dc.html` and U-6 (10 columns) do not. | no | No Monitoring column (U-6 outranks FEATURES for layout). Monitoring off is visible in Edit device. |
| 2 | Loss colour thresholds in the table (mockup shows 0.42 % amber). | no | > 0 and < 1 % Amber, ≥ 1 % Red (the Calls loss limit, M-15). |
| 3 | Revoked rows: which actions? | no | No Run test; Edit opens the modal read-only facts with Save/Revoke hidden ("Revoked 12 Nov by a.lee" as a `Text.Muted` line). |
| 4 | Link speed bounds and the half rule. | no | 1–100,000 Mbit/s; the half shown in the help line is PRP 02's `LinkSettings.DefaultRateMbps` (`max(1, round-half-up(Effective / 2))`, blank → 50) — the same value the Run test modal shows; never re-derive it. |
| 5 | "Other devices that still trust it" — this device cannot know who else paired with the peer. | no | List this device's other non-revoked peers (a mesh assumption, worded as in the mockup); a true list needs Phase 2 `GetSummary`. |
| 6 | `BusyInfo` and `LiveLinkSummary` appear in `PeerStatus` but are not registered in contracts.md. | no | Use PRP 08/14's real types; ask for them to be added to contracts.md § 5.3. |
| 7 | Local app version for "older than HQ". | no | `Assembly.GetEntryAssembly()`'s `AssemblyInformationalVersionAttribute` (strip "+commit"), read once in `RowContext`. |
| 8 | How long "address changed …" stays on the row. | no | 24 h. |
| 9 | Text for `Reachability.Unknown` (just paired / app just started). | no | Hollow grey "Not heard yet". |
| 10 | When are live values stale? | no | As-of older than 2 minutes (the unreachable threshold), unless PRP 14 exposes its own `IsStale` — then use that. |
| 11 | "today 09:12" (Main mockup, lower case) vs U-12 "Today 09:12" for tables. | no | Lower case "today 09:12" / "yesterday" here, because the mockup shows it as a caption under a value; record as a U-12 clarification request (caption form vs first-cell form). |
| 12 | Name line when the peer kept its hostname. | no | "BRANCH02-PC · its PC name, renamed on that device in its Settings". |
| 13 | "about 5 GB a month" (mockup) vs the exact 5.2 GB (FEATURES 2.4). | no | Whole GB as in the mockup; MB below 1 GB. |
| 14 | Status strip "Clock: synced ±0.8 ms" vs `ClockStatus.DisplayText` "Synced ±1.2 ms". | no | Lower-case the first letter in the strip; better: ask PRP 12/02 for `DisplayText.ClockStatusInline`. |
| 15 | Mockup "Revoke…" uses border #E3A6AB; U-5 `Button.DangerOutline` uses #C42B1C. | no | `Button.DangerOutline` (one danger-outline look app-wide). |

## Deviations

Built 30 Nov 2026. `contracts.md` § 3.1 (`NetworkTesterDefaults.MaxLinkSpeedMbps`, `DisplayText.VolumeRounded`), § 5.3
(`LiveLinkSummary` row: what the Devices rows read) and § 7 (`NavTarget`, `StatusStripViewModel`, the two converters, the new
tokens, `DevicesViewModel` / `DeviceRowViewModel`, `EditDeviceViewModel`) were updated in the same piece of work.

1. **Seams as built (task 1, § 8 Q6).** `PeerStatus`, `LiveLinkSummary` (`Engine.Peers`) and `BusyInfo` (`Engine.Sessions`) are
   as contracts.md § 5.3 lists them. `LiveLinkSummary.IsStale` exists, so § 8 Q10 uses PRP 14's flag, not a 2-minute rule
   here. PRP 12's `ClockStatus.StripText` already words the strip ("Clock: synced ±0.8 ms", "Clock: unverified", "Clock: not
   checked yet"), so § 8 Q14 is closed without lower-casing code; `ClockStatus.ShortText` is the Clock cell.
2. **`NavTarget.RunTest` added here** in PRP 18's exact shape (`RunTest(DeviceId PeerId, ProfileKind? Profile = null,
   RunRequest? Again = null)`): the rows must name it before PRP 18 registers its view model. Until then the navigation logs
   PRP 15's warning and nothing opens (`RowCommands_RunTestNotRegisteredYet_NothingOpensNoError`).
3. **Mapper signatures.** `Live(PeerStatus, now)` and `LastThroughput(PeerStatus, now, zone)` take the status (the summary
   lives in it and the muting needs its reachability); `Reachable(PeerStatus, revokedUtc, now, zone)` takes the revoke date
   from `PeerDevice`. `ClockCell.Kind` is a non-null `ClockStatusKind` (`Unknown` = the grey "—"). A row whose `PeerDevice`
   is revoked is shown revoked even if its status still says otherwise.
4. **Row surface beyond § 5:** every cell property is observable (a peer can rename itself), plus `NameAutomationName`
   ("Branch-02, open history"), `HasDot` (none for a revoked peer), `IsLossStrong`, `AreLiveValuesDisabled` (dashes or
   stale), `LiveAgeText` (stale values show their age, "3 min ago", in a caption under the RTT: U-6 "grey with their age"),
   `IsThroughputMissing`. `Tick(now)` re-applies the last `PeerView` at the new time (ages, today/yesterday, the 24 h
   address window, stale age); only changed texts raise `PropertyChanged`.
5. **Mockup over PRP: an Unreachable peer keeps its last reported clock** (Main.dc.html row 4 shows "Unverified" in amber);
   only Not running and Revoked read "—". § 5's table said Unreachable → "—"; the mockup ranks higher (CLAUDE.md).
6. **Ages use the one `DisplayText.Span`**, so 60 s since last heard reads "Degraded · 1 min", not the mockup's "60 s";
   "address changed …" on an earlier day inside the 24 h window reads "address changed yesterday 13:30"
   (`WallTimeInline`); "app closed since 27 Nov" when not today; "today 09:12" / "yesterday" / "3 days ago" / "12 Nov" /
   "12 Nov 2025" come from the existing `DisplayText.WallTimeRecent` (§ 8 Q11: caption form, lower case).
7. **§ 8 Q3:** a revoked row has no Run test link and no " · ", only Edit; the modal shows the facts read-only with
   "Revoked 12 Nov", no Save and no Revoke…. "by a.lee" is not shown: `PeerDevice` stores no revoked-by (the Activity row
   has it).
8. **§ 8 Q7:** the local version is the **App** assembly's informational version (build metadata stripped), not the entry
   assembly's: under the test host the entry assembly is the runner, which made every 1.0.0 peer "older". Both are the
   shared `<Version>` in the product.
9. **The this-device line hides while peers exist.** Main.dc.html starts the content with the heading (the status strip
   carries "This device: HQ"); FirstLaunch.dc.html's empty state is unchanged.
10. **Layout (G3, G4).** The outer `ScrollViewer` measures its content at infinite width, where star columns collapse to
    zero (seen in the first render: an empty table): the grid's `Width` is bound to the viewer's `ViewportWidth` with
    `MinWidth="1100"`, so it fills the card at 1280 and scrolls inside it below 1,100 px. The table panel is top-aligned
    and content-sized, so with few rows the footnote sits right under the card, and with many the grid scrolls itself.
11. **`OffscreenRenderer` runs one pass of queued dispatcher work** (to Background priority) before drawing, as a shown
    window would: a `DataGrid` realises its column widths from the queue. The earlier render tests are unchanged and pass.
12. **Subscriptions.** `IPeerDirectory.Changed` stays subscribed from the constructor (PRP 16's pattern, so the rows and
    the empty state are current whenever the tab is shown); only the 1 s ticker follows `LoadAsync` / `Unload`.
13. **`EditDeviceViewModel`** takes no `IUiDispatcher` (it listens to no engine event: it works on the view captured at open
    and re-reads the latest entry at Save, G9). `SaveErrorText` is the base `ErrorText` ("Could not save: …", the G9
    sentence, and "Could not revoke: …"). Added beyond § 5: the labels and headings as properties (U-11),
    `AreFieldsReadOnly`, `IsSaveVisible` / `IsStartRevokeVisible` / `IsCancelVisible`, an observable `Title`, and
    `CloseModalCommand` for the × (refused while `IsCloseBlocked`, PRP 16's pattern). A peer gone before Load shows "This
    device is no longer paired." with Save off.
14. **Esc (U-7).** No `ModalFrame` hook was needed: the panel sets `IsCloseBlocked`, and a `KeyBinding` on the view's root
    runs `KeepPeerCommand`, whose `CanExecute` is true only while the panel is open and no revoke is running, so with the
    panel shut the key reaches the shell's Esc. The view's code-behind only moves focus into the confirmation box when the
    panel appears.
15. **§ 8 Q4 / Q13 in Domain, one rule each.** `NetworkTesterDefaults.MaxLinkSpeedMbps` (100,000) bounds the field (G11:
    spaces and "," stripped, decimals and signs refused); the half comes from `LinkSettings.DefaultRateMbps`. The volume is
    pps × (72 B probe + 28 B IPv4/UDP) × 2 directions × 30 days, worded by the new `DisplayText.VolumeRounded` ("about
    5 GB", "about 520 MB"), not a format string in the view model.
16. **Defaults taken:** § 8 Q1 (no Monitoring column), Q2 (loss amber < 1 %, red ≥ 1 % — `CallsMaxLossPercent`), Q5 (this
    device's other non-revoked peers "still trust" it), Q8 (24 h), Q9 ("Not heard yet", hollow grey), Q12, Q15
    (`Button.DangerOutline`).
17. **Tokens added** (no literal in views): `Font.LineHeight.Small` 18, `Size.Field.Address` 320, `Size.Field.LinkSpeed`
    120, `Size.Field.Confirm` 260, `Padding.EditDeviceBody` 20 4 20 16. The address and confirm boxes are fixed-width and
    left-aligned (a `MaxWidth` centred them in the first render).
18. **Tests.** Engine.Tests' `FakeClockCheckService` is linked into App.Tests (no copy); `ShellHarness` exposes it as
    `Clock`. `FakePeerDirectory` records writes, can fail, gate a revoke, replace/reorder/remove peers and raise `Changed`
    on a pool thread. `TestModal` remembers the target it was loaded for. The XAML scans are in
    `Scanning/DevicesTableScanTests` (headers, star widths, right-aligned numeric headers + `MinWidth`, and the wording of
    both mockups). Added beyond § 6: unparseable/zone/busy/nothing-sent mapper cases, mockup row 1 end to end, reorder,
    Unload stops the ticker, address change, revoke failure, × refused while the panel is open, revoked and vanished
    peers, composition resolves the modal, `DisplayText.VolumeRounded`, the default Edit device render.
19. **G6:** `ClickMode` left alone; whether a first click on a row's link only selects the row is a Level 3 check.
20. **Level 3 not run** (needs two paired PCs): none of the six checks — ticking age and live values after a few
    minutes of monitoring, closing the other copy (Not running within one heartbeat, the tooltip on the disabled link),
    the cable pull (amber ~60 s, red ~2 min), Edit 800 / Metered / Save / reopen, revoke by exact name, and narrowing the
    window to 1024 (the table scrolls inside its card). Run them with PRP 14's and PRP 16's Level 3 on the site PCs.
