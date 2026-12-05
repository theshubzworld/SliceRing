# Third-Party Notices

SliceRing is an original desktop utility. It uses the following open-source libraries and optional external CLI backends. All trademarks and copyrights belong to their respective owners.

---

## Runtime & Test Dependencies

| Component | License | Source |
|---|---|---|
| **.NET 8 Runtime & BCL** (Microsoft) | MIT License | https://github.com/dotnet/runtime |
| **WPF (Windows Presentation Foundation)** | MIT License | https://github.com/dotnet/wpf |
| **xUnit.net** (test runner & framework) | Apache License 2.0 | https://github.com/xunit/xunit |
| **Microsoft.NET.Test.Sdk** | MIT License | https://github.com/microsoft/vstest |

---

## Bundled / Supported External CLI Backends

SliceRing invokes these tools as separate out-of-process CLI executables (never statically linked). When redistributed in the SliceRing installer under `backends\`, their respective license texts must accompany the distribution:

| Backend | Purpose in SliceRing | License | Source |
|---|---|---|---|
| **FFmpeg / FFprobe** | Video & audio conversion, compression, target-size bitrate encoding, resizing, GIF creation, trimming, muting, loudness normalization | LGPL v2.1+ or GPL v2+/v3+ (depending on build configuration; LGPL/GPL notice included) | https://ffmpeg.org/ |
| **7-Zip (`7z.exe`)** | `.7z` archive creation and `.7z`/`.rar` extraction | GNU LGPL v2.1+ (with unRAR license restriction for RAR decoding) | https://www.7-zip.org/ |
| **ImageMagick (`magick.exe`)** | Image conversion (JPG/PNG/WEBP), compression, resizing, EXIF/GPS metadata removal, combining images to PDF | Apache License 2.0 (ImageMagick License) | https://imagemagick.org/ |
| **Ghostscript (`gswin64c.exe`)** | PDF compression, merging, page splitting, and rendering PDF pages to PNG images | GNU Affero General Public License v3 (AGPL-3.0) or Artifex Commercial License | https://www.ghostscript.com/ |

### Bundled builds (staged in `dist\backends`)

| Backend | Version | Obtained from | Licence text shipped at |
|---|---|---|---|
| ImageMagick (`magick.exe`, portable Q16-HDRI x64) | 7.1.2-36 | https://github.com/ImageMagick/ImageMagick/releases/tag/7.1.2-36 | `backends\imagemagick-licence\LICENSE.txt`, `NOTICE.txt` (third-party notices for libraries compiled into the binary) |
| Ghostscript (`gswin64c.exe`, `gsdll64.dll`, `lib\`, `Resource\`, `iccprofiles\`) | 10.08.0 | https://github.com/ArtifexSoftware/ghostpdl-downloads/releases/tag/gs10080 | `backends\ghostscript\COPYING` (AGPL-3.0) |

**Ghostscript (AGPL-3.0) obligations.** SliceRing runs Ghostscript only as a separate process and does not link it. When you redistribute SliceRing with Ghostscript included, you must also make the corresponding Ghostscript source available (the release above links the matching source archive: https://ghostscript.com/releases/gsdnld.html) and keep `COPYING` with the binary. If you do not want to ship an AGPL component, delete `backends\ghostscript\` before packaging: SliceRing detects the absence, dims the PDF actions, and offers a download link instead.

> **Note:** Built-in `.zip` creation/extraction (`System.IO.Compression`), Copy Path, Show in Folder, and Copy FFmpeg Command have zero external backend dependencies.
