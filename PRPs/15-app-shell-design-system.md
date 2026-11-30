---
id: 15-app-shell-design-system
title: App shell and design system
status: done
depends_on: [02-domain-model, 05-storage-sqlite, 08-engine-host-responder]
milestone: mvp
confidence: 7/10
---

# PRP 15 — App shell and design system

## 1. Goal

Turn PRP 00's empty WPF window into the real **shell** every screen lives in: the startup order of
`ui-conventions.md` U-2 in `App.xaml.cs` (single instance, portable-location check, database open with the one
last-resort MessageBox, Generic Host, engine start, Settings-first when the Responder cannot listen), the
**design system** (`Theme/Tokens.xaml`, `Theme/Typography.xaml`, `Theme/Controls.xaml` with implicit styles for
every basic control and only the keyed variants U-5 lists, converters), and the window anatomy of U-3: custom
32 px title bar (`WindowChrome`), 44 px tab strip (Devices · Activity · Settings + breadcrumb + per-screen
toolbar slot), content host, 26 px status strip, and an in-window centred modal host with a scrim. It ships
the plumbing every screen PRP uses — `INavigationService`/`NavTarget`, `IDialogService`/`ModalViewModel<TResult>`,
`ViewModelBase`, `IUiDispatcher`, the shared controls (`StatusDot`, `InlineNotice`, `Card`, `KeyValueGrid`,
`Sparkline`) — and the **Close Network Tester?** modal wired to `IEngineHost.StopAsync(AppClosing)`. The four
screens are placeholders that PRPs 16–20 replace; charts are PRP 18.

**Definition of done**
- [x] `dotnet run --project src/NetworkTester.App -c Release` opens one window, **1280 × 800, centred**, with
      exactly four strips (title bar 32 · tab strip ≥ 44 · content · status strip ≥ 26) and no branding header row.
- [x] A second launch (same or another folder) does not open a second window: the first window is restored and
      activated, and the second process exits with code 0.
- [x] Running the app from `C:\Program Files\…` or a network share shows the reason inside the window (no
      MessageBox) and the engine is not started (`IPortableLocationCheck`, PRP 05).
- [x] A database that cannot be opened writes exactly one line to `data\startup-error.txt` and shows the
      **only** `MessageBox.Show` in the codebase (in `App.xaml.cs`), then exits with code 1.
- [x] When the Responder cannot listen (port in use / excluded range), the window opens on **Settings** with the
      reason shown inline; otherwise it opens on **Devices**.
- [x] Tabs, breadcrumb and toolbar slot work through `INavigationService`; Link detail and Run detail targets
      highlight the **Devices** tab; leaving a screen never stops anything.
- [x] Closing the window with ≥ 1 non-revoked peer shows "Close Network Tester?" (U-13, `CloseApp.dc.html`) word
      for word; **Close anyway** calls `IEngineHost.StopAsync(EngineStopReason.AppClosing, …)` then exits;
      **Keep open** and Esc keep the app open. With no peers the app closes without asking.
- [x] `Theme/Tokens.xaml` defines every key of U-4; **no `#RRGGBB` literal exists in any other `.xaml` file**.
- [x] `Theme/Controls.xaml` styles `Button, TextBox, ComboBox, CheckBox, RadioButton, DataGrid (+ row, cell,
      column header), TabControl/TabItem, ToolTip, ScrollBar, Hyperlink, ProgressBar, Window` implicitly, and the
      only keyed styles are the U-5 variants.
- [x] The U-14 scanning tests from PRP 22 pass over the shell, plus this PRP's `Xaml_NoBrandingHeaderRow`.
- [x] Off-screen render at 1280 × 800: caption buttons, tab strip, status strip and the CloseApp modal buttons
      are all inside the window bounds.
- [x] `dotnet build NetworkTester.sln -warnaserror`, `dotnet format NetworkTester.sln --verify-no-changes` and
      `dotnet test NetworkTester.sln -c Release` all pass.

## 2. Why

- Every screen PRP (16–20) is a `UserControl` + view model dropped into this shell. Without one navigation,
  one dialog host and one set of implicit styles, five PRPs would each invent their own and the app would look
  five ways (`feedback`: house style is the default, not an opt-in).
- It is where the portability promises become behaviour: no MessageBox but one, no Event Log, no `%TEMP%`
  residue from the host, one instance per PC (FEATURES 2.8 *Single instance*, *Portable folder*, *Logging*).
- It owns "While the app is closed" on this side (FEATURES 2.2): the close prompt and the `Bye` path through
  `IEngineHost.StopAsync`.
- Unblocks: 16 (Devices empty state + Pair modal), 17 (Devices table + Edit device), 18 (Run test + Run detail,
  charts, status-strip run link), 19 (Link detail, Activity), 20 (Settings).
- Design handoff: every full-window mockup's chrome (`Main.dc.html`, `FirstLaunch.dc.html`, `RunDetail.dc.html`,
  `LinkDetail.dc.html`, `Activity.dc.html`, `Settings.dc.html`) and `CloseApp.dc.html`; `ui-conventions.md`
  U-2 … U-15.

## 3. Scope

**In scope**
- `App.xaml` / `App.xaml.cs` startup and shutdown order (U-2), unhandled-exception logging, the last-resort
  MessageBox (database cannot open; another Windows user already runs the app).
- `Infrastructure/SingleInstanceGuard`, `Infrastructure/IUiDispatcher` + `WpfUiDispatcher`,
  `Infrastructure/StartupErrorWriter`.
- `Theme/Tokens.xaml`, `Theme/Typography.xaml`, `Theme/Controls.xaml`, `Theme/Converters/*` (the converters
  whose input types exist at this PRP's dependencies: bool/null/visibility, `RunState`, `PhaseState`,
  `Reachability`).
- `Shell/MainWindow` + `Shell/ShellViewModel` (**bodies replaced**; PRP 00 created the files),
  `Shell/StatusStripViewModel`, `Shell/ViewModelBase`, `Shell/ViewTemplates.xaml`, the toolbar template
  selector, placeholder screens.
- `Navigation/INavigationService`, `NavigationService`, `NavTarget`, `BreadcrumbPart`.
- `Dialogs/IDialogService`, `DialogService`, `ModalViewModel`, `ModalViewModel<TResult>`, the modal host.
- `Controls/StatusDot`, `InlineNotice` (+ `InlineNoticeKind`), `Card`, `KeyValueGrid`, `Sparkline`,
  `FieldState` (attached "invalid field" flag), `SpacedText` (letter-spaced text, see G9).
- `Features/CloseApp/CloseAppViewModel` + `CloseAppView`.
- `DisplayText.NameList` ("A", "A and B", "A, B and C") — **extends** PRP 02's `DisplayText`.
- Status strip: Responder state, "This device: <name>", low-disk badge, "Settings › This device" link, and two
  **empty slots** (clock, running run) that PRPs 17 and 18 fill.

