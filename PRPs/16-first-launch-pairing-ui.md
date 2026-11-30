---
id: 16-first-launch-pairing-ui
title: First launch and Pair device modal
status: done
depends_on: [07-identity-tls-pairing, 15-app-shell-design-system]
milestone: mvp
confidence: 7/10
---

# PRP 16 — First launch and Pair device modal

## 1. Goal

Two copies of the app on two PCs can be paired from the UI. The **Devices** tab shows the first-launch state of
`FirstLaunch.dc.html` — the "This device: … · listening on … · Change in Settings" line, the empty state "No
devices paired yet" with **Show a code** / **Enter a code** — and the toolbar's **Pair device** button; all three
open the **one** Pair device modal of `PairModal.dc.html` on the right tab. *Show a code* opens the pairing window
only when pressed, shows the address and the 8-digit code ("4829 1375") with a live "in 9:42 · works once"
countdown, the listening line and a live status (Waiting → "<name> (<ip>) is pairing…" → Paired), a wrong-try
notice with tries left, and Copy address and code / New code / Stop pairing. *Enter a code* has only the address
and code fields, keeps **Pair** disabled until both are valid, runs one "Contacting <address>…" phase with
**Stop**, and shows each failure inline with the fields kept. Success looks the same on both sides: "Paired with
<name> · v1.0.0", the fingerprint "should match the one on <name>'s screen", who can start tests, **Done** and
**Run Quick check**. Everything goes through PRP 07's `IPairingService`; this PRP adds no protocol or crypto.

**Definition of done**
- [x] With no peers, the Devices tab shows the empty state word for word (FirstLaunch mockup), and the
      "This device" line with the Responder's live endpoint.
- [x] The toolbar shows **Pair device** (primary, + glyph) on the Devices tab.
- [x] Pair device opens from the toolbar (Show a code tab), the empty-state **Show a code** (Show tab) and **Enter
      a code** (Enter tab); there is exactly one Pair device view and one view model.
- [x] Show a code: nothing is open until the button is pressed; then the address, the code, the countdown, the
      listening line and the status follow `IPairingService.Window` live; Stop pairing and closing the modal both
      close the window; New code replaces the code.
- [x] Enter a code: Pair is disabled until the address is valid and the code has exactly 8 digits; while
      contacting, the fields are read-only, the footer reads "Contacting <address>…" and Stop cancels; every
      failure layer of protocol.md P-11 shows inline with the fields kept.
- [x] On success (either side): heading, fingerprint line, who can start tests, footer hint "<name> now appears on
      Devices.", Done and Run Quick check; the Devices tab leaves the empty state.
- [x] The pairing code is never logged, never written to the database and, when copied, is marked as excluded
      from Windows clipboard history and cloud sync (G5).
- [x] View-model tests against a fake `IPairingService` cover every state; scanning and render tests pass at
      1280 × 800.
- [x] The three validation commands pass.

## 2. Why

- It is the first thing every site does (FEATURES 2.1 *First launch*, *Pair a device*, *Authentication*); without
  it two devices never see each other. The README's demoable prefix ends here ("two devices pair and see each
  other").
- Unblocks PRP 17 (the Devices table replaces this PRP's non-empty placeholder) and PRP 20 (Settings › Pairing
  opens the same modal).
- Design handoff: `FirstLaunch.dc.html`, `PairModal.dc.html` (read its `renderVals()` for every state and
  footer hint), `Flow.dc.html` lane 1; ui-conventions U-1, U-7, U-8.

## 3. Scope

**In scope**
- `Features/Devices/DevicesViewModel` + `DevicesView` **skeleton**: this-device line, empty state, toolbar,
  `OpenPairDeviceAsync(PairTab)`, a non-empty placeholder that PRP 17 replaces.
- `Features/Pairing/PairDeviceViewModel` + `PairDeviceView`, `PairTab`, `PairDeviceResult`.
- `Infrastructure/IClipboardService` + `WpfClipboardService` — **ownership moves from PRP 19 to here** (first
  consumer; §8 Q1). PRP 19 reuses it.
- **Reuse** PRP 07's public `Domain/Devices/PeerAddress` (parse "name or IP, optional :port"; contracts § 3.1,
  owner 07) for the address field — never a second parser.
- `DisplayText.WhoCanStartTests(DialDirections, localName, peerName)` — **extends** PRP 02's `DisplayText`
  (two users: this modal, PRP 17's Edit device). It is the ONE producer of that wording (moved here from PRP 07
  § 8 Q5; `PairedPeer` carries data only). The success panel is formatted here from `PairedPeer` via `DisplayText`
  ("Paired with Branch-05 · v1.0.0", `Fingerprint.ShortForm`).
