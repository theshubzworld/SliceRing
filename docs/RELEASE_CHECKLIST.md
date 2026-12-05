# SliceRing Release Checklist

Run through this before every release. Automated steps are first; the manual steps cover what the tool cannot see.

## 1. Automated (also run by `installer\build-release.ps1`)

```powershell
dotnet test SliceRing.sln -c Release
dotnet run --project tools/SliceRing.UiSnapshots -c Release
```

The UI tool renders the real windows offscreen and writes PNGs plus `report.md` to `artifacts/ui-snapshots/<timestamp>/`.
It exits with code 1 if any check at or above `--fail-on` (default `error`) fails, and `build-release.ps1` stops on that.

| Check | Rule |
|---|---|
| `contrast` | Text 4.5:1 (3:1 for large text and icon glyphs) against the colour it actually sits on |
| `wheel-palette-contrast` | Every wheel theme: labels, active slice, hub, tooltip, category tabs (tested over black *and* white desktops) |
| `clipped-text` / `clipped-element` | Text or controls cut off by their container (uses WPF's layout clip; `ActualWidth` alone is not reliable) |
| `overflow` | Content extending past its page or the window |
| `fits-window` | Wheel text, hint and slices stay inside the wheel window **after the wheel-size scale is applied** (measured in window coordinates, using the painted geometry) |
| `hint-overlap` | The wheel's hover hint never covers a slice |
| `hit-target` | Buttons, toggles, list items, combos and sliders at least 24 x 24 px |
| `type-size` | Text at least 11 px as rendered (error below 10 px) |
| `emoji-in-ui` / `emoji-in-source` | No emoji in rendered text, XAML or C#; icons come from `Themes/ActionIcons.cs` |
| `resource-keys` | Every `StaticResource` / `DynamicResource` / `FindResource` key exists |
| `self-test` | A synthetic window with one deliberate violation per rule must be caught, and a clean control must not be. Guards against a check being weakened |

Useful options: `--out <dir>`, `--fail-on warn`, `--dpi 1,1.25,1.5,2`, `--no-snapshots` (checks only), `--probe` (wheel-open frame timing; shows the wheel on screen briefly).

**Wheel sizes:** the wheel is rendered at the minimum (`WheelSize.Min`, 90%), 100% and the maximum (125%) in every state: idle, hover, a slice with a sub-ring (`parent-hover`), and the sub-ring open. The tool also reads back the wheel's scale transform and fails if it isn't the size it asked for.

**Marking something decorative:** set `Tag="decor"` on an element that is meant to be clipped or to bleed past its container (e.g. the Overview glow). Do not weaken a check to make a finding go away.

### What the tool does *not* verify
- **Real per-monitor DPI.** The 125 / 150 / 200 % snapshots re-rasterise the same layout at a higher scale; they confirm icons stay crisp, not that Windows lays the window out identically on a scaled monitor.
- **Motion.** Snapshots are static (animations are disabled for deterministic frames). Use `--probe` and look at the wheel by eye.
- **Native chrome:** the dark title bar (DWM) and the tray menu (WinForms) are not captured.
- **Text on gradients or images** is skipped by the contrast check; the wheel's own text is covered by `wheel-palette-contrast`.
- **The light dashboard.** Only the wheel has a light theme (Daylight); the dashboard is dark-only.

## 2. Anti-slop checklist (look at the snapshots)

- [ ] No emoji used as icons (one icon-font glyph set)
- [ ] No gradient text, no purple/blue "AI" gradient wash
- [ ] No row of three identical glass cards as a screen's main layout
- [ ] One accent colour competes on a screen; colour is spent on meaning (active, status, file category)
- [ ] No default-looking controls (scrollbars, checkboxes, tooltips, combo boxes)
- [ ] Each screen has one focal point
- [ ] Looks intentional at the minimum window size (860 x 580), the default (980 x 660) and large (1400 x 900)
- [ ] Wheel is legible in every theme, on both a dark and a light desktop
- [ ] Wheel at 90%, 100% and 125%: all labels readable (about 10 px or more at 90%), the hover hint fully visible and not covering a slice

## 3. Manual, on a real machine

- [ ] Complete `docs/MANUAL_TEST_CHECKLIST.md` (hooks, Explorer selection, drag trigger, multi-monitor DPI)
- [ ] Open the wheel at 100 % and at least one scaled monitor; labels are crisp and nothing clips at screen edges
- [ ] Turn Windows "Show animations" off: the wheel appears fully formed and nothing animates
- [ ] Dark title bar present on the main window and trim dialog
- [ ] Tray icon crisp on a dark and a light taskbar; tray menu dark with glyphs
- [ ] Run a real job: toast shows ring progress, then Done with Open / Show in folder / Delete last result

## 4. Packaging

- [ ] `installer\fetch-backends.ps1` has been run (ImageMagick and Ghostscript present in `dist\backends`)
- [ ] `THIRD_PARTY_NOTICES.md` is current; Ghostscript (AGPL-3.0) source obligation understood, or `backends\ghostscript\` removed
- [ ] `installer\build-release.ps1` completes; portable zip and (if Inno Setup is installed) the setup exe are produced
- [ ] In the portable folder, `SliceRing.exe` is the GUI app (no console window) and the CLI is the separate `cli\slicering.exe`. The script verifies this and aborts otherwise; **do not copy `slicering.exe` next to `SliceRing.exe`** (same name on Windows, so one silently replaces the other)
- [ ] When checking a zip listing, compare exact (case-sensitive) paths, not a loose match: Windows file names ignore case, so a loose match hides collisions like this one
- [ ] README screenshots regenerated from `artifacts/ui-snapshots/...` if the UI changed
