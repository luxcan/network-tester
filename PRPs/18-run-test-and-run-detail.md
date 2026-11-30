---
id: 18-run-test-and-run-detail
title: Run test modal and Run detail screen
status: done
depends_on: [04-domain-verdicts-badges-findings, 10-tcp-throughput-under-load, 11-path-mtu, 13-host-metrics-self-test, 15-app-shell-design-system, 17-devices-table-edit-device]
milestone: mvp
confidence: 6/10
---

# PRP 18 — Run test modal and Run detail screen

## 1. Goal

An operator can start every MVP test from the UI and watch it. **Run test** (from a Devices row, the Pair success
"Run Quick check", later Link detail and "Run again") opens the one Run test modal of `TestModal.dc.html`: title
"Run test · HQ ↔ Branch-02", the peer header line (ready / busy with who and until / app closed), four profile
cards (Quick check · Latency · Throughput · Commission link), the typed Latency duration / Commission "Latency
part for", the typed Rate and "Each direction for" with units, "What will run" from `ProfilePlanner`, the granted
values and why from `IRunCoordinator.PreflightAsync`, the amber/red load box with its tick from
`LoadBoxBuilder`, the footer hint, and **Start** → `IRunCoordinator.StartAsync` → the run's **Run detail**
screen. Run detail (`RunDetail.dc.html`) is one full-window screen, identical live and stored: breadcrumb, header
(state, setup, elapsed of total, progress bar), **Stop** while running (≤ 1 s, keeps the partial) or Copy summary
/ Export CSV / **Run again** when finished, the Phases column, Findings with the "Not tested" line, Your notes,
the RTT chart and stats row, the throughput chart and per-stream table, and "Both devices, per second" with
sparklines. The status strip shows a running run and links back to it; the Devices toolbar gains **Run
self-test**.

**Definition of done**
- [x] `NavTarget.RunTest(peer, profile?, again?)` opens the Run test modal; it opens on the requested profile,
      else the peer's last light profile, else Quick check — never on a heavy profile unless "Run again" asked for it.
- [x] Every field message, footer hint, load-box text and tick text equals `RunTestValidator`/`LoadBoxBuilder`
      output (PRP 02) — the view model composes none of them — and matches the mockup's wording.
- [x] The tick clears whenever the rate, its unit-free value, the duration per direction, its unit or the profile
      changes; Start stays disabled with the footer reason until valid and ticked.
- [x] App closed → every card disabled; peer busy with a heavy test → only Throughput and Commission link
      disabled; the header line says why in both cases (FEATURES 2.4).
- [x] A grant below the request shows "Branch-02 allows at most 600 Mbit/s, so the test runs at that." before
      Start, and the load box uses the granted values.
- [x] Start closes the modal and navigates to `NavTarget.RunDetail(runId)`; a start failure is shown inline in the
      modal with every value kept.
- [x] Run detail shows a live run (≤ 1 redraw per second, through `IUiDispatcher`) and a stored run with the same
      layout; Running / Completed / Stopped (partial) / Failed each render per U-9.
- [x] Stop ends the run within 1 s; the current phase reads "stopped", the rest "not run", the state "Stopped by
      a.lee · partial".
- [x] Leaving Run detail never stops the run; the status strip shows "Latency · Branch-02 · 0:42:10 of 1:00:00"
      and returns to it on click.
- [x] Your notes saves only Label and Notes (`IRunStore.SaveNotesAsync`).
- [x] `RttChart` and `ThroughputChart` (ScottPlot.WPF 5) draw from pure chart-data builders that are unit-tested.
- [x] View-model tests for every state, render tests at 1280 × 800, and the three validation commands pass.

## 2. Why