**Explicitly out of scope** (owner)
- Devices tab content, empty state, Pair device modal — **PRP 16**. Devices table, Edit device, the status-strip
  clock text — **PRP 17**. Run test modal, Run detail, `RttChart`/`ThroughputChart`, the status-strip running-run
  link, `LevelToBrushConverter` users — **PRP 18** (`LevelToBrushConverter` itself is created by **PRP 17**,
  the first UI PRP that depends on PRP 04's `Level`). Link detail, Activity, `IClipboardService`/`IFolderPicker`
  — **PRP 19** (see §8 Q7 on clipboard ownership). Settings content, firewall text, Remove from this PC —
  **PRP 20**.
- `IAppPaths`, `IPortableLocationCheck`, `DatabaseInitializer`, `DbLoggerProvider`, `IRawSampleGate` — **PRP 05**.
- `IEngineHost`, `ResponderStatus`, `IPeerDirectory`, `IRunCoordinator` — **PRP 08**.
- The U-14 scanning helpers and the generic scanning tests, the off-screen render helper — **PRP 22**
  (this PRP makes them pass and adds shell-specific cases).
- Packaging, publish folder — **PRP 21**.

## 4. Context

### Design references
| What | Where |
| --- | --- |
| Startup order | `PRPs/ai_docs/ui-conventions.md` U-2 |
| Window anatomy (heights, colours, contents) | U-3; markup of `design/mockups/Main.dc.html` lines 1–40 (title bar, tab strip) and the last `<div>` (status strip) |
| Tokens (every colour / font / size) | U-4 — copy every key and value into `Tokens.xaml`; this PRP does not restate them |
| Implicit vs keyed styles | U-5 |
| Tables | U-6 (DataGrid implicit style) |
| Modals (scrim, shell, Esc/Enter, one at a time) | U-7; `design/mockups/CloseApp.dc.html`, `PairModal.dc.html` (header/body/footer paddings) |
| Inline notices | U-8 |
| Dots and state colours | U-9 |
| MVVM, DI, navigation | U-11 |
| Close prompt wording | U-13 and `CloseApp.dc.html` (exact text) |
| Scanning + render tests | U-14; PRP 22 |
| Accessibility | U-15 |
| Close behaviour | FEATURES 2.2 *While the app is closed* |
| Single instance, portable folder, logging | FEATURES 2.8; `CLAUDE.md` *Portability* |

### Files to read first
| File | Why |
| --- | --- |
| `CLAUDE.md` | Locked decisions, portability, solution layout, validation commands |
| `PRPs/ai_docs/contracts.md` § 7 (App) and § 5.3 | Types this PRP owns; `IEngineHost`, `IPeerDirectory`, `IRunCoordinator` it consumes |
| `PRPs/ai_docs/ui-conventions.md` (all) | The rules this PRP turns into XAML |
| `src/NetworkTester.App/App.xaml(.cs)`, `Shell/MainWindow.xaml(.cs)`, `Shell/ShellViewModel.cs`, `Composition/AppServiceCollectionExtensions.cs` | PRP 00's skeleton. Keep `MainWindow(ShellViewModel)` ctor shape and the two singleton registrations |
| `src/NetworkTester.Engine/Hosting/IEngineHost.cs`, `ResponderStatus.cs`, `EngineServiceCollectionExtensions.cs` | PRP 08's host seam — read the **actual** signatures (§8 Q1) |
| `src/NetworkTester.Engine/Hosting/IAppPaths.cs`, `AppPaths.cs`, `Engine/Platform/IPortableLocationCheck.cs`, `LocationCheckResult.cs` | PRP 05 |
| `src/NetworkTester.Storage/DatabaseInitializer.cs`, `StorageServiceCollectionExtensions.cs` | How the database is opened and what is registered |
| `src/NetworkTester.Domain/Formatting/DisplayText.cs` | Reuse every formatter; add `NameList` beside them |
| `tests/NetworkTester.App.Tests/Support/*` | PRP 22's XAML scanning helpers and off-screen render helper — use them, do not fork |

### Library / API notes
- **CommunityToolkit.Mvvm 8.4.x** (pinned by PRP 00): `ObservableObject`, partial-property
  `[ObservableProperty] public partial string Text { get; set; }`, `[RelayCommand]` (async → `IAsyncRelayCommand`,
  `AllowConcurrentExecutions = false` by default), `[NotifyCanExecuteChangedFor(nameof(XCommand))]`.
- **Microsoft.Extensions.Hosting 10.0.x**: use `Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings
  { ContentRootPath = paths.AppDirectory, ApplicationName = "NetworkTester" })` — not `CreateApplicationBuilder`
  (G1). Keyed services: `AddKeyedSingleton<TService, TImpl>(object key)`, `GetRequiredKeyedService<T>(key)`.
- **WPF `WindowChrome`** (`System.Windows.Shell`): `CaptionHeight=32`, `ResizeBorderThickness=4`,
  `GlassFrameThickness=0`, `UseAeroCaptionButtons=False`, `CornerRadius=0`; interactive elements in the caption
  area need `WindowChrome.IsHitTestVisibleInChrome="True"`. Caption actions via `SystemCommands.MinimizeWindow`,
  `MaximizeWindow`, `RestoreWindow`, `CloseWindow`.
- **Named kernel objects**: `new Mutex(initiallyOwned: true, name, out bool createdNew)`,
  `new EventWaitHandle(false, EventResetMode.AutoReset, name, out createdNew)`, `EventWaitHandle.TryOpenExisting`,
  `ThreadPool.RegisterWaitForSingleObject`.
- `user32!AllowSetForegroundWindow(ASFW_ANY = -1)` from the second instance before it signals (G6).

### Known gotchas

| # | What bites | Fix |
| --- | --- | --- |
| **G1** | `Host.CreateApplicationBuilder` / `CreateDefaultBuilder` add the **EventLog** logger provider on Windows (writes to the Windows Event Log — residue, CLAUDE.md *Never*), Console/Debug providers, `appsettings*.json` from the content root and environment variables. | `Host.CreateEmptyApplicationBuilder(...)`; then `builder.Services.AddLogging()` (idempotent) and only `AddNetworkTesterStorage()`'s `DbLoggerProvider`. A test asserts no `EventLogLoggerProvider` is registered. |
| **G2** | `EngineHost` is an `IHostedService` (contracts § 5.3), so `host.StartAsync()` already starts it. Calling `IEngineHost.StartAsync` too starts the Responder twice (second bind → "port in use" against yourself). | Start the engine **only** through `host.StartAsync()`. On close call `IEngineHost.StopAsync(AppClosing)` first (sends `Stop`/`Bye`, ≤ 1 s), then `host.StopAsync()`; PRP 08's `IHostedService.StopAsync` must be a no-op after that (§8 Q1). |
| **G3** | `Window.Closing` is **not raised** when the Windows session ends (logoff, shutdown, Windows Update reboot) — WPF raises `Application.SessionEnding` instead. Peers would see "unreachable" instead of "Not running". | Handle `SessionEnding`: no prompt, call `IEngineHost.StopAsync(AppClosing)` with a 1 s budget synchronously-bounded (`.Wait(TimeSpan.FromSeconds(1.5))` is acceptable here and only here — the session is ending). |
| **G4** | `Closing` cannot `await`. Awaiting inside an `async void` handler after `e.Cancel` was left `false` closes the window before the prompt answers. | Always set `e.Cancel = true` unless `_closeConfirmed`; run `ShellViewModel.RequestCloseAsync()`; on `true` set `_closeConfirmed = true` and call `Application.Current.Shutdown()` after the engine stopped. |
| **G5** | A `Global\` mutex created by **another Windows user** (fast user switching, RDP) cannot be opened: `new Mutex(true, name, out _)` throws `UnauthorizedAccessException`. | Catch exactly that → `SingleInstanceState.RunningForAnotherUser` → last-resort MessageBox "Network Tester is already running for another Windows user on this PC. Only one copy can run per PC." and exit 0. Creating a `Global\` mutex needs no privilege. |
| **G6** | The first instance is not the foreground process, so its `Activate()` only flashes the taskbar. | The second instance (which *is* foreground) calls `AllowSetForegroundWindow(-1)` before `EventWaitHandle.Set()`. First instance, on the UI thread: `if (WindowState == Minimized) WindowState = Normal; Activate(); Topmost = true; Topmost = false; Focus();`. Verify in Level 3. Use `[DllImport("user32.dll")] [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]` in an `internal static class NativeMethods`; if SYSLIB1054 surfaces as a warning, switch to `[LibraryImport]` and add `<AllowUnsafeBlocks>true</AllowUnsafeBlocks>` to the App csproj only. |
| **G7** | Kernel object names are machine-global: a unit test that takes `Global\NetworkTester.SingleInstance` fails (or steals focus) when the developer has the app open. | `SingleInstanceGuard` has an `internal` constructor taking the name prefix; tests pass `Global\NetworkTester.Test.<Guid>`. |
| **G8** | An implicit `Style TargetType="Window"` does **not** apply to `MainWindow` (style lookup is by exact type). | In `Controls.xaml`: `<Style TargetType="{x:Type shell:MainWindow}" BasedOn="{StaticResource {x:Type Window}}"/>`. |
| **G9** | WPF has **no letter-spacing**. U-4's `Font.Size.Code` 34 with letter-spacing 5 and `TextBox.Code` letter-spacing 4 cannot be expressed on `TextBlock`/`TextBox`. | `Controls/SpacedText` (a `FrameworkElement` drawing `FormattedText` glyph by glyph with a `LetterSpacing` DP) for the shown code; `TextBox.Code` gets the 20 px size and 40 px height **without** letter-spacing (record in *Deviations*). |
| **G10** | Popups (`ToolTip`, `ComboBox` drop-down, `ContextMenu`) are separate visual trees: they do not inherit the window's `FontFamily`/`FontSize`/`Foreground`. | Set `FontFamily`, `FontSize`, `Foreground` explicitly in the implicit `ToolTip`, `ComboBoxItem` and `ComboBox` popup styles. |
| **G11** | An implicit `TextBlock` style in application resources leaks into every control template (DataGrid cells, ComboBox items, buttons) and costs layout time. | Never ship an implicit `TextBlock` style. Body font comes from the `Window` style through inheritance; text roles are the keyed `Text.*` styles (U-5 allows them). |
| **G12** | Aero2 templates ignore `Background`/`BorderBrush` for `ComboBox` and hard-code disabled colours for `Button`/`CheckBox`. Setting properties does not give the U-5 look. | Re-template `Button`, `ComboBox` (ToggleButton + Popup + ScrollViewer/ItemsPresenter), `CheckBox`, `RadioButton`, `TextBox`, `ScrollBar`, `ProgressBar`, `ToolTip`, `DataGridColumnHeader`. Keep templates minimal; no animations. |
| **G13** | `DataGrid` defaults: `CanUserAddRows=True` (a blank "new row" appears), `AutoGenerateColumns=True`, grid lines on, row headers visible. | Implicit style sets `AutoGenerateColumns=False, CanUserAddRows=False, CanUserDeleteRows=False, IsReadOnly=True, GridLinesVisibility=None, HeadersVisibility=Column, RowHeaderWidth=0, SelectionMode=Single, SelectionUnit=FullRow, CanUserResizeRows=False, BorderThickness=0, Background=Surface.Card`; `DataGridRow` style draws the 1 px `Brush.BorderRow` bottom border; `DataGridCell` style removes the focus rectangle and the blue selection fill (selection is not a concept in our tables). |
| **G14** | 1 px hairlines blur at 125/150 % scaling (PerMonitorV2, PRP 00 manifest). | `UseLayoutRounding=True` and `SnapsToDevicePixels=True` in the implicit `Window` style. |
| **G15** | `DropShadowEffect` on the modal card renders its text through a bitmap: no ClearType, slightly blurry text. | Put the shadow on a **sibling** `Border` behind the card (same size, `Brush.Surface.Card` fill), never on the element that holds text. |
| **G16** | With `WindowChrome`, a maximised window overhangs the monitor by the resize border (~7 px): title bar and status strip are clipped. | Root `Border.Margin` = `SystemParameters.WindowResizeBorderThickness + WindowNonClientFrameThickness`-derived value **only while** `WindowState == Maximized` (a `DataTrigger` in `MainWindow.xaml`). Verify at 100 % and 150 %. |
| **G17** | 1280 × 800 does not fit a 1366 × 768 laptop's work area (≈ 728 px high). | After `InitializeComponent`, clamp `Width`/`Height` to `SystemParameters.WorkArea` (never below `MinWidth 1024` / `MinHeight 680`), then centre. |
| **G18** | `ToolTip` does not show on a **disabled** element (Run test greyed "with the reason", U-5). | Implicit styles of `Button` (all variants) set `ToolTipService.ShowOnDisabled="True"`. |
| **G19** | Keyboard focus can Tab out of an in-window modal into the screen behind the scrim; `IsEnabled=False` on the content would grey everything (disabled visuals). | When a modal opens: content host `IsHitTestVisible=False` (the scrim already blocks the mouse) and `KeyboardNavigation.TabNavigation/ControlTabNavigation/DirectionalNavigation="Cycle"` on the modal card; move focus to the first focusable element in the card; restore the previously focused element on close. |
| **G20** | `Button.IsDefault` registers Enter for the whole window; two default buttons (screen + modal) fight. | Only modal **primary** buttons set `IsDefault="True"` (Enter = primary only when enabled — WPF ignores a disabled default button). Screens never use `IsDefault`. Esc is a `KeyBinding` on the modal host, never `IsCancel` (so a blocked modal can refuse it). |
| **G21** | `async void OnStartup` swallows nothing but crashes the process on an unhandled exception before any window exists. | Wrap the whole body in `try/catch`; before the host exists the catch writes `startup-error.txt` + the last-resort MessageBox; after, it logs through `ILogger<App>` and shows the shell's startup problem panel. |
| **G22** | `UseWPF` removes `System.IO` from implicit usings (PRP 00 gotcha). | `using System.IO;` where `Path`/`File` are used. |
| **G23** | `Application.ShutdownMode` default `OnLastWindowClose` exits the process when the last-resort MessageBox is the only top-level window, before cleanup. | `ShutdownMode="OnExplicitShutdown"` in `App.xaml`; every exit path calls `Shutdown(code)`. |
| **G24** | DataTemplates keyed by `DataType` must be in a dictionary merged into `Application.Resources` **before** the first `ContentControl` resolves; a template in a `UserControl`'s resources is invisible to the shell. | All view templates live in `Shell/ViewTemplates.xaml`, merged last in `App.xaml`. |

```
# NOT problems — checked, do not defend against them:
#   - "Segoe UI Variable Text, Segoe UI" as one FontFamily string works: WPF walks the comma list. On
#     Windows 10 it falls back to Segoe UI. (WPF ignores variable-font axes; the named family renders its
#     default instance — verify the look once in Level 3, it is not a correctness issue.)
#   - A Global\ mutex and EventWaitHandle need no admin and leave nothing behind when the process exits.
#   - x:Name fields do not trip CS8618 on .NET 10 WPF (PRP 00).
```

## 5. Implementation blueprint

### Contracts (exact signatures)

```csharp
// src/NetworkTester.App/Infrastructure/IUiDispatcher.cs
namespace NetworkTester.App.Infrastructure;
public interface IUiDispatcher
{
    bool CheckAccess();                         // true on the UI thread
    void Post(Action action);                   // queue on the UI thread (BeginInvoke, DispatcherPriority.Normal); exceptions are logged, never swallowed silently
    Task InvokeAsync(Action action);            // queue and await
}
// WpfUiDispatcher(Dispatcher dispatcher, ILogger<WpfUiDispatcher> logger) — constructed in App with Dispatcher.CurrentDispatcher.
// Tests use ImmediateUiDispatcher (tests/NetworkTester.App.Tests/Support), which runs the action inline.

// src/NetworkTester.App/Infrastructure/SingleInstanceGuard.cs
public sealed class SingleInstanceGuard : IDisposable
{
    public const string DefaultPrefix = @"Global\NetworkTester";      // + ".SingleInstance" / ".Activate"
    public static SingleInstanceGuard Create() => new(DefaultPrefix);
    internal SingleInstanceGuard(string namePrefix);
    public SingleInstanceState State { get; }                         // decided in the ctor
    public void SignalFirstInstance();                                // second instance: AllowSetForegroundWindow(-1) + Set()
    public void ListenForActivation(Action onActivate);               // first instance: RegisterWaitForSingleObject, callback on a pool thread
    public void Dispose();                                            // ReleaseMutex if owned, unregister wait, close handles
}
internal enum SingleInstanceState { Acquired, RunningHere, RunningForAnotherUser }

// src/NetworkTester.App/Infrastructure/StartupErrorWriter.cs
public static class StartupErrorWriter
{
    // One line, overwrite: "<UTC ISO-8601> <ExceptionType>: <Message>" (no stack trace, no paths beyond the data folder).
    // Returns false if even this file could not be written (the MessageBox then omits the "details in" sentence).
    public static bool TryWrite(IAppPaths paths, Exception error, TimeProvider time);
}

// src/NetworkTester.App/Navigation/NavTarget.cs  (nested records = one tightly coupled hierarchy, one file)
namespace NetworkTester.App.Navigation;
public abstract record NavTarget
{
    public abstract NavTarget OwningTab { get; }
    public sealed record Devices : NavTarget { public override NavTarget OwningTab => this; }
    public sealed record Activity : NavTarget { public override NavTarget OwningTab => this; }
    public sealed record Settings(string? Section = null) : NavTarget { public override NavTarget OwningTab => new Settings(); }
    public sealed record LinkDetail(DeviceId PeerId) : NavTarget { public override NavTarget OwningTab => new Devices(); }
    public sealed record RunDetail(RunId RunId) : NavTarget { public override NavTarget OwningTab => new Devices(); }
}
// Modal targets are added by the PRP that owns the modal (contract change, §8 Q3):
//   PRP 17: EditDevice(DeviceId PeerId);  PRP 18: RunTest(DeviceId PeerId, ProfileKind? Profile = null, RunRequest? Again = null).
// Settings section ids are string constants owned by PRP 20 ("this-device", "pairing", "clock", "limits", "firewall", "self-test").

// src/NetworkTester.App/Navigation/BreadcrumbPart.cs
public sealed record BreadcrumbPart(string Text, NavTarget? Target);   // Target null = current (SemiBold, not a link)

// src/NetworkTester.App/Navigation/INavigationService.cs
public interface INavigationService
{
    NavTarget Current { get; }
    ViewModelBase? CurrentScreen { get; }
    event EventHandler? Navigated;                                     // UI thread
    Task NavigateAsync(NavTarget target, CancellationToken ct = default);
}
// NavigationService(IServiceProvider services, IDialogService dialogs, ILogger<NavigationService> logger):
//   resolves services.GetKeyedService<ViewModelBase>(target.GetType()) — a ModalViewModel goes to IDialogService.ShowAsync
//   (Current/CurrentScreen unchanged); a screen: previous.Unload() if it is a different instance, then await vm.LoadAsync(target, ct),
//   then Current/CurrentScreen set and Navigated raised. Unregistered target type → log Warning, no change.

// src/NetworkTester.App/Shell/ViewModelBase.cs
public abstract partial class ViewModelBase : ObservableObject
{
    [ObservableProperty] public partial bool IsBusy { get; set; }
    [ObservableProperty] public partial string? ErrorText { get; set; }          // shown by the view as an InlineNotice (Error)
    public virtual IReadOnlyList<BreadcrumbPart> Breadcrumb => [];               // empty = tab strip shows no breadcrumb
    public virtual Task LoadAsync(NavTarget target, CancellationToken ct) => Task.CompletedTask;
    public virtual void Unload() { }                                              // unsubscribe engine events here
    // Runs work, sets IsBusy, logs and sets ErrorText = failureText + ": " + ex.Message on failure. Never swallows: OperationCanceledException
    // from the caller's token is the only exception not reported.
    protected Task RunSafeAsync(Func<CancellationToken, Task> work, string failureText, CancellationToken ct);
    protected ILogger Logger { get; }                                             // set by the protected ctor(ILogger logger)
}

// src/NetworkTester.App/Dialogs/ModalViewModel.cs
namespace NetworkTester.App.Dialogs;
public abstract partial class ModalViewModel : ViewModelBase
{
    public abstract string Title { get; }
    [ObservableProperty] public partial bool IsCloseBlocked { get; set; }        // Esc / × / window close refused (pairing, revoke in flight)
    public abstract void Cancel();                                               // × button, Esc, window close when not blocked
}
// src/NetworkTester.App/Dialogs/ModalViewModel{TResult}.cs
public abstract class ModalViewModel<TResult> : ModalViewModel
{
    private readonly TaskCompletionSource<TResult> _completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public Task<TResult> Completion => _completion.Task;
    protected abstract TResult CancelResult { get; }
    public sealed override void Cancel() => Close(CancelResult);
    protected void Close(TResult result);                                        // idempotent: TrySetResult
}

// src/NetworkTester.App/Dialogs/IDialogService.cs
public interface IDialogService
{
    ModalViewModel? Current { get; }
    event EventHandler? CurrentChanged;                                          // UI thread
    Task<TResult> ShowAsync<TResult>(ModalViewModel<TResult> modal, CancellationToken ct = default); // throws InvalidOperationException if a modal is open
    Task ShowAsync(ModalViewModel modal, CancellationToken ct = default);        // for NavigationService (result not needed)
    bool TryCancelCurrent();                                                     // false when none open or IsCloseBlocked
}

// src/NetworkTester.App/Shell/ShellViewModel.cs (REPLACED body; ctor shape stays injectable, Singleton)
public sealed partial class ShellViewModel : ObservableObject
{
    public ShellViewModel(INavigationService navigation, IDialogService dialogs, StatusStripViewModel statusStrip,
        IPeerDirectory peers, IEngineHost engine, IDeviceStore devices, ILocalSystemInfo systemInfo, IUiDispatcher ui,
        TimeProvider time, ILogger<ShellViewModel> logger);
    public StatusStripViewModel StatusStrip { get; }
    public ViewModelBase? CurrentScreen { get; }                                 // mirrors navigation
    public ModalViewModel? CurrentModal { get; }                                 // mirrors dialogs
    public bool IsModalOpen { get; }
    public bool IsDevicesSelected { get; } public bool IsActivitySelected { get; } public bool IsSettingsSelected { get; }
    public bool AreTabsEnabled { get; }                                          // false when the location check failed
    [ObservableProperty] public partial string? StartupProblemText { get; set; } // location / responder / options problem (InlineNotice Error)
    [RelayCommand] Task ShowDevicesAsync(); [RelayCommand] Task ShowActivityAsync(); [RelayCommand] Task ShowSettingsAsync();
    [RelayCommand] Task NavigateAsync(NavTarget target);                         // breadcrumb parts, status-strip links
    [RelayCommand] void CancelModal();                                           // Esc → dialogs.TryCancelCurrent()
    public Task InitializeAsync(StartupOutcome startup, CancellationToken ct);    // opens Devices, or Settings + reason
    public Task<bool> RequestCloseAsync(CancellationToken ct);                   // true = window may close (engine already stopped)
}
internal sealed record StartupOutcome(LocationCheckResult Location, ResponderStatus? Responder, string? OptionsProblem);

// src/NetworkTester.App/Shell/StatusStripViewModel.cs
public sealed partial class StatusStripViewModel : ObservableObject, IDisposable
{
    public StatusStripViewModel(IEngineHost engine, IDeviceStore devices, IRawSampleGate rawSamples, IUiDispatcher ui,
        TimeProvider time, INavigationService navigation);
    public bool IsListening { get; }                     // dot: Ok when true, Error when false
    public string ResponderText { get; }                 // "Listening on 10.1.2.3:47200 since 08:02" / "Not listening: port 47200 is in use" (§8 Q5)
    public string ThisDeviceText { get; }                // "This device: HQ"
    public string? ClockText { get; set; }               // slot — PRP 17 fills ("Clock: synced ±0.8 ms"); collapsed when null
    public string? RunningRunText { get; set; }          // slot — PRP 18 fills ("Latency · Branch-02 · 0:42:10 of 1:00:00")
    public NavTarget? RunningRunTarget { get; set; }     // slot — PRP 18
    public string? LowDiskText { get; }                  // "Low disk: raw samples paused" when !IRawSampleGate.KeepRawSamples
    [RelayCommand] Task OpenSettingsAsync();             // "Settings › This device" → NavTarget.Settings("this-device")
    [RelayCommand] Task OpenRunningRunAsync();           // PRP 18 uses it
    public Task RefreshAsync(CancellationToken ct);
}

// src/NetworkTester.App/Features/CloseApp/CloseAppViewModel.cs
namespace NetworkTester.App.Features.CloseApp;
public sealed partial class CloseAppViewModel : ModalViewModel<bool>       // true = Close anyway
{
    public CloseAppViewModel(ILogger<CloseAppViewModel> logger);
    public void Initialize(IReadOnlyList<string> peerNames, string thisDeviceName);
    public override string Title => "Close Network Tester?";
    public string FirstLine { get; }      // "<NameList(peers)> can no longer test this device while Network Tester is closed. Continuous monitoring to and from <this> pauses."
    public string SecondLineBefore { get; }   // "They will see <this> as "
    public string SecondLineBold { get; }     // "Not running (app closed)"
    public string SecondLineAfter { get; }    // ", not as a broken link, so no alerts are raised."
    public string LastLine { get; }           // "On a device that other devices test often, leave Network Tester open."
    protected override bool CancelResult => false;
    [RelayCommand] void CloseAnyway();        // Close(true)
    [RelayCommand] void KeepOpen();           // Close(false) — primary, IsDefault
}

// src/NetworkTester.Domain/Formatting/DisplayText.cs — EXTEND (PRP 02 owns the file)
public static string NameList(IReadOnlyList<string> names); // [] → "", ["A"] → "A", ["A","B"] → "A and B", ["A","B","C"] → "A, B and C"
```

Controls (all `public`, `src/NetworkTester.App/Controls/`, one per file; templates in `Theme/Controls.xaml`):

| Control | Base | Dependency properties |
| --- | --- | --- |
| `StatusDot` | `Control` | `Fill` (Brush), `IsHollow` (bool → 1.5 px ring in `Fill`), `Diameter` (double, default `Size.Dot` 8) |
| `InlineNotice` | `ContentControl` | `Kind` (`InlineNoticeKind`: `Error`, `Amber`, `Red`, `Danger`) — maps to the U-8 fills/borders/text |
| `InlineNoticeKind` | enum | — |
| `Card` | `HeaderedContentControl` | template: `Brush.Surface.Card`, 1 px `Brush.Border`, `Radius.Card`, padding 10 12, header = 13 px SemiBold |
| `KeyValueGrid` | `Panel` | `ColumnGap` (16), `RowGap` (4); children laid out in pairs (label, value), label column auto-sized to the widest label |
| `Sparkline` | `FrameworkElement` | `Values` (`IReadOnlyList<double>`), `Stroke` (Brush), `Maximum` (double?, null = auto); draws a 1.5 px polyline in `OnRender`, no axes; default size 100 × 18 |
| `FieldState` | static class (attached) | `IsInvalid` (bool) — the implicit `TextBox`/`ComboBox` style turns the border `Brush.Error` when set |
| `SpacedText` | `FrameworkElement` | `Text`, `LetterSpacing`, `FontSize`, `FontWeight`, `Foreground` (G9); exposes its text to UI Automation via `AutomationProperties.Name` set by the user |

Converters (`src/NetworkTester.App/Theme/Converters/`, each `public sealed class … : IValueConverter`, `ConvertBack`
throws `NotSupportedException`): `BoolToVisibilityConverter` (with `Invert`), `NullToVisibilityConverter`
(with `Invert`), `RunStateToBrushConverter` (Running → `Brush.Accent`, Completed → `Brush.Ok`, Stopped →
`Brush.Warn`, Failed → `Brush.Error`, Pending → `Brush.TextMuted`), `PhaseStateToBrushConverter` (U-9 phases),
`ReachabilityToBrushConverter` (Up `Brush.Ok`, Degraded `Brush.Warn`, Unreachable `Brush.Error`, NotRunning /
Unknown / Revoked `Brush.TextDisabled`). Converters look brushes up with `Application.Current.FindResource(key)`
— **never** a `new SolidColorBrush(Color.FromRgb(…))` (the hex rule applies to C# too, §7).

### Task list — in order

1. **READ** PRP 08's `IEngineHost`, `ResponderStatus`, `IPeerDirectory` and PRP 05's `IAppPaths`,
   `IPortableLocationCheck`, `LocationCheckResult`, `DatabaseInitializer`, `IRawSampleGate`, `IDeviceStore` as
   built. Where they differ from §5's assumptions (§8 Q1/Q2), follow the code and note it in *Deviations*.
2. **MODIFY** `src/NetworkTester.Domain/Formatting/DisplayText.cs` — add `NameList`; add its tests to
   `tests/NetworkTester.Domain.Tests/Formatting/DisplayTextTests.cs` (create the file only if PRP 02 did not).
3. **CREATE** `src/NetworkTester.App/Theme/Tokens.xaml` — `ResourceDictionary` with every U-4 key: brushes as
   `SolidColorBrush` (`x:Key="Brush.Accent"` …) **and** the matching `Color` resources (`Color.Accent` …, for
   ScottPlot in PRP 18), `FontFamily` `Font.Family` / `Font.Mono`, `sys:Double` sizes (`Font.Size.*`,
   `Size.ControlHeight` 30, `Size.ControlHeight.Large` 36, `Size.Dot` 8, `Size.Dot.Inline` 7, `Size.Dot.Phase` 14,
   `Size.TitleBar` 32, `Size.TabStrip` 44, `Size.StatusStrip` 26, `Size.Modal.Pair` 560, `Size.Modal.EditDevice`
   560, `Size.Modal.EditDevice.MaxHeight` 810, `Size.Modal.RunTest` 760, `Size.Modal.CloseApp` 520),
   `CornerRadius` `Radius.Control` 4 / `Radius.Card` 6 / `Radius.Modal` 8, `Thickness` paddings
   (`Padding.TableHeader` 7,10 · `Padding.ModalHeader` 20,16,20,10 · `Padding.ModalBody` 20,16 ·
   `Padding.ModalFooter` 20,12 · `Padding.Card` 12,10 · `Padding.Content` 12), `Spacing.*`, `Font.LetterSpacing.Code` 5,
   `Shadow.Modal` as a `DropShadowEffect` (BlurRadius 32, ShadowDepth 12, Direction 270, Opacity 0.22, Color black).
   **This is the only file with hex literals.**
4. **CREATE** `src/NetworkTester.App/Theme/Typography.xaml` — keyed `TextBlock` styles `Text.Caption` (11,
   `TextMuted`), `Text.Muted` (12, `TextMuted`), `Text.Small` (12, `TextSecondary`), `Text.Section` (14 SemiBold),
   `Text.Title` (18 SemiBold), `Text.Empty` (20 SemiBold), `Text.Kpi` (22 SemiBold), `Text.Fingerprint`
   (`Font.Mono`, 12), `Text.FieldError` (12, `ErrorText`), `Text.SectionAccent` (13 SemiBold `Accent` — the
   Edit device section headings). No implicit `TextBlock` style (G11).
5. **CREATE** `src/NetworkTester.App/Theme/Controls.xaml` — implicit styles per U-5 (G8, G10, G12–G14, G18,
   G20): `FocusVisual` (keyed resource used as `FocusVisualStyle` by every implicit style: 2 px `Brush.Accent`,
   1 px offset); `Window` + `shell:MainWindow` (BasedOn); `Button` (30 high, `ButtonFace`, `BorderControl`,
   `Radius.Control`, padding 0 12, disabled `ButtonDisabled`/#6E6E6E token); keyed `Button.Primary`,
   `Button.DangerOutline`, `Button.Danger`, `Button.Large`, `Button.Caption` (46 × 32, transparent, hover
   `BorderRow` fill, close button hover `Brush.Error` with white glyph), `Button.Link` (no chrome, `Accent`
   text, underline on hover, disabled `TextDisabled`); `TextBox` (30 high, `BorderControl` + bottom
   `BorderControlBottom`, read-only → `Surface.ReadOnly`, `FieldState.IsInvalid` → `Error` border); keyed
   `TextBox.Code` (20 px, 40 high, max width 240); `ComboBox` + `ComboBoxItem`; `CheckBox`, `RadioButton`
   (16 px box); `DataGrid`, `DataGridColumnHeader`, `DataGridRow`, `DataGridCell` (U-6); `TabControl`/`TabItem`
   (used inside modals: 38 high, selected SemiBold + 2 px accent underline — the Pair modal's tabs);
   `ToolTip`; `ScrollBar` (thin, 8 px, `BorderControl` thumb); `Hyperlink` (`Accent`, hover `AccentHover`);
   `ProgressBar` (4 px, `Border` track, indicator brush = `Foreground`). Templates for `Card`, `InlineNotice`,
   `StatusDot` (implicit, `TargetType` = the control).
6. **CREATE** converters (§5 table) in `src/NetworkTester.App/Theme/Converters/` and register one instance of
   each in `Controls.xaml` (`x:Key="Converter.BoolToVisibility"` etc. — converters are not styles, keys are fine).
7. **CREATE** the controls in `src/NetworkTester.App/Controls/` (§5 table). Each control's code holds layout and
   rendering only.
8. **CREATE** `src/NetworkTester.App/Infrastructure/IUiDispatcher.cs`, `WpfUiDispatcher.cs`,
   `SingleInstanceGuard.cs`, `SingleInstanceState.cs` (internal), `NativeMethods.cs` (internal; G6),
   `StartupErrorWriter.cs`.
9. **CREATE** `src/NetworkTester.App/Navigation/NavTarget.cs`, `BreadcrumbPart.cs`, `INavigationService.cs`,
   `NavigationService.cs`.
10. **CREATE** `src/NetworkTester.App/Shell/ViewModelBase.cs`, `src/NetworkTester.App/Dialogs/ModalViewModel.cs`,
    `ModalViewModel{TResult}.cs`, `IDialogService.cs`, `DialogService.cs` (one modal at a time; `Current` set and
    `CurrentChanged` raised on the UI thread; completion clears `Current` and restores focus via an event the
    host listens to).
11. **CREATE** `src/NetworkTester.App/Shell/PlaceholderScreenViewModel.cs` (internal sealed; `Title` = "Devices",
    "Activity", "Settings", "Link detail", "Run detail" by target) + `PlaceholderScreenView.xaml` — a centred
    `Text.Muted` line with the title. PRPs 16–20 replace the keyed registrations; nobody deletes the class until
    PRP 20 is done (then it may go, or stay for unregistered targets).
12. **CREATE** `src/NetworkTester.App/Shell/ToolbarTemplateSelector.cs` (internal; finds the `DataTemplate` keyed
    `"Toolbar." + item.GetType().Name` with `TryFindResource`, else `null` = empty slot) and
    `src/NetworkTester.App/Shell/ViewTemplates.xaml` (`DataTemplate DataType=` for `PlaceholderScreenViewModel`
    and `CloseAppViewModel`; each screen PRP adds its view template and its `Toolbar.<Vm>` template here).
13. **CREATE** `src/NetworkTester.App/Features/CloseApp/CloseAppViewModel.cs` + `CloseAppView.xaml(.cs)` —
    `CloseApp.dc.html`: width `Size.Modal.CloseApp`, body padding 20 20 12, gap 10, title 18 SemiBold, first line
    13 px line height 20, second line `TextSecondary` with a bold `Run`, last line 12 px `TextMuted`; footer
    `Surface.Footer`, top border `BorderSubtle`, right-aligned **Close anyway** (secondary) then **Keep open**
    (`Button.Primary`, `IsDefault`). No × in this modal (the mockup has none).
14. **CREATE** `src/NetworkTester.App/Shell/StatusStripViewModel.cs`.
15. **REPLACE** the body of `src/NetworkTester.App/Shell/ShellViewModel.cs` (§5 signature, pseudocode below).
16. **REPLACE** `src/NetworkTester.App/Shell/MainWindow.xaml` and `.xaml.cs` — layout below. Code-behind holds
    only window plumbing: `CommandBindings` for the four `SystemCommands`, the `Closing` / `StateChanged`
    handlers forwarding to `ShellViewModel`, the work-area clamp (G17) and the activation callback (G6). This is
    the one allowed exception to "no logic in code-behind" (U-11), and it contains no product rule.
17. **REPLACE** `src/NetworkTester.App/App.xaml` — `ShutdownMode="OnExplicitShutdown"`, no `StartupUri`, merged
    dictionaries in order `Theme/Tokens.xaml`, `Theme/Typography.xaml`, `Theme/Controls.xaml`,
    `Shell/ViewTemplates.xaml` (G24).
18. **CREATE** `src/NetworkTester.App/Composition/StartupServices.cs` (public static, owner 15, contracts § 7):
    `IPortableLocationCheck CreateLocationCheck()` (returns `new PortableLocationCheck()`, PRP 05's type) and
    `Task InitializeDatabaseAsync(IServiceProvider services, CancellationToken ct)` (resolves `DatabaseInitializer`).
    Only `Composition/` may name concrete Storage/Platform.Windows types (CLAUDE.md).
    **REPLACE** `src/NetworkTester.App/App.xaml.cs` — startup/shutdown pseudocode below. `MessageBox.Show`
    appears **only** here, in `ShowLastResortMessage`, between the `RS0030` pragma pair.
19. **MODIFY** `src/NetworkTester.App/Composition/AppServiceCollectionExtensions.cs` — `AddNetworkTesterApp()`
    (registrations in *Integration points*).
20. **MODIFY** `src/NetworkTester.App/NetworkTester.App.csproj` — `<InternalsVisibleTo Include="NetworkTester.App.Tests" />`
    (only if PRP 00 did not add it).
21. **CREATE** `tests/NetworkTester.App.Tests/Support/ImmediateUiDispatcher.cs`, `FakeEngineHost.cs`,
    `FakePeerDirectory.cs`, `FakeDeviceStore.cs`, `FakeRawSampleGate.cs`, `RecordingDialogService.cs` — only those
    PRP 22 did not already create (search first; one harness, never a second copy).
22. **CREATE** the tests in §6 Level 2.
23. Run §6 until green; tick §1.

### MainWindow layout (`Shell/MainWindow.xaml`)

```xml
<Window x:Class="NetworkTester.App.Shell.MainWindow" ... Title="Network Tester"
        Width="1280" Height="800" MinWidth="1024" MinHeight="680" WindowStartupLocation="CenterScreen"
        d:DataContext="{d:DesignInstance shell:ShellViewModel}">
  <WindowChrome.WindowChrome>
    <WindowChrome CaptionHeight="32" ResizeBorderThickness="4" GlassFrameThickness="0"
                  UseAeroCaptionButtons="False" CornerRadius="0"/>
  </WindowChrome.WindowChrome>
  <Border x:Name="Root">  <!-- G16 margin trigger while Maximized -->
    <Grid>
      <Grid x:Name="Strips" IsHitTestVisible="{Binding IsModalOpen, Converter=...Invert}">
        <Grid.RowDefinitions>
          <RowDefinition Height="32"/>                    <!-- title bar -->
          <RowDefinition Height="Auto" MinHeight="44"/>   <!-- tab strip -->
          <RowDefinition Height="*"/>                     <!-- content -->
          <RowDefinition Height="Auto" MinHeight="26"/>   <!-- status strip -->
        </Grid.RowDefinitions>
        <!-- Row 0: Surface.TitleBar; app glyph (Path: two 2.5-radius Accent circles joined by a 1.5 px line, 16 × 16,
             AutomationProperties.Name not set — decorative); "Network Tester" 12 px; caption buttons Button.Caption
             with IsHitTestVisibleInChrome=True and AutomationProperties.Name "Minimise" / "Maximise" (or "Restore") / "Close". -->
        <!-- Row 1: DockPanel, padding 0 12, bottom hairline Brush.Border: three tab Buttons (Devices, Activity, Settings)
             bound to Show*Command, each with Template="{StaticResource TabButtonTemplate}" (see below), 42 high, padding 0 12,
             selected = SemiBold Brush.Text + 2 px Brush.Accent bottom border, others Brush.TextSecondary. -->
        <!-- then the breadcrumb ItemsControl over CurrentScreen.Breadcrumb (" › " separators, Hyperlink parts, last part SemiBold),
             a star spacer, then ContentControl Content="{Binding CurrentScreen}" ContentTemplateSelector="{StaticResource ToolbarSelector}" -->
        <!-- Row 2: Surface.Window, padding 12: InlineNotice(Error) bound to StartupProblemText (collapsed when null) above
             ContentControl Content="{Binding CurrentScreen}" -->
        <!-- Row 3: Surface.TitleBar, top hairline Border, 12 px TextSecondary, gap 16: StatusDot + ResponderText,
             ThisDeviceText, ClockText, RunningRunText (Button.Link → OpenRunningRunCommand), LowDiskText (Brush.Warn, SemiBold),
             star spacer, Button.Link "Settings › This device" → OpenSettingsCommand. -->
      </Grid>
      <!-- Modal host: Grid Visibility=IsModalOpen, Background=Brush.Scrim, Padding 24 (as a Border), KeyBinding Esc → CancelModalCommand;
           centred: a Border with Shadow.Modal effect (G15) under the card Border (Surface.Card, BorderControl 1 px, Radius.Modal,
           ClipToBounds) whose Content = CurrentModal (DataTemplate from ViewTemplates.xaml), MaxHeight = ActualHeight − 48. -->
    </Grid>
  </Border>
</Window>
```

The tab "buttons" are plain `Button`s with `Template="{StaticResource TabButtonTemplate}"` defined in
`MainWindow.Resources` (a template, not a style: the house look of `Button` elsewhere is unchanged). Selection is
passed as `Tag="{Binding IsDevicesSelected}"` and the template triggers on `Tag = True` — not a `RadioButton` /
`ToggleButton`, whose click would overwrite a one-way `IsChecked` binding and desynchronise the tabs from
navigation. Each carries
`AutomationProperties.Name` = its text and exposes selection through `AutomationProperties.ItemStatus="Selected"`
when selected (U-15).

Modal views (owned by 15–18) build the U-7 shell themselves from three regions — header (`Padding.ModalHeader`,
`Text.Title`, × `Button.Caption`-sized 30 × 30 with `AutomationProperties.Name="Close"` bound to `CancelCommand`
on the modal view model, hidden when the modal has none), body in a `ScrollViewer` (`VerticalScrollBarVisibility=Auto`),
footer (`Surface.Footer`, top border `BorderSubtle`, `Padding.ModalFooter`). To avoid five copies of that frame,
**CREATE** `Controls/ModalFrame` (`HeaderedContentControl` with `Footer` DP and `ShowCloseButton` DP; template in
`Controls.xaml`) and use it in `CloseAppView`; PRPs 16–18 use it too. (§8 Q9: contract addition.)

### Pseudocode for the non-obvious parts

```csharp
// App.xaml.cs
protected override async void OnStartup(StartupEventArgs e)
{
    base.OnStartup(e);
    var time = TimeProvider.System;
    var guard = SingleInstanceGuard.Create();
    switch (guard.State)
    {
        case SingleInstanceState.RunningHere: guard.SignalFirstInstance(); guard.Dispose(); Shutdown(0); return;
        case SingleInstanceState.RunningForAnotherUser:
            ShowLastResortMessage("Network Tester is already running for another Windows user on this PC. Only one copy can run per PC.");
            guard.Dispose(); Shutdown(0); return;
    }
    _guard = guard;
    var paths = new AppPaths(AppContext.BaseDirectory);
    try
    {
        var location = StartupServices.CreateLocationCheck().Check(paths.AppDirectory);   // Composition helper: App.xaml.cs names no Platform.Windows type
        var builder = Host.CreateEmptyApplicationBuilder(new() { ContentRootPath = paths.AppDirectory, ApplicationName = "NetworkTester" });
        builder.Services.AddLogging();
        builder.Services.AddSingleton<IAppPaths>(paths).AddSingleton(time)       // the ONLY registrations of both (PRP 05 task 17 leaves them out)
            .AddSingleton<IUiDispatcher>(sp => new WpfUiDispatcher(Dispatcher, sp.GetRequiredService<ILogger<WpfUiDispatcher>>()));
        builder.Services.AddNetworkTesterWindowsPlatform().AddNetworkTesterStorage().AddNetworkTesterEngine().AddNetworkTesterApp();
        _host = builder.Build();
        HookUnhandledExceptions(_host.Services.GetRequiredService<ILogger<App>>());

        ResponderStatus? responder = null; string? optionsProblem = null;
        if (location.IsOk)
        {
            paths.EnsureDataDirectory();
            try { await StartupServices.InitializeDatabaseAsync(_host.Services, CancellationToken.None); }   // resolves the registered DatabaseInitializer (05)
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                bool written = StartupErrorWriter.TryWrite(paths, ex, time);
                ShowLastResortMessage("Network Tester could not open its database (data\\networktester.db): " + ex.Message
                    + (written ? " Details are in data\\startup-error.txt." : ""));
                Shutdown(1); return;
            }
            try { await _host.StartAsync(); }                                            // G2: starts EngineHost once
            catch (OptionsValidationException ox) { optionsProblem = "Settings in the database are not valid: " + string.Join(" ", ox.Failures); }
            responder = _host.Services.GetRequiredService<IEngineHost>().Responder;
        }
        var shell = _host.Services.GetRequiredService<ShellViewModel>();
        var window = _host.Services.GetRequiredService<MainWindow>();
        guard.ListenForActivation(() => Dispatcher.BeginInvoke(window.BringToFront));
        SessionEnding += (_, _) => StopEngineForSessionEnd();                                // G3
        await shell.InitializeAsync(new StartupOutcome(location, responder, optionsProblem), CancellationToken.None);
        MainWindow = window; window.Show();
    }
    catch (Exception ex) when (ex is not OutOfMemoryException)                               // G21
    {
        bool written = StartupErrorWriter.TryWrite(paths, ex, time);
        ShowLastResortMessage("Network Tester could not start: " + ex.Message + (written ? " Details are in data\\startup-error.txt." : ""));
        Shutdown(1);
    }
}

