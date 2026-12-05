using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SliceRing.Core.Configuration;
using SliceRing.Core.Registry;

namespace SliceRing.Core.Execution;

/// <summary>
/// Locates bundled or system-installed CLI backends (ffmpeg, ffprobe, 7z, magick, gs)
/// with clear diagnostic messages when an optional backend is missing.
/// </summary>
public sealed class BackendLocator
{
    private readonly AppSettings _settings;

    public BackendLocator(AppSettings settings)
    {
        _settings = settings;
    }

    public string? Resolve(string backendName)
    {
        string key = backendName.Trim().ToLowerInvariant();

        // 1. User settings override
        if (_settings.BackendPaths.TryGetValue(key, out var configured) &&
            !string.IsNullOrWhiteSpace(configured) &&
            File.Exists(configured))
        {
            return configured;
        }

        var exeNames = GetCandidateExeNames(key);

        // 2. Bundled backends folder beside SliceRing.exe
        if (Directory.Exists(SliceRingPaths.BundledBackendsDir))
        {
            foreach (var exe in exeNames)
            {
                var direct = Path.Combine(SliceRingPaths.BundledBackendsDir, exe);
                if (File.Exists(direct)) return direct;

                var nested = Directory.GetFiles(SliceRingPaths.BundledBackendsDir, exe, SearchOption.AllDirectories).FirstOrDefault();
                if (nested != null) return nested;
            }
        }

        // 3. System PATH
        var pathEnv = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
        foreach (var dir in pathEnv.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            foreach (var exe in exeNames)
            {
                try
                {
                    var candidate = Path.Combine(dir.Trim(), exe);
                    if (File.Exists(candidate)) return candidate;
                }
                catch { }
            }
        }

        // 4. Common Windows install directories
        foreach (var candidate in GetWellKnownLocations(key))
        {
            if (File.Exists(candidate)) return candidate;
        }

        return null;
    }

    public Dictionary<string, string?> GetAllStatuses() => new(StringComparer.OrdinalIgnoreCase)
    {
        ["ffmpeg"] = Resolve("ffmpeg"),
        ["ffprobe"] = Resolve("ffprobe"),
        ["7z"] = Resolve("7z"),
        ["magick"] = Resolve("magick"),
        ["gs"] = Resolve("gs")
    };

    /// <summary>
    /// Returns the actual external backend an action requires at runtime.
    /// Built-in workflow actions that invoke FFmpeg under the hood map to "ffmpeg"
    /// so UI badges, dimming, and unlock counts stay accurate.
    /// </summary>
    public static string GetEffectiveBackend(ActionDefinition action)
    {
        if (action.Backend.Equals("builtin", StringComparison.OrdinalIgnoreCase))
        {
            return action.Id.ToLowerInvariant() switch
            {
                "audio_split_silence" or "audio_concat" or "video_concat" or "media_mux_av" => "ffmpeg",
                _ => "builtin"
            };
        }
        return action.Backend;
    }

    /// <summary>True when the backend an action needs is available (builtin/script actions always are).</summary>
    public bool IsBackendReady(string backendName)
    {
        string key = backendName.Trim().ToLowerInvariant();
        if (key is "builtin" or "script") return true;
        return Resolve(key) != null;
    }

    public bool IsActionBackendReady(ActionDefinition action) =>
        IsBackendReady(GetEffectiveBackend(action));

    /// <summary>
    /// Returns a short "needs X" hint when the action's backend is missing, otherwise null.
    /// Shown on the wheel (dimmed slice + tooltip) so users learn about it before running.
    /// </summary>
    public string? GetMissingBackendHint(string backendName)
    {
        if (IsBackendReady(backendName)) return null;
        var info = BackendInfo.Find(backendName);
        return info == null
            ? $"Needs '{backendName}' — not found"
            : $"Needs {info.DisplayName} — not installed (see Output & Backends)";
    }

    public string? GetMissingBackendHint(ActionDefinition action) =>
        GetMissingBackendHint(GetEffectiveBackend(action));

    public static string GetMissingBackendHelp(string backendName)
    {
        var info = BackendInfo.Find(backendName);
        if (info == null) return $"Backend '{backendName}' was not found.";

        string how = info.InstallCommand != null
            ? $"Install it with:  {info.InstallCommand}"
            : $"Download it from {info.HomepageUrl}";

        return $"{info.DisplayName} ({info.ExeName}) was not found. {how}  — or place {info.ExeName} in the SliceRing\\backends folder, " +
               "or set its path in Settings → Output & Backends.";
    }

    private static string[] GetCandidateExeNames(string key) => key switch
    {
        "ffmpeg" => new[] { "ffmpeg.exe" },
        "ffprobe" => new[] { "ffprobe.exe" },
        "7z" => new[] { "7z.exe", "7za.exe" },
        "magick" => new[] { "magick.exe" },
        "gs" => new[] { "gswin64c.exe", "gswin32c.exe", "gs.exe" },
        _ => new[] { key.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? key : key + ".exe" }
    };

    private static IEnumerable<string> GetWellKnownLocations(string key)
    {
        switch (key)
        {
            case "ffmpeg":
                yield return @"C:\ffmpeg\bin\ffmpeg.exe";
                yield return @"C:\Program Files\ffmpeg\bin\ffmpeg.exe";
                break;
            case "ffprobe":
                yield return @"C:\ffmpeg\bin\ffprobe.exe";
                yield return @"C:\Program Files\ffmpeg\bin\ffprobe.exe";
                break;
            case "7z":
                yield return @"C:\Program Files\7-Zip\7z.exe";
                yield return @"C:\Program Files (x86)\7-Zip\7z.exe";
                break;
            case "magick":
                if (Directory.Exists(@"C:\Program Files"))
                {
                    foreach (var d in Directory.GetDirectories(@"C:\Program Files", "ImageMagick*"))
                        yield return Path.Combine(d, "magick.exe");
                }
                break;
            case "gs":
                if (Directory.Exists(@"C:\Program Files\gs"))
                {
                    foreach (var d in Directory.GetDirectories(@"C:\Program Files\gs"))
                        yield return Path.Combine(d, "bin", "gswin64c.exe");
                }
                break;
        }
    }
}
