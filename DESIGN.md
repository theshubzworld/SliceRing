# SliceRing Architecture & Design (`DESIGN.md`)

## 1. Product Philosophy
SliceRing (*"Hold. Spin. Done."*) is built from scratch as a fast, offline-first Windows desktop utility. Three non-negotiable principles govern every layer:
1. **Zero Input Lag:** Low-level hooks must never perform COM queries, file I/O, or UI work synchronously.
2. **Original File Safety:** Originals are strictly read-only inputs. SliceRing never overwrites, modifies, or deletes an original file; collisions are always auto-numbered, and Undo tracks only files explicitly created by SliceRing.
3. **Data-Driven Extensibility:** Every action lives in validated JSON (`config/actions.default.json`, `%APPDATA%\SliceRing\actions.json`, and `%APPDATA%\SliceRing\plugins\*.json`) rather than hard-coded menus.

---

## 2. Technology Stack Decision

| Option Considered | Outcome | Rationale |
|---|---|---|
| Rust + Tauri v2 | Not chosen | Requires Rust toolchain + WebView2 multi-process runtime (~80–150 MB idle). Making a `WS_EX_NOACTIVATE` transparent WebView2 window accept live OS OLE drag-and-drop (`IDropTarget`) with per-slice hit-testing mid-drag is fragile. |
| Hybrid C# + Web UI | Not chosen | Adds IPC hop latency and two-process packaging complexity without solving WebView2 drag/no-activate constraints. |
| **C# / .NET 8 + WPF (Chosen)** | **Selected** | Native DirectX per-pixel transparency (`AllowsTransparency="True"`), rock-solid `WS_EX_NOACTIVATE` non-activating overlay, <30 ms warm open latency, native WPF `AllowDrop` + `DragOver`/`Drop` polar hit-testing onto radial slices during Explorer drags (Trigger B), first-class Shell COM & Win32 hook interop, and a single shared `SliceRing.Core` library for both GUI and `slicering` CLI. |

---

## 3. Solution Structure

