# UI conventions — WPF, design tokens, MVVM

Extracted from the approved mockups in `design/mockups/*.dc.html` (read their markup and the `renderVals()`
scripts for exact wording and state rules) and from FEATURES 2.1–2.9. Rule ids `U-n` are cited by PRPs and
tests. PRP 15 builds the tokens, implicit styles and shell; every screen PRP (16–20) obeys this file.

## U-1 Screen → mockup → owning PRP

| Screen / modal | Mockup | Opened from | Owner |
| --- | --- | --- | --- |
| Window chrome, tab strip, status strip | every full-window mockup | — | 15 |
| Close Network Tester? | `CloseApp.dc.html` | window close when peers exist | 15 |
| Devices tab — empty state (first launch) | `FirstLaunch.dc.html` | start, no peers | 16 |
| Pair device modal (Show a code / Enter a code) | `PairModal.dc.html` | Devices toolbar, empty state, Settings > Pairing | 16 |
| Devices tab — table | `Main.dc.html` | tab | 17 |
| Edit <name> modal + inline Revoke | `DeviceModal.dc.html` | row "Edit", link detail "Edit device" | 17 |
| Run test modal | `TestModal.dc.html` | row "Run test", link detail, Pair success "Run Quick check", Run detail "Run again" | 18 |
| Run detail screen (live + stored) | `RunDetail.dc.html` | Start, Runs table "Open", Activity test row, status strip | 18 |
| Link detail (history + Runs) | `LinkDetail.dc.html` | click a device name | 19 |
| Activity tab | `Activity.dc.html` | tab | 19 |
| Settings tab | `Settings.dc.html` | tab, status strip link | 20 |
| User workflow (reference only) | `Flow.dc.html` | — | — |

**Known discrepancy.** `Flow.dc.html` step 2 says "Result in the same dialog"; FEATURES 2.4 (later, authoritative)
says Start closes the modal and opens the Run detail screen. Build the Run detail screen.

## U-2 Startup order (`App.OnStartup`, PRP 15)

1. `SingleInstanceGuard` — named mutex `Global\NetworkTester.SingleInstance` (one copy per PC, from any folder,
   FEATURES 2.8; two copies would fight for the ports). Already held → signal the first instance (a named
   `EventWaitHandle` in the same namespace) to restore and activate its window, then `Shutdown()`. If the first
   instance belongs to another Windows user, say so in the last-resort message and exit.
2. `AppPaths` from `AppContext.BaseDirectory`; `IPortableLocationCheck` → if not OK, show the reason in the main
   window's Settings-first error panel (not a MessageBox) and do not start the engine.
3. Open and migrate the database. If it cannot be opened at all: write `data\startup-error.txt` (one line) and
   show the last-resort MessageBox — the ONLY MessageBox in the codebase.
4. Build the Generic Host; start Engine (`IEngineHost.StartAsync`).
5. Show `MainWindow` at **1280 × 800**, centred, `MinWidth = 1024`, `MinHeight = 680`. Open on Devices — or on
   Settings when the Responder could not start (port in use / excluded range), with the reason inline.

## U-3 Window anatomy (top to bottom)