- Keyed registration of `DevicesViewModel` for `NavTarget.Devices` (replacing PRP 15's placeholder).

**Explicitly out of scope** (owner)
- CPace, TLS, the pairing window rules (10 min, single use, 5 tries, one exchange at a time), dial-back, NAT
  detection, pins, Activity rows, and the **text** of each P-11 failure — **PRP 07** (`IPairingService`,
  `PairingOutcome.Failed.Text`).
- The Devices table, rows, Edit device — **PRP 17**. The Run test modal that "Run Quick check" opens — **PRP 18**
  (`NavTarget.RunTest`); until PRP 18 exists the button closes the modal and navigates to Devices.
- "· firewall: Windows Defender Firewall" in the this-device line — the segment appears once **PRP 20** registers
  `IFirewallInfo` (§8 Q3).
- "Reachable on ports 47200–47201 (Domain, Private)" — needs PRP 20's reachability + firewall profile; this PRP
  shows the mockup's "Listening on ports 47200–47201" (§8 Q4).
- The Settings › Pairing entry point — **PRP 20** (it calls `DevicesViewModel.OpenPairDeviceAsync` or navigates
  with the same `PairTab`).
- Run self-test on the Devices toolbar — **PRP 18** (needs PRP 13's `ISelfTestService`).
- Pair by device file — Later (FEATURES 2.1).

## 4. Context

### Design references
| What | Where |
| --- | --- |
| Empty state, this-device line, toolbar | `design/mockups/FirstLaunch.dc.html` (whole file) |
| Pair device modal, every state and footer hint | `design/mockups/PairModal.dc.html` markup + `renderVals()` |
| Behaviour and defaults | FEATURES 2.1 *First launch*, *Authentication between devices*, *Pair a device*, *Error layers* |
| Exchange, rules P-7.1…P-7.7 | `PRPs/ai_docs/protocol.md` P-7 |
| Failure texts | protocol.md P-11 (text is produced by PRP 07; this PRP shows it) |
| Contact timeouts | protocol.md P-13 (5 s TCP connect, 15 s whole exchange) |
| Modal shell, Esc rule | ui-conventions U-7 (Esc blocked while pairing is in flight) |
| Error notice look | U-8 *Error notice* |
| Formats (code "4829 1375", fingerprint, ports en dash) | U-12 |
| Accessibility ("Code 4829 1375") | U-15 |

### Files to read first
| File | Why |
| --- | --- |
| `PRPs/ai_docs/contracts.md` § 5.3 (`IPairingService` seam), § 7 | Owned and consumed types |
| `src/NetworkTester.Engine/Pairing/IPairingService.cs`, `PairingWindowState.cs`, `PairingCode.cs`, `PairingOutcome.cs`, `PairingFailure.cs` | **The actual shapes PRP 07 shipped** — §5 assumes the members listed under *Contracts consumed*; adapt to the code and record it |
| `src/NetworkTester.Engine/Control/` (`ControlDialer`, any address parser) | Reuse PRP 07's address parsing if it exists (task 1) |
| `src/NetworkTester.App/Shell/*`, `Dialogs/*`, `Navigation/*`, `Controls/*`, `Theme/*` | PRP 15's shell; use `ModalFrame`, `InlineNotice`, `KeyValueGrid`, `SpacedText`, `StatusDot`, `FieldState` |
| `src/NetworkTester.Engine/Hosting/IEngineHost.cs`, `ResponderStatus.cs` | Listening endpoint, ports |
| `src/NetworkTester.Engine/Persistence/IDeviceStore.cs` | `GetLocalAsync` for the name and advertised address |
| `src/NetworkTester.Engine/Peers/IPeerDirectory.cs` | `Peers` + `Changed` for empty vs non-empty |
| `src/NetworkTester.Domain/Formatting/DisplayText.cs` | Code, fingerprint, ports, m:ss formats — reuse |

### Contracts consumed (assumed shapes — verify in task 1)
```csharp
// PRP 07's shapes (contracts.md § 5.3; nested case records):
//   PairingWindowState.Off
//   PairingWindowState.Waiting(PairingCode Code)                       expiry at Code.ExpiresUtc
//   PairingWindowState.Contact(PairingCode Code, string FromAddress, string? FromName)   null name → "10.50.0.9 is pairing…"
//   PairingWindowState.WrongTry(PairingCode Code, string FromAddress, int TriesLeft)     Waiting continues: code and countdown stay
//   PairingWindowState.Paired(PairedPeer Peer)                         PairedPeer(PeerDevice Peer, bool ViaNat) — data only
//   PairingWindowState.Expired, PairingWindowState.Closed(int WrongTries)
//   PairingOutcome.Succeeded(PairedPeer Peer) | PairingOutcome.Failed(PairingFailure Failure, string Text, int? TriesLeft)
//   PairingCode: Digits (8 ASCII digits), DisplayText "4829 1375", AddressText, ExpiresUtc
```

### Library / API notes
- `System.Windows.Clipboard.SetDataObject(object data, bool copy)` with a `DataObject` holding
  `DataFormats.UnicodeText` plus three registered formats (G5). Must run on the STA UI thread.
- `TimeProvider.CreateTimer(callback, state, dueTime, period)` for the 1 s countdown (callback on a pool thread →
  `IUiDispatcher.Post`). `FakeTimeProvider.Advance` drives it in tests.
- CommunityToolkit.Mvvm `[RelayCommand(IncludeCancelCommand = true)]` gives `PairCommand` + `PairCancelCommand`
  (the **Stop** button) with a `CancellationToken` parameter.

### Known gotchas

| # | What bites | Fix |
| --- | --- | --- |
| **G1** | `IPairingService.WindowChanged` is raised on an engine thread (contracts § 5.3). Setting bound properties from it throws or silently misses updates. | Subscribe in the modal's constructor/`LoadAsync`; handler reads `Window` and applies it through `IUiDispatcher.Post`. Unsubscribe in `Unload` and when the modal completes. |
| **G2** | A countdown computed by subtracting 1 each tick drifts and freezes when the PC sleeps. | Every tick recomputes `ExpiresUtc − time.GetUtcNow()`; ≤ 0 shows the Expired state even if the engine's `Expired` event has not arrived yet. Dispose the timer when not Waiting. |
| **G3** | Closing the modal (× / Esc / Done) while a code is shown leaves the pairing window **open** for up to 10 minutes — a device nobody watches would accept a pair. | `Cancel` and Done on the Show tab call `CloseWindowAsync`; the modal's completion path does it once (idempotent). FEATURES 2.1: "never open by default". |
| **G4** | Esc / × during "Contacting…" would abandon an exchange mid-CPace; the far side counts a wrong try for nothing. | `IsCloseBlocked = true` while `PairCommand.IsRunning` (U-7). **Cancel** in the footer during contacting = Stop (cancel the token, await the command) then close. |
| **G5** | Copying "4829 1375" puts the code in Windows **clipboard history** (Win + V) and **cloud clipboard** — a code reaching disk/cloud breaks "pairing codes never reach disk" (CLAUDE.md *Security*). | `WpfClipboardService.SetSensitiveText` adds `CanIncludeInClipboardHistory` = DWORD 0, `CanUploadToCloudClipboard` = DWORD 0 and `ExcludeClipboardContentFromMonitorProcessing` (any value) as `MemoryStream` data next to the text. Verify with Win + V in Level 3. |
| **G6** | `Clipboard.SetDataObject` throws `COMException` (`CLIPBRD_E_CANT_OPEN`, 0x800401D0) when another process holds the clipboard. | Retry up to 5 times, 50 ms apart (UI thread, `await Task.Delay` is fine outside the measurement path); then return false and show the inline notice "Could not copy: another program is using the clipboard. Try again." Never swallow. |
| **G7** | The `Text` of a `TextBox` bound with the default `UpdateSourceTrigger=LostFocus` leaves Pair disabled until focus moves. | `UpdateSourceTrigger=PropertyChanged` on both fields. |
| **G8** | `TextBox.IsReadOnly` keeps the field focusable and selectable but the implicit style must show `Surface.ReadOnly` — PRP 15's style does; do not use `IsEnabled=False` (greys the text the operator must still read). | Bind `IsReadOnly` to `IsContacting`. |
| **G9** | The code typed with spaces or a dash ("4829 1375", "4829-1375") must validate; letters must not. | Accept digits, spaces and `-`; strip spaces/dashes; valid ⇔ exactly 8 digits remain and nothing else was typed (§8 Q6). Pass the stripped digits to `PairAsync`. |
| **G10** | An IPv6 literal contains colons; "fe80::1:47200" is ambiguous. | IPv4 only in the MVP (FEATURES Q21): an address with more than one colon is valid only in brackets `[v6]:port`; the parser says "Enter a name or IPv4 address, optionally :port" otherwise (§8 Q5). |
| **G11** | `SpacedText` (PRP 15 G9) does not take keyboard focus or expose text to screen readers by itself. | Set `AutomationProperties.Name` = "Code 4829 1375" (U-15) on it through a bound `CodeAutomationName`. |
| **G12** | `PairingWindowState` may move from `Contact` to `Paired` faster than the UI renders "is pairing…" (sub-second on a LAN). | Do not animate or enforce a minimum display time; just show the latest state. Tests assert the mapping, not the sequence timing. |

## 5. Implementation blueprint

### Contracts (exact signatures)

```csharp
// src/NetworkTester.App/Features/Pairing/PairTab.cs
namespace NetworkTester.App.Features.Pairing;
public enum PairTab { ShowCode, EnterCode }

// src/NetworkTester.App/Features/Pairing/PairDeviceResult.cs
public sealed record PairDeviceResult(DeviceId? PairedPeer, bool RunQuickCheck)
{
    public static PairDeviceResult Cancelled { get; } = new(null, false);
}

// src/NetworkTester.App/Features/Pairing/PairShowState.cs
public enum PairShowState { Off, Waiting, Contact, Paired, Expired, Closed }
// src/NetworkTester.App/Features/Pairing/PairEnterState.cs
public enum PairEnterState { Form, Contacting, Paired }

// src/NetworkTester.App/Features/Pairing/PairDeviceViewModel.cs
public sealed partial class PairDeviceViewModel : ModalViewModel<PairDeviceResult>
{
    public PairDeviceViewModel(IPairingService pairing, IDeviceStore devices, IEngineHost engine, IClipboardService clipboard,
        IUiDispatcher ui, TimeProvider time, ILogger<PairDeviceViewModel> logger);
    public void Initialize(PairTab tab);
    public override string Title => "Pair device";

    [ObservableProperty] public partial PairTab SelectedTab { get; set; }     // tabs stay switchable unless IsContacting
    public bool IsShowTab { get; } public bool IsEnterTab { get; }

    // Show a code
    public PairShowState ShowState { get; }
    public string AddressText { get; }            // "hq.example.lan" (+ ":47300" when the control port is not 47200)
    public string CodeText { get; }               // "4829 1375"
    public string CodeAutomationName { get; }     // "Code 4829 1375"
    public string ExpiresText { get; }            // "in 9:42 · works once"
    public string StatusText { get; }             // "Waiting for the other device…" / "Branch-05 (10.50.0.9) is pairing…"
    public string ListeningText { get; }          // "Listening on ports 47200–47201"
    public bool IsListening { get; }
    public string? WrongTryText { get; }          // "A wrong code was tried from 10.50.0.9 · 4 tries left. After 5, pairing closes."
    public string? ShowNoticeText { get; }        // Expired / Closed / clipboard failure (§8 Q7)
    [RelayCommand] Task ShowCodeAsync(CancellationToken ct);     // "Show a code" and "New code"
    [RelayCommand] Task StopPairingAsync(CancellationToken ct);  // closes the window → ShowState Off
    [RelayCommand] void CopyAddressAndCode();

    // Enter a code
    [ObservableProperty, NotifyCanExecuteChangedFor(nameof(PairCommand))] public partial string Address { get; set; }
    [ObservableProperty, NotifyCanExecuteChangedFor(nameof(PairCommand))] public partial string Code { get; set; }
    public PairEnterState EnterState { get; }
    public bool IsContacting { get; }
    public bool IsAddressInvalid { get; }         // only after the field was non-empty and lost validity (no red on an empty form)
    public string? EnterFailureText { get; }      // PairingOutcome.Failed.Text verbatim; cleared when either field changes
    [RelayCommand(CanExecute = nameof(CanPair), IncludeCancelCommand = true)] Task PairAsync(CancellationToken ct);

    // Both tabs
    public bool IsPaired { get; }
    public string? PairedHeading { get; }         // "Paired with Branch-05 · v1.0.0"
    public string? FingerprintText { get; }       // "2B90-44AF-1C7D"
    public string? FingerprintNote { get; }       // "(should match the one on Branch-05's screen)"
    public string? WhoCanStartText { get; }       // DisplayText.WhoCanStartTests(...)
    public string? NatText { get; }               // "This link goes through NAT." when ViaNat
    public string FooterHint { get; }             // per §5 footer table
    [RelayCommand] Task DoneAsync();              // Close(new(peer, false))
    [RelayCommand] Task RunQuickCheckAsync();     // Close(new(peer, true))
    protected override PairDeviceResult CancelResult => PairDeviceResult.Cancelled;
}

// src/NetworkTester.App/Features/Devices/DevicesViewModel.cs  (skeleton; PRP 17 extends with the table)
namespace NetworkTester.App.Features.Devices;
public sealed partial class DevicesViewModel : ViewModelBase
{
    public DevicesViewModel(IPeerDirectory peers, IDeviceStore devices, IEngineHost engine, IDialogService dialogs,
        INavigationService navigation, IServiceProvider services, IUiDispatcher ui, ILogger<DevicesViewModel> logger,
        IFirewallInfo? firewall = null);        // optional until PRP 20 registers it (§8 Q3)
    public bool HasPeers { get; }               // any peer, revoked included (revoked rows still show in PRP 17's table)
    public bool IsListening { get; }
    public string ThisDeviceName { get; }       // "BRANCH-05-PC" (bold run)
    public string ThisDeviceRest { get; }       // " · listening on 10.50.0.9:47200 · firewall: Windows Defender Firewall"
    [RelayCommand] Task PairDeviceAsync();      // toolbar → OpenPairDeviceAsync(PairTab.ShowCode)
    [RelayCommand] Task ShowCodeAsync();        // empty state
    [RelayCommand] Task EnterCodeAsync();       // empty state
    [RelayCommand] Task ChangeInSettingsAsync(); // NavTarget.Settings("this-device")
    public Task OpenPairDeviceAsync(PairTab tab, CancellationToken ct = default); // PRP 20 calls this for Settings › Pairing
}

// src/NetworkTester.App/Infrastructure/IClipboardService.cs   (owner moves 19 → 16, §8 Q1)
namespace NetworkTester.App.Infrastructure;
public interface IClipboardService
{
    Task<bool> SetTextAsync(string text);                 // normal text (PRP 19's Copy summary)
    Task<bool> SetSensitiveTextAsync(string text);        // excluded from history + cloud (G5)
}
// WpfClipboardService(IUiDispatcher ui, ILogger<WpfClipboardService> logger) — retries per G6; logs the HRESULT, never the text.

// src/NetworkTester.Domain/Devices/PeerAddress.cs   (PRP 07 owns it — reused here, shape for reference)
namespace NetworkTester.Domain.Devices;
public readonly record struct PeerAddress(string Host, int Port)
{
    public static bool TryParse(string? text, int defaultPort, out PeerAddress address); // trims; "host", "host:port", "[v6]:port"; port 1–65535; host ≤ 253 chars, labels [A-Za-z0-9-], or an IPv4 literal
    public override string ToString();   // "host" when Port == defaultPort is not known here → always "host:port"; use DisplayText for UI
}

// src/NetworkTester.Domain/Formatting/DisplayText.cs — EXTEND
public static string WhoCanStartTests(DialDirections directions, string localName, string peerName);
// Both → "Both devices"; ThisToPeer only → "<localName> only"; PeerToThis only → "<peerName> only"; None → "Neither device (no direction can dial)"
// The ONLY producer of this wording (§8 Q10). PRP 07's PairedPeer has no display text.
```

### State → text tables (from `PairModal.dc.html` `renderVals()` and FEATURES 2.1)

Show a code (body):

| `ShowState` | Body |
| --- | --- |
| Off | "Use this when the other person will type a code on their device. Pairing is off until you press the button, and stays on for 10 minutes." · listening line · `Button.Large` + `Button.Primary` **Show a code** (Large is the 36 px variant; a keyed variant BasedOn Primary — see §8 Q9) |
| Waiting / Contact | "Read the address and the code to the person at the other device. They press **Pair device › Enter a code** and type both." · code box (`Brush.CodeBox`, border `Brush.AccentBand`, radius 6, padding 14 16; `KeyValueGrid`: "Address" → `AddressText` 20 SemiBold, "Code" → `SpacedText` 34 SemiBold spacing 5, "Expires" → `ExpiresText` 13) · spinner glyph + `StatusText` in `Brush.AccentHover` · listening line · `WrongTryText` as `InlineNotice Kind=Error` when set |
| Paired | success block (below) |
| Expired | `InlineNotice Error` "The code expired before anyone used it. Press New code to show another." + **New code** (§8 Q7) |
| Closed | `InlineNotice Error` "Pairing closed after 5 wrong codes. Press Show a code to start again." + **Show a code** (§8 Q7) |

Enter a code (body): "Use this when the other device is showing a code. Type what the other person reads to you." ·
label "Address of the other device (name or IP; add :port if not 47200)" (the port is the default control port
from `NetworkTesterDefaults`, never a literal in the view model) + `TextBox` placeholder "e.g.
branch05.example.lan" · label "8-digit code from the other device" + `TextBox.Code` placeholder "e.g. 4829 1375"
(`InputScope="Number"`) · `EnterFailureText` as `InlineNotice Kind=Error`. Placeholders: a `TextBlock` overlay
in the view (WPF has no placeholder; PRP 15's `TextBox` template exposes `Tag` as the placeholder text — if it
does not, add that to PRP 15's template rather than per-view overlays).

Success (both tabs): green check glyph 22 px + `PairedHeading` 16 SemiBold; `KeyValueGrid` 12 px: "Its
fingerprint" → `Text.Fingerprint` + `FingerprintNote`; "Who can start tests" → `WhoCanStartText`; `NatText`
below as a `Text.Muted` line when set.

Footer (left hint · right buttons):

| State | Hint (12 px `TextMuted`) | Buttons |
| --- | --- | --- |
| Show · Off / Expired / Closed | — | — |
| Show · Waiting / Contact | "Only one device can pair with this code." | Copy address and code · New code · Stop pairing (all secondary) |
| Enter · Form, invalid | "Enter the address and the 8-digit code" | Cancel · **Pair** (disabled primary) |
| Enter · Form, valid | — | Cancel · **Pair** (primary, `IsDefault`) |
| Enter · Contacting | "Contacting branch05.example.lan…" | Cancel · Stop (Pair hidden) |
| Paired (either) | "Branch-05 now appears on Devices." | Done · **Run Quick check** (primary) |

The header has the × (`ShowCloseButton=True`); tabs are the implicit `TabItem` look from PRP 15 (38 high,
selected SemiBold + 2 px accent underline), placed in a `TabControl` whose header row has a bottom
`Brush.BorderSubtle` hairline, padding 0 20. Body `min-height` 300 (`MinHeight="300"`) so switching tabs does
not resize the modal.

This-device line (Devices tab, 12 px `TextSecondary`): `StatusDot` 7 px (`Ok` when listening, `Error` when not)
+ "This device: " + **name** + rest, then `Button.Link` "Change in Settings". Not listening: rest = " · not
listening: port 47200 is in use" (same wording as PRP 15 §8 Q5, from `ResponderStatus`).

Empty state (white `Card`-like border filling the content, centred stack max width 560, gap 14): the two-circle
dashed glyph (56 × 32, `Brush.Accent`, a `Path` in XAML — colours from tokens), "No devices paired yet"
(`Text.Empty`), "Pairing takes two people, one at each device, usually on a phone call. One person shows a code,
the other enters it." (`TextSecondary`, line height 20), buttons **Show a code** (`Button.Large` primary) and
**Enter a code** (`Button.Large` secondary), caption "Tests are chosen later, when you press Run test on a paired
device." (`Text.Muted`).

### Task list — in order

1. **READ** PRP 07's `Domain/Devices/PeerAddress` (reuse it, never a second parser), pairing-code
   formatting/validation (`PairingCode`, `DisplayText`), and `PairingWindowState`/`PairingOutcome`/`PairedPeer` as
   built; §5 uses those shapes.
2. **MODIFY** `src/NetworkTester.Domain/Formatting/DisplayText.cs` — add `WhoCanStartTests`; tests in
   `tests/NetworkTester.Domain.Tests/Formatting/DisplayTextTests.cs`.
3. (No task: `PeerAddress` and its tests are PRP 07's.)
4. **CREATE** `src/NetworkTester.App/Infrastructure/IClipboardService.cs`, `WpfClipboardService.cs`.
5. **CREATE** `src/NetworkTester.App/Features/Pairing/PairTab.cs`, `PairDeviceResult.cs`, `PairShowState.cs`,
   `PairEnterState.cs`, `PairDeviceViewModel.cs`, `PairDeviceView.xaml(.cs)` (uses PRP 15's `ModalFrame`, width
   `Size.Modal.Pair`; `d:DataContext="{d:DesignInstance pairing:PairDeviceViewModel}"`).
6. **CREATE** `src/NetworkTester.App/Features/Devices/DevicesViewModel.cs`, `DevicesView.xaml(.cs)` (this-device
   line, empty state, and when `HasPeers` a `Text.Muted` placeholder "Devices paired: <n>" that PRP 17 replaces),
   and the toolbar template.
7. **MODIFY** `src/NetworkTester.App/Shell/ViewTemplates.xaml` — `DataTemplate` for `DevicesViewModel`,
   `PairDeviceViewModel`; `DataTemplate x:Key="Toolbar.DevicesViewModel"` with **Pair device** (`Button.Primary`,
   a 14 px "+" `Path` whose stroke is `{Binding Foreground, RelativeSource={RelativeSource AncestorType=Button}}`
   so it follows the primary button's white text without a colour of its own; `AutomationProperties.Name="Pair device"`).
8. **MODIFY** `src/NetworkTester.App/Composition/AppServiceCollectionExtensions.cs` — replace the Devices
   placeholder line with `AddKeyedSingleton<ViewModelBase>(typeof(NavTarget.Devices), (sp, _) => sp.GetRequiredService<DevicesViewModel>())`
   + `AddSingleton<DevicesViewModel>()`; `AddTransient<PairDeviceViewModel>()`; `AddSingleton<IClipboardService, WpfClipboardService>()`.
9. **CREATE** the tests (§6). Add `FakePairingService` and `FakeClipboardService` to
   `tests/NetworkTester.App.Tests/Support/` (search first).
10. Run §6 until green.

### Pseudocode for the non-obvious parts

```csharp
// PairDeviceViewModel — applying engine state (always on the UI thread)
private void OnWindowChanged(object? sender, EventArgs e) => _ui.Post(() => Apply(_pairing.Window));

private void Apply(PairingWindowState state)
{
    switch (state)                                           // adapt to PRP 07's shape (record hierarchy or Kind enum)
    {
        case Waiting w:  ShowState = PairShowState.Waiting; _code = w.Code; _expiresUtc = w.Code.ExpiresUtc; WrongTryText = null; StartCountdown(); break;
        case Contact c:  ShowState = PairShowState.Contact; StatusText = c.FromName is { } n ? $"{n} ({c.FromAddress}) is pairing…" : $"{c.FromAddress} is pairing…"; break;
        case WrongTry t: ShowState = PairShowState.Waiting;
                         WrongTryText = $"A wrong code was tried from {t.FromAddress} · {t.TriesLeft} {(t.TriesLeft == 1 ? "try" : "tries")} left. After {NetworkTesterDefaults.PairingMaxWrongTries}, pairing closes."; break;
        case Paired p:   StopCountdown(); SetPaired(p.Peer); break;      // p.Peer is a PairedPeer
        case Expired:    StopCountdown(); ShowState = PairShowState.Expired; break;
        case Closed:     StopCountdown(); ShowState = PairShowState.Closed; break;
        default:         StopCountdown(); ShowState = PairShowState.Off; break;
    }
}
// "1 tries left" → singular: "1 try left" (§8 Q8). The same rule applies to the Enter-tab text if PRP 07 composes it — flag there.

// SetPaired(PairedPeer paired): the ONLY place the success panel's text is composed
//   PairedHeading   = $"Paired with {paired.Peer.Name} · v{paired.Peer.AppVersion}"
//   FingerprintText = paired.Peer.Fingerprint.ShortForm ; FingerprintNote = $"(should match the one on {paired.Peer.Name}'s screen)"
//   WhoCanStartText = DisplayText.WhoCanStartTests(paired.Peer.DialDirections, localName, paired.Peer.Name)
//   NatText         = paired.ViaNat ? "This link goes through NAT." : null

private void Tick() // timer callback marshalled to UI
{
    var left = _expiresUtc - _time.GetUtcNow();
    if (left <= TimeSpan.Zero) { ShowState = PairShowState.Expired; StopCountdown(); return; }   // G2
    ExpiresText = "in " + DisplayText.Clock(left) + " · works once";   // m:ss — use the DisplayText overload PRP 02 shipped for "m:ss"
}

private async Task PairAsync(CancellationToken ct)
{
    IsCloseBlocked = true; EnterState = PairEnterState.Contacting; EnterFailureText = null;
    try
    {
        var outcome = await _pairing.PairAsync(Address.Trim(), Digits(Code), ct);
        switch (outcome)
        {
            case PairingOutcome.Succeeded s: SetPaired(s.Peer); break;
            case PairingOutcome.Failed f:    EnterState = PairEnterState.Form; EnterFailureText = f.Text; break;   // fields kept
        }
    }
    catch (OperationCanceledException) when (ct.IsCancellationRequested) { EnterState = PairEnterState.Form; }   // Stop: no failure text
    catch (Exception ex) { LogPairingFailed(Logger, ex); EnterState = PairEnterState.Form;
                           EnterFailureText = "Pairing failed: " + ex.Message; }
    finally { IsCloseBlocked = false; }
}

// CA1848/CA1873 are errors: [LoggerMessage] source-generated partial methods only (CLAUDE.md Conventions).
// Static form with an ILogger parameter: the logger lives on ViewModelBase, not in a field of this class.
[LoggerMessage(Level = LogLevel.Error, Message = "Pairing failed unexpectedly")]
private static partial void LogPairingFailed(ILogger logger, Exception ex);
// The address and the code are passed to the engine only; never logged (the logger gets the PairingFailure enum, not the text fields).

// Completion (Cancel, Done, Run Quick check): if the Show tab opened a window that is not Paired → await _pairing.CloseWindowAsync(ct) (G3).

// DevicesViewModel.OpenPairDeviceAsync
var modal = _services.GetRequiredService<PairDeviceViewModel>();
modal.Initialize(tab);
var result = await _dialogs.ShowAsync(modal, ct);
if (result.RunQuickCheck && result.PairedPeer is { } peer)
    await _navigation.NavigateAsync(RunQuickCheckTarget(peer), ct);
// RunQuickCheckTarget: until PRP 18 adds NavTarget.RunTest it is `new NavTarget.Devices()`; PRP 18 changes this ONE line to
// `new NavTarget.RunTest(peer, ProfileKind.QuickCheck)`.
```

### Integration points
| Concern | Change |
| --- | --- |
| DI | `AddSingleton<DevicesViewModel>()` + keyed for `NavTarget.Devices`; `AddTransient<PairDeviceViewModel>()`; `AddSingleton<IClipboardService, WpfClipboardService>()` |
| Templates | `ViewTemplates.xaml`: `DevicesViewModel` → `DevicesView`, `PairDeviceViewModel` → `PairDeviceView`, `Toolbar.DevicesViewModel` |
| Domain | `DisplayText.WhoCanStartTests` — contracts.md § 3.1 *Extended by* gains 16; `PeerAddress` reused (07) |
| Contracts | `IClipboardService`/`WpfClipboardService` owner 16 (contracts.md § 7, done) |
| Data written | Nothing by this PRP. Pins, devices and Activity rows are written by PRP 07 inside `data\networktester.db`. The clipboard is the only thing outside the app, and the code is marked non-persistent there (G5). |

## 6. Validation loop

### Level 1 — build & style
```bash
dotnet format NetworkTester.sln
dotnet build NetworkTester.sln -warnaserror
dotnet format NetworkTester.sln --verify-no-changes
```

### Level 2 — tests (App.Tests unless noted; PRP 22 conventions)

| Test | Asserts |
| --- | --- |
| `DisplayTextTests.WhoCanStartTests_EachDirection_MatchesWording` (Domain.Tests, theory) | Both → "Both devices"; ThisToPeer → "HQ only"; PeerToThis → "Branch-05 only"; None → "Neither device (no direction can dial)" |
| `PairDeviceViewModelTests.Initialize_ShowTab_StartsOffWithoutOpeningWindow` | `ShowState == Off`, `FakePairingService.OpenCalls == 0` |
| `PairDeviceViewModelTests.ShowCode_Waiting_ShowsAddressCodeAndCountdown` | `AddressText` "hq.example.lan", `CodeText` "4829 1375", `CodeAutomationName` "Code 4829 1375", `ExpiresText` "in 10:00 · works once" |
| `PairDeviceViewModelTests.ShowCode_NonDefaultControlPort_AddressIncludesPort` | "hq.example.lan:47300" |
| `PairDeviceViewModelTests.Countdown_AdvanceFakeTime_UpdatesEverySecond` | after `Advance(18 s)` → "in 9:42 · works once" |
| `PairDeviceViewModelTests.Countdown_PastExpiry_ShowsExpiredWithoutEngineEvent` | G2 |
| `PairDeviceViewModelTests.WindowContact_WithName_ShowsIsPairing` | "Branch-05 (10.50.0.9) is pairing…"; without name "10.50.0.9 is pairing…" |
| `PairDeviceViewModelTests.WindowWrongTry_ShowsTriesLeftNotice` | "A wrong code was tried from 10.50.0.9 · 4 tries left. After 5, pairing closes."; 1 left → "1 try left" |
| `PairDeviceViewModelTests.WindowClosed_ShowsClosedNotice` / `WindowExpired_ShowsExpiredNotice` | §5 table texts |
| `PairDeviceViewModelTests.WindowPaired_ShowsSuccessBlock` | heading "Paired with Branch-05 · v1.0.0", `FingerprintText` "2B90-44AF-1C7D", note "(should match the one on Branch-05's screen)", who "Both devices", footer "Branch-05 now appears on Devices." |
| `PairDeviceViewModelTests.WindowChanged_OnEngineThread_AppliesThroughDispatcher` | recording dispatcher sees the post; no property changed before it runs (G1) |
| `PairDeviceViewModelTests.Cancel_WhileWaiting_ClosesPairingWindow` / `Done_AfterPaired_DoesNotCloseAgain` | G3, idempotence |
| `PairDeviceViewModelTests.StopPairing_ClosesWindowAndReturnsToOff` | — |
| `PairDeviceViewModelTests.NewCode_WhileWaiting_ReplacesCode` | second `OpenWindowAsync`, new `CodeText`, wrong-try notice cleared |
| `PairDeviceViewModelTests.CopyAddressAndCode_UsesSensitiveClipboard` | `FakeClipboardService.SensitiveTexts == ["Address: hq.example.lan\r\nCode: 4829 1375"]`, `SetTextAsync` never called |
| `PairDeviceViewModelTests.CopyAddressAndCode_ClipboardBusy_ShowsNotice` | "Could not copy: another program is using the clipboard. Try again." |
| `PairDeviceViewModelTests.Pair_EmptyFields_CannotExecuteWithHint` | `PairCommand.CanExecute` false; hint "Enter the address and the 8-digit code" |
| `PairDeviceViewModelTests.Pair_CodeForms_ValidityTheory` (theory) | "48291375", "4829 1375", "4829-1375" valid; "4829137", "482913751", "4829 137a", "" invalid |
| `PairDeviceViewModelTests.Pair_InvalidAddress_CannotExecute` | — |
| `PairDeviceViewModelTests.Pair_Contacting_LocksFieldsBlocksCloseAndShowsHint` | `IsContacting`, `IsCloseBlocked`, hint "Contacting branch05.example.lan…" |
| `PairDeviceViewModelTests.Pair_Stop_ReturnsToFormWithoutFailureText` | cancel command → `EnterState == Form`, `EnterFailureText` null, fields unchanged |
| `PairDeviceViewModelTests.Pair_EachFailure_ShowsEngineTextAndKeepsFields` (theory over every `PairingFailure`) | `EnterFailureText` == the fake `PairingOutcome.Failed`'s `Text` verbatim; `Address`/`Code` unchanged; `IsCloseBlocked` false |
| `PairDeviceViewModelTests.Pair_FailureThenEdit_ClearsFailureText` | editing either field clears it |
| `PairDeviceViewModelTests.Pair_Success_ShowsSuccessAndNat` | `NatText` "This link goes through NAT." when `ViaNat` |
| `PairDeviceViewModelTests.RunQuickCheck_CompletesWithPeerAndFlag` | result `(peerId, true)` |
| `PairDeviceViewModelTests.Logging_NeverContainsCodeOrAddress` | a capturing `ILogger` across a failed and a successful pairing contains neither "48291375", "4829 1375" nor the address |
| `DevicesViewModelTests.Load_NoPeers_ShowsEmptyStateAndThisDeviceLine` | `HasPeers` false; name "BRANCH-05-PC"; rest " · listening on 10.50.0.9:47200" (no firewall segment without `IFirewallInfo`) |
| `DevicesViewModelTests.Load_WithFirewallInfo_AppendsFirewallSegment` | " · firewall: Windows Defender Firewall" (fake `IFirewallInfo`) |
| `DevicesViewModelTests.Load_ResponderNotListening_ShowsReason` | " · not listening: port 47200 is in use", `IsListening` false |
| `DevicesViewModelTests.PeersChanged_FirstPeerAdded_LeavesEmptyState` | `HasPeers` flips via dispatcher |
| `DevicesViewModelTests.EnterCode_OpensPairModalOnEnterTab` / `PairDevice_OpensOnShowTab` | `RecordingDialogService` shows one `PairDeviceViewModel` with the tab |
| `DevicesViewModelTests.ChangeInSettings_NavigatesToThisDeviceSection` | `NavTarget.Settings("this-device")` |
| `XamlScanTests.PairDeviceView_ContainsMockupStrings` | the static strings of §5 tables appear in `PairDeviceView.xaml` or the view model source exactly (guards against paraphrase) |
| PRP 22's U-14 scanning tests | green over the new XAML |
| `PairingRenderTests.PairModal_EachStateAt1280x800_FooterInsideCard` (STA, PRP 22 helper) | Off, Waiting with wrong-try notice, Enter form with failure, Paired: footer buttons inside the 560-wide card and the card inside 1280 × 800 |
| `DevicesRenderTests.EmptyState_At1280x800_ButtonsCentredAndVisible` | both empty-state buttons inside the content area; toolbar Pair device inside the tab strip |

```bash
dotnet test tests/NetworkTester.Domain.Tests -c Release
dotnet test tests/NetworkTester.App.Tests -c Release
```

### Level 3 — run it (two copies, never on a real site's folder)
Make two throwaway copies of the Release build folder, e.g. on two test PCs or two VMs (one PC cannot run two
copies: single instance). At the default size, not maximised:
- [ ] Copy A: Devices tab shows the empty state and "This device: <hostname> · listening on <ip>:47200".
- [ ] A › Pair device › Show a code: code, countdown ticking, "Listening on ports 47200–47201".
- [ ] B › Enter a code with a wrong code: inline "The code did not match… (4 tries left)", fields kept; A shows
      the wrong-try notice from B's IP.
- [ ] B with the right code: "Contacting …" then success on both; fingerprints match the other screen; both
      Devices tabs leave the empty state.
- [ ] B › Enter a code against a stopped A (app closed): "Network Tester is not running there."; against a firewall
      DROP rule on A (created by the tester in Windows Defender Firewall, removed afterwards): "No answer on port
      47200 after 5 s…".
- [ ] Copy address and code, then Win + V: the code does **not** appear in clipboard history.
- [ ] Close A's modal while a code is shown, then B tries the code: "<address> is not pairing right now, or its
      code expired. Ask for a new code."
- [ ] Close A with B paired: the CloseApp prompt (PRP 15) lists B; Close anyway; B's status then reads not running
      once PRP 17 shows rows.

## 7. Anti-patterns

- ❌ Never compose a P-11 failure text in the view model — show `PairingOutcome.Failed.Text` (PRP 07 owns the words).
- ❌ Never open the pairing window on modal open, on app start, or from Settings without the press of **Show a code**.
- ❌ Never log, store or put on a command line the code or the typed address/code pair; never copy the code with
  the plain `SetTextAsync`.
- ❌ No second modal for "Enter a code" and no wizard: one Pair device modal, two tabs (U-7).
- ❌ Pairing asks nothing about tests, link speed, limits or monitoring (FEATURES 2.1) — no extra fields.
- ❌ No hex colours or ad-hoc format strings: tokens and `DisplayText`.
- ❌ No MessageBox for any pairing error — inline `InlineNotice` only.

## 8. Open questions

| # | Question | Blocking? | Default if unanswered |
| --- | --- | --- | --- |
| 1 | `IClipboardService` ownership. | — | Closed: contracts.md § 7 gives it to this PRP (`SetTextAsync` + `SetSensitiveTextAsync`); PRP 19 and PRP 20 reuse it. |
| 2 | Does PRP 07's `PairingWindowState.Contact` carry the dialler's name? | no | If not, show "10.50.0.9 is pairing…" and ask PRP 07 to add `FromName` from `Hello`. |
| 3 | The "· firewall: …" segment needs `IFirewallInfo` (PRP 20), which runs after this PRP. | no | Optional ctor parameter (`IFirewallInfo? firewall = null`, supported by Microsoft.Extensions.DependencyInjection for parameters with defaults — verify on first build; if not, inject `IEnumerable<IFirewallInfo>` and take the first). The text is `FirewallStatus.ManagedBy` verbatim (mockup "Windows Defender" vs FEATURES "Windows Defender Firewall": use what Security Center reports). |
| 4 | Mockup "Listening on ports 47200–47201" vs FEATURES "Reachable on ports 47200–47201 (Domain, Private)". | no | Show the mockup line from `ResponderStatus` (control port – data port, en dash). PRP 20 may switch it to the Reachable form when a reachability record and the firewall profiles exist. |
| 5 | Address validation message (not in mockups). | no | No per-field message; Pair stays disabled and the footer hint reads "Enter the address and the 8-digit code". |
| 6 | Code input: allow dashes and spaces? | no | Yes (G9); nothing else. |
| 7 | Wording for Expired / Closed on the Show tab (not in mockups). | no | §5 table. |
| 8 | "1 tries left" grammar. | no | "1 try left" here; PRP 07 should do the same in its Enter-tab text. |
| 9 | Empty-state buttons are 36 px "large" primary and secondary; U-5 lists `Button.Large` but not "large primary". | no | `Button.Large` sets height/padding only; the primary one is a second keyed style `Button.LargePrimary` BasedOn `Button.Primary` — **or** PRP 15 makes `Button.Large` an attached `Size` flag. Default: ask PRP 15 to make `Button.Large` BasedOn `Button` and add `Button.LargePrimary` BasedOn `Button.Primary` (U-5 list gains one entry). |
| 10 | Who-can-start wording for one direction (moved here from PRP 07 § 8 Q5). | no | "<name> only" (§5), produced only by `DisplayText.WhoCanStartTests`; FEATURES' row text "tests run from Branch-02 only" stays PRP 17's. The mockup shows only "Both devices". |
| 11 | The FirstLaunch mockup reads "· firewall: Windows Defender"; FEATURES 2.1 reads "Windows Defender Firewall". | no | Deliberate difference: the segment shows `IFirewallInfo`'s `ManagedBy` verbatim (the full Security Center product name, the same value Settings › Firewall shows), following the authority order (FEATURES above mockups). Flag it to the user. |

## Deviations

Built 30 Nov 2026. `contracts.md` § 3.1 (`DisplayText.WhoCanStartTests`), § 5.3 (`PairingCode.Normalise`) and § 7 (the
App rows this PRP owns, the new tokens and `Button.LargePrimary`) and `ui-conventions.md` U-5 were updated in the same
piece of work.

1. **Seams as built (task 1).** `PairingWindowState`, `PairingOutcome`, `PairedPeer` and `PairingCode` (with `AddressText`
   and `DisplayText`) matched § 5; `Contact` carries `FromName` (§ 8 Q2 closed). `PeerAddress` is PRP 07's record class
   (`TryParse(text, defaultPort, out PeerAddress?)`), reused for the address field. It accepts a bare IPv6 literal as a
   host, so G10's IPv4-only message is not added: § 8 Q5's default holds (no per-field message, Pair stays disabled, the
   field turns red once something invalid is typed).
2. **One code parser (G9).** PRP 07's internal `PairingFrames.NormaliseCode` (spaces only) became the public
   `PairingCode.Normalise`, which also drops dashes; `PairingClient` and the modal both use it. Behaviour change for the
   engine: "4829-1375" is now accepted there too (`Engine.Tests/Pairing/PairingCodeTests`).
3. **`InitializeAsync(PairTab, ct)`** instead of `Initialize(PairTab)`: it reads this device's name (who can start tests)
   and its control and data ports (listening line, "add :port if not 47200" label). The dialog service never calls
   `LoadAsync` on a modal shown directly, so the modal subscribes in its constructor and detaches on its own `Closed`
   event (G1), which also cancels an exchange in flight and closes a window it opened (G3). Only a window this modal
   opened is shown: a stale `Expired`/`Paired` from the service is ignored (FEATURES 2.1).
4. **Close paths (G4).** The header × binds to `CloseModalCommand` (CanExecute = not `IsCloseBlocked`) because the base
   `CancelCommand` is not gated; the footer Cancel is `DismissCommand` (Stop, await the command, then close).
   `CopyAddressAndCodeAsync` is async (the clipboard seam is); `Done` / `RunQuickCheck` are plain commands.
5. **View-model surface beyond § 5:** the tabs bind `TabItem.IsSelected` two-way to `IsShowTab`/`IsEnterTab` (so they have
   setters), `IsShowTabEnabled`/`IsEnterTabEnabled` lock the other tab while contacting and after success (the selected
   tab is never greyed), visibility flags per panel, `RestartText`, and the sentences, labels and placeholders as
   properties (U-11). Expired and Closed show their notice plus **New code** / **Show a code**; a busy clipboard uses the
   same `ShowNoticeText`. A Responder that is not listening shows `ResponderStatusText.StatusLine` ("Not listening: port
   47200 is in use") in the error colour where the mockup has the listening line.
6. **`DevicesViewModel`** takes `Func<PairDeviceViewModel>` (PRP 15's `Func<CloseAppViewModel>` pattern) instead of
   `IServiceProvider`, and is `IDisposable`. **No `IFirewallInfo` parameter and no "· firewall: …" segment (§ 8 Q3, Q11):**
   the interface does not exist yet; PRP 20 adds the parameter, the segment and `Load_WithFirewallInfo_AppendsFirewallSegment`.
   Run Quick check navigates to `NavTarget.Devices` (one line, for PRP 18).
7. **`ResponderStatusText.NotListeningReason`** extracted from `StatusLine` so the status strip and the this-device line
   word the reason once (" · not listening: port 47200 is in use").
8. **Theme (§ 8 Q9 default).** `Button.LargePrimary` (BasedOn `Button.Primary`) added to the U-5 list and to the scanning
   test's allowed keys; `Button.Large` padding 0 16 → 0 18 (the mockup's). The implicit `TextBox` shows `Tag` as its
   placeholder while empty; its template no longer puts `Padding` on the content host as a margin (the render showed the
   text 18 px in: the TextBox already applies its padding there). The `TabControl` header row takes the control's
   `Padding` (the modal's 0 20) with a `Brush.BorderSubtle` hairline across the full width; `TabItem` gains the mockup's
   4 px gap. New tokens: `Font.Size.CodeAddress`, `Font.Size.Heading`, `Padding.Button.Large`, `Padding.Placeholder`,
   `Padding.CodeBox`, `Padding.EmptyState`.
9. **Footer layout.** The first render put the Show-tab hint under "Copy address and code": the buttons now dock right
   and the hint wraps in the space left (the three Show-tab buttons keep the normal 0 12 padding to fit 560); the render
   test asserts the hint never overlaps a footer button. Explicit `TextBlock`s inside `InlineNotice` set `TextWrapping`
   themselves (the notice's template style reaches only generated text).
10. **Tests.** `XamlScanTests.PairDeviceView_ContainsMockupStrings` is `Scanning/MockupWordingTests` (plus a Devices twin);
    `DevicesRenderTests.EmptyState_…` lives in `Features/PairingRenderTests` beside the modal states (an extra
    "EnterEmpty" state shows the placeholders). The window-render helpers moved from `MainWindowRenderTests` to
    `Support/Wpf/ShellRender` (three users). New support: `FakePairingService`, `FakeClipboardService`,
    `QueuedUiDispatcher` (G1); Engine.Tests' `CapturingLoggerProvider` is linked. No `RecordingDialogService`: the real
    `DialogService` is used, as in PRP 15. `WpfClipboardService` is tested on its data object only (the real clipboard
    belongs to the user). Added beyond § 6: tab-locking, dismiss-while-contacting, unexpected-exception, Responder
    not-listening and dashed-code-passes-digits cases.
11. **Level 3 not run** (needs two PCs or VMs): none of the eight two-copy checks, including Win + V clipboard history
    (G5) and the PRP 15 hand-overs (Program Files / network share, port 47200 taken, 150 % scaling). Run them before
    the first site visit.
