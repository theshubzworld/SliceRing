using System;
using System.Collections.Generic;
using System.Linq;

namespace SliceRing.Core.Execution;

/// <summary>Static metadata for each external CLI backend SliceRing can drive.</summary>
public sealed class BackendInfo
{
    public required string Key { get; init; }
    public required string DisplayName { get; init; }
    public required string ExeName { get; init; }
    /// <summary>What the backend unlocks, in plain words.</summary>
    public required string Purpose { get; init; }
    /// <summary>winget package id, or null when the tool isn't published on winget (e.g. Ghostscript).</summary>
    public string? WingetId { get; init; }
    public required string HomepageUrl { get; init; }

    /// <summary>One-line install command, or null when there isn't a reliable one (use <see cref="HomepageUrl"/>).</summary>
    public string? InstallCommand => WingetId == null ? null : $"winget install --id {WingetId} -e";

    public static IReadOnlyList<BackendInfo> All { get; } = new List<BackendInfo>
    {
        new() { Key = "ffmpeg",  DisplayName = "FFmpeg",       ExeName = "ffmpeg.exe",     Purpose = "Video & audio actions",            WingetId = "Gyan.FFmpeg",                HomepageUrl = "https://ffmpeg.org/download.html" },
        new() { Key = "ffprobe", DisplayName = "FFprobe",      ExeName = "ffprobe.exe",    Purpose = "Duration probing & size estimates", WingetId = "Gyan.FFmpeg",                HomepageUrl = "https://ffmpeg.org/download.html" },
        new() { Key = "7z",      DisplayName = "7-Zip",        ExeName = "7z.exe",         Purpose = "7z archives & extraction",          WingetId = "7zip.7zip",                  HomepageUrl = "https://www.7-zip.org/" },
        new() { Key = "magick",  DisplayName = "ImageMagick",  ExeName = "magick.exe",     Purpose = "Image convert, compress, resize",   WingetId = "ImageMagick.ImageMagick",    HomepageUrl = "https://imagemagick.org/script/download.php" },
        new() { Key = "gs",      DisplayName = "Ghostscript",  ExeName = "gswin64c.exe",   Purpose = "PDF compress, merge, split",        WingetId = null,                         HomepageUrl = "https://ghostscript.com/releases/gsdnld.html" },
    };

    public static BackendInfo? Find(string key) =>
        All.FirstOrDefault(b => b.Key.Equals(key?.Trim(), StringComparison.OrdinalIgnoreCase));
}