- **`SliceRing.Core` (`net8.0`)** — Pure, UI-independent domain logic (fully unit-tested):
  - `Configuration`: `AppSettings`, `SettingsStore`, `SliceRingPaths`.
  - `Registry`: `ActionDefinition`, `ActionRegistry` (JSON loading, per-entry schema validation, plugin hot-loading, extension/folder matching).
  - `Execution`: `OutputNaming` (collision auto-numbering + writability pre-flight), `BackendLocator` (settings override → bundled `backends\` → `PATH` → well-known paths), `MediaAnalyzer` (`ffprobe` cached probing + target-size bitrate math + hover size estimates), `CommandBuilder` (safe `ArgumentList` expansion + copyable CLI formatting), `FfmpegProgressParser`, `JobQueue` (concurrency-limited `SemaphoreSlim`, batch grouping, cancellation + process-tree kill, partial-output cleanup, built-in Zip/Extract/Copy/Reveal).
  - `Features`: `SmartOrderEngine`, `ProfileManager`, `UndoHistoryStore`.
  - `Logging`: `AppLogger` (thread-safe rotating local file log).
- **`SliceRing.Native` (`net8.0-windows`)** — Win32 & Shell COM integration:
  - `InputHookService`: `WH_KEYBOARD_LL` (Trigger A tap-then-hold / hold-only state machine + Esc cancel), `WH_MOUSE_LL` (Trigger B mouse drag detector), `RegisterHotKey` (Trigger C `Ctrl+Alt+Space`).
  - `ExplorerSelectionService`: Queries `IShellWindows` matching foreground HWND and verifying Windows 11's active tab via `IServiceProvider → IShellBrowser.GetWindow` (`ShellTabWindowClass`), plus `SWC_DESKTOP` (`FindWindowSW`) for Windows Desktop selections (`Progman`/`WorkerW`).
  - `MonitorDpiHelper`: Per-Monitor V2 DPI scaling (`GetDpiForMonitor`) and work-area clamping (`GetMonitorInfo`) so the wheel never clips at monitor edges.
  - `StartupManager`: Optional `HKCU\...\Run` registration.
- **`SliceRing.App` (`net8.0-windows10.0.19041.0`, WPF)** — Tray host and UI:
  - `TrayController`: Silent system tray icon with procedural vector icon and quick menu.
  - `RadialWheelWindow`: Transparent topmost non-activating vector wheel with primary ring, dynamically expanding nested sub-ring, hover preview pill, 115 ms cubic-out open / 85 ms close animations, dark/light/system themes, and full keyboard/mouse/drag-drop support.
  - `ToastWindow`: Non-activating bottom-right progress & completion card with a ring progress indicator, Cancel, Open file, Show in folder, and Delete last result.
  - `TrimDialog`: Dark trim dialog with a live range bar and input validation. (The earlier standalone `SettingsWindow` was unused and has been retired; `MainWindow` is the single settings experience.)
  - `Themes/`: design tokens (`Tokens.xaml`), control styles (`Controls.xaml`), generated wheel palettes (`WheelTheme.cs`) and the icon map (`ActionIcons.cs`).
- **`SliceRing.Cli` (`slicering`)** — Console frontend sharing `SliceRing.Core` for scripting, `--print-command`, backend diagnostics, and CLI execution.
- **`SliceRing.Tests` (xUnit)** — Automated unit tests covering registry validation, collision naming, command expansion, bitrate math, FFmpeg progress parsing, smart ordering, profiles, and end-to-end Zip + Undo execution.

---

## 4. Key Technical Decisions

### Non-Blocking Hook Design
Windows silently unhooks a `WH_KEYBOARD_LL` or `WH_MOUSE_LL` callback if it exceeds `LowLevelHooksTimeout`. SliceRing's hook callbacks only update primitive state fields and post all events to `ThreadPool` / WPF `Dispatcher.BeginInvoke`. Normal typing passes through untouched; keys are only swallowed while the wheel is actively open (for `Esc` or trigger-key repeat suppression).

### Windows 11 Multi-Tab Explorer Selection
In Windows 11, multiple Explorer tabs share one top-level `CabinetWClass` HWND. Matching `IShellWindows` entries solely by `win.HWND == foregroundHwnd` can return an inactive tab. SliceRing locates the active `ShellTabWindowClass` child HWND and compares it against `IShellBrowser.GetWindow()` from each `IShellWindows` entry, ensuring the active tab's selection is always read.

### Target-Size Bitrate Math
For target-size video compression (`8 MB`, `25 MB`, `100 MB`), `MediaAnalyzer` probes duration via `ffprobe` and computes:
$$\text{video\_kbps} = \left\lfloor \frac{\text{target\_MB} \times 8192 \times 0.94}{\text{duration\_s}} - \text{audio\_kbps} \right\rfloor$$
The `0.94` factor reserves 6% for MP4 container muxing overhead, and the result is clamped to `[120, 25000]` kbps alongside `-maxrate` and `-bufsize` rate-control flags.

### Motion System
All animation goes through `Themes/Motion.cs`, with durations from `SliceRing.Core/Design/MotionSpec.cs`:

| Token | Value | Used for |
|---|---|---|
| Fast | 90 ms | hover lift, press, tooltips, every exit |
| Base | 140 ms | toggle slide, sub-ring growth, wheel open at "Smooth" |
| Slow | 240 ms | page transitions, toast entrance |
| Spring | 190 ms | wheel open at "Bouncy" (the only overshoot easing) |

Rules: entrances use ease-out, exits use ease-in and never stagger; motion must never delay interaction (the wheel is hoverable from the first frame); and when Windows "Show animations" is off, `Motion.Enabled` is false and everything jumps in 1 ms (stagger delays are dropped too). `Tokens.xaml` mirrors Fast/Base/Slow for XAML storyboards, and a unit test fails if the two drift apart.

**Wheel open:** the hub appears first, then slices fan in clockwise a few ms apart (5 / 8 / 12 ms for Snappy / Smooth / Bouncy). Each slice's shape, colour tab, glyph and label are one host canvas, so ten small animations carry the whole open and the hover lift rides on the same group. The open finishes in about 150 / 230 / 330 ms (worst case, 10 slices). The old `BitmapCache` was removed because per-slice animations invalidate it every frame.

![Wheel opening, frame by frame](docs/screenshots/Wheel_open_filmstrip.png)

**Measured (this machine, offscreen harness, not the shipped app):** the open renders at roughly 90–100 fps with no sustained dropped frames; the 1–2 slow frames per open also appear with animations disabled, so they come from showing the window, not from the stagger. With animations off the wheel appears fully formed and does not change afterwards. The previous implementation was not benchmarked, so no speed-up or parity claim is made.

Known limit: XAML storyboards (toggle slide, button press) cannot read the Windows animation setting; the press scale is only 3% over 90 ms.

### UI Quality Tooling
`tools/SliceRing.UiSnapshots` loads the real `MainWindow`, `RadialWheelWindow`, `ToastWindow` and `TrimDialog` offscreen (windows parked off-screen or fully transparent, so nothing flashes), snapshots them, and runs automated checks (see `docs/RELEASE_CHECKLIST.md`). Two implementation notes worth knowing:
- **Clipping is detected with `LayoutInformation.GetLayoutClip`, not `ActualWidth`.** A TextBlock whose text doesn't fit and has no trimming keeps its natural `ActualWidth`; WPF just hides the overflow with a layout clip. A check based on `ActualWidth` passes every cut-off label.
- **Measure in window coordinates for scaled content.** The wheel is scaled about its centre by the size setting, inside a fixed-size window. Checks measured relative to the root ignore the root's own transform, so they cannot see content pushed off the edge at 125%. `RunWindowFit` measures in window coordinates and uses a shape's painted geometry (`RenderedGeometry`), not its layout rectangle (which starts at the canvas origin).
- **Snapshots must render the element, not a `VisualBrush`.** A `VisualBrush` stretches the element's *content bounds* to the target rectangle, which silently shrinks overflowing content: a 125% wheel looked identical to a 100% one. `Render.Save` renders the element directly.
- **The wheel's hover hint is outside the scaled group** so it keeps a constant size and cannot be pushed off the window, and it is placed using the ring's real extent on each side (the sub-ring only exists around the hovered slice). When measuring an element you also place with `Margin`, remember `DesiredSize` includes its margins.
- **The wheel-size range lives in one place** (`SliceRing.Core/Configuration/WheelSize.cs`, minimum 90%): below that, labels rendered under 10 px.
- **The tool tests itself.** `SelfTest` builds a window with one deliberate violation per rule and a clean control; if a check stops catching its violation (or starts flagging the clean control) the run fails.

### Process Security & Path Safety
External backends are always launched via `ProcessStartInfo.ArgumentList` (never `cmd.exe /c` string concatenation), preventing command injection and preserving spaces and Unicode characters in file paths.