| Strip | Height | Background | Content |
| --- | --- | --- | --- |
| Title bar | 32 | `Surface.TitleBar` #EBEEF2 | 16 px app glyph (two #005FB8 circles joined), "Network Tester" 12 px, caption buttons 46 × 32 (minimise, maximise, close) via `WindowChrome` |
| Tab strip | 44 (min) | transparent over `Surface.Window` | Tabs **Devices · Activity · Settings** (42 high, 0 12 padding, selected = SemiBold #1B1B1B + 2 px #005FB8 bottom border, others #3D3D3D), breadcrumb for Link detail / Run detail ("Devices › Branch-02 › Commission link · today 09:12"), then right-aligned screen actions (toolbar). Bottom hairline #E0E0E0. **No branding header row above it.** |
| Content | * | `Surface.Window` #F3F3F3, padding 12 | Cards on white |
| Status strip | 26 (min) | #EBEEF2, top hairline #E0E0E0, 12 px #3D3D3D | Responder dot + "Listening on 10.1.2.3:47200 since 08:02", "This device: HQ", "Clock: synced ±0.8 ms", a running run ("Latency · Branch-02 · 0:42:10 of 1:00:00", click → Run detail), "Low disk: raw samples paused" badge, right: "Settings › This device" link |

Screen actions live on the tab strip (Devices: **Pair device** primary + **Run self-test**; Settings: **Save**
primary; Activity: filters + **Export CSV**; Link detail: range picker, Edit device, Export CSV, Copy summary,
**Run test** primary; Run detail: **Stop** (danger outline) while running, then Copy summary, Export CSV, **Run
again** primary).

## U-4 Design tokens (`Theme/Tokens.xaml`, PRP 15)

Every colour, size and font in XAML comes from a token. **No hex literal in a view** (a scanning test enforces it).

### Colours

| Key | Value | Use |
| --- | --- | --- |
| `Brush.Accent` | #005FB8 | primary buttons, selected tab underline, links, focus ring, chart p50 / forward line |
| `Brush.AccentHover` | #003E92 | link hover, pairing "waiting" text |
| `Brush.AccentSubtle` | #F0F6FD | selected profile card, current phase row |
| `Brush.AccentBand` | #CFE2F6 | chart min–max / p5–p95 band, code box border |
| `Brush.CodeBox` | #F5F8FC | pairing code box background |
| `Brush.Ok` | #0F7B0F | up / synced / good findings / completed |
| `Brush.Warn` | #9D5D00 | amber values, stopped/partial, older version |
| `Brush.Error` | #C42B1C | unreachable dot, lost-probe ticks, invalid field border |
| `Brush.ErrorText` | #A3261A | inline field errors, danger button text, "above half" line |
| `Brush.Text` | #1B1B1B | body text |
| `Brush.TextSecondary` | #3D3D3D | labels, inactive tabs, status strip |
| `Brush.TextMuted` | #5C5C5C | captions, headers in tables, help lines |
| `Brush.TextDisabled` | #8A8A8A | "—" values, disabled "Run test", hollow not-running dot |
| `Brush.Surface.Window` | #F3F3F3 | window background |
| `Brush.Surface.TitleBar` | #EBEEF2 | title bar, status strip |
| `Brush.Surface.Card` | #FFFFFF | cards, tables, modals |
| `Brush.Surface.TableHeader` | #FAFAFA | table header row |
| `Brush.Surface.Footer` | #F7F7F7 | modal footer |
| `Brush.Surface.ReadOnly` | #F5F5F5 | read-only inputs |
| `Brush.Border` | #E0E0E0 | card borders, header underline, strip hairlines |
| `Brush.BorderRow` | #EDEDED | **hairline row separator**, phase rows, inner dividers |
| `Brush.BorderControl` | #D1D1D1 | buttons, inputs, modal border |
| `Brush.BorderControlBottom` | #8A8A8A | input bottom edge (Fluent style) |
| `Brush.BorderSubtle` | #E5E5E5 | "What will run" box, disabled card, footer top |
| `Brush.ButtonFace` | #FBFBFB | secondary buttons |
| `Brush.ButtonDisabled` | #E5E5E5 / text #6E6E6E | disabled primary |
| `Brush.Scrim` | #52000000 (black 32 %) | modal overlay |
| `Brush.Amber.Background` / `.Border` / `.Text` / `.Strong` | #FFF8E1 / #E9D48A / #5A3E00 / #3D2A00 | load box ≤ 50 % |
| `Brush.Red.Background` / `.Border` / `.Text` / `.Strong` | #FDF3F4 / #E3A6AB / #8A1C14 / #6B140E | load box > 50 %, revoke panel (#F1BBBF border) |
| `Brush.Error.Background` / `.Border` | #FDE7E9 / #F1BBBF | inline error notice (wrong code, timeout) |
| `Brush.Chart.Reverse` | #B85C00 | reverse-direction throughput line, NIC sparkline |
| `Brush.Chart.UnderLoad` | #F1E6D6 | "under load" shaded span |
| `Brush.Chart.Grid` | #EDEDED | chart gridlines |
| `Brush.Chart.RateLine` | #8A8A8A dashed 5 4 | chosen-rate line |
| `Brush.PhaseWaiting` | #C8C8C8 | hollow ring of a waiting phase |

### Typography

`Font.Family` = "Segoe UI Variable Text, Segoe UI" (fallback list in one resource). Monospace
`Font.Mono` = "Consolas" — **only** for fingerprints. Sizes: `Font.Size.Caption` 11, `Font.Size.Small` 12,
`Font.Size.Body` 13 (default), `Font.Size.Section` 14 (card headings, "Devices paired with HQ"),
`Font.Size.Title` 18 (modal and Run detail h1), `Font.Size.Empty` 20 (empty-state heading, pairing address),
`Font.Size.Kpi` 22 (link detail KPI value), `Font.Size.Code` 34 (pairing code, letter-spacing 5). Weights:
Regular and SemiBold (600) only.

### Metrics

| Key | Value |
| --- | --- |
| `Size.ControlHeight` | 30 (buttons, inputs, selects); 36 for the large empty-state / Show a code buttons |
| `Size.TableRow` | Devices table: 24 content + 6 padding (two-line cells allowed); Link detail Runs / Activity: 32 |
| `Size.TableHeaderPadding` | 7 10 (12 px SemiBold #5C5C5C) |
| `Radius.Control` | 4 · `Radius.Card` 6 · `Radius.Modal` 8 |
| `Size.Dot` | 8 (status), 7 (inline status lines), 14 (phase ring) |
| `Spacing` | 4 / 6 / 8 / 10 / 12 / 16 / 20 / 24 |
| `Shadow.Modal` | 0 12 32, 22 % black |
| Modal widths | Pair device 560, Edit device 560 (max height 810), Run test 760, Close app 520 |

## U-5 Implicit styles only (`Theme/Controls.xaml`)

- `Button`, `TextBox`, `ComboBox`, `CheckBox`, `RadioButton`, `DataGrid` (+ row, cell, column header),
  `TabControl`/tab items, `ToolTip`, `ScrollBar`, `Hyperlink`, `ProgressBar`, `Window` get **implicit** styles
  (no `x:Key`) so every screen looks identical without asking. A view never sets `Style="{StaticResource …}"` on
  a basic control to get the house look.
- Variants that are a different concept get a **keyed** style **based on** the implicit one, and only these:
  `Button.Primary` (accent fill, white text), `Button.DangerOutline` (white, #C42B1C border, #A3261A SemiBold
  text: Stop, Revoke…, Remove from this PC…), `Button.Danger` (fill #A3261A: the final "Revoke Branch-02"),
  `RadioButton.Segment` (PRP 19: one segment of a segmented picker, Link detail's range "1 h · 24 h · 7 d · 30 d · Custom…";
  accent fill when checked, a left hairline separator, the group's border drawn around it),
  `Button.Large` (36 high), `Button.LargePrimary` (36 high primary: the empty state's and Pair modal's **Show a code**,
  PRP 16), `Button.Caption` (title-bar buttons), `Button.Link` (hyperlink-looking command:
  "Run test", "Edit", "Open"), `TextBox.Code` (20 px, letter-spacing 4, 40 high), `Text.*` roles
  (`Text.Caption`, `Text.Muted`, `Text.Section`, `Text.Title`, `Text.Fingerprint`).
- **At most one primary button** per modal footer or screen toolbar.
- Disabled primary: #E5E5E5 fill, #6E6E6E text. A disabled command that has a reason shows it (tooltip on the
  disabled link, and inline text where the mockup has it: "Start is off: the other app is closed").
- Focus: 2 px #005FB8 outline, 1 px offset, on every focusable element (`FocusVisualStyle` implicit).

## U-6 Tables (record lists)

- `DataGrid` read-only, no grid lines except a **1 px #EDEDED bottom border per row** (hairline separator), header
  #FAFAFA with a #E0E0E0 bottom border, inside a white card (#E0E0E0 border, radius 6). No alternating rows.
- Every list of records is a **table with a trailing action column** ("Run test · Edit", "Open") that opens a
  centred modal or a screen. Never double-click-to-edit, never a hover-revealed glyph, never a context menu as
  the only way.
- Numeric columns right-aligned. Missing values "—" in #8A8A8A. Stale values (older than their expected update
  interval) turn grey with their age and are never green (FEATURES 2.2).
- Column widths: Devices table uses the mockup's percentages (12/15/8/16/7/6/7/12/7/10 %) at min width 1100,
  horizontally scrollable inside its card below that.

## U-7 Modals (one modal per concept)

- In-window overlay: a full-window `Brush.Scrim` grid with the modal card centred, padding 24 around. Not a
  separate `Window`, never a MessageBox. One modal at a time (`IDialogService`, PRP 15).
- Shell: header (padding 16 20 4–10, 18 px SemiBold title, × close 30 × 30 at right), body (padding 16 20,
  scrolls if needed), footer (#F7F7F7, top border #E5E5E5, padding 12 20; left: hint text 12 px #5C5C5C or a
  danger action; right: secondary then primary).
- Esc = Cancel/close (except while a pairing or a revoke confirmation is in flight); Enter = primary only when it
  is enabled.
- **One modal per concept, create = edit:** Pair device (one modal, two tabs), Edit device (peers only; it holds
  Revoke inline, not a second dialog), Run test (one modal, four profiles), Close app. Confirmations are
  **inline** in the modal (revoke: type the name; heavy test: tick box; Remove from this PC: inline panel in
  Settings).

## U-8 Inline notices and warnings

| Kind | Look | Examples |
| --- | --- | --- |
| Field error | 12 px #A3261A text under the field; field border #C42B1C | "Enter 1 minute to 24 hours." "Enter 5 seconds to 1 hour." "Enter 1 to 800 Mbit/s (the link speed set in Edit device)." |
| Error notice | #FDE7E9 fill, #F1BBBF border, radius 6, padding 8 10, 12 px #8A1C14 | "The code did not match…", "No answer on port 47200 after 5 s…", "A wrong code was tried from 10.50.0.9 · 4 tries left. After 5, pairing closes." |
| Amber load box (≤ 50 %) | #FFF8E1 / #E9D48A, text #5A3E00, strong #3D2A00 | "Users on this link may notice it while it runs. Half of the link or less leaves room for them." |
| Red load box (> 50 %) | #FDF3F4 / #E3A6AB, text #8A1C14 SemiBold, strong #6B140E | "Above half of the link. 600 of 800 Mbit/s leaves little room for real users: …" |
| Danger panel | #FDF3F4 / #F1BBBF, title #8A1C14 | Revoke Branch-02, Remove from this PC… |
| Status line | 7 px dot + 12 px text in the dot's colour | "Responder listening on 10.1.2.3:47200 since 08:02" |

The load box and its texts come from `LoadBoxBuilder` (Domain, PRP 02); views bind, they do not compose text.

## U-9 Dots, findings and state colours

- Reachable: filled 8 px #0F7B0F "Up · 4 s ago"; amber #9D5D00 "Degraded · 60 s"; red #C42B1C SemiBold
  "Unreachable · 2 min"; **hollow grey** ring (1.5 px #8A8A8A) "Not running" + "app closed since 08:40".
- Findings: 8 px dot green/amber/red + 12 px text, line height 17; the "Not tested" line follows a hairline,
  11 px #5C5C5C.
- Phases: done = filled green 14 px; current = 2 px #005FB8 ring + row #F0F6FD SemiBold; waiting = 1.5 px
  #C8C8C8 ring, text #5C5C5C; stopped = filled #9D5D00 "stopped"; not run = waiting ring "not run".
- Run state: Running #005FB8, Completed #0F7B0F, Stopped/partial #9D5D00, Failed #C42B1C. The progress bar
  (4 px, #E0E0E0 track) takes the state colour. "● LIVE" 11 px SemiBold #0F7B0F while running.

## U-10 Charts (ScottPlot.WPF, PRP 18)

- RTT per second: p50 line #005FB8 2 px, min–max band #CFE2F6, lost probes as red #C42B1C 2 px ticks at the
  bottom, under-load span #F1E6D6, gridlines #EDEDED, axis labels 11 px #5C5C5C, height 150. Legend as plain XAML
  chips above the plot (not ScottPlot's legend).
- Throughput per second: forward #005FB8, reverse #B85C00, dashed #8A8A8A chosen-rate line, omit seconds greyed,
  height 130.
- Link detail RTT history: p50 per minute + p5–p95 band, height 200, x-axis in the viewer's local time.
- Sparklines (host metrics): 100 × 18 `Polyline`, 1.5 px, no axes.
- Charts redraw at most once per second from `RunSnapshot`; they never poll the engine.

## U-11 MVVM, DI, navigation

- CommunityToolkit.Mvvm 8.4: `ObservableObject`, partial-property `[ObservableProperty]`, `[RelayCommand]`
  (async commands with `CanExecute` re-evaluated by `[NotifyCanExecuteChangedFor]`).
- View models never touch WPF types (no `Brush`, no `Visibility`, no `Dispatcher`); they expose state enums /
  `Level` and the views map them with converters in `Theme/Converters`. Engine events arrive on engine threads
  and are marshalled through `IUiDispatcher` (one place).
- Composition: `App.xaml.cs` builds the Generic Host; `Composition/AppServiceCollectionExtensions` registers
  views and view models (screens Singleton per tab, modals Transient), `AddNetworkTesterEngine()`,
  `AddNetworkTesterStorage()`, `AddNetworkTesterWindowsPlatform()`.
- Views are `UserControl`s resolved by `DataTemplate` keyed on view-model type (`Shell/ViewTemplates.xaml`).
  Code-behind holds no logic beyond `InitializeComponent` and chart plumbing.
- Navigation (`INavigationService`): `NavTarget.Devices | Activity | Settings | LinkDetail(DeviceId) |
  RunDetail(RunId)`; tabs highlight the owning tab (Link detail and Run detail live under Devices). Leaving Run
  detail never stops a run.
- Every user-visible string is in the view model or Domain text builders, matching FEATURES/mockup wording
  word for word; no resource-file localisation in the MVP.

## U-12 Display formats (`DisplayText`, PRP 02)

| Thing | Format | Example |
| --- | --- | --- |
| RTT / jitter | 1 decimal + " ms" | "12.4 ms", "0.9 / 2.4 ms" |
| Loss | 2 decimals + " %" and "n of N" | "0.42 %", "1 of 2,900" |
| Rate | integer + " Mbit/s"; NIC speeds "1 Gbit/s" | "399 Mbit/s" |
| Percent of link | integer + " %" | "50 %" |
| Duration (typed) | "10 s", "5 min", "1 h", "1 h 30 min", "1 min 5 s" | mockup `fmt()` |
| Elapsed / total | "m:ss" under 1 h, "h:mm:ss" otherwise | "1:18 of about 1:45", "0:42:10 of 1:00:00" |
| Volume | "about N MB" / "about 1.0 GB" | M-13 |
| Wall time | 24 h "09:12"; today → "Today 09:12" (table) / "today 09:12" (breadcrumb); yesterday → "Yesterday 17:40"; older this year → "12 Nov"; else "12 Nov 2025" | — |
| Age | "4 s ago", "2 min", "3 days ago" | — |
| Pair / direction | "HQ ↔ Branch-02", "HQ → Branch-02" (U+2194, U+2192) | — |
| Fingerprint | Consolas, "2B90-44AF-1C7D" | — |
| Pairing code | "4829 1375" (space after 4 digits) | — |
| Ports | "47200–47201" (en dash) | — |

Numbers use the invariant culture with "," thousands separators; times are the viewer's local zone.

## U-13 Close prompt (`CloseApp.dc.html`, PRP 15)

When at least one non-revoked peer exists, closing the window cancels the close and shows the modal:
"Close Network Tester?" — "<peer list> can no longer test this device while Network Tester is closed. Continuous
monitoring to and from <this device> pauses." / "They will see <this device> as **Not running (app closed)**, not
as a broken link, so no alerts are raised." / "On a device that other devices test often, leave Network Tester
open." Buttons: **Close anyway** (secondary), **Keep open** (primary). Close anyway → `IEngineHost.StopAsync(
AppClosing)` (Stop on runs, `Bye` to peers, ≤ 1 s), then exit. Peer list: "A", "A and B", "A, B and C".

## U-14 Testing UI (PRP 22 policy, every UI PRP adds cases)

WPF bindings fail silently, so XAML rules are proved by **text-scanning tests** in App.Tests over
`src/NetworkTester.App/**/*.xaml`:
- `Xaml_NoHexColourLiterals_OutsideTokens` — no `#RRGGBB` outside `Theme/Tokens.xaml`.
- `Xaml_BasicControls_HaveNoKeyedHouseStyle` — no `Style=` on `Button/TextBox/ComboBox/CheckBox/DataGrid` except
  the keyed variants listed in U-5.
- `Xaml_EveryBindingPath_ExistsOnItsViewModel` — `{Binding X}` paths resolve against the `d:DataContext`
  view-model type by reflection (each view declares `d:DataContext="{d:DesignInstance vm:…}"`).
- `Xaml_StyleTargetType_MatchesElement` — a style's `TargetType` matches where it is used.
- `Code_NoMessageBox_ExceptStartupCrash` — `MessageBox.Show` appears only in `App.xaml.cs` (the last-resort
  startup paths: database cannot open, another Windows user already runs the app).
- `Xaml_NoBrandingHeaderRow` — the shell has exactly title bar, tab strip, content, status strip.
View-model tests cover state and wording; at least one off-screen render test per screen (`RenderTargetBitmap`
at 1280 × 800 on an STA thread) checks that key elements are inside the window bounds at the default size.
Verify visually at **1280 × 800, never maximised**.

## U-15 Accessibility

Every interactive element has an `AutomationProperties.Name` (icon buttons: "Minimise", "Maximise", "Close"); the
pairing code exposes "Code 4829 1375"; the profile cards are a radio group; charts expose a text summary as
their automation name (as the mockups' `aria-label`s do); colour is never the only signal (every dot has text).
