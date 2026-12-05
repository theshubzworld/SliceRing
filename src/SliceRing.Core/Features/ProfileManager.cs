using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using SliceRing.Core.Configuration;
using SliceRing.Core.Registry;

namespace SliceRing.Core.Features;

public sealed class WheelProfile
{
    public string Name { get; set; } = string.Empty;
    /// <summary>Folder name or path substring match (e.g. "Downloads", "C:\Projects\Media").</summary>
    public string? FolderContains { get; set; }
    /// <summary>Foreground process name match (e.g. "explorer", "TOTALCMD64").</summary>
    public string? ProcessName { get; set; }
    /// <summary>Action IDs to pin at the front of the wheel when this profile matches.</summary>
    public List<string> PinnedActionIds { get; set; } = new();
    /// <summary>Action IDs to hide when this profile matches.</summary>
    public List<string> HiddenActionIds { get; set; } = new();
}

/// <summary>
/// Resolves per-folder or per-app wheel profiles from %APPDATA%\SliceRing\profiles.json.
/// Ships with a sensible default "Downloads" profile out of the box.
/// </summary>
public sealed class ProfileManager
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    private readonly string _path;
    private List<WheelProfile> _profiles = new();

    public IReadOnlyList<WheelProfile> Profiles => _profiles;

    public ProfileManager(string? path = null)
    {
        _path = path ?? SliceRingPaths.ProfilesFilePath;
        Load();
    }

    public void Reload() => Load();

    public void EnsureFileExists()
    {
        if (!File.Exists(_path))
            Save(_profiles.Count > 0 ? _profiles : CreateDefaultProfiles());
    }

    public WheelProfile? MatchProfile(string? activeFolderPath, string? foregroundProcessName)
    {
        foreach (var p in _profiles)
        {
            bool folderMatch = !string.IsNullOrWhiteSpace(p.FolderContains) &&
                               !string.IsNullOrWhiteSpace(activeFolderPath) &&
                               activeFolderPath.Contains(p.FolderContains, StringComparison.OrdinalIgnoreCase);

            bool procMatch = !string.IsNullOrWhiteSpace(p.ProcessName) &&
                             !string.IsNullOrWhiteSpace(foregroundProcessName) &&
                             foregroundProcessName.Equals(p.ProcessName, StringComparison.OrdinalIgnoreCase);

            if (folderMatch || procMatch)
                return p;
        }
        return null;
    }

    public List<ActionDefinition> ApplyProfile(WheelProfile? profile, IReadOnlyList<ActionDefinition> actions)
    {
        if (profile == null) return actions.ToList();

        var hidden = new HashSet<string>(profile.HiddenActionIds, StringComparer.OrdinalIgnoreCase);
        var filtered = actions.Where(a => !hidden.Contains(a.Id)).ToList();

        if (profile.PinnedActionIds.Count == 0)
            return filtered;

        var pinnedRank = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < profile.PinnedActionIds.Count; i++)
            pinnedRank[profile.PinnedActionIds[i]] = i;

        return filtered
            .Select((a, idx) => (Action: a, Index: idx, Rank: pinnedRank.TryGetValue(a.Id, out int r) ? r : int.MaxValue))
            .OrderBy(x => x.Rank)
            .ThenBy(x => x.Index)
            .Select(x => x.Action)
            .ToList();
    }

    public void Save(List<WheelProfile> profiles)
    {
        _profiles = profiles;
        try
        {
            var dir = Path.GetDirectoryName(_path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(_path, JsonSerializer.Serialize(_profiles, JsonOptions));
        }
        catch { }
    }

    private void Load()
    {
        try
        {
            if (!File.Exists(_path))
            {
                _profiles = CreateDefaultProfiles();
                Save(_profiles);
                return;
            }

            var json = File.ReadAllText(_path);
            _profiles = JsonSerializer.Deserialize<List<WheelProfile>>(json, JsonOptions) ?? new();
        }
        catch
        {
            _profiles = CreateDefaultProfiles();
        }
    }

    private static List<WheelProfile> CreateDefaultProfiles() => new()
    {
        new WheelProfile
        {
            Name = "Downloads",
            FolderContains = "Downloads",
            PinnedActionIds = new List<string>
            {
                "archive_extract_folder",
                "video_target_size",
                "video_compress",
                "image_compress",
                "pdf_compress"
            }
        }
    };
}
