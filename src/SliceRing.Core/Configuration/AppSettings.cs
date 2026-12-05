using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using SliceRing.Core.Logging;

namespace SliceRing.Core.Configuration;

public enum TriggerMode
{
    TapThenHold,
    HoldOnly
}

public enum OutputLocationMode
{
    NextToOriginal,
    CustomFolder
}

public enum ThemeMode
{
    Dark,
    Light,
    System
}

public enum WheelDesignStyle
{
    NeonOrbit,
    FrostedGlass,
    CyberGlow,
    EmeraldPulse,
    SunsetEmber,
    MinimalMono
}

public enum WheelAnimationStyle
{
    Snappy,
    Smooth,
    Bouncy
}

public sealed class AppSettings
{
    /// <summary>Virtual-key code for the trigger key (default: Space = 0x20).</summary>
    public int TriggerVirtualKey { get; set; } = 0x20; // VK_SPACE

    public string TriggerKeyName { get; set; } = "Space";

    [JsonConverter(typeof(JsonStringEnumConverter))]
    public TriggerMode TriggerMode { get; set; } = TriggerMode.TapThenHold;

    /// <summary>Max milliseconds between initial tap and the hold press in TapThenHold mode.</summary>
    public int TapWindowMs { get; set; } = 500;

    /// <summary>Milliseconds the trigger key must be held before opening the radial wheel.</summary>
    public int HoldDelayMs { get; set; } = 130;

    /// <summary>Enable opening the wheel by tapping the trigger key while dragging files.</summary>
    public bool EnableDragTrigger { get; set; } = true;

    /// <summary>Fallback global hotkey modifiers (MOD_CONTROL=2 | MOD_ALT=1 => 3).</summary>
    public uint FallbackHotkeyModifiers { get; set; } = 0x0003; // Ctrl + Alt

    /// <summary>Fallback global hotkey virtual key (default: Space = 0x20).</summary>
    public uint FallbackHotkeyVirtualKey { get; set; } = 0x20; // Space

    public string FallbackHotkeyDisplay { get; set; } = "Ctrl+Alt+Space";

    public bool StartWithWindows { get; set; } = false;

    [JsonConverter(typeof(JsonStringEnumConverter))]
    public OutputLocationMode OutputMode { get; set; } = OutputLocationMode.NextToOriginal;

    public string CustomOutputFolder { get; set; } = string.Empty;

    [JsonConverter(typeof(JsonStringEnumConverter))]
    public ThemeMode Theme { get; set; } = ThemeMode.Dark;

    [JsonConverter(typeof(JsonStringEnumConverter))]
    public WheelDesignStyle WheelDesign { get; set; } = WheelDesignStyle.NeonOrbit;

    [JsonConverter(typeof(JsonStringEnumConverter))]
    public WheelAnimationStyle WheelAnimation { get; set; } = WheelAnimationStyle.Smooth;

    /// <summary>Visual scale multiplier for the radial wheel (see WheelSize: 0.90 to 1.25).</summary>
    public double WheelScale { get; set; } = 1.0;

    public int MaxConcurrentJobs { get; set; } = 2;

    public bool SmartOrderingEnabled { get; set; } = true;
    public bool ShowHoverPreview { get; set; } = true;
    public bool ShowToasts { get; set; } = true;

    public HashSet<string> DisabledActionIds { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Optional user overrides for backend executable paths (ffmpeg, ffprobe, 7z, magick, gs).</summary>
    public Dictionary<string, string> BackendPaths { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Default target sizes in MB offered for video target-size compression.</summary>
    public List<int> TargetSizePresetsMb { get; set; } = new() { 8, 25, 100 };
}

public sealed class SettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    private readonly string _path;

    public SettingsStore(string? path = null)
    {
        _path = path ?? SliceRingPaths.SettingsFilePath;
    }

    public AppSettings Load()
    {
        try
        {
            if (!File.Exists(_path))
            {
                var defaults = new AppSettings();
                Save(defaults);
                return defaults;
            }

            var json = File.ReadAllText(_path);
            var settings = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions) ?? new AppSettings();
            // System.Text.Json deserializes collections with default (case-sensitive) comparers; restore OrdinalIgnoreCase.
            settings.DisabledActionIds = new HashSet<string>(
                settings.DisabledActionIds ?? Enumerable.Empty<string>(),
                StringComparer.OrdinalIgnoreCase);
            settings.BackendPaths = new Dictionary<string, string>(
                settings.BackendPaths ?? new Dictionary<string, string>(),
                StringComparer.OrdinalIgnoreCase);
            return settings;
        }
        catch (Exception ex)
        {
            AppLogger.Instance.Warn($"Failed to load settings from {_path}, using defaults: {ex.Message}");
            return new AppSettings();
        }
    }

    public void Save(AppSettings settings)
    {
        try
        {
            var dir = Path.GetDirectoryName(_path);
            if (!string.IsNullOrEmpty(dir))
                Directory.CreateDirectory(dir);

            var json = JsonSerializer.Serialize(settings, JsonOptions);
            File.WriteAllText(_path, json);
        }
        catch (Exception ex)
        {
            AppLogger.Instance.Error($"Failed to save settings to {_path}", ex);
        }
    }
}