// The ONLY MessageBox in the codebase (Code_NoMessageBox_ExceptStartupCrash). BannedSymbols.txt bans the type,
// so the one call sits inside the RS0030 pragma pair (CLAUDE.md Conventions):
private static void ShowLastResortMessage(string text)
{
#pragma warning disable RS0030 // last-resort startup crash (ui-conventions U-2)
    MessageBox.Show(text, "Network Tester", MessageBoxButton.OK, MessageBoxImage.Error);
#pragma warning restore RS0030
}

// ShellViewModel.RequestCloseAsync
public async Task<bool> RequestCloseAsync(CancellationToken ct)
{
    if (dialogs.Current is { } open)
    {
        if (open is CloseAppViewModel || open.IsCloseBlocked) return false;   // already asking / pairing or revoke in flight
        dialogs.TryCancelCurrent();                                            // §8 Q4 default
    }
    var names = peers.Peers.Where(p => p.Status.Reachability != Reachability.Revoked).Select(p => p.Peer.Name).ToList();
    if (names.Count > 0)
    {
        var local = await devices.GetLocalAsync(ct);
        var modal = services.GetRequiredService<CloseAppViewModel>();          // Transient
        modal.Initialize(names, local?.Name ?? systemInfo.Hostname);           // ILocalSystemInfo (05 G12): DNS host name, never the NetBIOS name
        if (!await dialogs.ShowAsync(modal, ct)) return false;                 // Keep open / Esc
    }
    using var budget = CancellationTokenSource.CreateLinkedTokenSource(ct);
    budget.CancelAfter(TimeSpan.FromSeconds(2));                               // engine promises ≤ 1 s; never hang the close
    try { await engine.StopAsync(EngineStopReason.AppClosing, budget.Token); }
    catch (OperationCanceledException) { LogEngineStopTimedOut(logger); }
    return true;
}

