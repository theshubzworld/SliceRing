using System;
using System.Collections.Generic;

namespace SliceRing.Core.UI;

/// <summary>
/// Produces concise, horizontal, single-line labels for radial segments without losing meaning.
/// Full labels and rich explanations always appear in the contextual description panel below the wheel.
/// </summary>
public static class WheelLabelFormatter
{
    private static readonly Dictionary<string, string> CompactOverrides = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Target Size"] = "Target MB",
        ["Extract MP3"] = "To MP3",
        ["Copy FFmpeg"] = "FFmpeg",
        ["Strip EXIF"] = "Strip EXIF",
        ["Combine PDF"] = "To PDF",
        ["Compress PDF"] = "Compress",
        ["Merge PDFs"] = "Merge",
        ["Split Pages"] = "Split",
        ["To Images"] = "To PNG",
        ["Extract Here"] = "Extract",
        ["Extract Folder"] = "To Folder",
        ["7z Archive"] = "7z",
        ["Copy Path"] = "Copy Path",
        ["Show Folder"] = "Reveal",
        ["Stitch Clips"] = "Stitch",
        ["Stitch Audio"] = "Stitch",
        ["Split Silence"] = "By Silence",
        ["Combine A+V"] = "Merge A+V",
        ["Frame PNG"] = "Frame PNG"
    };

    public static string FormatSegmentLabel(string rawLabel, int maxChars = 11)
    {
        if (string.IsNullOrWhiteSpace(rawLabel))
            return string.Empty;

        string trimmed = rawLabel.Trim();
        if (CompactOverrides.TryGetValue(trimmed, out var concise))
            return concise;

        if (trimmed.Length <= maxChars)
            return trimmed;

        // Clean single-line truncation with ellipsis if a user plugin defines a very long label
        return trimmed[..(maxChars - 1)].TrimEnd() + "…";
    }
}
