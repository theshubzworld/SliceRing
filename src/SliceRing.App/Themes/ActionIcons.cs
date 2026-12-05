using System;
using System.Collections.Generic;

namespace SliceRing.App.Themes;

/// <summary>
/// One consistent vector icon set for every action: Segoe Fluent Icons glyphs (Win11) with Segoe MDL2 Assets
/// as the fallback (Win10). Replaces the emoji in actions.default.json, which render differently per Windows build.
/// Plugin actions that supply their own emoji fall back to their category glyph so the UI stays consistent.
/// </summary>
public static class ActionIcons
{
    public const string FontFamilyName = "Segoe Fluent Icons, Segoe MDL2 Assets";

    public const string Compress = "";   // arrows pointing inward
    public const string Expand = "";     // arrows pointing outward (resize)
    public const string Target = "";
    public const string Video = "";
    public const string Music = "";
    public const string Sparkle = "";
    public const string Scissors = "";
    public const string Mute = "";
    public const string Terminal = "";
    public const string Swap = "";
    public const string Picture = "";
    public const string Eye = "";
    public const string Document = "";
    public const string Pulse = "";
    public const string Layers = "";
    public const string Snip = "";
    public const string Download = "";
    public const string FolderArrow = "";
    public const string Archive = "";
    public const string Copy = "";
    public const string FolderOpen = "";
    public const string Tools = "";

    private static readonly Dictionary<string, string> ById = new(StringComparer.OrdinalIgnoreCase)
    {
        ["video_compress"] = Compress,
        ["video_target_size"] = Target,
        ["video_to_mp4"] = Video,
        ["video_resize"] = Expand,
        ["video_extract_audio"] = Music,
        ["video_to_gif"] = Sparkle,
        ["video_trim"] = Scissors,
        ["video_mute"] = Mute,
        ["video_split"] = Snip,
        ["video_extract_frame"] = Picture,
        ["video_concat"] = Layers,
        ["media_mux_av"] = Video,
        ["video_copy_ffmpeg_cmd"] = Terminal,

        ["image_convert"] = Swap,
        ["image_compress"] = Compress,
        ["image_resize"] = Expand,
        ["image_strip_metadata"] = Eye,
        ["image_to_pdf"] = Document,

        ["audio_convert"] = Swap,
        ["audio_compress"] = Compress,
        ["audio_normalize"] = Pulse,
        ["audio_trim"] = Scissors,
        ["audio_split"] = Snip,
        ["audio_split_silence"] = Pulse,
        ["audio_concat"] = Layers,

        ["pdf_compress"] = Compress,
        ["pdf_merge"] = Layers,
        ["pdf_split"] = Snip,
        ["pdf_to_images"] = Picture,

        ["archive_extract_here"] = Download,
        ["archive_extract_folder"] = FolderArrow,
        ["generic_zip"] = Archive,
        ["generic_7z"] = Archive,
        ["generic_copy_path"] = Copy,
        ["generic_show_in_folder"] = FolderOpen,
    };

    private static readonly Dictionary<string, string> ByCategory = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Video"] = Video,
        ["Image"] = Picture,
        ["Audio"] = Music,
        ["PDF"] = Document,
        ["Archive"] = Archive,
        ["Utility"] = Tools,
        ["Custom"] = Tools,
    };

    /// <summary>Glyph for an action: exact id match, else its category, else a neutral tool glyph.</summary>
    public static string For(string actionId, string? category)
    {
        if (ById.TryGetValue(actionId, out var g)) return g;
        if (!string.IsNullOrEmpty(category) && ByCategory.TryGetValue(category, out g)) return g;
        return Tools;
    }
}