[LoggerMessage(Level = LogLevel.Warning, Message = "Engine did not stop within 2 s; closing anyway")]
private static partial void LogEngineStopTimedOut(ILogger logger);             // CA1848/CA1873 are errors: [LoggerMessage] only
```

`peers.Peers` is read on the UI thread; `IPeerDirectory.Peers` returns an immutable snapshot (PRP 08). Revoked
peers are excluded — a revoked device can no longer test this one anyway.

### Integration points
| Concern | Change |
| --- | --- |
| DI — infrastructure | `AddNetworkTesterApp()`: no `TimeProvider`/`IAppPaths` registration (App.OnStartup registers each exactly once); `AddSingleton<INavigationService, NavigationService>()`; `AddSingleton<IDialogService, DialogService>()`; `AddSingleton<ShellViewModel>()`; `AddSingleton<MainWindow>()`; `AddSingleton<StatusStripViewModel>()`; `AddTransient<CloseAppViewModel>()`. `IUiDispatcher` and `IAppPaths` are registered in `App.OnStartup` (they need the dispatcher / the already-built paths). |
| DI — screens (keyed by `NavTarget` type) | `AddKeyedSingleton<ViewModelBase>(typeof(NavTarget.Devices), (sp, _) => new PlaceholderScreenViewModel("Devices", …))`, same for `Activity`, `Settings`; `AddKeyedTransient<ViewModelBase>` for `LinkDetail`, `RunDetail`. PRPs 16–20 **replace** their line (tab screens Singleton, detail screens Transient, modals Transient — U-11). |
| Engine / Storage / Platform | `AddNetworkTesterEngine()` (08), `AddNetworkTesterStorage()` (05), `AddNetworkTesterWindowsPlatform()` (owner PRP 05, contracts § 5.3) |
| Resources | `App.xaml` merges Tokens → Typography → Controls → ViewTemplates |
| Domain | `DisplayText.NameList` added (contracts.md § 3.1 *Extended by* gains 15) |
| Status strip slots | `ClockText` (PRP 17), `RunningRunText`/`RunningRunTarget` (PRP 18) — settable properties, collapsed when null |
| Data written | **Only** `data\startup-error.txt` (via `IAppPaths.StartupErrorPath`), and only on a startup crash. Kernel objects (mutex, event) are not files and vanish with the process. Nothing else outside the database. |

## 6. Validation loop

### Level 1 — build & style
```bash
dotnet format NetworkTester.sln
dotnet build NetworkTester.sln -warnaserror
dotnet format NetworkTester.sln --verify-no-changes
```
Expected: 0 warnings, 0 errors, no format changes. XAML files are UTF-8 without BOM and CRLF too (`dotnet format`
does not check `.xaml`; PRP 22's scanning helper asserts it — if it does not, add `Xaml_Files_AreCrlfWithoutBom`).

### Level 2 — tests (`tests/NetworkTester.App.Tests` unless noted; conform to PRP 22)

| Test | Asserts |
| --- | --- |
| `DisplayTextTests.NameList_ZeroOneTwoThree_JoinsWithCommasAndAnd` (Domain.Tests, theory) | `[]`→`""`, `["A"]`→`"A"`, `["A","B"]`→`"A and B"`, `["A","B","C"]`→`"A, B and C"`, four names → `"A, B, C and D"` |
| `CloseAppViewModelTests.Initialize_ThreePeers_FirstLineMatchesMockup` | exactly "Branch-02, Branch-03 and Branch-04 can no longer test this device while Network Tester is closed. Continuous monitoring to and from HQ pauses." |
| `CloseAppViewModelTests.Initialize_AnyPeers_SecondAndLastLinesMatchMockup` | "They will see HQ as " + "Not running (app closed)" + ", not as a broken link, so no alerts are raised." and "On a device that other devices test often, leave Network Tester open." |
| `CloseAppViewModelTests.Cancel_Esc_CompletesWithFalse` / `CloseAnyway_CompletesWithTrue` | completion values |
| `ShellViewModelTests.RequestCloseAsync_NoPeers_StopsEngineWithoutModal` | no modal shown; `FakeEngineHost.StopReasons == [AppClosing]`; returns true |
| `ShellViewModelTests.RequestCloseAsync_OnlyRevokedPeers_StopsEngineWithoutModal` | revoked peers do not trigger the prompt |
| `ShellViewModelTests.RequestCloseAsync_KeepOpen_DoesNotStopEngine` | returns false, engine untouched |
| `ShellViewModelTests.RequestCloseAsync_CloseAnyway_StopsEngineWithAppClosing` | returns true after `StopAsync(AppClosing)` |
| `ShellViewModelTests.RequestCloseAsync_EngineHangs_ReturnsTrueWithinBudget` | fake `StopAsync` never completes → returns true after the 2 s budget (FakeTimeProvider-driven CTS where possible, else `[Trait("Category","Timing")]` with a 5 s bound) |
| `ShellViewModelTests.RequestCloseAsync_BlockedModalOpen_ReturnsFalse` | `IsCloseBlocked = true` modal → false, modal still open |
| `ShellViewModelTests.RequestCloseAsync_OpenModalNotBlocked_CancelsItThenPrompts` | open modal completes with its cancel result, then the CloseApp modal is current |
| `ShellViewModelTests.InitializeAsync_ResponderListening_OpensDevices` | `Current` is `NavTarget.Devices`, `StartupProblemText` null |
| `ShellViewModelTests.InitializeAsync_ResponderPortInUse_OpensSettingsWithReason` | `Current` is `NavTarget.Settings`, `StartupProblemText` = the `ResponderStatus` reason text (§8 Q5) |
| `ShellViewModelTests.InitializeAsync_LocationNotOk_ShowsReasonAndDisablesTabs` | `AreTabsEnabled == false`, reason text per §8 Q6, no navigation to a screen that needs the database |
| `NavigationServiceTests.NavigateAsync_RunDetail_HighlightsDevicesTab` | `Current.OwningTab == new NavTarget.Devices()`; shell's `IsDevicesSelected` true |
| `NavigationServiceTests.NavigateAsync_SameTabTwice_ReusesSingletonScreen` | same instance; `LoadAsync` called twice |
| `NavigationServiceTests.NavigateAsync_LinkDetailThenRunDetail_UnloadsPrevious` | first screen's `Unload` called once |
| `NavigationServiceTests.NavigateAsync_ModalTarget_ShowsThroughDialogServiceAndKeepsScreen` | a test-only keyed `ModalViewModel` registration opens via `IDialogService`; `CurrentScreen` unchanged |
| `NavigationServiceTests.NavigateAsync_UnregisteredTarget_LogsWarningAndKeepsCurrent` | no throw, no change |
| `DialogServiceTests.ShowAsync_WhileModalOpen_Throws` | `InvalidOperationException` |
| `DialogServiceTests.TryCancelCurrent_Blocked_ReturnsFalseAndKeepsModal` | — |
| `DialogServiceTests.Close_CompletesTaskAndClearsCurrent` | `Current` null, `CurrentChanged` raised once |
| `StatusStripViewModelTests.Refresh_Listening_ShowsListeningSince` | "Listening on 10.1.2.3:47200 since 08:02" with a FakeTimeProvider local zone; `IsListening` true |
| `StatusStripViewModelTests.Refresh_PortInUse_ShowsNotListening` | "Not listening: port 47200 is in use", `IsListening` false |
| `StatusStripViewModelTests.Refresh_RawSamplesPaused_ShowsLowDiskBadge` | "Low disk: raw samples paused"; null when kept |
| `StatusStripViewModelTests.ResponderStatusChanged_OnEngineThread_AppliesThroughDispatcher` | event raised on a pool thread → properties change only via `IUiDispatcher.Post` (recording dispatcher) |
| `SingleInstanceGuardTests.Create_Twice_SecondIsRunningHere` | unique test prefix (G7) |
| `SingleInstanceGuardTests.SignalFirstInstance_InvokesActivationCallback` | callback runs within 5 s (`[Trait("Category","Timing")]`) |
| `StartupErrorWriterTests.TryWrite_WritesOneLineInsideDataFolder` | file is `paths.StartupErrorPath`, exactly one line, starts with an ISO UTC stamp, contains no newline in the message; path is under the throwaway app folder |
| `CompositionRootTests.AddNetworkTesterApp_TabScreensAreKeyedSingletons_DetailScreensTransient` | descriptors by key and lifetime |
| `CompositionRootTests.HostBuilder_HasNoEventLogLoggerProvider` | building the host as `App` does (fakes for engine/storage) registers no `EventLogLoggerProvider`, `ConsoleLoggerProvider` or `DebugLoggerProvider` (G1) |
| `ConverterTests.RunStateToBrush_EachState_MapsToTokenKey` | every `RunState` value maps to the U-9 token (resolve through a test `ResourceDictionary` loaded from `Tokens.xaml`) |
| `XamlScanTests.Xaml_NoBrandingHeaderRow` | `MainWindow.xaml` root strip grid has exactly four `RowDefinition`s: `32`, `Auto`+`MinHeight=44`, `*`, `Auto`+`MinHeight=26` |
| `XamlScanTests.Tokens_DefinesEveryU4Key` | every key listed in U-4 exists in `Tokens.xaml` (key list kept in the test as data) |
| `XamlScanTests.Controls_KeyedStyles_AreOnlyU5Variants` | every `<Style x:Key=…>` in `Controls.xaml`/`Typography.xaml` is in the U-5 list (+ `FocusVisual`) |
| `XamlScanTests.Xaml_CaptionButtons_HaveAutomationNames` | "Minimise", "Maximise", "Close" present (U-15) |
| `XamlScanTests.Code_NoColorLiterals_InAppCSharp` | no `Color.FromRgb(`, `Color.FromArgb(`, `ColorConverter.ConvertFromString(` or `"#` + 6 hex digits in `src/NetworkTester.App/**/*.cs` |
| PRP 22's U-14 tests (`Xaml_NoHexColourLiterals_OutsideTokens`, `Xaml_BasicControls_HaveNoKeyedHouseStyle`, `Xaml_EveryBindingPath_ExistsOnItsViewModel`, `Xaml_StyleTargetType_MatchesElement`, `Code_NoMessageBox_ExceptStartupCrash`) | green over every file this PRP adds |
| `ShellRenderTests.MainWindowContent_At1280x800_StripsAndCaptionButtonsInsideBounds` (STA, PRP 22 helper) | render the window's root element at 1280 × 800: the three caption buttons, the three tab buttons, the status strip's "Settings › This device" link are fully inside (0, 0, 1280, 800) and the content row height ≥ 600 |
| `ShellRenderTests.CloseAppModal_At1280x800_ButtonsInsideCard` | both buttons inside the 520-wide card, card centred ±1 px |

```bash
dotnet test tests/NetworkTester.Domain.Tests -c Release
dotnet test tests/NetworkTester.App.Tests -c Release
dotnet test NetworkTester.sln -c Release
```

### Level 3 — run it
```bash
dotnet build NetworkTester.sln -c Release
dotnet run --project src/NetworkTester.App -c Release
```
The build output folder is the app folder; its `data\` is a throwaway (never point the app at a real site's
folder). Manual checks — **at the default size, never maximised** (U-14):
- [ ] Window opens 1280 × 800 centred; title bar 32, tab strip 44, status strip 26; hairlines crisp at 100 %
      and at 150 % scaling (Settings › Display, then sign out/in not needed with PerMonitorV2).
- [ ] Drag by the title bar, double-click to maximise; maximised: title bar and status strip not clipped (G16);
      restore. Snap with Win + ←.
- [ ] Start a second copy from the same folder and from a copy of the folder elsewhere: the first window comes to
      the front (also when minimised) and no second window appears.
- [ ] Tab through the window: every focusable element shows the 2 px accent focus outline.
- [ ] Copy the build folder into `C:\Program Files\` (admin copy) and run it as a normal user: the in-window reason
      appears, no MessageBox, no `data\` created there.
- [ ] Rename `data\networktester.db` to a text file containing garbage: one MessageBox, `data\startup-error.txt`
      has one line, exit code 1 (`echo $LASTEXITCODE`).
- [ ] With another process listening on 47200 (`pwsh -c "$l=[Net.Sockets.TcpListener]::new([Net.IPAddress]::Any,47200);$l.Start();Read-Host"`):
      the app opens on Settings with the reason.
- [ ] Event Viewer › Windows Logs › Application has **no** entry from this run.
- [ ] Close with no peers: exits at once. (The prompt with peers is checked in PRP 16's Level 3 after pairing.)

## 7. Anti-patterns

- ❌ No `MessageBox` anywhere but `App.ShowLastResortMessage`. Errors go to `ViewModelBase.ErrorText` /
  `InlineNotice`.
- ❌ No hex colour in any `.xaml` but `Tokens.xaml`, and none in C# (converters and charts look tokens up).
- ❌ No keyed style for the house look of a basic control, and no per-screen copy of a style. A new look that is
  a different concept needs a U-5 entry first.
- ❌ No `Dispatcher`, `Brush`, `Visibility` or `Window` in a view model (U-11). Engine events reach properties only
  through `IUiDispatcher`.
- ❌ Do not start the engine twice (G2), do not use `Host.CreateApplicationBuilder` (G1), do not read
  `appsettings.json` (there are no config files — FEATURES 2.8 *Config*).
- ❌ Do not write anything outside `IAppPaths.DataDirectory`; no `%TEMP%` crash dumps, no log files.
- ❌ No second `Window` for a modal and no `Popup` for a modal — the in-window host only (U-7).
- ❌ No `DateTime.Now`; inject `TimeProvider`.
- ❌ Do not add a branding header row, a logo strip or a banner above the tab strip.

## 8. Open questions

| # | Question | Blocking? | Default if unanswered |
| --- | --- | --- | --- |
| 1 | `IEngineHost` signatures are not spelled out in contracts.md (`StopAsync(AppClosing)` needs a reason type; status needs a change event). | — | Closed: contracts.md § 5.3 now lists PRP 08's members — `ResponderStatus Responder { get; }`, `event EventHandler? ResponderStatusChanged`, `Task StartAsync(ct)`, `Task StopAsync(EngineStopReason reason, CancellationToken ct)` with `enum EngineStopReason { AppClosing }`, `Task ApplySettingsAsync(ct)`; `IHostedService.StopAsync` is a no-op after `StopAsync(AppClosing)`. |
| 2 | `LocationCheckResult` shape (PRP 05): enum or record with text? | no | Treat it as a record with `IsOk` and a `Kind` (`Ok/NotWritable/NetworkShare/ProgramFiles`); map to text in `Shell/StartupProblemText` (internal) per Q6. |
| 3 | Modal targets in `NavTarget` (Run test, Edit device) are not in U-11's list. | no | Navigation also opens modals: PRP 17 adds `NavTarget.EditDevice`, PRP 18 `NavTarget.RunTest`, so every caller (Devices row, Pair success, Link detail, Run again) uses one seam. |
| 4 | Window close while another modal is open. | no | Blocked modal (`IsCloseBlocked`) → the close is ignored; otherwise the open modal is cancelled and the close prompt shows. Alt+F4 is the only route (the scrim covers the caption buttons, as the mockups draw it). |
| 5 | Wording when the Responder is not listening (status strip / Settings-first notice). | no | Status strip: "Not listening: port 47200 is in use" / "Not listening: port 47200 is reserved by Windows (excluded range)" / "Not listening: address 10.1.2.3 is not on this PC". Notice: the same sentence + " Change the port in Settings › This device." Ports from `ResponderStatus`, never literals. PRP 20 may move the notice into its This device section. |
| 6 | Wording for a refused location (U-2 step 2). | no | NotWritable / ProgramFiles: "Network Tester cannot run from this folder because it cannot write here. Copy the whole folder to a folder on this PC that you can write to (or a USB drive) and start it there." NetworkShare: "Network Tester cannot run from a network share: its database needs a local disk. Copy the whole folder to this PC (or a USB drive) and start it there." |
| 7 | `IClipboardService` is owned by PRP 19 but PRP 16 (Copy address and code) needs it first. | no | Ownership moves to PRP 16 (contract change requested); this PRP does not create it. |
| 8 | Do the low-disk badge and the clock slot belong here? contracts.md says "05/20" add the badge, but 05 cannot touch App. | no | This PRP wires the badge from `IRawSampleGate` (05 is a dependency) by polling every 10 s (no change event exists); PRP 17 fills the clock slot (it depends on PRP 12). |
| 9 | `ModalFrame`, `FieldState`, `SpacedText`, `InlineNoticeKind`, `BreadcrumbPart`, `ModalViewModel` (non-generic base) are not in contracts.md § 7. | no | Create them here (public, one file each) and add them to contracts.md § 7 with owner 15. |
| 10 | The mockups word the status strip two ways: Main, FirstLaunch and RunDetail say "Listening on 10.1.2.3:47200 since 08:02"; Activity and Settings say "Responder listening on 10.1.2.3:47200 since 08:02". | no | One status strip, "Listening on … since …" (the majority of mockups). "Responder listening on …" stays only in the Settings This-device status line (PRP 20, matching that mockup's body text). Flag it to the user. |

## Deviations

Built 30 Nov 2026. `contracts.md` § 3.1 (`DisplayText.NameList`) and § 7 (every App row this PRP owns) were updated in
the same piece of work.

1. **Seams as built (task 1, § 8 Q1/Q2).** `IEngineHost` and `LocationCheckResult` matched § 5. `LocationCheckResult`
   already carries its user text (PRP 05's `PortableLocationCheck`), so the shell shows `Location.Text` and there is no
   separate `StartupProblemText` mapper (§ 8 Q6's wording lives in Platform.Windows). `IHostedService.StopAsync` of
   `EngineHost` is already a no-op after `StopAsync(AppClosing)` (`_started` is false).
2. **Composition.** `AddNetworkTesterApp()` still registers Platform.Windows, Storage and Engine itself (PRP 00's shape,
   and the existing composition tests); `App.CreateHostBuilder(IAppPaths, TimeProvider)` registers the two instances
   `OnStartup` built, once. PRP 00's `DatabaseStartup` hosted service is deleted: `StartupServices.InitializeDatabaseAsync`
   runs after `Build()` and before `StartAsync()`.
3. **`ShellViewModel` constructor.** Takes `Func<CloseAppViewModel>` (registered beside the transient) instead of
   `IServiceProvider`, plus `TimeProvider` (the 2 s stop budget runs on it, so the hang test uses fake time) and no
   `IUiDispatcher` (everything it listens to is raised on the UI thread). `InitializeAsync` is internal (its
   `StartupOutcome` is internal). `INavigationService.Current` is nullable (nothing is shown before the first navigation;
   the folder-refused window never navigates). `NavigationService` also calls `LoadAsync` on a modal before showing it.
4. **`ModalViewModel`** gained `CancelCommand` (the ModalFrame's ×) and an `event Closed` the dialog service listens to,
   so the non-generic `ShowAsync` can complete without knowing `TResult`.
5. **Responder wording (§ 8 Q5).** "Not listening: the chosen address is not on this PC" — `ResponderStatus` does not carry
   the address that failed, and pulling `EngineOptions` into the status strip for one sentence was not worth it; PRP 20 can
   add the address from its Settings model. The Settings-first notice is the status line + ". Change the port in Settings ›
   This device." The window opens on `Settings("this-device")` for a Responder failure and for invalid stored settings.
6. **G9.** `TextBox.Code` is 20 px, 40 high, max 240, centred, **without** letter-spacing (WPF has none on a TextBox).
   `SpacedText` does the shown code's spacing.
7. **G16.** The maximised margin is `SystemParameters.WindowResizeBorderThickness` (a `DataTrigger` on `WindowState`), not a
   computed resize + frame sum. Level 3 at 150 % still to confirm.
8. **Tokens beyond U-4** (each a different concept the styles needed; listed in contracts § 7): `Brush.TextOnAccent`
   (white on accent/danger), `Brush.ButtonFaceHover` #F0F0F0 (secondary hover; the mockups draw no hover), `Brush.ButtonDisabledText`
   (U-4 lists #6E6E6E inside `ButtonDisabled`), `Brush.Danger.Border` (#F1BBBF revoke panel), `Brush.Transparent`, sizes and
   paddings for the tab, caption button, window and modal parts.
9. **Converters.** The three state → brush converters share `TokenBrushConverter<TState>` (one lookup rule, `TokenKey`
   testable without an `Application`). `ConverterTests` check every key against `Tokens.xaml` by scanning, not by loading it.
10. **Unhandled exceptions.** A UI-thread exception is logged (Critical, Logs table) and marked handled: an unhandled one
    would end in a Windows Error Reporting / .NET Runtime Event Log entry, which the portability rules forbid. Background and
    unobserved-task exceptions are logged.
11. **Toolbar slot.** `ToolbarTemplateSelector` returns an empty template, never null: with null WPF falls back to the
    screen's own view template and drew the screen in the toolbar (seen in the first render).
12. **Test harness.** App.Tests links Engine.Tests' self-contained `FakeDeviceStore`, `FakeLocalSystemInfo` and
    `InMemoryRawSampleGate` (one harness, not copies) and adds `ImmediateUiDispatcher`, `FakeEngineHost`, `FakePeerDirectory`,
    `RecordingScreen`, `TestModal`, `ShellHarness`. No `RecordingDialogService`: the real `DialogService` is used.
    `CompositionRootTests.*` live in `CompositionTests`; `XamlScanTests.*` in `XamlRulesTests`; `ShellRenderTests.*` in
    `MainWindowRenderTests`. Added beyond § 6: `Theme_HasNoImplicitTextBlockStyle` (G11), `Xaml_Files_AreCrlfWithoutBom`.
13. **`SingleInstanceGuard.Dispose`** releases the mutex only on the thread that took it (a mutex release from another
    thread throws); from any other thread closing the handle is enough.
14. **PRP 13 hand-over done:** `MainWindow.OnStateChanged` calls `InteractiveStateTracker.ReportMinimised`.
15. **Level 3, run on this PC (30 Nov 2026):** the Release build opens one window titled "Network Tester"; a second launch
    exits with code 0 and leaves one process; no `startup-error.txt`; closing with no peers exits with code 0 at once.
    Renders at 1280 x 800 (`renders/MainWindow.png`, `renders/CloseApp.png`) match `Main.dc.html` chrome and
    `CloseApp.dc.html`. **Not run live**, covered by tests only: Program Files / network share (the shell path:
    `InitializeAsync_LocationNotOk_ShowsReasonAndDisablesTabs`; needs an admin copy), the corrupt-database MessageBox (it
    blocks until clicked), port 47200 taken (`InitializeAsync_ResponderPortInUse_OpensSettingsWithReason`), 150 % scaling
    and the maximised margin (G16), the first window coming to the front over another app (G6), and Event Viewer. Run
    them with PRP 16's Level 3.
