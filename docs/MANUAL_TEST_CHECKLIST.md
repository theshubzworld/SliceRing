# SliceRing Manual Test Checklist

Use this checklist to verify interactive Win32 hooks, Explorer/Desktop COM selection, radial wheel UI, and multi-monitor DPI behavior on Windows 10/11.

---

## 1. Tray & Startup
- [ ] Launch `SliceRing.exe`: no main window appears; SliceRing icon appears in the system tray with tooltip `"SliceRing — Hold. Spin. Done."`.
- [ ] Launch a second instance: exits silently without duplicating the tray icon.
- [ ] Toggle **Start with Windows** in tray menu and verify `HKCU\Software\Microsoft\Windows\CurrentVersion\Run\SliceRing` is created/removed.
- [ ] Click **Open Log File**: `%LOCALAPPDATA%\SliceRing\logs\slicering.log` opens and shows hook installation entries.

## 2. Trigger A — Keyboard Tap-then-Hold
- [ ] Type normally in Notepad / browser with spaces: zero lag, zero swallowed spaces, wheel never opens.
- [ ] Select an `.mp4` file in File Explorer, tap `Space` once, then press & hold `Space` (~180 ms): radial wheel opens centered at cursor in <150 ms.
- [ ] Hover **Compress** slice: outer nested sub-ring expands showing **Small / Balanced / High**; hover preview pill displays description + estimated output size.
- [ ] Move cursor onto **Balanced** and release `Space`: wheel closes smoothly and background job starts immediately.
- [ ] Repeat while hovering center hub or outside wheel and release `Space`: wheel cancels with no job started.
- [ ] Press `Esc` while wheel is open: wheel closes immediately and cancels.
- [ ] Repeat on **Windows Desktop** (select an icon on Desktop, tap-then-hold `Space`): Desktop selection is detected and wheel opens.
- [ ] On **Windows 11 multi-tab File Explorer**, open 2 tabs with different files selected: wheel always reads the **active** tab's selection.

## 3. Trigger B — Drag + Trigger Key
- [ ] Click and start dragging a file in File Explorer (keep left mouse button held).
- [ ] Tap the trigger key (`Space`) while dragging: wheel opens under cursor without cancelling the Explorer drag operation.
- [ ] Drag over a slice (and into a nested sub-ring option): slice highlights cleanly.
- [ ] Release mouse button over the slice: action executes on the dropped file(s).

## 4. Trigger C — Fallback Global Hotkey
- [ ] Select 1 or more files in Explorer and press `Ctrl+Alt+Space` (if not claimed by another app): wheel opens for current selection.
- [ ] Click a slice to run; click outside or right-click to cancel.

## 5. Multi-Monitor, DPI & Edge Clamping
- [ ] Move cursor to the top-left, top-right, bottom-left, and bottom-right corners of the screen and open the wheel: entire wheel + tooltip stays clamped inside the monitor work area.
- [ ] Test on a secondary monitor with a different DPI scaling (e.g., 100% vs 150%): wheel renders crisp and centers accurately on the cursor.

## 6. Actions, Safety, Toasts & Undo
- [ ] Run **Compress** on a video with spaces & Unicode in its filename: original is untouched, `<name>_compressed.mp4` is created next to it.
- [ ] Run the exact same action again: `<name>_compressed (2).mp4` is created (no overwrite).
- [ ] During a long video encode, verify progress bar updates in the toast and **Cancel** aborts FFmpeg and cleans up the partial output file.
- [ ] Click **Open file** and **Show in folder** on completion toast.
- [ ] Click **Delete last result** on completion toast: only the SliceRing-created output is deleted; original remains intact.
- [ ] Select multiple files and run **Zip**: creates a single combined `.zip` with progress bar.
- [ ] Test a read-only folder (e.g., `C:\Program Files`): displays a readable error toast without crashing.

## 7. Differentiating Features & Settings
- [ ] Run **Extract MP3** on `.mp4` files 3 times: verify **Extract MP3** moves to the top (12 o'clock) slice on the wheel (Smart Ordering).
- [ ] Open a file inside `Downloads`: verify the center hub shows the `Downloads` profile badge and pinned actions appear first.
- [ ] Drop a custom `.json` action into `%APPDATA%\SliceRing\plugins\`: trigger wheel again — new action appears immediately with no restart or rebuild.
- [ ] Toggle Dark / Light / System theme in Settings and confirm wheel palette updates.
