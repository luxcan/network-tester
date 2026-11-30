---
id: 19-link-detail-activity-export
title: Link detail, history, Activity, CSV export and Copy summary
status: done
depends_on: [14-continuous-monitoring-reachability, 18-run-test-and-run-detail]
milestone: mvp
confidence: 7/10
---

# PRP 19 — Link detail, history, Activity, CSV export and Copy summary

## 1. Goal

Clicking a device name opens **Link detail** (`LinkDetail.dc.html`): a range picker over the continuous-monitoring
history, five KPI cards, the RTT history chart with under-load spans, labelled gaps and pinned timeline notes, and
the **Runs** table whose **Open** goes to Run detail. The **Activity** tab (`Activity.dc.html`) lists every event with
Device / Kind / When filters; test rows open Run detail. **Export CSV** writes stable, documented CSV for a run, a
range or the Activity list to a folder chosen once and remembered; **Copy summary** puts ticket-ready text on the
clipboard (UTC plus each site's local time, "as reported by HQ"). Refused connections are aggregated into one
Activity row per source per 5 minutes. After this PRP the MVP's "done means" (FEATURES § 3) is reached.

**Definition of done**
- [x] `Features/LinkDetail/` and `Features/Activity/` view models and views exist, registered, reachable by `NavTarget.LinkDetail(peerId)` and the Activity tab; text, columns and states match the mockups and § 5 tables word for word.
- [x] `Engine/Export/IRunExporter.cs`, `CsvRunExporter.cs`, `SummaryTextBuilder.cs` (+ supporting records) exist; `docs/export-csv.md` documents every column of the three CSV kinds.
- [x] `App/Infrastructure/IFolderPicker.cs` (+ WPF implementation) and `ExportFolder.cs` exist; the export folder is asked once and stored in `Settings` (`Export.Folder`). Copy summary reuses PRP 16's `IClipboardService.SetTextAsync`.
- [x] Run detail's **Copy summary** and **Export CSV** (PRP 18 buttons) are wired to these services.
- [x] The Activity tab shows PRP 07's aggregated "Refused connections" rows ("14 refused in 5 min, dropped silently") unchanged.
- [x] Timeline notes follow one modal per concept: the same `TimelineNoteViewModel` adds a note and, opened from a note marker, edits or deletes it (`TimelineNoteViewModel_OpenExisting_SavesThroughUpdate`).
- [x] CSV golden files and the summary golden texts pass; view-model, filter and range tests pass.
- [x] U-14 scanning tests pass over the new XAML; `LinkDetailView_At1280x800_…` and `ActivityView_At1280x800_…` render tests pass (nothing clipped, toolbar on one row, no horizontal scroll at the default size).
- [x] The three CLAUDE.md validation commands pass; manual checks at **1280 × 800, not maximised** (renders checked; the two-PC Level 3 checks are not run, see Deviations).

## 2. Why

- FEATURES 2.5 *History view* — "the Devices table and link detail fill with history without anyone pressing
  anything" (2.4 monitoring) is only visible here; 2.7.9 *Activity* is the audit trail of "who ran what against my
  device"; 2.9 *CSV export and Copy summary* is how a result reaches a carrier ticket.
- Completes the MVP loop of FEATURES § 3: paired (16), commissioned in one press (18), watched continuously (14,
  shown here), every number badged (18, 19).
- Unblocks **21** (packaging is last; its "nothing written outside the folder" check must know that Export is the
  one user-directed write outside the folder, § 4 G9).

## 3. Scope

**In scope**
- `LinkDetailViewModel` + view, `RunRowViewModel`, `KpiCardViewModel`, `HistoryRange`, the **Custom range** and
  **Timeline note** modals (one each; the note modal both creates and edits — § 8 Q2).
- `ActivityViewModel` + view, `ActivityRowViewModel`, filter options.
- `IRunExporter`/`CsvRunExporter` (run, range, activity), `SummaryTextBuilder` (run, range), `CsvColumns`,
  `ExportResult`, `SummarySites`, `docs/export-csv.md`.
- `IFolderPicker`/`WpfFolderPicker`, `ExportFolder` (asks once, remembers). `IClipboardService` is PRP 16's — reused.
- `RollupRangeAggregator` (Domain) — the range KPIs/summary/CSV maths over rollups — **only if** PRP 14's
  `LinkHistory` does not already expose those values (search first; § 4).
- `RttChart` (PRP 18) **extended** for the per-minute history (gap spans with labels, note markers).
- Peer UTC offset storage for "each site's local time" (`PeerDevice.UtcOffsetMinutes`, migration).
- Wiring Run detail's Copy summary / Export CSV.

**Explicitly out of scope** (owner)
- Producing rollups, gaps, under-load tags, `LinkHistory` — **PRP 14**. This PRP reads them.
- Run detail screen itself, `RttChart`/`ThroughputChart` creation — **PRP 18**.
- Edit device modal — **PRP 17**; Run test modal — **PRP 18** (opened from here).
- "Show Device B's view" (pull the peer's history) — **Phase 2** (FEATURES 2.5 pitfall).
- Baselines / Compare / Diagnose — **Phase 2**. Certification report — **Phase 2**.
- Per-row hash chain on Activity — **Later** (FEATURES 2.7.9).
- Writing Activity rows for tests, pairing, revoke, limits, app closed — their owners (**07, 08, 14, 17, 20**).
- The refused-connections aggregation and its Activity row — **PRP 07** (`RefusedConnectionAggregator`).

## 4. Context

### Design references
| What | Where |
| --- | --- |
| Link detail screen | `design/mockups/LinkDetail.dc.html` — breadcrumb line 35, range picker 37–43, toolbar 44–47, KPI cards 52–78, chart card 80–99, Runs table 101–111 |
| Activity tab | `design/mockups/Activity.dc.html` — filters 38–41, columns 47, example rows 49–56 |
| Product rules | `docs/FEATURES.md` 2.5 *History view*, *Result storage and retention*; 2.7.9; 2.9; 2.4 *Continuous latency monitoring* (gap labels) |
| Maths | `PRPs/ai_docs/measurement.md` M-2.2 (merge histograms, never average percentiles), M-3 (too few samples), M-5 (loss direction), M-7 (Delay spread = PDV), M-11, M-22 |
| Shell, tokens, tables, notices, charts, formats | `PRPs/ai_docs/ui-conventions.md` U-3 (tab strip actions), U-4, U-5, U-6, U-7, U-8, U-10 (Link detail RTT history: p50 + p5–p95 band, height 200, local time axis), U-11, U-12, U-14 |
| Seams | `PRPs/ai_docs/contracts.md` § 5.2 (`IRollupStore`, `IGapStore`, `ITimelineNoteStore`, `IActivityLog`, `ISettingsStore` `Export.Folder`), § 5.3 (`IRunQueries`, `IPeerDirectory`, `IMonitoringService.GetHistoryAsync`, `IRunExporter`, `SummaryTextBuilder`), § 7 (`IClipboardService`, `IFolderPicker`, Link detail / Activity view models) |

### Existing code to read first
| File | Why |
| --- | --- |
| `src/NetworkTester.Engine/Monitoring/LinkHistory.cs`, `IMonitoringService.cs` (PRP 14) | What the history already carries. **Search it before creating `RollupRangeAggregator`.** Needed members are listed in § 5 |
| `src/NetworkTester.Engine/Runs/IRunQueries.cs`, `RunSnapshot`, `SampleChunkCodec.cs` (PRP 08) | Runs list; decoding raw chunks for run export |
| `src/NetworkTester.Domain/Runs/Run.cs`, `RunListItem.cs`, `RunOutcome.cs`, `ReportedUser.cs` (PRP 02), `Findings/CoverageLine.cs` (PRP 04) | Texts reused verbatim ("Stopped by a.lee at 0:14 · partial", "a.lee (reported by HQ)", "a.lee on HQ", "Not tested: …") |
| `src/NetworkTester.Domain/Formatting/DisplayText.cs` (PRP 02) | Every format; extended here with `Size` |
| `src/NetworkTester.App/Features/RunDetail/RunDetailViewModel.cs` (PRP 18) | Copy summary / Export CSV commands to wire |
| `src/NetworkTester.App/Controls/RttChart.xaml(.cs)` (PRP 18) | Extended for history |
| `src/NetworkTester.App/Shell/*`, `Navigation/*`, `Dialogs/*`, `Theme/*`, `Controls/InlineNotice`, `Controls/Card` (PRP 15) | Breadcrumb/toolbar slot, `NavTarget`, `IDialogService`, implicit styles, notices |
| `src/NetworkTester.Engine/Control/ControlListener.cs` (PRP 07) | Whether refused connections are already aggregated into Activity |
| `tests/NetworkTester.App.Tests/Support/` (PRP 22) | XAML scanning helpers, off-screen render helper, fakes |

### Library / API notes
- WPF `Microsoft.Win32.OpenFolderDialog` (.NET 8+; `FolderName`, `InitialDirectory`, `ShowDialog(Window)`).
- WPF `System.Windows.Clipboard.SetDataObject(object, bool copy)`; `COMException` HRESULT `0x800401D0` (CLIPBRD_E_CANT_OPEN).
- ScottPlot.WPF 5.x (pinned by PRP 00): `WpfPlot`, `Plot.Add.Scatter`, `Plot.Add.FillY` (band), `Plot.Add.HorizontalSpan`/`VerticalSpan`
  (under-load/gap shading), `Plot.Add.VerticalLine` (note markers), `Plot.Axes.DateTimeTicksBottom()`. Colours are read
  from `Tokens.xaml` brushes in the control's code-behind (chart plumbing is the one code-behind exception, U-11).
- `System.Globalization.CultureInfo.InvariantCulture` for every CSV number; `TimeZoneInfo.Local.GetUtcOffset(DateTimeOffset)`.

### Known gotchas
| # | What bites | Fix |
| --- | --- | --- |
| G1 | `Clipboard.SetDataObject`/`SetText` throws `COMException` 0x800401D0 when another process holds the clipboard (RDP clipboard redirection, clipboard managers). | PRP 16's `WpfClipboardService.SetTextAsync` already retries and returns `false` → this PRP shows the inline error notice "Could not copy: another app is using the clipboard. Try again." |
| G2 | A CSV written with the current culture on a German/French PC gets `12,4` decimals and `;`-separated expectations — not "stable". | Every number via `InvariantCulture`; test under `de-DE` (`CsvRunExporter_UnderDeDeCulture_UsesDotDecimals`). |
| G3 | Direction text "HQ → Branch-02" contains U+2192; Excel opens UTF-8 **without BOM** as ANSI and garbles it. | CSV never writes arrows: `from_device`, `to_device` columns. Files are UTF-8 without BOM (§ 8 Q3); device names are the only non-ASCII risk. |
| G4 | Percentiles over a range computed by averaging minute p95s are wrong (M-2.2). | Merge the minute `LogHistogram`s, then take the percentile. Test `RangeAggregate_P95_FromMergedHistograms_NotAveraged`. |
| G5 | At 1 pps (metered) a minute has 60 samples: per-minute p95 is "too few samples" (M-22), so the band has holes. | Draw the band only where the minute has ≥ 100 samples; the range KPI p95/p99 still come from the merged histogram with M-3 gating ("p99 —" + tooltip "Too few samples for p99"). |
| G6 | A 30-day range at minute resolution is 43,200 points per series; rebuilding the plot every second stutters. | Rebuild only on range change or when a new minute arrives (≤ 1 / 60 s for relative ranges); never per second. |
| G7 | Raw per-packet chunks are deleted after 30 days (PRP 05 retention); a run export older than that has no per-probe rows. | Fall back to the per-second `Intervals1s` records and say so in the result notice: "Raw samples older than 30 days were removed; exported per-second records instead." |
| G8 | Engine events (`IPeerDirectory.Changed`, `IRunCoordinator.RunEnded`) arrive on engine threads. | Marshal through `IUiDispatcher` (U-11). |
| G9 | **Writes outside the app folder.** Export writes to a folder the user picks (FEATURES 2.9 requires it). `OpenFolderDialog` also makes **Windows** record the folder in its common-dialog MRU under `HKCU\…\Explorer\ComDlg32` — registry residue the app did not write but caused. | Export is the one user-directed write outside the folder: the file goes only where the user chose. Default the first dialog to the app folder (§ 8 Q4). Record the ComDlg32 MRU as known OS residue for PRP 21's docs and its "nothing outside" check (which runs without Export). |
| G10 | Export file names built from device names can contain `\ / : * ? " < > |` and reserved names. | `CsvFileNames.Sanitise` replaces `Path.GetInvalidFileNameChars()` with `-`; never overwrite: `FileMode.CreateNew`, on `IOException` (exists) append ` (2)`, ` (3)` … |
| G11 | A 24 h Latency run at 50 pps is ~4.3 M echo rows (~350 MB CSV). | Stream with a `StreamWriter` (64 KB buffer) on a background task; the button shows "Exporting…" and is disabled while it runs; no in-memory `List` of rows. |
| G12 | Monitoring history exists only on the pair's designated initiator (M-22). Opening Link detail on the other device shows nothing. | Empty-state text names where it is kept (§ 5 texts); never "no data" alone (looks like an outage, FEATURES 2.5 pitfall). |
| G13 | `TimeProvider`-driven refresh timers outlive the screen when the view model is a per-tab Singleton. | Start the refresh timer in `OnActivated`, dispose it in `OnDeactivated` (PRP 15's `ViewModelBase` hooks; if absent, the `INavigationService` navigated event). |
| G14 | A `DataGrid` with a `Button.Link` "Open" column swallows the first click as row selection. | `SelectionUnit="FullRow"` and `IsReadOnly`; the link uses PRP 15's `Button.Link` style which sets `Focusable` correctly — verify by the view-model command test and one manual click. |

## 5. Implementation blueprint

### Data model / contracts

```csharp
namespace NetworkTester.Engine.Export;

public interface IRunExporter
{
    Task<ExportResult> ExportRunAsync(RunId runId, string folder, CancellationToken ct);
    Task<ExportResult> ExportRangeAsync(DeviceId peerId, DateTimeOffset fromUtc, DateTimeOffset toUtc, string folder, CancellationToken ct);
    Task<ExportResult> ExportActivityAsync(ActivityQuery query, string folder, CancellationToken ct);
}
public sealed record ExportResult(string FilePath, long Rows, string? Note);   // Note e.g. the G7 fallback sentence
public static class CsvColumns          // the documented, stable headers (docs/export-csv.md mirrors them)
{
    public static IReadOnlyList<string> Run { get; }
    public static IReadOnlyList<string> Range { get; }
    public static IReadOnlyList<string> Activity { get; }
}
public sealed class CsvRunExporter : IRunExporter
{   // ctor: IRunStore, IRunQueries, IRollupStore, IGapStore, ITimelineNoteStore, IActivityLog, IDeviceStore, TimeProvider, ILogger<CsvRunExporter>
}
public sealed record SummarySites(string LocalName, TimeSpan LocalUtcOffset, string PeerName, TimeSpan? PeerUtcOffset, string MeasuredFrom);
public sealed class SummaryTextBuilder
{
    public string ForRun(Run run, SummarySites sites);
    public string ForRange(LinkHistory history, IReadOnlyList<RunListItem> runs, SummarySites sites, DateTimeOffset fromUtc, DateTimeOffset toUtc);
}
// internal: CsvWriter (RFC 4180 quoting, invariant culture, CRLF), CsvFileNames
```

```csharp
namespace NetworkTester.App.Infrastructure;
// IClipboardService / WpfClipboardService: PRP 16's (Task<bool> SetTextAsync, SetSensitiveTextAsync) — reused, not created
public interface IFolderPicker { string? PickFolder(string? initialFolder); }       // null = cancelled
public sealed class WpfFolderPicker : IFolderPicker;                              // OpenFolderDialog, owner = MainWindow
public sealed class ExportFolder(IFolderPicker picker, ISettingsStore settings, IAppPaths paths)   // asks once, remembers
{
    public Task<string?> GetAsync(bool chooseAgain, CancellationToken ct);
    // saved = Export.Folder; return it when !chooseAgain && Directory.Exists(saved);
    // else picked = picker.PickFolder(saved ?? paths.AppDirectory) (§ 8 Q4); null → null; else save and return.
}
```

```csharp
namespace NetworkTester.App.Features.LinkDetail;
public enum HistoryRange { LastHour, Last24Hours, Last7Days, Last30Days, Custom }
public sealed partial class LinkDetailViewModel : ViewModelBase
{
    public Task OpenAsync(DeviceId peerId, CancellationToken ct);
    [ObservableProperty] public partial HistoryRange Range { get; set; }          // default LastHour (mockup)
    public string Breadcrumb { get; }                                             // "Devices › Branch-02" via PRP 15's slot
    public KpiCardViewModel Rtt { get; } ; Loss; Jitter; DelayVariation; LastThroughput;
    public RttChartData Chart { get; }                                            // PRP 18 type, extended (§ below)
    public string ChartTitle { get; }                                             // "Round-trip time, HQ ↔ Branch-02"
    public string MeasuredFromText => _history.MeasuredText;                     // PRP 14's LinkHistory.MeasuredText — "Measured from HQ · 10 pps · 72 B",
                                                                                  // "· 1 pps" when metered, "Measured from Branch-02" for shared rollups; never formatted here
    public string? EmptyText { get; }
    public ObservableCollection<RunRowViewModel> Runs { get; }
    public string? RunsEmptyText { get; }
    public string? NoticeText { get; } ; public Level? NoticeLevel { get; }       // export / copy feedback
    public bool CanRunTest { get; } ; public string? RunTestDisabledReason { get; }
    // [RelayCommand]s: SelectRange(HistoryRange), CustomRange, AddNote, EditDevice, ExportCsv, CopySummary, RunTest, OpenRun(RunId), ChangeExportFolder
}
public sealed record KpiCardViewModel(string Title, string Value, string? SubLine, string? SecondLine, string? ToolTip);
public sealed record RunRowViewModel(RunId Id, string Started, string Profile, string Summary, string Trust, Level TrustLevel,
    string StartedBy, string Outcome, RunState OutcomeState);
// Modals (one each, centred, U-7): CustomRangeViewModel (+ view), TimelineNoteViewModel (+ view).
// TimelineNoteViewModel is ONE modal for the concept: Initialize(peerId, atUtc) = add mode (Save → ITimelineNoteStore.AddAsync);
// Initialize(TimelineNote existing) = edit mode (Save → UpdateAsync, plus a Delete… button → DeleteAsync). Clicking a note
// marker on the chart (or its tooltip's "Edit") opens it in edit mode.

namespace NetworkTester.App.Features.Activity;
public sealed partial class ActivityViewModel : ViewModelBase
{
    public IReadOnlyList<FilterOption<DeviceId?>> DeviceOptions { get; }
    public IReadOnlyList<FilterOption<ActivityKind?>> KindOptions { get; }
    public IReadOnlyList<FilterOption<TimeSpan>> WhenOptions { get; }
    [ObservableProperty] public partial FilterOption<DeviceId?> Device { get; set; }   // "All devices"
    [ObservableProperty] public partial FilterOption<ActivityKind?> Kind { get; set; } // "All events"
    [ObservableProperty] public partial FilterOption<TimeSpan> When { get; set; }      // "Last 7 days"
    public ObservableCollection<ActivityRowViewModel> Rows { get; }
    public string? LimitText { get; }
    // [RelayCommand]s: ExportCsv, OpenRun(RunId), ChangeExportFolder
}
public sealed record FilterOption<T>(string Text, T Value);
public sealed record ActivityRowViewModel(string Time, string Event, RunId? RunId, string Devices, string StartedBy,
    string Granted, string Volume, string Outcome, OutcomeTone Tone);
// OutcomeTone is PRP 02's Domain enum (Activity/OutcomeTone.cs), copied from ActivityEntry.OutcomeTone — no App-side enum.
// OutcomeToneToBrushConverter (this PRP, Theme/Converters): Normal → Brush.Text, Muted #5C5C5C, Warn #9D5D00, Error #C42B1C (tokens)
```

`LinkHistory` members this PRP reads (PRP 14 owns the type; if one is missing, add it there and record a
*Deviation* in both PRPs): `Rollups` (`MinuteRollup`, minute or hour rows), `Gaps`, `UnderLoadSpans`,
`MeasuredFromName`, `IsMeasuredHere`, `RatePps`, `PayloadBytes`, `MonitoringEnabled`,
`ForwardVariationP50Ms?`, `ReverseVariationP50Ms?`. If `LinkHistory` does not already aggregate the range,
**CREATE** `src/NetworkTester.Domain/Latency/RollupRangeAggregator.cs` + `RollupRangeSummary.cs`:
`RollupRangeSummary Aggregate(IReadOnlyList<MinuteRollup>)` → Sent, Received, LostForward, LostReverse,
Min/P50/P95/P99 (`PercentileValue`, from the merged histogram, M-3 gated), JitterMeanMs (weighted by received),
DelaySpreadMs (= p99 − min, M-7), plus `PerMinute` points (p5/p50/p95, `PercentileValue` each). It has three
users (KPIs, range CSV, range summary), so it is a real abstraction, not a speculative one.

`RttChart` (PRP 18) — **extended**: `RttChartData` gains `Resolution` (`PerSecond` | `PerMinute` | `PerHour`),
`GapSpans` (`from, to, label, kind`), `NoteMarkers` (`at, to?, text`). Shading: under load `Brush.Chart.UnderLoad`,
outage `Brush.Red.Background`, no data (app closed / host down / latency run) `Brush.Surface.Window` with the label
in 11 px `Brush.TextMuted` above the span; note markers dashed `Brush.TextMuted` lines with the note as tooltip.
No new tokens.

`PeerDevice` (PRP 02) — **extended**: `int? UtcOffsetMinutes` (init). PRP 06's `Hello`/`HelloAck` carry it; the
`Hello` handler of PRP 08 stores it (MODIFY). Migration `AddPeerUtcOffset` adds `Devices.UtcOffsetMinutes`.

### Exact texts

Link detail (toolbar on the tab strip, U-3; one primary = **Run test**):

| Element | Text / rule |
| --- | --- |
| Breadcrumb | "Devices › {peer}" ("Devices" is a link back) |
| Range picker | segmented `1 h` · `24 h` · `7 d` · `30 d` · `Custom…` (group automation name "Time range"); selected = accent fill |
| Toolbar | `Edit device` · `Export CSV` · `Copy summary` · **`Run test`** (primary, play glyph); disabled Run test shows `RunTestDisabledReason` as tooltip |
| KPI 1 title | "RTT p50 · last hour" / "· last 24 hours" / "· last 7 days" / "· last 30 days" / custom "· 12 Nov 09:00 – 13 Nov 09:00" |
| KPI 1 | value "12.4 ms"; sub "min 11.9 · p95 14.1 · p99 18.9" (1 decimal, no unit); gated value "p99 —" with tooltip "Too few samples for p99" |
| KPI 2 | title "Loss"; value "0.00 %"; sub "0 of 36,000 · HQ → Branch-02 0 · Branch-02 → HQ 0" (full device names, wraps to two lines if needed — § 8 Q1) |
| KPI 3 | title "RTT jitter"; value "0.9 ms"; sub "Delay spread 6.5 ms" (or "Delay spread —" + tooltip "Too few samples for p99") |
| KPI 4 | title "Delay variation by direction"; lines "HQ → Branch-02 +0.3 ms", "Branch-02 → HQ +0.2 ms" (`DisplayText.SignedMs`, PRP 12); "—" when absent |
| KPI 5 | title "Last throughput · 09:12" (today → time only; else `DisplayText` table date, e.g. "Yesterday 17:40"); lines "HQ → Branch-02 482 Mbit/s", "Branch-02 → HQ 471 Mbit/s"; none → title "Last throughput", line "No throughput test yet" |
| Chart card | title "Round-trip time, HQ ↔ Branch-02"; legend chips "p50 per minute" (or "p50 per hour"), "p5–p95", "under load (excluded from baseline)"; right "Measured from HQ · 10 pps · 72 B" (metered "· 1 pps ·"); link "Add note…" |
| Gap labels | "app closed at DR-Site", "measuring host down", "Latency run in progress", "Outage {duration}" |
| Empty (monitoring off) | "Continuous monitoring is off for Branch-02. Turn it on in Edit device." |
| Empty (kept on the peer, G12) | "Monitoring for this pair runs from Branch-02, so its history is kept there." |
| Empty (no data in range) | "No monitoring data in this range." |
| Runs card | header "Runs"; columns `Started` · `Profile` · `Summary` · `Trust` · `Started by` · `Outcome` · (Open); row values from `RunListItem` ("Today 09:12", "Commission link", "12.4 ms p50 · 0 % loss · 482 / 471 Mbit/s · +6 ms under load", "All green", "a.lee (reported by HQ)", "Completed" / "Stopped by a.lee at 0:14 · partial"); Trust coloured by `Level`, Outcome by state (U-9); action "Open" |
| Runs empty | "No runs in this range." |
| Notices (status line, U-8) | "Exported {rows:N0} rows to {path}" + link "Change folder…"; "Summary copied to the clipboard."; error notice "Could not write to {folder}: {reason}. Choose another folder." / "Could not copy: another app is using the clipboard. Try again." |
| Custom range modal | title "Custom range"; fields "From", "To" (local, "yyyy-MM-dd HH:mm"); errors "Enter a date and time like 2026-11-28 09:00.", "The start must be before the end.", "History goes back 2 years."; footer Cancel · **Show** |
| Timeline note modal | title "Timeline note"; fields "From", "Until (optional)", "Note" (1–500 chars, "Enter a note of up to 500 characters."); footer Cancel · **Save note** |

Activity (filters and Export on the tab strip, U-3; rows 32 px, U-6):

| Element | Text / rule |
| --- | --- |
| Filters | label "Device" → "All devices", then peers by name (revoked last); label "Kind" → "All events", "Tests", "App closed", "Refused connections", "Limits changed", "Paired", "Revoked", "Identity changed", "Address changed", "Settings changed", "Find MTU", "Self-test", "Remove from this PC"; label "When" → "Last 24 hours", "Last 7 days" (default), "Last 30 days", "Last 180 days"; button "Export CSV" |
| Columns | `Time` · `Event` · `Devices` · `Started by` · `Granted` · `Volume` (right-aligned) · `Outcome` |
| Cells | Time `DisplayText` table format ("Today 09:12", "26 Nov 10:15"); Event = `EventText`, a `Button.Link` to Run detail when `RunId` is set; missing values "—" (`Brush.TextDisabled`); Volume `DisplayText.Size` ("1.0 GB", "0.1 MB"); Outcome colour from `ActivityEntry.OutcomeTone` (PRP 02) through `OutcomeToneToBrushConverter` |
| Limit | 2,000 rows; when hit: "Showing the latest 2,000 events. Narrow the filters to see older ones." |
| Empty | "No events match these filters." |
| Refused row (engine) | Event "Refused connections" · Devices "from 203.0.113.7" · Started by "not a paired device" · Granted — · Volume — · Outcome "14 refused in 5 min, dropped silently" (Error tone) |

### CSV (documented in `docs/export-csv.md`; columns are append-only — never reorder or rename)

Common: UTF-8 without BOM, CRLF, RFC 4180 quoting, header row, invariant culture, booleans `1`/`0`, empty = null,
times `timestamp_utc` ISO 8601 `yyyy-MM-ddTHH:mm:ss.ffffffZ`, ms with 3 decimals, Mbit/s with 3 decimals.
File names: `NetworkTester_{local}-{peer}_{profile}_{yyyyMMdd-HHmmss}Z.csv`,
`NetworkTester_{local}-{peer}_range_{from}Z_{to}Z.csv`, `NetworkTester_{local}_activity_{yyyyMMdd-HHmmss}Z.csv` (G10).

| File | `record` values | Columns, in order |
| --- | --- | --- |
| Run | `echo`, `echo_second`, `connect`, `throughput`, `mtu`, `host` | `run_id, record, timestamp_utc, device, from_device, to_device, seq, size_class, payload_bytes, status, lost, late, warmup, rtt_ms, raw_rtt_ms, turnaround_ms, under_load, second, sent, received, rtt_min_ms, rtt_p50_ms, rtt_max_ms, attempt, connect_ms, connect_outcome, syn_retransmitted, received_bytes, goodput_mbps, omit, stream, mtu_size_bytes, mtu_try, mtu_acked, mtu_local_message_size, cpu_total_pct, busiest_core_pct, own_cpu_pct, nic_name, nic_speed_bps, full_duplex, in_mbps, out_mbps, other_traffic_mbps, nic_errors, nic_discards, udp_receive_drops, tcp_retransmit_pct, connection, wifi_signal_pct, vpn_adapter_in_path, clock` |
| Range | `minute`, `hour`, `gap`, `note` | `record, timestamp_utc, end_utc, from_device, to_device, sent, received, lost_forward, lost_reverse, loss_pct, rtt_min_ms, rtt_p5_ms, rtt_p50_ms, rtt_p95_ms, rtt_p99_ms, jitter_ms, longest_gap_ms, under_load, label, gap_kind, note, created_by` |
| Activity | — | `timestamp_utc, kind, event, devices, started_by, granted, volume_bytes, outcome, run_id, peer_id` |

`device` on `host` rows = the device the metrics belong to (both devices, by name — FEATURES 2.9); on other rows
the measuring (initiator) device. `timestamp_utc` of an echo row = the chunk's `StartUtc` + (`SendNs` − the chunk's
first `SendNs`) (initiator wall clock at send, ± 1 ms — documented). `status` ∈ `received|lost|late|in_flight_at_stop|send_failed_message_size`.

### Copy summary (golden texts in tests)

```
Network Tester · Commission link · HQ ↔ Branch-02
Time: 2026-11-28 01:12:03–01:14:41 UTC · HQ 09:12–09:14 (UTC+08:00) · Branch-02 09:12–09:14 (UTC+08:00)
Started by a.lee, as reported by HQ · measured from HQ
Outcome: Completed
Method: UDP echo 72 B and 1,300 B, best effort (DSCP 0, UDP 47201); TCP 4 streams at 400 Mbit/s, 10 s each way
Latency (small probes): RTT p50 12.4 ms · min 11.9 · p95 14.1 · p99 18.9 ms
Loss: 0.00 % (0 of 2,900) · HQ → Branch-02 0 · Branch-02 → HQ 0
Jitter: 0.9 / 2.4 ms (mean / worst second) · Delay spread 6.5 ms
Throughput: HQ → Branch-02 482 Mbit/s · Branch-02 → HQ 471 Mbit/s
Under load: +6 ms while loading HQ → Branch-02 (Good) · +4 ms while loading Branch-02 → HQ (Good)
Trust: All green
Findings:
- <each Finding.Text, in stored order>
Not tested: QoS classes, other times of day (see monitoring).
Calls limits: provisional set v<ThresholdsUsed.Version>
```
Rules: lines for tests the profile did not run are omitted; every number through `DisplayText`; directions by device
name; "Started by … as reported by HQ" always (FEATURES 2.9); outcome = `RunOutcome.DisplayText`; findings and
"Not tested" are the **stored** ones (never recomputed); unknown peer offset → "Branch-02 local time unknown".
Range summary: line 1 "Network Tester · Link HQ ↔ Branch-02 · continuous monitoring", the Time line, "Measured from
HQ · 10 pps · 72 B", the KPI lines, "Gaps: app closed at DR-Site 08:40–09:05 (HQ time); …" (or "Gaps: none"), "Runs
in this range: 3" followed by one line per run ("- Today 09:12 Commission link · Completed").

### Task list — in order

1. **SEARCH** `LinkHistory`, `IMonitoringService`, `IntervalAggregator`, `LogHistogram` users for an existing range aggregate; search `DisplayText` for a size format. Record what you reuse in *Deviations*.
2. **MODIFY** `src/NetworkTester.Domain/Formatting/DisplayText.cs` — add `Size(long bytes)` ("1.0 GB", "0.1 MB", "512 B"; same thresholds as `Volume` without "about").
3. **CREATE** (if task 1 found nothing) `src/NetworkTester.Domain/Latency/RollupRangeSummary.cs`, `RollupRangeAggregator.cs`.
4. **MODIFY** `src/NetworkTester.Domain/Devices/PeerDevice.cs` (+ `UtcOffsetMinutes`), `src/NetworkTester.Storage/Entities/DeviceEntity.cs` + `Stores/DeviceStore.cs`; **RUN** `dotnet tool run dotnet-ef migrations add AddPeerUtcOffset -p src/NetworkTester.Storage -s src/NetworkTester.App -o Migrations`; `dotnet format`. **MODIFY** PRP 08's `Hello`/`HelloAck` handling to store the peer's `utcOffsetMinutes` and send the local one (`TimeZoneInfo.Local.GetUtcOffset(now)`).
5. **CREATE** `src/NetworkTester.Engine/Export/IRunExporter.cs`, `ExportResult.cs`, `CsvColumns.cs`, `CsvWriter.cs` (internal), `CsvFileNames.cs` (internal), `CsvRunExporter.cs`, `SummarySites.cs`, `SummaryTextBuilder.cs`; **MODIFY** `EngineServiceCollectionExtensions` (Singletons).
6. **CREATE** `docs/export-csv.md` — one table per file kind, every column: name, unit, meaning, which `record`s fill it. A test compares its column lists with `CsvColumns`.
7. (No task: refused connections are aggregated and written by PRP 07's `RefusedConnectionAggregator`; this PRP only lists the rows.)
8. **CREATE** `src/NetworkTester.App/Infrastructure/IFolderPicker.cs`, `WpfFolderPicker.cs`, `ExportFolder.cs`. **REUSE** PRP 16's `IClipboardService` (**MODIFY** it only if a member is missing, and record it).
9. **MODIFY** `src/NetworkTester.App/Controls/RttChart.xaml.cs` + `RttChartData` (PRP 18) — history resolution, gap spans, note markers, automation name summary ("RTT over the last hour: median 12.4 ms, p95 14.1 ms, 1 outage").
10. **MODIFY** `src/NetworkTester.App/Theme/Controls.xaml` — keyed `RadioButton.Segment` **based on** the implicit `RadioButton` style for the range picker (the only new keyed style; U-5 addition, Contract gap 6). Add it to PRP 22's allowed-keyed-styles list.
11. **CREATE** `src/NetworkTester.App/Features/LinkDetail/HistoryRange.cs`, `KpiCardViewModel.cs`, `RunRowViewModel.cs`, `LinkDetailViewModel.cs`, `LinkDetailView.xaml(.cs)`, `CustomRangeViewModel.cs` + `CustomRangeView.xaml(.cs)`, `TimelineNoteViewModel.cs` + `TimelineNoteView.xaml(.cs)`. Every view declares `d:DataContext="{d:DesignInstance vm:…}"`.
12. **CREATE** `src/NetworkTester.App/Features/Activity/FilterOption.cs`, `ActivityRowViewModel.cs`, `ActivityViewModel.cs`, `ActivityView.xaml(.cs)`; add `Theme/Converters/OutcomeToneToBrushConverter.cs` for PRP 02's Domain `OutcomeTone`.
13. **MODIFY** `src/NetworkTester.App/Shell/ViewTemplates.xaml` (DataTemplates), `Composition/AppServiceCollectionExtensions.cs` (Link detail and Activity view models Singleton per U-11, modals Transient, infrastructure Singletons), `Navigation/NavigationService.cs` (route `NavTarget.LinkDetail(peerId)` → `LinkDetailViewModel.OpenAsync`; the Activity tab → `ActivityViewModel`).
14. **MODIFY** `src/NetworkTester.App/Features/Devices/DeviceRowViewModel.cs` (PRP 17) — the Name link navigates to `NavTarget.LinkDetail` (if PRP 17 left a placeholder).
15. **MODIFY** `src/NetworkTester.App/Features/RunDetail/RunDetailViewModel.cs` (PRP 18) — Copy summary → `SummaryTextBuilder.ForRun` + `IClipboardService.SetTextAsync` (PRP 16); Export CSV → `ExportFolder` + `IRunExporter.ExportRunAsync`; same notices.
16. **CREATE** tests (§ 6); run the validation loop; manual checks at 1280 × 800.

### Pseudocode for the non-obvious parts

```csharp
// LinkDetailViewModel.LoadRangeAsync — one place for every refresh (range change, timer, RunEnded, Changed)
(from, to) = Range switch { LastHour => (now − 1 h, now), …, Custom => (_customFrom, _customTo) };
var historyTask = _monitoring.GetHistoryAsync(peerId, from, to, ct);
var runsTask = _runs.ListForPeerAsync(peerId, from, to, ct);
var notesTask = _notes.ListAsync(peerId, from, to, ct);
await Task.WhenAll(historyTask, runsTask, notesTask);
var agg = RollupRangeAggregator.Aggregate(history.Rollups);               // or LinkHistory's own (task 1)
await _ui.InvokeAsync(() => { Kpis(agg, history, lastThroughput); Chart = Build(history, notes); Runs.Reset(rows); });
// Last throughput: newest RunListItem with throughput in ANY range (not only the selected one) — query once on open:
//   PeerView.Status.Live.LastThroughput (PRP 14) if present, else ListForPeerAsync(peer, now − 2 y, now).
// Relative ranges re-query every 60 s (TimeProvider timer, G6/G13); Custom never auto-refreshes.

// ExportCsv command (Link detail = range; Run detail = run; Activity = query)
var folder = await _exportFolder.GetAsync(chooseAgain: false, ct); if (folder is null) return;   // cancelled: no notice
IsExporting = true;
try { var r = await Task.Run(() => _exporter.ExportRangeAsync(peerId, from, to, folder, ct), ct);
      Notice($"Exported {r.Rows:N0} rows to {r.FilePath}" + (r.Note is null ? "" : $" {r.Note}"), Level.Green); }
catch (Exception e) when (e is IOException or UnauthorizedAccessException)
{   Notice($"Could not write to {folder}: {Reason(e)}. Choose another folder.", Level.Red); LogExportFailed(Logger, e); }
finally { IsExporting = false; }

// CA1848/CA1873 are errors: [LoggerMessage] source-generated partial methods only (CLAUDE.md Conventions).
[LoggerMessage(Level = LogLevel.Warning, Message = "CSV export failed")]
private static partial void LogExportFailed(ILogger logger, Exception ex);    // never logs the folder or file name

// CsvRunExporter.ExportRunAsync
run = await _runs.GetAsync(id) ?? throw new InvalidOperationException("Run not found");
await using var w = CsvWriter.CreateNew(folder, CsvFileNames.ForRun(run, names));      // G10
w.Header(CsvColumns.Run);
rawSeen = false;
await foreach (chunk in _runs.ReadChunksAsync(id, SampleChunkKind.Echo, ct)) { rawSeen = true; foreach (s in SampleChunkCodec.DecodeEcho(chunk)) w.EchoRow(run, s, chunk); }
if (!rawSeen && run has a latency phase) { note = G7 sentence; foreach (sec in Intervals1s chunks) w.EchoSecondRow(...); }
… Connect, ThroughputIntervals, Mtu chunks …
foreach (kind in [HostMetricsLocal, HostMetricsPeer]) foreach (h in decode) w.HostRow(run, h, device: kind == Local ? localName : peerName);
return new ExportResult(path, w.Rows, note);
```

### Integration points
| Concern | Change |
| --- | --- |
| DI (Engine) | `IRunExporter` → `CsvRunExporter`, `SummaryTextBuilder` — Singletons in `AddNetworkTesterEngine` |
| DI (App) | `IFolderPicker`, `ExportFolder` Singletons (`IClipboardService` is registered by PRP 16); `LinkDetailViewModel`, `ActivityViewModel` Singletons (per tab); `CustomRangeViewModel`, `TimelineNoteViewModel` Transient |
| Navigation | `NavTarget.LinkDetail(DeviceId)` (Devices tab highlighted), `NavTarget.RunDetail(RunId)` from Runs "Open" and Activity test rows |
| Dialogs | `IDialogService` opens Custom range, Timeline note, PRP 17's Edit device, PRP 18's Run test |
| Migration | `dotnet tool run dotnet-ef migrations add AddPeerUtcOffset -p src/NetworkTester.Storage -s src/NetworkTester.App -o Migrations` |
| Settings | reads/writes `Export.Folder` only |

## 6. Validation loop

### Level 1 — build & style
```bash
dotnet build NetworkTester.sln -warnaserror
dotnet format NetworkTester.sln --verify-no-changes
```

### Level 2 — unit tests

`tests/NetworkTester.Domain.Tests` (if `RollupRangeAggregator` is created):

| Test | Asserts |
| --- | --- |
| `RangeAggregate_P95_FromMergedHistograms_NotAveraged` | 60 minutes with different shapes: p95 equals the p95 of all values, not the mean of minute p95s (G4) |
| `RangeAggregate_OnePps_GatesP95AndP99PerMinute_RangeP99StillWhenEnough` | M-3 (G5) |
| `RangeAggregate_LossSplitAndJitterWeighted` | sums and weighted mean |
| `DisplayText_Size_FormatsBytes` | 1,000,000,000 → "1.0 GB"; 100,000 → "0.1 MB" |

`tests/NetworkTester.Engine.Tests/Export/` (fake stores; goldens under `Export/Golden/*.csv` and `*.txt`, opt-in regeneration as PRP 06's goldens):

| Test | Asserts |
| --- | --- |
| `CsvRunExporter_QuickCheckRun_MatchesGoldenCsv` | byte-for-byte |
| `CsvRunExporter_ThroughputRun_HostRowsForBothDevicesLabelledByName` | `host` rows with `device` = "HQ" and "Branch-02" |
| `CsvRunExporter_HeaderRows_EqualCsvColumnsAndDocs` | headers = `CsvColumns.*` = the lists parsed from `docs/export-csv.md` |
| `CsvRunExporter_UnderDeDeCulture_UsesDotDecimals` | (G2) |
| `CsvRunExporter_FieldWithCommaQuoteOrNewline_IsQuoted` | RFC 4180 |
| `CsvRunExporter_NoArrowsInOutput` | no U+2192/U+2194 in any file (G3) |
| `CsvRunExporter_ExistingFile_NeverOverwritten` | second export gets " (2)" (G10) |
| `CsvRunExporter_DeviceNameWithInvalidChars_Sanitised` | — |
| `CsvRunExporter_RawChunksExpired_FallsBackToSecondsWithNote` | (G7) |
| `CsvRunExporter_RangeExport_MinuteRowsGapsAndNotes` | records `minute`, `gap`, `note` in time order |
| `CsvRunExporter_ActivityExport_MatchesGoldenCsv` | — |
| `SummaryTextBuilder_CommissionLink_MatchesGoldenText` | full text above |
| `SummaryTextBuilder_StartedBy_SaysAsReportedBy` | "Started by a.lee, as reported by HQ" |
| `SummaryTextBuilder_TimeLine_UtcPlusEachSiteLocal` | offsets +08:00 / +01:00 |
| `SummaryTextBuilder_PeerOffsetUnknown_SaysLocalTimeUnknown` | — |
| `SummaryTextBuilder_StoppedPartial_UsesStoredOutcomeAndFindings` | "Outcome: Stopped by a.lee at 0:14 · partial"; findings not recomputed |
| `SummaryTextBuilder_QuickCheck_OmitsThroughputAndUnderLoadLines` | — |
| `SummaryTextBuilder_Range_ListsGapsAndRuns` | — |

`tests/NetworkTester.App.Tests` (PRP 22 fakes: peer directory, monitoring, run queries, stores, navigation, dialogs, clipboard, folder picker, `FakeTimeProvider`, a synchronous `IUiDispatcher`):

| Test | Asserts |
| --- | --- |
| `LinkDetailViewModel_Open_DefaultsToLastHourAndQueriesThatRange` | fakes saw (now − 1 h, now) |
| `LinkDetailViewModel_SelectRange_RequeriesAndRetitlesKpi` | "RTT p50 · last 7 days" |
| `LinkDetailViewModel_Kpis_MatchMockupWording` | the five cards' texts for the mockup's values |
| `LinkDetailViewModel_TooFewSamples_ShowsDashWithTooltip` | "p99 —" + "Too few samples for p99" |
| `LinkDetailViewModel_MonitoringOff_ShowsOffText` / `…_HistoryKeptOnPeer_ShowsWhereText` / `…_NoData_ShowsNoDataText` | § 5 texts (G12) |
| `LinkDetailViewModel_GapsAndUnderLoad_MapToChartSpansWithLabels` | "app closed at DR-Site", "measuring host down", "Latency run in progress" |
| `LinkDetailViewModel_RunsTable_RowsFromRunListItems` | columns, trust level, outcome state |
| `LinkDetailViewModel_OpenRun_NavigatesToRunDetail` | `NavTarget.RunDetail(id)` |
| `LinkDetailViewModel_RunTestDisabled_ExposesReason` | — |
| `LinkDetailViewModel_ExportFirstTime_AsksFolderAndRemembersIt` | picker called once, `Export.Folder` saved, notice text |
| `LinkDetailViewModel_ExportSecondTime_UsesRememberedFolder` | picker not called |
| `LinkDetailViewModel_ExportCancelled_NoNotice` | — |
| `LinkDetailViewModel_ExportAccessDenied_ShowsErrorNotice` | — |
| `LinkDetailViewModel_CopySummary_ClipboardBusy_ShowsRetryNotice` | (G1) |
| `LinkDetailViewModel_RelativeRange_RefreshesEveryMinute_CustomDoesNot` | `FakeTimeProvider.Advance(60 s)` (G6) |
| `LinkDetailViewModel_Deactivated_StopsRefreshTimer` | (G13) |
| `CustomRangeViewModel_StartAfterEnd_ShowsError_ShowDisabled` | exact messages |
| `TimelineNoteViewModel_Save_AddsNoteThroughStore` | — |
| `TimelineNoteViewModel_OpenExisting_SavesThroughUpdate` | the same modal opened from a marker calls `UpdateAsync` with the same id, never `AddAsync` |
| `TimelineNoteViewModel_OpenExisting_DeleteRemovesNote` | `DeleteAsync(id)` after the in-modal confirm |
| `LinkDetailViewModel_SharedRollups_ShowsMeasuredFromPeerTextFromHistory` | fake `LinkHistory.MeasuredText` "Measured from Branch-02" appears verbatim |
| `ActivityViewModel_Defaults_AllDevicesAllEventsLast7Days` | query passed to the fake log |
| `ActivityViewModel_DeviceAndKindFilters_PassPeerIdAndKind` | — |
| `ActivityViewModel_TestRow_EventIsLinkToRunDetail_NonTestRowIsPlain` | — |
| `ActivityViewModel_OutcomeTone_CopiedFromEntry` | `ActivityEntry.OutcomeTone` reaches `ActivityRowViewModel.Tone` unchanged (Stopped → Warn, refused → Error, app closed → Muted are set by the writers) |
| `ActivityViewModel_LimitReached_ShowsLimitText` | — |
| `ActivityViewModel_MissingValues_ShowDash` | "—" |
| `RunDetailViewModel_CopySummaryAndExport_UseTheSharedServices` | PRP 18 view model wired |
| `ExportFolder_SavedFolderDeleted_AsksAgain` | — |
| `Xaml_*` (PRP 22 U-14 scanning tests, now covering the new views) | no hex, no keyed house style except the U-5 list + `RadioButton.Segment`, every binding path exists on its `d:DataContext` |
| `LinkDetailView_At1280x800_ToolbarOnOneRow_KpisChartAndRunsInsideWindow` (PRP 22 render helper, STA) | bounding rects inside 1280 × 800; tab strip height = 44; no horizontal scrollbar visible |
| `ActivityView_At1280x800_FiltersOnOneRow_TableInsideWindow` | — |

```bash
dotnet test tests/NetworkTester.Engine.Tests -c Release --filter "FullyQualifiedName~Export"
dotnet test tests/NetworkTester.App.Tests -c Release
dotnet test NetworkTester.sln -c Release
```

### Level 3 — run it
```bash
dotnet run --project src/NetworkTester.App -c Release
```
Two paired copies with monitoring on for at least 15 minutes; window at its **default 1280 × 800** (never maximised):
- [ ] Click a device name: breadcrumb "Devices › Branch-02", 1 h selected, five cards filled, chart shows p50 and band, "Measured from HQ · 10 pps · 72 B", Runs table lists today's runs; compare with `LinkDetail.dc.html` side by side.
- [ ] Close the peer's app for 2 minutes: the chart shows a span labelled "app closed at Branch-02" (not an outage).
- [ ] 24 h / 7 d / 30 d / Custom… re-query; the KPI title follows the range.
- [ ] Export CSV first time asks for a folder (opens at the app folder); second time does not; the file opens in Excel with dots as decimals; the notice shows the path.
- [ ] Copy summary, paste into Notepad: matches the golden layout, UTC and both local times.
- [ ] Activity tab: filters work; a test row opens Run detail; `Test-NetConnection <this PC> -Port 47200` from an unpaired PC produces "Refused connections · from <ip> · not a paired device" within 5 minutes.
- [ ] Resize to the minimum 1024 × 680: the tab strip wraps, nothing overlaps.

## 7. Anti-patterns

- ❌ Don't format the measured-from caption; it comes from `IMonitoringService.GetHistoryAsync` (`LinkHistory.MeasuredText`, PRP 14).
- ❌ Don't create a clipboard service or a refused-connections recorder — PRP 16's and PRP 07's exist.
- ❌ Don't average percentiles across minutes or runs (M-2.2).
- ❌ Don't recompute a stored run's findings, verdict or badges for the summary or CSV — print what was stored.
- ❌ Don't write "upload/download" or arrows into CSV; directions are device names (`from_device`/`to_device`).
- ❌ Don't write anything outside the app folder except the export file the user asked for, in the folder they chose (G9).
- ❌ Don't use a MessageBox for export errors or clipboard failures — inline notices (U-8).
- ❌ Don't compose number formats in views or exporters ad hoc — `DisplayText` for screens; the invariant CSV rules for files.
- ❌ Don't poll the engine every second from Link detail; one query per range change or per new minute.
- ❌ Don't add a second folder-picker or "export settings" dialog — `ExportFolder` asks once; "Change folder…" re-asks.
- ❌ Don't show "no data" without saying why (app closed / kept on the peer / monitoring off) — it reads as an outage.
- ❌ Don't create a parallel aggregate if `LinkHistory` already provides one (search first, task 1).

## 8. Open questions

| # | Question | Blocking? | Default if unanswered |
| --- | --- | --- | --- |
| 1 | The mockup abbreviates the peer in KPI lines ("HQ → B 0 · B → HQ 0"); CLAUDE.md says directions are always labelled with device names. | no | Full device names; the sub-line may wrap to two lines (cards grow) |
| 2 | Editing timeline notes. | — | Closed: PRP 05 adds `ITimelineNoteStore.UpdateAsync/DeleteAsync`; notes stay chart markers, and clicking one opens the same `TimelineNoteViewModel` in edit mode (one modal per concept). |
| 3 | CSV encoding: UTF-8 without BOM (scripts) vs with BOM (Excel shows non-ASCII device names correctly). | no | Without BOM; ASCII-only headers and no arrows (G3) |
| 4 | First folder dialog location. | no | The app's own folder, so a user who just presses Select keeps the export inside the portable folder; the ComDlg32 MRU entry is Windows' own residue (G9) |
| 5 | Activity mockup row "Quick check · Granted 20 pps · 30 s" conflicts with FEATURES (Quick check = 50 pps). | no | Show whatever `GrantedText` the engine stored (PRP 08 writes 50 pps); the mockup row is placeholder data |
| 6 | Activity volume shows "1.0 GB" (actual) where the Run test load box shows "about 1.0 GB" (estimate). | no | Activity uses `DisplayText.Size` (no "about") |
| 7 | How often Activity refreshes while visible (the log has no change event). | no | On every navigation to the tab, after an export, and every 60 s while it is the active tab |

## Contract gaps raised by this PRP

1. `IRunExporter` has no signature in `contracts.md` → the three methods of § 5; plus supporting `ExportResult`, `CsvColumns`, `SummarySites`, and App `ExportFolder` (three users: Link detail, Activity, Run detail).
2. `LinkHistory` (PRP 14) members are not listed → the members in § 5; a range aggregate over rollups (`RollupRangeAggregator`/`RollupRangeSummary`) belongs either in `LinkHistory` (PRP 14) or in Domain — decide once.
3. "Each site's local time" needs the peer's UTC offset → `PeerDevice.UtcOffsetMinutes` (*Extended by 19*), `Devices.UtcOffsetMinutes` (migration `AddPeerUtcOffset`), `Hello`/`HelloAck.utcOffsetMinutes` (PRP 06 Contract gap 4).
4. Closed: `ITimelineNoteStore.UpdateAsync`/`DeleteAsync` added (contracts § 5.2, PRP 05).
5. Closed: Domain `OutcomeTone` (PRP 02) and `ActivityEntry.OutcomeTone`; no App-side enum.
6. U-5's keyed-style list has no segmented picker for the range control → add `RadioButton.Segment` to U-5 (and PRP 22's allowed list).
7. `DisplayText` has no exact-size format → `DisplayText.Size` (*Extended by 19*).
8. `RttChart`/`RttChartData` (PRP 18) are "per second" in U-10 → *Extended by 19* for per-minute history, gap spans and note markers.
9. Closed: `RefusedConnectionAggregator` (PRP 07, contracts § 5.3) owns refused-connections aggregation.

## Deviations

Built 30 Nov 2026. `contracts.md` § 1 (test fakes), § 3.1 (`PeerDevice.UtcOffsetMinutes`, `DisplayText.MsNumber`), § 5.3 (`IRunExporter` /
`CsvRunExporter` / `SummaryTextBuilder` as built, `GapLabels`, `LinkHistory` last-throughput direction), § 6 (`Devices.UtcOffsetMinutes`) and § 7
(every App row this PRP owns, `RunDetailViewModel`, the chart types, tokens) and `ui-conventions.md` U-5 (`RadioButton.Segment`) were updated in
the same piece of work.

1. **Task 1 — no `RollupRangeAggregator`.** PRP 14's `LinkHistory.Totals` already aggregates the range exactly as § 5 asks (every minute
   histogram merged, M-3 gating, received-weighted jitter, delay spread = p99 − min, loss and its direction split), so the KPI cards and the
   range summary read it and no Domain aggregator / `RollupRangeSummary` was created (anti-pattern "no parallel aggregate"). The planned
   `RangeAggregate_*` Domain tests therefore do not exist; that maths is PRP 14's `LinkHistoryBuilder` tests. The range CSV prints each stored
   minute / hour row with its own gated percentiles. `LinkHistory` has no `MonitoringEnabled` / `RatePps` members: monitoring on/off comes from
   `IPeerDirectory` (`PeerView.Link`), the caption is `LinkHistory.MeasuredText` verbatim.
2. **`DisplayText.Size` not added:** the existing `VolumeExact` is that format ("1.0 GB", "0.1 MB", already tested with those values). Added
   instead `DisplayText.MsNumber` ("11.9": the KPI / summary series "min 11.9 · p95 14.1 · p99 18.9", which had no unit-less format).
3. **PRP 14 change (recorded there too):** `MonitoringService`'s last throughput is now this device → peer / peer → this device whichever side
   started the run (a responder copy is swapped), so Link detail's "Last throughput" lines and the Devices table's "482 / 471" are labelled
   right.
4. **Peer UTC offset.** PRP 06 already sends `utcOffsetMinutes` in Hello / HelloAck; it is stored at pairing (`PairingClient`,
   `PairingServerHandler`) and refreshed at every peer-link link-up (`PeerLinkManager.StoreUtcOffsetAsync`), not in a PRP 08 Hello handler (none
   stores peer facts). `PeerDevice.UtcOffsetMinutes` is an `init` member, not positional, so no caller changed. Migration `AddPeerUtcOffset` was
   made with the `dotnet-ef` local tool; its BOM was stripped by the CRLF / no-BOM normalisation. An offset beyond ±14 h reads "local time unknown".
5. **`SummaryTextBuilder`** has a constructor `(IRunStore, IDeviceStore, TimeProvider)` and async `ForRunAsync` / `ForRangeAsync` that look up the
   names and offsets; the § 5 `ForRun` is `static`, `ForRange` keeps its signature. The Method line's port is the default data port (47201): a stored
   run keeps no peer data port. No findings reads "Findings: none"; the Calls limits line only when `ThresholdsUsed` is stored; the range summary's
   jitter is "0.9 ms (mean)" (rollups have no worst second) and an open gap reads "since 09:40".
6. **CSV details** (all in `docs/export-csv.md`): `CsvRunExporter` takes no `IRunQueries` (it reads chunks); `echo_second` rows are written only as
   the G7 fallback; `under_load` is 1/0; a throughput second is a total row (`stream` empty) plus one row per stream; every free-text field is
   arrow-free ("HQ and Branch-02", "4 to 6"), Activity included; a missing folder is `DirectoryNotFoundException`; a file that fails midway is deleted.
   Goldens live in the existing `Golden/Export/` folder (copied by the project's `Golden\**` rule), written only by the skipped
   `ExportGoldenRegenerator`.
7. **Shared export / copy feedback (new App type, three users).** `ExportFeedback` (+ `Controls/ExportFeedbackView`) holds the folder flow, the
   "Exporting…" state and the status-line / error notice for Link detail, Activity and Run detail, instead of a `NoticeText` / `NoticeLevel` pair
   per screen. "Change folder…" re-asks and repeats the last export there. Run detail's `CopySummaryCommand` / `ExportCsvCommand` are set by its
   constructor (three new parameters) and its Export button shows "Exporting…".
8. **Link detail is keyed transient** (a detail screen, like Run detail; `NavigationService` and contracts § 7 say detail screens are transient), not a
   singleton. The 60 s refresh timer starts in `LoadAsync` and stops in `Unload` (G13). No `IRunCoordinator.RunEnded` subscription: a relative
   range re-queries once a minute and Run test / Edit device / a saved note refresh at once; `IPeerDirectory.Changed` updates the name and Run test.
9. **Note markers.** The chart's ScottPlot input is off (PRP 18), so a marker cannot be clicked or show a WPF tooltip: the notes in range are
   listed under the chart as links ("Today 08:57 Carrier maintenance", tooltip = the note) that open the same `TimelineNoteViewModel` in edit
   mode. Its inline delete confirmation (not worded by § 5) reads "Delete this note? This cannot be undone." with **Keep note** / **Delete note**.
10. **Runs table Outcome colour** follows the mockup (Completed plain, stopped amber, failed red) through `OutcomeToneToBrushConverter` from
    `RunListItem.OutcomeLevel`, not `RunState` (which would make Completed green).
11. **Range picker:** `RangeOptionViewModel`s rendered as `RadioButton.Segment`s; Custom… cancelled keeps the previous range. Chart x labels show
    dates beyond 24 h ("26 Nov"). Gated minutes (fewer than 100 echoes) leave NaN holes in the band (G5). Empty-state order when a range has no
    points: monitoring off → kept on the peer (G12) → no data.
12. **§ 8 defaults taken:** Q1 (full device names; the Loss sub-line wraps to two lines at 1280), Q3 (no BOM), Q4 (first dialog at the app folder;
    the ComDlg32 MRU entry is Windows' residue, for PRP 21's docs), Q5 (stored `GrantedText` shown), Q6 (`VolumeExact`), Q7 (refresh on visit, filter
    change, export and every 60 s; the Activity query ends at now + 1 min so a row written this second shows).
13. **Tokens / styles added:** `Font.Size.KpiLine` 15, `Size.Field.DateTime` 170, `Size.Chart.History` 200, `Size.Modal.CustomRange` 440,
    `Size.Modal.TimelineNote` 520, keyed `RadioButton.Segment` (added to `XamlRulesTests`' allowed list); `Converter.OutcomeToneToBrush`.
14. **Tests** beyond § 6: pairing stores the offset, `DeviceStore` round-trips it, Change folder…, range Copy summary, Custom… cancelled, add / edit a
    note from Link detail, missing export folder, the two modals rendered (`TimelineNote-Edit`, `CustomRange-Error`), composition resolves the new
    screens, wording scan `LinkDetailActivityAndExport_ContainMockupStrings`. Test files: Engine.Tests `Export/*`; App.Tests
    `Features/LinkDetailViewModelTests`, `LinkDetailModalTests`, `ActivityViewModelTests`, `LinkDetailRenderTests`,
    `Controls/HistoryChartDataBuilderTests`, `Infrastructure/ExportFolderTests`. `FakeActivityLog` gained `Queries`; it, `InMemorySettingsStore` and
    `InMemoryTimelineNoteStore` are linked into App.Tests; new App.Tests fakes `FakeFolderPicker`, `FakeMonitoringService`, `FakeRunExporter`.
15. **Housekeeping:** the CRLF / no-BOM normalisation also rewrote `docs/FEATURES.md` and `docs/reviews/latency-test-review.md` (bare LF lines;
    content unchanged).
16. **Charts render blank off-screen (PRP 18 G2):** the history chart's gaps, labels, note lines and NaN holes are covered by
    `HistoryChartDataBuilderTests`; whether ScottPlot draws them as intended is a Level 3 check.
17. **Level 3 not run** (needs two paired PCs with monitoring running): none of the seven checks — the live history, an "app closed at" span, the
    range buttons against real data, Export CSV opened in Excel, Copy summary pasted into Notepad, the Activity filters with a real refused
    connection, and narrowing to 1024 × 680. Run them with PRPs 14–18's Level 3 on the site PCs.
