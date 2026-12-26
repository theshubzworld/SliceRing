<div align="center">

<img src="brand/SliceRing-Banner.png" alt="SliceRing — Hold. Spin. Done." width="100%" />

<br />

# SliceRing

**Hold. Spin. Done.** — Instant, 100% local radial file actions right under your cursor for Windows 10 & 11.

[![Latest Release](https://img.shields.io/github/v/release/theshubzworld/SliceRing?style=for-the-badge&color=14B8A6&label=Download)](https://github.com/theshubzworld/SliceRing/releases/latest)
[![Live Site](https://img.shields.io/badge/Website-theshubzworld.github.io/SliceRing-0F172A?style=for-the-badge&logo=githubpages&logoColor=5EEAD4)](https://theshubzworld.github.io/SliceRing/)
[![Buy Me a Coffee](https://img.shields.io/badge/%E2%98%95%20Buy%20Me%20a%20Coffee-Support%20SliceRing-FFDD00?style=for-the-badge&logo=buy-me-a-coffee&logoColor=181920)](https://buymeacoffee.com/shubzworld)
[![Windows 10/11](https://img.shields.io/badge/Windows-10%20%2F%2011%20(x64)-0F172A?style=for-the-badge&logo=windows11&logoColor=5EEAD4)](https://github.com/theshubzworld/SliceRing/releases/latest)
[![.NET 8](https://img.shields.io/badge/.NET-8.0%20WPF-0F172A?style=for-the-badge&logo=dotnet&logoColor=5EEAD4)](#build-from-source)
[![100% Local](https://img.shields.io/badge/Privacy-100%25%20Local%20%26%20Offline-0F172A?style=for-the-badge&logoColor=5EEAD4)](#safety-first-by-design)

<p>
  <a href="https://github.com/theshubzworld/SliceRing/releases/latest/download/SliceRing-Setup-1.0.0.exe"><b>Download Installer (All-in-One)</b></a>
  &nbsp;•&nbsp;
  <a href="https://github.com/theshubzworld/SliceRing/releases/latest/download/SliceRing.exe"><b>Portable EXE</b></a>
  &nbsp;•&nbsp;
  <a href="https://theshubzworld.github.io/SliceRing/"><b>Interactive Website</b></a>
  &nbsp;•&nbsp;
  <a href="#built-in-actions"><b>35+ Actions</b></a>
  &nbsp;•&nbsp;
  <a href="#screenshots"><b>Screenshots</b></a>
</p>

</div>

---

## Why SliceRing?

Converting a video, compressing a clip under 8 MB for Discord, trimming a vocal track, splitting audio into 10-second partitions, rendering a PDF into crisp 600 DPI PNGs, or extracting an archive shouldn't mean opening three bloated apps or uploading private files to shady web converters.

**SliceRing** sits silently in your Windows system tray. Select any file or folder in **File Explorer** or on the **Desktop**, hold **`Space`**, flick onto a slice, and release — done in under a second.

---

## How It Works (3 Effortless Triggers)

| Trigger | Gesture | Best For |
| :--- | :--- | :--- |
| **Hold & Flick** | Select files in Explorer / Desktop → tap then hold **`Space`** → hover a slice → release | Instant muscle-memory file actions |
| **Drag & Drop** | Start dragging files → tap **`Space`** → drop directly onto any wheel slice | Dragging from any window or folder |
| **Global Hotkey** | Select files → press **`Ctrl + Alt + Space`** → click any slice | One-handed click-to-run workflow |

> Every trigger key, hold delay, tap window, and fallback shortcut is fully customizable with live key recorders inside the **Control Center**.

---

## Screenshots

<p align="center">
  <img src="docs/screenshots/Overview.png" alt="SliceRing Control Center Overview" width="88%" />
</p>

| Radial Wheel (Neon Orbit) | Radial Wheel (Frosted Glass) | Contextual Presets Submenu |
| :---: | :---: | :---: |
| <img src="docs/screenshots/Wheel_Signal.png" alt="Neon Orbit Wheel" width="280" /> | <img src="docs/screenshots/Wheel_Daylight.png" alt="Frosted Glass Wheel" width="280" /> | <img src="docs/screenshots/Wheel_Submenu.png" alt="Presets Submenu" width="280" /> |

| 6 Live Wheel Themes | Visual Audio & Video Trimmer | Progress & Safe Undo Toast |
| :---: | :---: | :---: |
| <img src="docs/screenshots/Designs.png" alt="Wheel Themes" width="280" /> | <img src="docs/screenshots/Trim.png" alt="Trim Dialog" width="280" /> | <img src="docs/screenshots/Toast_Done.png" alt="Completion Toast" width="280" /> |

---

## Built-In Actions

SliceRing ships with **35+ context-aware actions** that automatically filter to match whatever file types you select — plus smart usage ordering that moves your most-used actions closest to your cursor.

| Category | Included Actions |
| :--- | :--- |
| **Video** | Compress (`Small`, `Balanced`, `High`), **Target Size** (`8 MB` / `25 MB` / `100 MB` auto-bitrate), Convert to MP4, Resize (`1080p`, `720p`, `480p`), **Visual Trimmer** (live frame preview + dual-handle slider), **Partition / Split** (`10s`, `15s`, `30s`, `60s`, or Custom duration / N equal parts + overlap), First / Last Frame PNG, Video to GIF, Extract MP3 / WAV, Mute Audio, Stitch Multiple Clips, Copy FFmpeg Command |
| **Audio** | **Visual Audio Trimmer** (live waveform + selection playback), **Partition / Split** (`10s`, `15s`, `30s`, `60s`, or Custom + overlap), **Split on Silence** (auto-cut vocal/podcast phrases), Convert to MP3 / WAV / FLAC / M4A, Normalize Loudness (`EBU R128`), Stitch Multiple Audio Tracks, **Combine Video + Audio** (mux audio onto video) |
| **Images** | **Live Image Compressor** (real-time exact KB readout as you drag Quality/Scale sliders, Before/After visual preview, format switch `WebP`/`JPG`/`PNG`, & **Target-KB Auto-Fit**), Convert (`PNG`, `JPG`, `WebP`, `ICO`), Quick Compress (`Small`, `Balanced`, `High`), Resize (`50%`, `1080px`, `1920px`), Strip EXIF Metadata, Rotate, Grayscale |
| **PDF** | **PDF to High-DPI PNG** (`300 DPI` / `600 DPI` / `150 DPI` anti-aliased), Compress PDF (`Screen`, `Ebook`, `Prepress`), Split Pages, Merge Multiple PDFs |
| **Archives** | Create ZIP, Create 7z Archive, Extract to Folder, Extract Here (Zip-Slip & collision safe) |
| **Utilities** | Copy Full Path(s), Reveal in File Explorer, **Custom Action Builder** (zero-rebuild JSON plugins) |

---

## Safety First, By Design

- **Originals are never touched:** SliceRing never modifies or overwrites your source files. Outputs save cleanly beside the original (or to your custom output folder) with automatic collision numbering (`file (2).mp4`).
- **One-click Safe Undo:** Every completion toast and the dashboard include **Undo / Delete last result** — tracked strictly to files SliceRing itself created, with built-in protected-folder guards (`Desktop`, `Downloads`, `Documents`, drive roots).
- **Zip-Slip & Collision Protected:** Archive extraction validates every entry path against directory traversal and auto-renames colliding files instead of overwriting.
- **100% Local & Offline:** Zero telemetry, zero cloud uploads, zero accounts.

---

## Quick Start

Choose either download from [**Latest Releases**](https://github.com/theshubzworld/SliceRing/releases/latest):

1. **Windows Installer — `SliceRing-Setup-1.0.0.exe` (Recommended):**
   - Full all-in-one setup wizard with Start Menu & optional Desktop shortcuts, *Start with Windows*, **`slicering` CLI** on `PATH`, and **bundled FFmpeg, 7-Zip, ImageMagick & Ghostscript** so all 35+ actions work out of the box.
2. **Portable Single-File — `SliceRing.exe`:**
   - Zero install — double-click and run directly. Auto-detects any local FFmpeg, 7-Zip, ImageMagick, or Ghostscript installed on your system (or install via `winget`):
   ```powershell
   winget install --id Gyan.FFmpeg
   winget install --id 7zip.7zip
   winget install --id ImageMagick.ImageMagick
   ```
   *(Ghostscript for PDF actions can be downloaded from [ghostscript.com](https://www.ghostscript.com/releases/gsdnld.html) or linked directly in **Settings → Output & Backends**.)*

---

## Custom Actions & Folder Profiles (Zero Rebuild)

- **Drop-in Plugins:** Use the built-in **Custom Action Builder** under *Keep / Hide Actions*, or drop any `.json` action file into `%APPDATA%\SliceRing\plugins\` — SliceRing hot-reloads it immediately.
- **Folder Profiles:** Edit `%APPDATA%\SliceRing\profiles.json` to automatically pin or hide specific actions per folder (e.g., pinning *Extract*, *Target Size*, and *Compress* inside `Downloads`).

---

## CLI Usage

SliceRing also includes a full headless CLI (`slicering`):

```powershell
# List actions matching a file type
slicering list mp4

# Inspect detected backends
slicering backends

# Compress a video or partition audio into 12-second clips with 1s overlap
slicering run video_compress:balanced clip.mp4
slicering run audio_split:custom vocal.wav --partition-sec 12 --partition-overlap 1

# Preview the exact underlying command without running it
slicering run video_target_size:8mb clip.mp4 --print-command

# Undo the most recent output
slicering undo
```

---

## Build From Source

Requires **.NET 8 SDK** on Windows 10/11 (x64):

```powershell
# Build entire solution
dotnet build SliceRing.sln -c Release

# Publish standalone single-file SliceRing.exe
dotnet publish src/SliceRing.App/SliceRing.App.csproj -c Release -r win-x64 `
  --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
  -p:EnableCompressionInSingleFile=true -o dist
```

---

## 🤝 Contributing

Contributions are very welcome — whether that's new file actions, presets, radial themes, or performance fixes.

1. Fork the repo and branch from `main`:
   ```powershell
   git checkout -b feature/my-improvement
   ```
2. Make your change, then confirm it builds cleanly:
   ```powershell
   dotnet build SliceRing.sln -c Release
   ```
3. Commit and open a Pull Request.

Found a bug or have an idea? [Open an issue](https://github.com/theshubzworld/SliceRing/issues).

---

## 🧩 More apps by Shubz World

<table>
  <tr>
    <td align="center" width="52">
      <a href="https://theshubzworld.github.io/InstaGrab-iOS/">
        <img src="docs/assets/instagrab-icon-128.png" width="36" height="36" alt="InstaGrab" />
      </a>
    </td>
    <td>
      <strong><a href="https://theshubzworld.github.io/InstaGrab-iOS/">InstaGrab</a></strong> &nbsp;·&nbsp; <a href="https://theshubzworld.github.io/InstaGrab-iOS/">Website</a> &nbsp;·&nbsp; <a href="https://github.com/theshubzworld/InstaGrab-iOS">GitHub</a><br />
      <sub>Native SwiftUI iPhone app &amp; Share Extension — Quick Grab authorized Instagram Reels, photos &amp; carousels straight to an offline Library and add-only Photos.</sub>
    </td>
  </tr>
  <tr>
    <td align="center" width="52">
      <a href="https://theshubzworld.github.io/Reword-iOS/">
        <img src="docs/assets/reword-icon-128.png" width="36" height="36" alt="Reword" />
      </a>
    </td>
    <td>
      <strong><a href="https://theshubzworld.github.io/Reword-iOS/">Reword</a></strong> &nbsp;·&nbsp; <a href="https://theshubzworld.github.io/Reword-iOS/">Website</a> &nbsp;·&nbsp; <a href="https://github.com/theshubzworld/Reword-iOS">GitHub</a><br />
      <sub>Type. Fix. Humanize. Reply. Full daily QWERTY iPhone AI keyboard with 20 writing actions, 4 studio themes, voice notes &amp; 9 BYOK AI providers.</sub>
    </td>
  </tr>
  <tr>
    <td align="center" width="52">
      <a href="https://theshubzworld.github.io/ShutDaCut/">
        <img src="docs/assets/shutdacut-icon-128.png" width="36" height="36" alt="ShutDaCut" />
      </a>
    </td>
    <td>
      <strong><a href="https://theshubzworld.github.io/ShutDaCut/">ShutDaCut</a></strong> &nbsp;·&nbsp; <a href="https://theshubzworld.github.io/ShutDaCut/">Website</a> &nbsp;·&nbsp; <a href="https://github.com/theshubzworld/ShutDaCut">GitHub</a><br />
      <sub>Free, local-first AI video editor for Windows — 60fps multi-track timeline, Groq Whisper word-synced lyrics, Premiere Color &amp; WebAudio EQ, 4 Studio Themes &amp; NVIDIA NVENC + optional RTX NGX 4K upscaling.</sub>
    </td>
  </tr>
  <tr>
    <td align="center" width="52">
      <a href="https://theshubzworld.github.io/RecordME/">
        <img src="docs/assets/recordme-icon-128.png" width="36" height="36" alt="Recordme" />
      </a>
    </td>
    <td>
      <strong><a href="https://theshubzworld.github.io/RecordME/">Recordme</a></strong> &nbsp;·&nbsp; <a href="https://theshubzworld.github.io/RecordME/">Website</a> &nbsp;·&nbsp; <a href="https://github.com/theshubzworld/RecordME">GitHub</a><br />
      <sub>Free Windows system-tray screen recorder, 5 ms freeze-frame snip with auto window snap, 13-tool Paint Studio, 65 ms offline OCR &amp; smart auto-zoom motion editor.</sub>
    </td>
  </tr>
  <tr>
    <td align="center" width="52">
      <a href="https://theshubzworld.github.io/OwliO/">
        <img src="docs/assets/owlio-icon-128.png" width="36" height="36" alt="Owlio" />
      </a>
    </td>
    <td>
      <strong><a href="https://theshubzworld.github.io/OwliO/">Owlio</a></strong> &nbsp;·&nbsp; <a href="https://theshubzworld.github.io/OwliO/">Website</a> &nbsp;·&nbsp; <a href="https://github.com/theshubzworld/OwliO">GitHub</a><br />
      <sub>Free, 100% offline Windows voice typing across 100+ languages, 27 Indian languages &amp; Hinglish powered by local Whisper, Bodhan Flex &amp; Parakeet TDT.</sub>
    </td>
  </tr>
</table>

---

## 📄 License

Released under the **Apache License 2.0**. See [LICENSE](LICENSE) for the full terms.

<br>

<div align="center">

<img src="docs/assets/SliceRing-Icon.png" width="44" height="44" alt="SliceRing icon">

**SliceRing** · *Hold. Spin. Done.*

<sub>Crafted for Windows with ❤️ by <a href="https://github.com/theshubzworld">Shubz World (@theshubzworld)</a> · <a href="https://theinstadna.com">theinstadna.com</a> · Instagram: <a href="https://instagram.com/theinstadna">@theinstadna</a> · <a href="https://instagram.com/shubz.ai.labs">@shubz.ai.labs</a></sub>

<br><br>

<a href="https://buymeacoffee.com/shubzworld"><img src="https://img.shields.io/badge/%E2%98%95%20Buy%20Me%20a%20Coffee-Support%20Shubz%20World-FFDD00?style=for-the-badge&logo=buy-me-a-coffee&logoColor=181920" alt="Buy Me a Coffee"></a>

</div>
