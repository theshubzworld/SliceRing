using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using SliceRing.Core.Configuration;
using SliceRing.Core.Registry;

namespace SliceRing.Core.Features;

/// <summary>
/// Learns which actions the user invokes most for each file extension
/// and orders radial wheel slices so top actions sit in the easiest positions (12 o'clock & top-right).
/// </summary>
public sealed class SmartOrderEngine
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    private readonly string _path;
    private readonly object _lock = new();

    // extension -> (actionId -> usageCount)
    private Dictionary<string, Dictionary<string, int>> _usage = new(StringComparer.OrdinalIgnoreCase);

    public SmartOrderEngine(string? path = null)
    {
        _path = path ?? SliceRingPaths.UsageFilePath;
        Load();
    }

    public void RecordUsage(IReadOnlyList<string> filePaths, string actionId)
    {
        if (string.IsNullOrWhiteSpace(actionId) || filePaths.Count == 0) return;

        var key = GetExtensionKey(filePaths);
        lock (_lock)
        {
            if (!_usage.TryGetValue(key, out var map))
            {
                map = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                _usage[key] = map;
            }

            map[actionId] = map.TryGetValue(actionId, out int count) ? count + 1 : 1;
            Save();
        }
    }

    public int GetUsageCount(string extKey, string actionId)
    {
        lock (_lock)
        {
            return _usage.TryGetValue(extKey, out var map) && map.TryGetValue(actionId, out int count)
                ? count
                : 0;
        }
    }

    public List<ActionDefinition> OrderActions(IReadOnlyList<string> filePaths, IReadOnlyList<ActionDefinition> actions, bool enabled)
    {
        if (!enabled || actions.Count <= 1 || filePaths.Count == 0)
            return actions.ToList();

        var key = GetExtensionKey(filePaths);
        lock (_lock)
        {
            if (!_usage.TryGetValue(key, out var map) || map.Count == 0)
                return actions.ToList();

            // Preserve relative default order for ties, bubble frequently-used actions to index 0, 1, 2...
            return actions
                .Select((action, index) => (Action: action, Index: index, Score: map.TryGetValue(action.Id, out int c) ? c : 0))
                .OrderByDescending(x => x.Score)
                .ThenBy(x => x.Index)
                .Select(x => x.Action)
                .ToList();
        }
    }

    public static string GetExtensionKey(IReadOnlyList<string> filePaths)
    {
        var first = filePaths[0];
        if (Directory.Exists(first)) return "folder";
        var ext = Path.GetExtension(first).TrimStart('.').ToLowerInvariant();
        return string.IsNullOrEmpty(ext) ? "file" : ext;
    }

    private void Load()
    {
        try
        {
            if (!File.Exists(_path)) return;
            var json = File.ReadAllText(_path);
            var loaded = JsonSerializer.Deserialize<Dictionary<string, Dictionary<string, int>>>(json);
            if (loaded != null)
            {
                _usage = new Dictionary<string, Dictionary<string, int>>(StringComparer.OrdinalIgnoreCase);
                foreach (var kv in loaded)
                    _usage[kv.Key] = new Dictionary<string, int>(kv.Value, StringComparer.OrdinalIgnoreCase);
            }
        }
        catch { _usage = new(StringComparer.OrdinalIgnoreCase); }
    }

    private void Save()
    {
        try
        {
            var dir = Path.GetDirectoryName(_path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(_path, JsonSerializer.Serialize(_usage, JsonOptions));
        }
        catch { }
    }
}