- This is where the product produces its first measured result (README: "the first measured result appears at
  18"): FEATURES 2.4 *Run a test*, *Run detail screen*, *Findings*, *Host metrics on both devices*, 2.7.4
  *Confirm-before-load* (the safety promise: a production link is never loaded by reflex).
- Unblocks PRP 19 (Runs table "Open", Activity test rows, Copy summary / Export CSV wire into this screen) and
  PRP 21 (packaging a complete MVP).
- Design handoff: `TestModal.dc.html`, `RunDetail.dc.html` (read both `renderVals()`), `Flow.dc.html` lane 2 —
  note U-1's *Known discrepancy*: Flow says "Result in the same dialog"; build the Run detail screen.

## 3. Scope

**In scope**
- `NavTarget.RunTest(DeviceId PeerId, ProfileKind? Profile = null, RunRequest? Again = null)` — **extends** PRP 15.
- `Features/RunTest/RunTestViewModel`, `ProfileCardViewModel`, `PhaseLineViewModel`, `RunTestView`.
- `Features/RunDetail/RunDetailViewModel`, `PhaseRowViewModel`, `FindingRowViewModel`, `HostMetricRowViewModel`,
  `StreamRowViewModel`, `HostMetricRows` (pure builder), `RunDetailView` + its toolbar template.
- `Controls/RttChart`, `Controls/ThroughputChart` (ScottPlot.WPF), `Controls/RttChartData`, `RttChartDataBuilder`,
  `Controls/ThroughputChartData`, `ThroughputChartDataBuilder`.
- `StatusStripViewModel` running-run slot (`RunningRunText`, `RunningRunTarget`).
- `DisplayText.RunStateHeader(RunOutcome)` ("Running", "Completed", "Stopped by a.lee · partial", "Failed: app
  closed at Branch-02") — **extends** PRP 02 (contracts.md lists 18 under *Extended by*).
- PRP 16's `RunQuickCheckTarget` line → `new NavTarget.RunTest(peer, ProfileKind.QuickCheck)`.
- Devices toolbar **Run self-test** → `ISelfTestService` (PRP 13) + `NavTarget.Settings("self-test")` (§8 Q8).

**Explicitly out of scope** (owner)
- Validation rules, messages, plan phase lists, load-box texts, volume — **PRP 02** (`RunTestValidator`,
  `ProfilePlanner`, `LoadBoxBuilder`). Grants and their reasons — **PRP 02** `LimitPolicy` via **PRP 08**
  `PreflightAsync`. Findings, badges, verdicts, the Not-tested line — **PRP 04** (delivered in `RunSnapshot`).
- Running the tests, both-ends recording, Stop semantics, orphan recovery — **PRPs 08–13**.
- Copy summary text, CSV export, `IFolderPicker` — **PRP 19**; this PRP places the two buttons and PRP 19 binds
  them (hidden until then, §8 Q6). Link detail's RTT history chart — **PRP 19** (it reuses `RttChart`).
- Self-test results UI — **PRP 20** (Settings › Self-test and storage).
- "Run when free", impact watchdog, Force the path — Phase 2.

## 4. Context

### Design references
| What | Where |
| --- | --- |
| Run test modal, every state | `design/mockups/TestModal.dc.html` markup + `renderVals()` (`defs`, `fmt`, `canStart`, `footHint`, `statusText`) |
| Run detail, Running/Completed/Stopped, per profile | `design/mockups/RunDetail.dc.html` markup + `renderVals()` (phase styles `ok/now/wait/stop`, findings, `notTested`, `clockText`) |
| Profiles, typed fields, load box, busy/closed rules | FEATURES 2.4 *Run a test*; 2.7.4 |
| Run detail contents | FEATURES 2.4 *Run detail screen*, *Findings on a run*, *Host metrics on both devices* |
| Statistics shown | measurement.md M-1…M-13 (stats row), M-17/M-18 (findings, Not tested), M-20 (host rows) |
| Charts | ui-conventions U-10 |
| Modal rules | U-7 (width 760, body scrolls, Enter = Start only when enabled) |
| Dots / phases / run state colours | U-9 |
| Formats | U-12 ("1:18 of about 1:45", "about 1.0 GB", "HQ → Branch-02") |

### Files to read first
| File | Why |
| --- | --- |
| `PRPs/ai_docs/contracts.md` § 3.1 (profiles), § 5.3 (`IRunCoordinator`, `IRunSession`, `RunSnapshot`, `IRunQueries`) | The seams this PRP consumes |
| `src/NetworkTester.Domain/Profiles/*` | `RunRequest`, `RunTestInput`, `RunTestValidation`, `RunTestValidator`, `LoadBox`, `LoadBoxBuilder`, `ProfilePlanner`, `PhasePlan`, `RunPlan` — read the real signatures |
| `src/NetworkTester.Engine/Runs/IRunCoordinator.cs`, `IRunSession.cs`, `RunSnapshot.cs`, `RunPreflight.cs`, `RunSessionEventArgs.cs`, `IRunQueries.cs` | Real shapes (§8 Q1, Q2) |
| `src/NetworkTester.Engine/SelfTest/ISelfTestService.cs` | Toolbar Run self-test |
| `src/NetworkTester.Domain/Runs/*`, `Latency/*`, `Throughput/*`, `HostMetrics/*`, `Findings/*`, `Badges/Level.cs` | Snapshot contents |
| `src/NetworkTester.App/Controls/*`, `Theme/*`, `Dialogs/*`, `Navigation/*`, `Shell/StatusStripViewModel.cs` | PRP 15/17 plumbing (`ModalFrame`, `Sparkline`, `StatusDot`, `InlineNotice`, `LevelToBrushConverter`) |
| `src/NetworkTester.App/Features/Pairing/` / `Devices/` | The two call sites to update (Run Quick check, row Run test) |

### Library / API notes
- **ScottPlot.WPF 5.x** (pin from PRP 00): `ScottPlot.WPF.WpfPlot`; `wpfPlot.Plot.Add.Scatter(xs, ys)` (line;
  `MarkerSize = 0`, `LineWidth = 2`), `Plot.Add.FillY(xs, yLow, yHigh)` (band), `Plot.Add.HorizontalSpan(x1, x2)`
  (shaded x-range — **verify the name/semantics in the pinned version**: in ScottPlot 5 a *horizontal* span covers
  a range of X), `Plot.Add.HorizontalLine(y)` with `LinePattern = LinePattern.Dashed`, `Plot.Add.VerticalLine(x)`
  or short `Plot.Add.Line(x, y0, x, y1)` for lost-probe ticks; `Plot.Axes.SetLimits`, `Plot.Grid.MajorLineColor`,
  `Plot.FigureBackground.Color`, `Plot.DataBackground.Color`, `Plot.Axes.Bottom.TickLabelStyle.FontSize = 11`,
  `wpfPlot.Refresh()`. Disable mouse pan/zoom (`wpfPlot.UserInputProcessor.Disable()` in 5.0.40+; older 5.0.x:
  `wpfPlot.Interaction.Disable()` — **verify**). Colours: `ScottPlot.Color.FromARGB(uint)` built from the token
  `Color.*` resources (PRP 15 task 3), never literals.
- CommunityToolkit.Mvvm: `[RelayCommand(IncludeCancelCommand = true)]` not used for Stop — Stop calls
  `IRunSession.StopAsync`, never cancels the start token.
- `TimeProvider.CreateTimer` for the preflight debounce (300 ms) and the 1 Hz coalescing gate.

### Known gotchas

| # | What bites | Fix |
| --- | --- | --- |
| **G1** | `IRunSession.Updated` fires on an engine thread; marshalling every event and replacing 86,400-point series each time can flood the dispatcher if the engine ever sends faster than 1 Hz (or several runs are live). | Keep `_latest` (Interlocked.Exchange); post one apply only when none is pending (`_applyPending` flag); the apply reads `_latest`. Redraw charts at most once per second (U-10). |
| **G2** | ScottPlot.WPF renders through SkiaSharp into a `WriteableBitmap`; `RenderTargetBitmap` of an off-screen `WpfPlot` may come out blank and SkiaSharp needs its native `libSkiaSharp.dll` in the test output. | Chart **correctness** is tested on `RttChartDataBuilder`/`ThroughputChartDataBuilder` (pure); render tests only assert the chart host's bounds. If App.Tests fails to load SkiaSharp natively, mark chart-hosting render tests `[Trait("Category","Render")]` and record it. |
| **G3** | A 24 h Latency run has 86,400 per-second intervals; a per-second *p50* aggregated to per-minute by averaging breaks "percentiles are never averaged". | The chart draws per-second p50 points as delivered (ScottPlot handles 100k+) and the min–max band (min of mins / max of maxes is legal). Per-minute p50/p95 bands for long runs come from the engine (raw-sample based, M-11) when `RunSnapshot` provides them (§8 Q3) — never computed here. |
| **G4** | `RunSnapshot` lacks fields the screen shows: start/end time (breadcrumb "today 09:12", "finished 09:14"), peer id/name and local name (breadcrumb, legend, host column titles), the chosen rate (dashed "rate 400 Mbit/s"), per-stream stats, label/notes, and the original `RunRequest` (Run again). | Closed in contracts § 5.3 (§8 Q2): `RunSnapshot` carries `StartedUtc`, `PeerId`, `PeerName`, `LocalName`, `Label`, `Notes` and `RunRequest Request` (chosen rate = `Request.RateMbps`). Only the end time and per-stream stats may still need the stored `Run` (`IRunStore.GetAsync`) if PRP 08 did not add them; record which path was used. |
| **G5** | A tick box bound `TwoWay` to `IsConfirmed` keeps its value when the rate changes unless the view model clears it. | Every setter of `RateText`, `DurationPerDirectionText`, `DurationPerDirectionUnit` and `SelectedProfile` sets `IsConfirmed = false` (not the latency duration — the mockup's `setDur` keeps the tick). |
| **G6** | `PreflightAsync` contacts the peer (granted values); calling it on every keystroke floods the control channel. | Debounce 300 ms after the last change, cancel the previous call's token, show the previous grant meanwhile; never call while fields are invalid. Preflight failure (peer unreachable mid-edit) → header line from the failure, Start disabled. |
| **G7** | Start pressed twice (Enter + click) starts two runs. | `StartCommand` is an `IAsyncRelayCommand` (no concurrent executions); `IsCloseBlocked = true` while starting. |
| **G8** | Navigating to Run detail **before** the modal has closed leaves the scrim over the new screen. | Close the modal with the `RunId` first; the caller (`NavigationService`'s modal branch is fire-and-forget) — so `RunTestViewModel` itself calls `INavigationService.NavigateAsync(new NavTarget.RunDetail(id))` **after** `Close(id)` has completed (`await Completion`). |
| **G9** | The Run test modal at 1280 × 800 with Commission link (8 phases + rate + duration + load box) is taller than the window (mockup preview is 860 high). | `ModalFrame` body scrolls; header (title + header line) and footer (hint + Start) stay fixed; render test asserts Start is visible. |
| **G10** | The Run detail page is taller than 800 (mockup preview 1010 high). | The content area is a vertical `ScrollViewer`; the tab strip (with Stop) and the run header stay outside it, so Stop is always visible. |
| **G11** | Wrapping two columns (mockup `flex-wrap`) — at 1024 wide the left column (230–280) plus a 560 main column still fits; below, WPF `Grid` does not wrap. | Two-column `Grid` (`280` / `*`, main `MinWidth=560`); at the 1024 minimum width the page scrolls horizontally inside the content `ScrollViewer` rather than wrapping. |
| **G12** | `IRunSession.Completion` faults if the run fails; awaiting it unguarded crashes the dispatcher continuation. | `try { await session.Completion; } catch (Exception ex) { log }` then reload the stored snapshot either way (a failed run is still stored). |
| **G13** | `TextBox` `inputmode=numeric` does not exist in WPF; typing "1,5" or "1.5" in Latency duration. | Pass raw text and unit to `RunTestValidator` (it owns parsing: invariant culture, `,` accepted as decimal like the mockup's `replace(',', '.')`); the view model never parses numbers itself. |
| **G14** | The Stop button lives in the tab-strip toolbar template, which is bound to the screen view model through `ToolbarTemplateSelector` — a `Command` binding there resolves against the screen VM, not the shell. | Toolbar template `DataContext` is the `RunDetailViewModel` (PRP 15 selector passes the screen as content); bind `StopCommand` directly. |

## 5. Implementation blueprint

### Contracts (exact signatures)

```csharp
// src/NetworkTester.App/Navigation/NavTarget.cs — EXTEND
public sealed record RunTest(DeviceId PeerId, ProfileKind? Profile = null, RunRequest? Again = null) : NavTarget
{ public override NavTarget OwningTab => new Devices(); }

// src/NetworkTester.App/Features/RunTest/ProfileCardViewModel.cs
namespace NetworkTester.App.Features.RunTest;
public sealed partial class ProfileCardViewModel : ObservableObject
{
    public ProfileKind Profile { get; }
    public string Name { get; } public string Description { get; } public string DurationText { get; }   // §5 card texts
    public bool IsHeavy { get; }
    [ObservableProperty] public partial bool IsSelected { get; set; }
    [ObservableProperty] public partial bool IsEnabled { get; set; }
    public IRelayCommand PickCommand { get; }
}
// src/NetworkTester.App/Features/RunTest/PhaseLineViewModel.cs
public sealed record PhaseLineViewModel(string Number, string Name, string Detail);  // from PhasePlan

// src/NetworkTester.App/Features/RunTest/RunTestViewModel.cs
public sealed partial class RunTestViewModel : ModalViewModel<RunId?>
{
    public RunTestViewModel(IRunCoordinator coordinator, IPeerDirectory peers, IDeviceStore devices, ILocalSystemInfo system,
        INavigationService navigation, IUiDispatcher ui, TimeProvider time, ILogger<RunTestViewModel> logger);
    public override Task LoadAsync(NavTarget target, CancellationToken ct);   // NavTarget.RunTest
    public override string Title { get; }                  // "Run test · HQ ↔ Branch-02" (DisplayText.Pair)
    public string HeaderLine { get; }                      // §5 header lines
    public PeerReadiness Readiness { get; }                // Ready / BusyHeavy / AppClosed / Unavailable → dot colour (Ok / Warn / TextMuted / Error)
    public IReadOnlyList<ProfileCardViewModel> Profiles { get; }
    public ProfileKind SelectedProfile { get; }
    // Latency duration (Latency, Commission link)
    public bool ShowsLatencyDuration { get; }
    public string LatencyLabel { get; }                    // "Run for" / "Latency part for"
    public string LatencyHelp { get; }                     // "no load on the link · about 0.1 Mbit/s each way · keep the app open at both ends" / "the idle latency part, before the load"
    [ObservableProperty] public partial string LatencyDurationText { get; set; }        // default "1"
    [ObservableProperty] public partial DurationUnit LatencyDurationUnit { get; set; }  // Minutes | Hours
    public string? LatencyDurationError { get; }           // validator: "Enter 1 minute to 24 hours."
    // Heavy fields (Throughput, Commission link)
    public bool ShowsHeavyFields { get; }
    [ObservableProperty] public partial string RateText { get; set; }                   // default = half the link speed (validator/planner default)
    public string RatePercentText { get; }                 // "50 % of the 800 Mbit/s link speed" (+ " · above half") / "link speed 800 Mbit/s" when invalid
    public bool IsRateAboveHalf { get; }                   // red border + ErrorText percentage line
    public string? RateError { get; }                      // "Enter 1 to 800 Mbit/s (the link speed set in Edit device)."
    [ObservableProperty] public partial string DurationPerDirectionText { get; set; }   // default "10"
    [ObservableProperty] public partial DurationUnit DurationPerDirectionUnit { get; set; } // Seconds | Minutes | Hours
    public string? DurationPerDirectionError { get; }      // "Enter 5 seconds to 1 hour."
    public string? GrantText { get; }                      // "Branch-02 allows at most 600 Mbit/s, so the test runs at that."
    // What will run
    public IReadOnlyList<PhaseLineViewModel> Phases { get; }
    // Load box
    public LoadBox? LoadBox { get; }                       // null for light profiles or when blocked; the view binds its texts and IsRed
    [ObservableProperty] public partial bool IsConfirmed { get; set; }
    public string? StartErrorText { get; }
    public string FooterHint { get; }                      // RunTestValidation.FooterHint, or the blocked text
    [RelayCommand(CanExecute = nameof(CanStart))] Task StartAsync(CancellationToken ct);
    protected override RunId? CancelResult => null;
}
// src/NetworkTester.App/Features/RunTest/DurationUnit.cs — ONLY if PRP 02's RunTestInput does not already define the unit enum (search first).
// src/NetworkTester.App/Features/RunTest/PeerReadiness.cs — public enum { Ready, BusyHeavy, AppClosed, Unavailable }

// src/NetworkTester.App/Features/RunDetail/RunDetailViewModel.cs
namespace NetworkTester.App.Features.RunDetail;
public sealed partial class RunDetailViewModel : ViewModelBase
{
    public RunDetailViewModel(IRunCoordinator coordinator, IRunQueries queries, IRunStore runs, IPeerDirectory peers,
        ILocalSystemInfo system, INavigationService navigation, IUiDispatcher ui, TimeProvider time, ILogger<RunDetailViewModel> logger);
    public override Task LoadAsync(NavTarget target, CancellationToken ct);   // NavTarget.RunDetail
    public override void Unload();                                            // unsubscribe; NEVER stops the run
    public override IReadOnlyList<BreadcrumbPart> Breadcrumb { get; }        // Devices › Branch-02 › Commission link · today 09:12
    // Header
    public string TitleText { get; }          // "Commission link · HQ ↔ Branch-02"
    public RunState State { get; }            // dot + text + progress colour (RunStateToBrushConverter)
    public string StateText { get; }          // DisplayText.RunStateHeader(outcome)
    public string SetupText { get; }          // snapshot.SetupText ("latency 1 min · 400 Mbit/s (50 %) · 10 s each way · started by a.lee on HQ")
    public string ClockText { get; }          // "1:18 of about 1:45" / "24:10 of 1:00:00" / "finished 09:14"
    public double ProgressPercent { get; }    // 0–100
    public bool IsLive { get; } public bool IsEnded { get; }
    [RelayCommand(CanExecute = nameof(CanStop))] Task StopAsync(CancellationToken ct);
    [RelayCommand] Task RunAgainAsync();      // NavTarget.RunTest(peer, profile, Again: request)
    public IAsyncRelayCommand? CopySummaryCommand { get; set; }   // PRP 19 sets; button collapsed while null
    public IAsyncRelayCommand? ExportCsvCommand { get; set; }     // PRP 19 sets
    // Left column
    public ObservableCollection<PhaseRowViewModel> Phases { get; }
    public ObservableCollection<FindingRowViewModel> Findings { get; }
    public string NotTestedLine { get; }
    [ObservableProperty] public partial string? Label { get; set; }
    [ObservableProperty] public partial string? Notes { get; set; }
    public string NotesCaption => "Only the label and notes can change. Measured values never do.";
    [RelayCommand] Task SaveNotesAsync(CancellationToken ct);
    // Main column
    public bool ShowsLatency { get; } public bool ShowsThroughput { get; }
    public RttChartData? Rtt { get; } public string RttAutomationName { get; }       // text summary (U-15)
    public string RttPercentilesText { get; }  // "12.4 / 14.1 / 18.9 ms"
    public string LossGapText { get; }         // "1 of 2,900 · 20 ms"
    public string JitterText { get; }          // "0.9 / 2.4 ms"
    public string LargePacketsText { get; }    // "0 of 290 lost"
    public Level? LargePacketsLevel { get; }
    public ThroughputChartData? Throughput { get; } public string ThroughputAutomationName { get; }
    public string ForwardLegend { get; } public string ReverseLegend { get; } public string RateLegend { get; }  // "HQ → Branch-02", "Branch-02 → HQ", "rate 400 Mbit/s"
    public string ThroughputNowText { get; }   // "now: HQ → Branch-02 399 Mbit/s" / "result: 399 / 398 Mbit/s"
    public ObservableCollection<StreamRowViewModel> Streams { get; }
    public string LocalHostHeader { get; }     // "HQ (this device)"
    public string PeerHostHeader { get; }      // "Branch-02"
    public ObservableCollection<HostMetricRowViewModel> HostRows { get; }
}
public sealed record PhaseRowViewModel(string Name, string ValueText, PhaseState State);          // U-9 ring/fill by State
public sealed record FindingRowViewModel(string Text, Level Level);
public sealed record StreamRowViewModel(string Stream, string ForwardMbps, string ForwardRetransmits, string ForwardRtt,
    string ReverseMbps, string ReverseRetransmits, string ReverseRtt);                            // "—" while running
public sealed record HostMetricRowViewModel(string Label, string LocalText, IReadOnlyList<double>? LocalSpark,
    string PeerText, IReadOnlyList<double>? PeerSpark, bool SparkIsNic);                          // NIC sparkline uses Brush.Chart.Reverse

// src/NetworkTester.App/Features/RunDetail/HostMetricRows.cs  (public static, pure)
public static class HostMetricRows
{
    public static IReadOnlyList<HostMetricRowViewModel> Build(IReadOnlyList<HostMetricsSample> local, IReadOnlyList<HostMetricsSample> peer);
}

// src/NetworkTester.App/Controls/RttChartData.cs
public sealed record RttChartData(
    IReadOnlyList<double> Seconds, IReadOnlyList<double> P50Ms,
    IReadOnlyList<double> BandLowMs, IReadOnlyList<double> BandHighMs, string BandLabel,   // "min–max" (run) / "p5–p95" (PRP 19 history)
    IReadOnlyList<double> LostAtSeconds, IReadOnlyList<(double From, double To)> UnderLoad,
    IReadOnlyList<(double From, double To, string Label)> Gaps,                              // PRP 19 (app closed / host down / latency run); empty here
    double TotalSeconds, bool XIsWallClock);                                                 // false = "m:ss" from run start; true = local time (PRP 19)
// src/NetworkTester.App/Controls/RttChartDataBuilder.cs  (public static, pure)
public static class RttChartDataBuilder { public static RttChartData FromRun(RunSnapshot snapshot); }
// src/NetworkTester.App/Controls/ThroughputChartData.cs
public sealed record ThroughputChartData(
    IReadOnlyList<double> ForwardSeconds, IReadOnlyList<double> ForwardMbps, IReadOnlyList<bool> ForwardIsOmit,
    IReadOnlyList<double> ReverseSeconds, IReadOnlyList<double> ReverseMbps, IReadOnlyList<bool> ReverseIsOmit,
    double? RateMbps, double TotalSeconds);
// src/NetworkTester.App/Controls/ThroughputChartDataBuilder.cs (public static, pure)
public static class ThroughputChartDataBuilder { public static ThroughputChartData FromRun(RunSnapshot snapshot, double? chosenRateMbps); }
// src/NetworkTester.App/Controls/RttChart.xaml(.cs), ThroughputChart.xaml(.cs) — UserControl hosting a WpfPlot; DP `Data`; redraw on change.

// src/NetworkTester.Domain/Formatting/DisplayText.cs — EXTEND
public static string RunStateHeader(RunOutcome outcome);   // Running → "Running"; Completed → "Completed"; Stopped → "Stopped by a.lee · partial"
                                                           // (or "Stopped: app closed at Branch-02 · partial"); Failed → outcome reason "Failed: app closed at Branch-02"
```

### Run test — texts and rules (from `TestModal.dc.html`)

Profile cards (2 × 4 grid → `UniformGrid Columns="4"`, gap 8; radio group: `AutomationProperties.Name` "Profile",
each card a `RadioButton` with a local template — selected: 2 px `Accent` border + `AccentSubtle` fill; disabled:
`BorderSubtle` border, `Surface.Footer` fill, opacity 0.6):

| Profile | Name | Description | Duration line | Heavy |
| --- | --- | --- | --- | --- |
| QuickCheck | Quick check | Connect time and latency. No load on the link. | about 30 s | no |
| Latency | Latency | Full UDP echo: RTT, loss by direction, jitter. You choose how long. | 1 min to 24 h | no |
| Throughput | Throughput | TCP, one direction after the other. You choose rate and time. | 10 s to 1 h each way · loads link (§8 Q9) | yes |
| CommissionLink | Commission link | Everything, plus latency while loaded. You choose rate and times. | about 2 min by default · loads link | yes |

Header line (12 px, 7 px dot):

| Peer state (from `RunPreflight` + `PeerStatus`) | Colour | Text |
| --- | --- | --- |
| Ready | Ok | "Branch-02 is up · v1.0.0 · last test 09:12" ("· last test …" omitted when none; date per U-12) |
| Busy with a heavy test (`BusyInfo`) | Warn | "Branch-02 is running a heavy test for r.singh (from Branch-03) until 09:40. Quick check and Latency still work." |
| App closed (`NotRunning`) | TextMuted | "DR-Site's app is closed since 08:40. Ask someone there to open Network Tester." (straight apostrophe, §8 Q10) |
| Unreachable / one-way / other `RunTestDisabledReason` | Error | `PeerStatus.RunTestDisabledReason` verbatim; every card disabled |
| Throughput not allowed by the peer (`TestRejectReason.NotAllowed` in preflight) | Warn | "Branch-02 does not allow throughput tests from HQ. Quick check and Latency still work." (§8 Q11) |
| This device is serving a heavy test | Warn | "HQ is serving a heavy test for r.singh (from Branch-03) until 09:40. Quick check and Latency still work." (§8 Q11) |

Latency duration row: bold "Duration" + help (12 `TextMuted`); then label (13 `Text`) + `TextBox` width 90 +
`ComboBox` (minutes / hours) + hint "recommended 1 minute · up to 24 hours"; error under it in
`Text.FieldError`, `FieldState.IsInvalid` on the box.

Heavy rows (label column 150 wide, SemiBold): "Rate" + box 90 + "Mbit/s" + `RatePercentText` (12; `ErrorText`
when above half); error indented 158. "Each direction for" + box 90 + `ComboBox` (seconds / minutes / hours) +
"recommended 10 seconds · up to 1 hour"; error indented 158. `GrantText` (12, `Warn`) under the rate row.

"What will run": bold heading; box `BorderSubtle` radius 6; rows 30 high with a `BorderRow` hairline: number
(20 wide, 12 `TextMuted`), name, detail (12 `TextMuted`) — exactly `RunPlan.Phases[i].DisplayName` / `Detail`.

Load box (`LoadBox` from `LoadBoxBuilder`, view only binds): `InlineNotice Kind=Amber|Red` padding 12, gap 8:
three columns "Rate" (18 SemiBold) / "Load" (14 SemiBold, two lines) / "Data sent" (18 SemiBold) with 12 px
labels; the warning line (SemiBold when red); the long-load line when present; the `CheckBox` with the tick text.

Footer: hint left; **Cancel** (secondary) and **Start** (`Button.Primary`, `IsDefault`). Hints come from
`RunTestValidation.FooterHint`; when blocked the view model shows "Start is off: the other app is closed" /
"Start is off: the device is busy with a heavy test" (mockup) — if PRP 02's validator already returns those for a
blocked input, use it and do not duplicate.

### Run detail — texts and rules (from `RunDetail.dc.html`)

- Breadcrumb: `Devices` (→ Devices) › `<peer>` (→ LinkDetail) › **"<profile name> · <start wall time>"** (U-12
  breadcrumb form "today 09:12").
- Toolbar (tab strip, right): running → **Stop** (`Button.DangerOutline`, 12 px square glyph, `AutomationProperties.Name="Stop"`);
  ended → Copy summary · Export CSV (collapsed while their commands are null) · **Run again** (`Button.Primary`).
- Header (padding 10 12 0, gap 12): h1 `Text.Title` TitleText; state dot 8 + StateText SemiBold in the state
  colour; SetupText 12 `TextMuted`; star; ClockText 12 `TextMuted`; then a 4 px `ProgressBar` with
  `Foreground` = state brush.
- Clock text: running → `DisplayText.Clock(elapsed, total, isEstimate)` where `isEstimate` is true for Quick
  check and Commission link and false for Latency and Throughput ("1:18 of about 1:45", "24:10 of 1:00:00",
  "0:09 of 0:24"; §8 Q12); ended → "finished 09:14".
- Phases card: rows `MinHeight` 26, gap 8, 14 px ring/fill per U-9 (`PhaseStateToBrushConverter` from PRP 15);
  current row `AccentSubtle` fill, SemiBold, radius 4; value 11 `TextMuted`. Texts are `PhaseProgress.DisplayName`
  and `ValueText` verbatim ("Find MTU 1,400 B", "6 of 10 s", "stopped", "not run", "both devices").
- Findings card: 8 px dot (`LevelToBrushConverter`) + 12 px text, line height 17; hairline; `NotTestedLine` 11
  `TextMuted` (from `RunSnapshot.NotTestedLine`).
- Your notes (ended only): "Label" `TextBox`, "Notes" `TextBox` (`AcceptsReturn`, 3 lines, `TextWrapping=Wrap`),
  `NotesCaption` `Text.Caption`, **Save notes** `Button.Primary` right-aligned (a card action, not the toolbar —
  U-5's one-primary rule is per toolbar/footer).
- RTT card (Quick check, Latency, Commission link): heading "Round-trip time, per second"; XAML legend chips
  p50 (14 × 2 `Accent`), min–max (14 × 8 `AccentBand`), lost probe (2 × 10 `Error`), under load (14 × 8
  `Chart.UnderLoad`); "● LIVE" 11 SemiBold `Ok` while `IsLive`; `RttChart` 150 high; stats row (4 columns, top
  hairline): "RTT p50 / p95 / p99", "Loss · longest gap", "Jitter (mean / worst second)", "Large packets (1,300 B)"
  — values from `Summary.Latency` small-probe stats via `DisplayText` ("—" for a gated percentile, M-3).
- Throughput card (Throughput, Commission link): heading "Throughput, per second"; legend chips forward (`Accent`),
  reverse (`Chart.Reverse`), dashed rate (`Chart.RateLine`); `ThroughputNowText` right; `ThroughputChart` 130 high;
  per-stream `DataGrid` (implicit style): Stream · "HQ → Branch-02" · Retransmits · TCP RTT · "Branch-02 → HQ" ·
  Retransmits · TCP RTT, numbers right-aligned.
- Host card (every profile): heading "Both devices, per second" + "so you can tell a busy PC from a busy link";
  `DataGrid` columns: label · LocalHostHeader · spark (110) · PeerHostHeader · spark (110). Rows from
  `HostMetricRows.Build` (M-20):

| Row label | Value (last sample; deltas summed over the run for counters, §8 Q13) | Spark |
| --- | --- | --- |
| CPU total · busiest core | "18 % · 31 %" | busiest core % |
| Network Tester's own CPU | "6 %" | — |
| Network card · now in / out | "Ethernet 1 Gbit/s · 12 / 401 Mbit/s" (name, `DisplayText` NIC speed, duplex "half duplex" appended only when half) | in + out Mbit/s, `Chart.Reverse` |
| Other traffic on the PC | "3 Mbit/s" | — |
| Card errors · discards | "0 · 0" | — |
| UDP receive drops · TCP retransmits | "0 · 0.01 %" | — |
| Connection | "Wired · no VPN client · clock ±0.8 ms" ("Wi-Fi 62 % · …", "VPN client adapter · …") | — |

  Peer column "—" for every row when there are no peer samples (peer lacks `host-metrics-v1`). Sparklines are
  decimated to ≤ 100 points by bucket **max** (CPU/NIC are not percentiles; max keeps spikes visible).

### Task list — in order

1. **READ** the real `RunPreflight`, `RunSnapshot`, `RunSessionEventArgs`, `IRunQueries`, `RunTestValidator`,
   `LoadBoxBuilder`, `ProfilePlanner`, `RunTestInput`, `ISelfTestService`; adapt §5 names; list every missing
   field in *Deviations* and in the reply to the orchestrator (G4, §8 Q1–Q3).
2. **MODIFY** `src/NetworkTester.Domain/Formatting/DisplayText.cs` — `RunStateHeader`; Domain tests.
3. **MODIFY** `src/NetworkTester.App/Navigation/NavTarget.cs` — `RunTest`.
4. **CREATE** `src/NetworkTester.App/Controls/RttChartData.cs`, `RttChartDataBuilder.cs`, `ThroughputChartData.cs`,
   `ThroughputChartDataBuilder.cs` (pure; tests first).
5. **CREATE** `src/NetworkTester.App/Controls/RttChart.xaml(.cs)`, `ThroughputChart.xaml(.cs)` — code-behind is
   chart plumbing only (U-11): build the plot from `Data`, colours from `Application.Current.FindResource("Color.Accent")`
   etc., axis labels 11 px `TextMuted`, gridlines `Chart.Grid`, no ScottPlot legend, input disabled; X axis ticks
   "m:ss"/"h:mm" from run start (`XIsWallClock=false`) or local time (`true`, PRP 19). Omit seconds of throughput
   drawn as a separate segment in `TextDisabled`. `AutomationProperties.Name` bound from the view.
6. **CREATE** `src/NetworkTester.App/Features/RunTest/PeerReadiness.cs`, (`DurationUnit.cs` only if absent in
   Domain), `ProfileCardViewModel.cs`, `PhaseLineViewModel.cs`, `RunTestViewModel.cs`, `RunTestView.xaml(.cs)`
   (`ModalFrame`, width `Size.Modal.RunTest`).
7. **CREATE** `src/NetworkTester.App/Features/RunDetail/PhaseRowViewModel.cs`, `FindingRowViewModel.cs`,
   `StreamRowViewModel.cs`, `HostMetricRowViewModel.cs`, `HostMetricRows.cs`, `RunDetailViewModel.cs`,
   `RunDetailView.xaml(.cs)`.
8. **MODIFY** `src/NetworkTester.App/Shell/ViewTemplates.xaml` — `RunTestViewModel` → `RunTestView`,
   `RunDetailViewModel` → `RunDetailView`, `Toolbar.RunDetailViewModel` (Stop / Copy summary / Export CSV / Run again),
   and extend `Toolbar.DevicesViewModel` with **Run self-test** (secondary, clock glyph, after Pair device).
9. **MODIFY** `src/NetworkTester.App/Shell/StatusStripViewModel.cs` — subscribe to `IRunCoordinator.RunStarted` /
   `RunEnded` and the newest active session's `Updated` (via `IUiDispatcher`): `RunningRunText` =
   "<profile> · <peer> · <clock text>" ("Latency · Branch-02 · 0:42:10 of 1:00:00"), `RunningRunTarget` =
   `RunDetail(id)`; null when no run is active (§8 Q7).
10. **MODIFY** `src/NetworkTester.App/Features/Devices/DevicesViewModel.cs` — `RunSelfTestCommand`
    (`ISelfTestService` start, then `NavTarget.Settings("self-test")`); row `RunTestCommand` already targets
    `NavTarget.RunTest` (PRP 17).
11. **MODIFY** `src/NetworkTester.App/Features/Devices/DevicesViewModel.cs` (or wherever PRP 16 put it) — replace
    `RunQuickCheckTarget` with `new NavTarget.RunTest(peer, ProfileKind.QuickCheck)`.
12. **MODIFY** `src/NetworkTester.App/Composition/AppServiceCollectionExtensions.cs` —
    `AddKeyedTransient<ViewModelBase, RunTestViewModel>(typeof(NavTarget.RunTest))`, replace the RunDetail
    placeholder with `AddKeyedTransient<ViewModelBase, RunDetailViewModel>(typeof(NavTarget.RunDetail))`.
13. **CREATE** tests (§6); add `FakeRunCoordinator`, `FakeRunSession`, `FakeRunQueries`, `FakeRunStore`,
    `FakeSelfTestService`, `SnapshotBuilder` (fluent test data for the four mockup states) to App.Tests `Support/`.
14. Run §6 until green.

### Pseudocode for the non-obvious parts

```csharp
// RunTestViewModel — one recompute for every field change (UI thread)
private void Recompute()
{
    var input = new RunTestInput(SelectedProfile, LatencyDurationText, LatencyDurationUnit, RateText,
                                 DurationPerDirectionText, DurationPerDirectionUnit, IsConfirmed);   // shape per PRP 02
    _validation = RunTestValidator.Validate(input, _link);                // messages, CanStart, FooterHint, parsed values or defaults
    LatencyDurationError = _validation.ErrorFor(RunTestField.LatencyDuration);   // adapt to PRP 02's ValidationMessage list
    RateError = ...; DurationPerDirectionError = ...;
    var request = _validation.ToRequest(_peerId, _startedBy);             // or build RunRequest from parsed/default values
    var plan = ProfilePlanner.Plan(request, _localName, _peerName, _link);
    Phases = plan.Phases.Select((p, i) => new PhaseLineViewModel((i + 1).ToString(CultureInfo.InvariantCulture), p.DisplayName, p.Detail)).ToList();
    LoadBox = plan.IsHeavy && !IsBlocked ? LoadBoxBuilder.Build(request, _grant, _link, _localName, _peerName) : null;
    FooterHint = IsBlocked ? BlockedHint() : _validation.FooterHint;
    StartCommand.NotifyCanExecuteChanged();
    SchedulePreflight();                                                  // G6
}
private bool CanStart() => !IsBlocked && !SelectedCard.IsBlocked && _validation.CanStart && !StartCommand.IsRunning;

private async Task StartAsync(CancellationToken ct)
{
    IsCloseBlocked = true; StartErrorText = null;
    try
    {
        var session = await _coordinator.StartAsync(_validation.ToRequest(_peerId, _startedBy), ct);
        if (!SelectedCardIsHeavy) await _peers.SaveLinkSettingsAsync(_link with { LastLightProfile = SelectedProfile }, ct);
        IsCloseBlocked = false;
        Close(session.Id);
        await Completion;                                                 // G8: scrim gone first
        await _navigation.NavigateAsync(new NavTarget.RunDetail(session.Id), CancellationToken.None);
    }
    catch (Exception ex) when (ex is not OperationCanceledException)
    {
        LogRunStartFailed(Logger, ex);                                    // no user values logged beyond profile kind
        StartErrorText = "Could not start: " + ex.Message;               // engine exceptions carry user text (P-11 / reject reasons)
    }
    finally { IsCloseBlocked = false; }
}
// Initial profile (LoadAsync): target.Again?.Profile ?? target.Profile ?? link.LastLightProfile ?? QuickCheck;
// with Again: fill the fields from the request (durations, rate) — the tick stays cleared (FEATURES 2.4 Run again).

// RunDetailViewModel.LoadAsync
_runId = ((NavTarget.RunDetail)target).RunId;
_session = _coordinator.ActiveRuns.FirstOrDefault(s => s.Id == _runId);
if (_session is not null)
{
    _session.Updated += OnUpdated;                                         // engine thread
    Apply(_session.Current);
    _ = WatchCompletionAsync(_session);                                    // G12 — never fire-and-forget without the try/catch inside
}
else Apply(await _queries.LoadSnapshotAsync(_runId, ct) ?? throw new InvalidOperationException("Run not found")); // RunSafeAsync shows "Could not open the run: …"
// G4: start time, peer id and names, label, notes and the RunRequest now come from RunSnapshot itself
// (contracts § 5.3, owner 08) — no second store read for the header or Run again.

private void OnUpdated(object? s, RunUpdatedEventArgs e)                  // G1
{
    Volatile.Write(ref _latest, ((IRunSession)s!).Current);
    if (Interlocked.Exchange(ref _applyPending, 1) == 0)
        _ui.Post(() => { Interlocked.Exchange(ref _applyPending, 0); Apply(Volatile.Read(ref _latest)!); });
}

private async Task WatchCompletionAsync(IRunSession session)
{
    try { await session.Completion; } catch (Exception ex) { LogRunEndedWithError(Logger, ex); }
    var stored = await _queries.LoadSnapshotAsync(session.Id, CancellationToken.None);
    _ui.Post(() => { session.Updated -= OnUpdated; if (stored is not null) Apply(stored); });   // what was seen live = what history shows
}

private async Task StopAsync(CancellationToken ct) => await _session!.StopAsync(_system.UserName, ct);  // ≤ 1 s by contract; button disabled meanwhile

// CA1848/CA1873 are errors: [LoggerMessage] source-generated partial methods only (CLAUDE.md Conventions).
// Static form with an ILogger parameter, because the logger lives on ViewModelBase, not in a field of this class.
[LoggerMessage(Level = LogLevel.Warning, Message = "Run start failed")]
private static partial void LogRunStartFailed(ILogger logger, Exception ex);       // RunTestViewModel
[LoggerMessage(Level = LogLevel.Information, Message = "Run ended with an error")]
private static partial void LogRunEndedWithError(ILogger logger, Exception ex);    // RunDetailViewModel
```

### Integration points
| Concern | Change |
| --- | --- |
| DI | keyed transient `RunTestViewModel` (`NavTarget.RunTest`) and `RunDetailViewModel` (`NavTarget.RunDetail`) |
| Navigation | `NavTarget.RunTest` added; PRP 16's Run Quick check and PRP 17's row Run test now open the modal |
| Status strip | `RunningRunText` / `RunningRunTarget` filled (contracts.md § 7: 18 adds the running-run link) |
| Devices toolbar | **Run self-test** added (contracts.md has no owner for this button — §8 Q8) |
| Domain | `DisplayText.RunStateHeader` |
| PRP 19 hooks | `RunDetailViewModel.CopySummaryCommand` / `ExportCsvCommand` settable; `RttChart` + `RttChartData` reused by Link detail |
| Data written | `LinkSettings.LastLightProfile` (through `IPeerDirectory.SaveLinkSettingsAsync`) and run Label/Notes (`IRunStore.SaveNotesAsync`), both in `data\networktester.db`. Runs and samples are written by the engine. Nothing outside the app folder. |

## 6. Validation loop

### Level 1 — build & style
```bash
dotnet format NetworkTester.sln
dotnet build NetworkTester.sln -warnaserror
dotnet format NetworkTester.sln --verify-no-changes
```

### Level 2 — tests (App.Tests unless noted; PRP 22 conventions; `SnapshotBuilder` reproduces the mockup data)

| Test | Asserts |
| --- | --- |
| `DisplayTextTests.RunStateHeader_EachOutcome_MatchesRunDetailMockup` (Domain.Tests, theory) | "Running", "Completed", "Stopped by a.lee · partial", "Failed: app closed at Branch-02" |
| `RunTestViewModelTests.Load_NoProfileGiven_OpensOnQuickCheck` | — |
| `RunTestViewModelTests.Load_LastLightProfileLatency_OpensOnLatency` | from `LinkSettings.LastLightProfile` |
| `RunTestViewModelTests.Load_LastProfileHeavy_StillOpensOnQuickCheck` | heavy never preselected |
| `RunTestViewModelTests.Load_RunAgainHeavy_OpensOnItWithValuesAndNoTick` | Commission link, "400", "10" seconds, `IsConfirmed` false |
| `RunTestViewModelTests.Title_UsesPairText` | "Run test · HQ ↔ Branch-02" |
| `RunTestViewModelTests.HeaderLine_EachPeerState_Theory` | the six header texts of §5 and their `Readiness` |
| `RunTestViewModelTests.AppClosed_DisablesEveryCardAndStart` | all `IsEnabled` false; footer "Start is off: the other app is closed" |
| `RunTestViewModelTests.BusyHeavy_DisablesOnlyHeavyCards` | Quick check/Latency enabled, Start works for them; selecting is impossible for heavy; footer for a heavy selection "Start is off: the device is busy with a heavy test" |
| `RunTestViewModelTests.Cards_TextsMatchMockup` | names, descriptions, duration lines of §5 table |
| `RunTestViewModelTests.Phases_EachProfile_ComeFromPlanner` | QuickCheck: Connecting · Connect time "10 tries" · Latency "30 s at 50 pps · small + large packets" · Saving; Commission with 10 s: the 8 rows incl. "Throughput HQ → Branch-02 (with latency)" "2 s warm-up + 10 s" (via real `ProfilePlanner`) |
| `RunTestViewModelTests.LatencyDuration_OutOfRange_ShowsValidatorMessage` | "0", "25" hours → "Enter 1 minute to 24 hours."; Start disabled |
| `RunTestViewModelTests.Rate_OutOfRange_ShowsValidatorMessage` | "0", "801" → "Enter 1 to 800 Mbit/s (the link speed set in Edit device)."; footer "Fix the rate or duration above to start" |
| `RunTestViewModelTests.Rate_AboveHalf_RedBoxAndPercentLine` | "600" of 800 → `IsRateAboveHalf`, "75 % of the 800 Mbit/s link speed · above half", red `LoadBox`, tick text "I understand this uses 75 % of the production link and will affect users for about 20 s" |
| `RunTestViewModelTests.Rate_AtHalf_AmberBox` | "400" → amber, "Users on this link may notice it while it runs. Half of the link or less leaves room for them.", "I understand this loads the production link for about 20 s", volume "about 1.0 GB" |
| `RunTestViewModelTests.DurationPerDirection_Over5Minutes_AddsLongLoadLine` | "6" minutes → "Long load: Branch-02 can refuse a duration above its own limit, and Stop ends it at any time." |
| `RunTestViewModelTests.BlankLinkSpeed_DefaultsTo50AndCapsAt100` | `RateText` "50"; "101" invalid |
| `RunTestViewModelTests.Tick_ClearedByRateDurationUnitAndProfileChanges_Theory` | each change sets `IsConfirmed` false; a latency-duration change does not (G5) |
| `RunTestViewModelTests.Heavy_NotTicked_FooterAsksForTick` | "Tick the confirmation above to start"; ticked → "Total about 24 s · Stop ends it within 1 s and keeps what was measured" (validator text) |
| `RunTestViewModelTests.Preflight_GrantBelowRequest_ShowsGrantTextAndUsesGrantInLoadBox` | "Branch-02 allows at most 600 Mbit/s, so the test runs at that."; LoadBox rate "600 Mbit/s (75 %)" |
| `RunTestViewModelTests.Preflight_DebouncedAndCancelled` | three rate edits within 300 ms (FakeTimeProvider) → one `PreflightAsync` call; the earlier token cancelled (G6) |
| `RunTestViewModelTests.Start_Success_ClosesThenNavigatesToRunDetail` | modal completed with the id **before** `NavigateAsync(RunDetail(id))` is called (G8) |
| `RunTestViewModelTests.Start_LightProfile_SavesLastLightProfile` / `Start_Heavy_DoesNotSave` | — |
| `RunTestViewModelTests.Start_CoordinatorThrows_ShowsInlineErrorKeepsValues` | `StartErrorText`, fields unchanged, modal open, `IsCloseBlocked` false |
| `RunTestViewModelTests.Start_DoubleInvoke_StartsOnce` | G7 |
| `RttChartDataBuilderTests.FromRun_SecondsWithLoss_MapsP50BandAndLostTicks` | seconds 0..n, P50 = interval p50 ms, band = min/max, a second with lost > 0 appears in `LostAtSeconds` |
| `RttChartDataBuilderTests.FromRun_LoadedSpans_MapsToUnderLoad` | spans in seconds from run start |
| `RttChartDataBuilderTests.FromRun_NoIntervals_EmptySeries` | no throw, `TotalSeconds` from the estimate |
| `RttChartDataBuilderTests.FromRun_NeverAveragesPercentiles` | builder output P50 values ⊆ input interval p50 values (no derived p50) |
| `ThroughputChartDataBuilderTests.FromRun_BytesPerSecond_ToMbpsAndOmitFlags` | 50,000,000 B in 1 s → 400 Mbit/s; omit seconds flagged; forward/reverse split by direction; rate line from the chosen rate |
| `HostMetricRowsTests.Build_MockupSample_MatchesRowTexts` | the 7 labels and "18 % · 31 %", "6 %", "Ethernet 1 Gbit/s · 12 / 401 Mbit/s", "3 Mbit/s", "0 · 0", "0 · 0.01 %", "Wired · no VPN client · clock ±0.8 ms" |
| `HostMetricRowsTests.Build_NoPeerSamples_PeerColumnDashes` | — |
| `HostMetricRowsTests.Build_LongRun_SparklinesDecimatedToMax100PointsKeepingMax` | a single 98 % spike survives decimation |
| `RunDetailViewModelTests.Load_ActiveRun_ShowsLiveRunningState` (Commission running mockup) | StateText "Running", ClockText "1:18 of about 1:45", phases with "HQ → Branch-02" Current "6 of 10 s", rest Waiting; three live findings; Stop enabled; notes hidden |
| `RunDetailViewModelTests.Load_StoredCompleted_ShowsEndedLayout` | "Completed", "finished 09:14", Copy/Export hidden until set, Run again present, notes shown, "result: 399 / 398 Mbit/s" |
| `RunDetailViewModelTests.Load_StoppedPartial_ShowsStoppedAndNotRun` | "Stopped by a.lee · partial"; phases "stopped" / "not run"; progress colour Warn |
| `RunDetailViewModelTests.Load_Failed_ShowsReason` | "Failed: app closed at Branch-02", Error colour |
| `RunDetailViewModelTests.Load_UnknownRun_ShowsError` | `ErrorText` "Could not open the run: …" |
| `RunDetailViewModelTests.Profile_DeterminesCharts_Theory` | QuickCheck/Latency → RTT only; Throughput → throughput only; Commission → both; host card always |
| `RunDetailViewModelTests.Updated_ManyEventsOnEngineThread_AppliesLatestOncePerPost` | 50 events before the dispatcher runs → one apply with the last snapshot (G1) |
| `RunDetailViewModelTests.Stop_CallsSessionStopWithUserName` | `StopAsync("a.lee")`; button disabled while running |
| `RunDetailViewModelTests.Completion_ReloadsStoredSnapshot` | after `Completion` completes, `LoadSnapshotAsync` called and `IsLive` false |
| `RunDetailViewModelTests.Completion_Faulted_StillReloads` | G12 |
| `RunDetailViewModelTests.Unload_DoesNotStopRun_AndUnsubscribes` | no `StopAsync`; later events change nothing |
| `RunDetailViewModelTests.SaveNotes_SavesOnlyLabelAndNotes` | `IRunStore.SaveNotesAsync(id, "Before QoS change", "Baseline…")` |
| `RunDetailViewModelTests.RunAgain_NavigatesWithRequest` | `NavTarget.RunTest(peer, Commission, Again: request)` |
| `RunDetailViewModelTests.Breadcrumb_ThreeParts` | "Devices" → Devices, "Branch-02" → LinkDetail, "Commission link · today 09:12" current |
| `RunDetailViewModelTests.StatsRow_GatedPercentile_ShowsDash` | too few samples for p99 → "12.4 / 14.1 / — ms" |
| `StatusStripViewModelTests.RunStarted_ShowsRunningRunAndTarget` / `RunEnded_ClearsIt` | "Latency · Branch-02 · 0:42:10 of 1:00:00" |
| `DevicesViewModelTests.RunSelfTest_StartsServiceAndNavigatesToSettings` | — |
| `XamlScanTests.RunTestAndRunDetail_ContainMockupHeadings` | "What will run", "Round-trip time, per second", "Throughput, per second", "Both devices, per second", "so you can tell a busy PC from a busy link", "Phases", "Findings", "Your notes", "Save notes" |
| PRP 22's U-14 tests | green (charts expose `AutomationProperties.Name`) |
| `RunTestRenderTests.CommissionHeavyRed_At1280x800_StartVisibleBodyScrolls` (STA) | Start and Cancel inside the window; body scroll viewer extent > viewport (G9) |
| `RunDetailRenderTests.CommissionRunning_At1280x800_HeaderStopPhasesInsideWindow` | Stop, the state text and the first phase row inside the window; content scrolls (G10). Chart pixels not asserted (G2). |

```bash
dotnet test tests/NetworkTester.Domain.Tests -c Release
dotnet test tests/NetworkTester.App.Tests -c Release
dotnet test NetworkTester.sln -c Release
```

### Level 3 — run it (two paired throwaway copies; on a test network, never a production link)
At 1280 × 800, not maximised:
- [ ] Devices › Run test: opens on Quick check, header "… is up · v1.0.0"; Start → Run detail live, RTT chart
      grows each second, "● LIVE", phases advance, Completed with findings and "Not tested: load (run Commission
      link), QoS classes, other times of day (see monitoring)."
- [ ] Throughput at a low rate (e.g. 5 Mbit/s on a 10 Mbit/s link speed set in Edit device): amber box, tick
      required, Start → both directions charted; result line and per-stream table filled.
- [ ] Type 6 Mbit/s: red box with the percentage tick text; change the rate: tick cleared.
- [ ] Start a 5 min Latency run, go to Activity tab: status strip shows "Latency · <peer> · m:ss of 5:00"; click it:
      back on Run detail; Stop: within 1 s "Stopped by <user> · partial", "stopped"/"not run".
- [ ] On the peer, close the app during a run: this side ends "Stopped: app closed at <peer> · partial".
- [ ] Save notes, reopen the run (Activity/Link detail when PRP 19 exists, else via status-strip history): notes kept.
- [ ] Commission link at 1280 × 800: the modal scrolls, Start stays visible; Run detail scrolls, Stop stays visible.

## 7. Anti-patterns

- ❌ Never compose a validation message, footer hint, load-box sentence, phase list, finding or Not-tested line
  in the view model — bind Domain output (PRP 02/04). One validator for UI and Responder.
- ❌ Never start a heavy profile without the tick, never keep the tick after a rate/duration change, never warn
  with a MessageBox (FEATURES 2.7.4).
- ❌ Never average percentiles for a chart band or a stats row; never recompute a stored run's values or verdicts.
- ❌ Never stop a run because its screen was left or unloaded.
- ❌ No "upload/download" wording; directions are "HQ → Branch-02".
- ❌ No polling the engine for charts: redraw from `RunSnapshot` on `Updated`, ≤ 1 Hz (U-10).
- ❌ No colour literals in chart code — tokens via `Color.*` resources.
- ❌ No Phase 2 controls (Run when free, source address, certification) "for later".

## 8. Open questions

| # | Question | Blocking? | Default if unanswered |
| --- | --- | --- | --- |
| 1 | `RunPreflight`'s shape. | no | **Adapt to PRP 08's** `RunPreflight(RunPlan Plan, IReadOnlyList<PhaseGrant> Grants, BusyInfo? PeerBusy, BusyInfo? LocalBusy, DialFailure? Failure, string? FailureText, string? MissingCapabilityText, bool CanStart)`: the heavy grant is `Grants.First(g => g.Requested is TcpThroughputSpec)` (`Reject` / `RejectText`), the `PeerView` comes from `IPeerDirectory`, `LastTestUtc` from `IRunQueries.ListForPeerAsync`. No second preflight shape. |
| 2 | `RunSnapshot` lacks StartedUtc, EndedUtc, PeerId, PeerName, LocalName, Label, Notes, the `RunRequest`, chosen rate, per-stream stats (G4). `RunSessionEventArgs` is referenced but not registered. | no | `StartedUtc`, `PeerId`, `PeerName`, `LocalName`, `Label`, `Notes` and `RunRequest Request` are now on `RunSnapshot` (contracts § 5.3, owner 08); the chosen rate is `Request.RateMbps`. EndedUtc and per-stream stats still come from `Summary` / the stored `Run` if PRP 08 did not add them. `RunSessionEventArgs` is registered (08). |
| 3 | Per-minute RTT bands for long Latency runs (FEATURES 2.4) need engine minute records. | no | Per-second p50 + min–max band only until `RunSnapshot` carries minute records computed from raw samples. |
| 4 | Does the Pair success "Run Quick check" start the run directly? | no | No — it opens the Run test modal on Quick check (one press more, but the same modal and its header line; Quick check needs no confirmation). |
| 5 | Run again for a heavy profile. | no | Same values, tick cleared (FEATURES 2.4). |
| 6 | Copy summary / Export CSV before PRP 19. | no | Buttons collapsed while their commands are null; PRP 19 sets them in `RunDetailViewModel` (it extends this view model). |
| 7 | Several runs active at once (one heavy + light ones): which one is on the status strip? | no | The most recently started; when it ends, the next active one. |
| 8 | Devices toolbar "Run self-test" has no owner in contracts.md (PRP 13 says 17/18/20; PRP 17 does not depend on 13). | no | Here: start `ISelfTestService`, then navigate to Settings › Self-test and storage, where PRP 20 shows progress and result. One press. |
| 9 | Throughput card reads "10 s to 1 h each way" but the range is 5 s to 1 h (FEATURES 2.4). | no | Keep the mockup text (it describes the recommended start); flag for the designer. |
| 10 | Mockup "DR-Site’s" (curly) vs Main tooltip "DR-Site's" (straight). | no | Straight apostrophe everywhere (the codebase's strings are ASCII-apostrophe). |
| 11 | Header texts for "throughput not allowed" and "this device is busy" are not in the mockup. | no | §5 table wording. |
| 12 | "about" in the elapsed text for which profiles? | no | Quick check and Commission link (estimates); Latency and Throughput exact — as the mockup's three examples. |
| 13 | Host counters (errors, drops): last second or whole run? | no | Errors/discards/drops summed over the run (M-20 "deltas during the run"); rates (CPU, Mbit/s, retransmit %) last second. |

## Deviations

Built 30 Nov 2026. `contracts.md` § 1 (`FakeRunCoordinator`), § 3.1 (`DisplayText.RunStateHeader`, `MsSeries(double?…)`) and
§ 7 (`NavTarget`, `StatusStripViewModel`, the converter, the new tokens, the chart controls, `DevicesViewModel`,
`RunTestViewModel`, `RunDetailViewModel` rows) were updated in the same piece of work.

1. **Seams as built (task 1, § 8 Q1, Q2, G4).** `RunPreflight` is § 8 Q1's shape. `RunSnapshot` carries `StartedUtc`, `PeerId`,
   `PeerName`, `LocalName`, `Label`, `Notes` and `Request` (the chosen rate is `Request.RateMbps`). It has **no `EndedUtc`**: for an
   ended run `RunSnapshotBuilder` makes `Elapsed` = end − start, so "finished 09:14" is `StartedUtc + Elapsed`. Per-stream values
   come from `Summary.Throughput.Forward/Reverse` (`StreamMbps`, `StreamStats`). **No second store read** (`IRunStore.GetAsync`
   unused). `IRunSession.Updated` carries the snapshot (`RunUpdatedEventArgs.Snapshot`), which G1's apply uses.
2. **Constructors.** `RunTestViewModel` also takes `IRunQueries` (§ 8 Q1: "last test 09:12" from `ListForPeerAsync` over the last
   365 days). `RunDetailViewModel` takes no `IPeerDirectory`: every name is in the snapshot. `DevicesViewModel` gains
   `ISelfTestService` and `ILocalSystemInfo` (after `TimeProvider`); `StatusStripViewModel` gains `IRunCoordinator` (last).
3. **ScottPlot.WPF 5.1.59 and the locked TFM (flag for the owner).** Its dependency SkiaSharp.Views.WPF 3.119.0 ships only
   `net462` and `net*-windows10.0.19041` builds, so the locked `net10.0-windows` takes the `net462` build (NU1701). NU1701 is
   suppressed project-wide in `NetworkTester.App` and `NetworkTester.App.Tests` (a transitive warning cannot be suppressed on
   the package reference); the plot is created, styled and drawn in the render tests without error. The alternative is moving
   App and App.Tests to `net10.0-windows10.0.19041.0`, a locked-decision change left to the owner. API names verified in this
   version: `Add.ScatterLine(xs, ys, color)`, `Add.FillY(xs, lows, highs)`, `Add.HorizontalSpan(x1, x2, color)` (an X range),
   `Add.HorizontalLine(y, width, color, LinePattern.Dashed)`, `Add.Line(x1, y1, x2, y2)`, `WpfPlot.UserInputProcessor.Disable()`,
   `WpfPlot.Menu = null`, `Plot.Axes.SetLimits`, `Plot.Grid.MajorLineColor`, `TickGenerators.NumericAutomatic.LabelFormatter`,
   `new ScottPlot.Color(r, g, b, a)` from the `Color.*` token (no literal).
4. **G2.** SkiaSharp loads in App.Tests (no `Render` trait needed), but `RenderTargetBitmap` of the off-screen `WpfPlot` is blank:
   the PNGs show empty chart areas. Render tests assert the chart host's bounds (150 high); chart correctness is in
   `ChartDataBuilderTests`. Whether the charts draw in a shown window is a Level 3 check.
5. **Chart X axis and under-load spans.** X = each interval's `StartUtc` − the run's `StartedUtc`, so a Commission link's latency
   phases share one axis. The under-load spans are the runs of consecutive seconds the engine tagged with a load direction
   (`SecondInterval.UnderLoad`), not `RunSnapshot.LoadedSpans`: those are initiator monotonic nanoseconds and the snapshot carries
   no anchor to turn them into run seconds. The reverse throughput direction is drawn after the forward one's last second.
   § 8 Q3 default: per-second p50 and min–max only.
6. **Header line (§ 5 table, § 8 Q11).** `PeerReadiness.BusyHeavy` also covers "HQ is serving a heavy test …" (preflight
   `LocalBusy`) and "Branch-02 does not allow throughput tests from HQ." (a heavy preflight's `NotAllowed` grant, kept until a later
   heavy preflight says otherwise). Not in the mockup: Degraded reads "Branch-02 is degraded · v1.0.0", a peer neither heard nor
   reached yet "has not answered yet"; a `RunTestDisabledReason` or dial failure gets a final period; a preflight that throws reads
   "Could not reach Branch-02: …". "last test" is "09:12" today, else "yesterday 17:40" / "12 Nov" (PRP 17's
   `DeviceRowMapper.TimeOrDate`, now internal and reused). App closed with no last-heard time omits " since …".
7. **Blocked footers.** The validator words them: app closed → `AppClosedReason`, busy / local heavy → `HeavyBusyReason`; an
   Unavailable peer passes its reason ("Start is off: Branch-02 has not answered for 2 min"), not-allowed passes the refusal
   phrase. A preflight refusal of exactly the current request (a Latency run already on the pair, a missing capability) is
   shown in the grant line and as "Start is off: …".
8. **Grant line and load box.** `GrantText` shows every distinct reason of the last preflight for any profile (placed after the
   heavy fields); the load box uses the granted rate / duration only when that preflight answered exactly the current request
   (G6: the previous grant text stays shown meanwhile). While the rate is invalid the validator returns no `LoadBox`, so the box
   is hidden (the mockup shows it with dashes).
9. **Opening profile.** A requested heavy profile without `Again` opens on the light default (DoD: heavy only for Run again).
   Run again converts durations back to the typed form (whole hours → hours, whole minutes → minutes, else seconds).
10. **Host rows (M-20, § 8 Q13).** `HostMetricsSample.ClockText` is `ClockStatus.DisplayText` ("Synced ±0.8 ms"), so the
    Connection row reads "Wired · no VPN client · clock synced ±0.8 ms" (mockup "clock ±0.8 ms"); Wi-Fi without a signal reads
    "Wi-Fi", an unknown kind "Unknown connection". Errors, discards and drops are summed; rates are the last second.
11. **Run detail texts.** Latency's clock uses `DisplayText.Clock`'s long form ("0:24:10 of 1:00:00"; the mockup's Run detail
    shows "24:10 of 1:00:00", its status strip "0:42:10 of 1:00:00"). Loss · longest gap counts lost + late small probes
    (headline = small probes, M-9; `LossSummary.LossPercent` counts late as lost); "Large packets" is green at 0 lost, else
    amber. The stats row reads "—" until the engine has a latency summary (it fills `Summary` per finished phase), and the
    per-stream table is empty until a direction has its summary. `RttAutomationName` / `ThroughputAutomationName` are text
    summaries built from those values (U-15).
12. **Layout (G9–G11).** The Run test header (title + peer line) is the `ModalFrame` header, so it stays fixed while the body
    scrolls. Run detail's header stays outside the content `ScrollViewer`; the two columns take the viewport's width with
    `MinWidth` 850 (280 + 10 + 560) and scroll horizontally below it. Tables are `DataGrid`s with template columns; the
    direction and device column headers bind through `RelativeSource` to the screen. Whether the mouse wheel over a table still
    scrolls the page is a Level 3 check.
13. **§ 8 defaults taken:** Q1, Q2 (above), Q3, Q4 (Run Quick check opens the modal on Quick check), Q5, Q6 (Copy summary / Export
    CSV collapsed until PRP 19 sets the commands: `ShowsCopySummary` / `ShowsExportCsv`), Q7 (most recently started, then the
    next active run), Q8 (Run self-test starts `ISelfTestService.RunAsync` without waiting for it and opens
    `Settings("self-test")`, still PRP 15's placeholder until PRP 20; an immediate refusal shows "Could not run the self-test: …"
    and stays, a later failure is logged), Q9, Q10, Q11, Q12, Q13.
14. **Status strip.** `RunningRunText` / `RunningRunTarget` now have private setters; PRP 17's slot test was replaced by
    `RunningRunSlot_NoActiveRun_…`, `RunStarted_…`, `RunEnded_ClearsIt`, `RunEnded_AnotherStillActive_ShowsThatOne`.
15. **Tests.** Engine.Tests' `FakeRunCoordinator` was extended (recorded `Preflights` / `Starts`, `OnPreflight` / `OnStart`,
    `Raise`) and linked into App.Tests with `InMemoryRunStore` (used instead of a new `FakeRunStore`); new App.Tests support:
    `FakeRunSession`, `FakeRunQueries`, `FakeSelfTestService`, `SnapshotBuilder`; `ShellHarness` exposes `Runs`, `RunQueries`,
    `SelfTest`. `XamlScanTests.RunTestAndRunDetail_ContainMockupHeadings` lives in `Scanning/MockupWordingTests`; the render tests
    are `Features/RunRenderTests` (Commission red modal, Quick check modal, Commission running, Commission completed; PNGs
    `RunTest-CommissionRed`, `RunTest-QuickCheck`, `RunDetail-CommissionRunning`, `RunDetail-CommissionCompleted`). The
    composition test registers an `ImmediateUiDispatcher` (the real one is registered by `App.OnStartup`). Added beyond § 6:
    unreachable preflight, busy + Run again heavy, duration-each-way range, latency change keeps the tick, × refused while
    starting, requested light / heavy profile, Throughput clock without "about", empty stats row, self-test refusal, chart
    builders' empty and no-probe seconds, host rows Wi-Fi / half duplex / VPN and summed counters.
16. **Tokens and styles.** New tokens (no literal in views): `Size.Field.Number` 90, `Size.Field.Label` 150, `Size.Field.Unit` 104,
    `Size.RunDetail.MainMinWidth` 560, `Padding.RunTestBody`, `Padding.LoadBox`; `Converter.PeerReadinessToBrush`. Grid and
    DataGrid widths (280, 110) are literals: a `sys:Double` resource cannot set a `GridLength` / `DataGridLength`. View-local
    keyed `TextBlock` styles are named `Text.*` (the U-5 scan allows only that prefix for `TextBlock`).
17. **Housekeeping.** Normalising line endings also rewrote PRPs 11, 12 and 14 from mixed to CRLF (content unchanged).
18. **Level 3 not run** (needs two paired PCs): none of the seven checks — live charts growing each second, Throughput at a low
    rate with the amber box and both directions charted, the red box and tick clearing, the status strip during a 5 min Latency
    run and Stop within 1 s, the peer closing its app mid-run, notes kept after reopening, and the Commission link modal / Run
    detail scrolling at 1280 × 800 in a real window (also: charts drawn in a shown window, item 4; wheel over tables, item 12).
