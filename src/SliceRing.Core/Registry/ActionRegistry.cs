using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using SliceRing.Core.Configuration;
using SliceRing.Core.Logging;

namespace SliceRing.Core.Registry;

/// <summary>
/// Loads, validates, merges, and filters actions from the default JSON registry,
/// user overrides, and drop-in JSON plugins in %APPDATA%\SliceRing\plugins\.
/// Invalid entries are logged as warnings and skipped without breaking valid actions.
/// </summary>
public sealed class ActionRegistry
{
    private static readonly HashSet<string> ValidBackends = new(StringComparer.OrdinalIgnoreCase)
    {
        "ffmpeg", "7z", "magick", "gs", "builtin", "script"
    };

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    private readonly List<ActionDefinition> _actions = new();
    private readonly List<string> _warnings = new();

    public IReadOnlyList<ActionDefinition> AllActions => _actions;
    public IReadOnlyList<string> LoadWarnings => _warnings;

    public RegistryLoadResult LoadFromDefaultLocations()
    {
        var files = new List<string>();
        if (File.Exists(SliceRingPaths.DefaultActionsFilePath))
        {
            files.Add(SliceRingPaths.DefaultActionsFilePath);
        }
        else
        {
            // Single-file .exe fallback: materialize embedded default actions into %APPDATA%\SliceRing\actions.default.json
            var fallbackDefault = Path.Combine(SliceRingPaths.AppDataDir, "actions.default.json");
            if (TryExtractEmbeddedDefaultActions(fallbackDefault))
                files.Add(fallbackDefault);
        }

        if (File.Exists(SliceRingPaths.UserActionsFilePath))
            files.Add(SliceRingPaths.UserActionsFilePath);

        if (Directory.Exists(SliceRingPaths.PluginsDir))
        {
            files.AddRange(Directory.GetFiles(SliceRingPaths.PluginsDir, "*.json", SearchOption.TopDirectoryOnly)
                .OrderBy(f => f, StringComparer.OrdinalIgnoreCase));
        }

        return LoadFromFiles(files);
    }

    private static bool TryExtractEmbeddedDefaultActions(string targetPath)
    {
        try
        {
            using var stream = typeof(ActionRegistry).Assembly.GetManifestResourceStream("SliceRing.Core.actions.default.json");
            if (stream == null) return false;

            var dir = Path.GetDirectoryName(targetPath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

            using var fs = File.Create(targetPath);
            stream.CopyTo(fs);
            return true;
        }
        catch
        {
            return false;
        }
    }

    public RegistryLoadResult LoadFromFiles(IEnumerable<string> jsonPaths)
    {
        _actions.Clear();
        _warnings.Clear();
        var byId = new Dictionary<string, ActionDefinition>(StringComparer.OrdinalIgnoreCase);

        foreach (var path in jsonPaths)
        {
            if (!File.Exists(path))
            {
                AddWarning($"Registry file not found: {path}");
                continue;
            }

            try
            {
                var json = File.ReadAllText(path);
                ParseAndMerge(json, path, byId);
            }
            catch (Exception ex)
            {
                AddWarning($"Failed to parse registry file '{Path.GetFileName(path)}': {ex.Message}");
            }
        }

        _actions.AddRange(byId.Values);

        var result = new RegistryLoadResult();
        result.Actions.AddRange(_actions);
        result.Warnings.AddRange(_warnings);
        return result;
    }

    public RegistryLoadResult LoadFromJson(string json, string sourceName = "inline")
    {
        _actions.Clear();
        _warnings.Clear();
        var byId = new Dictionary<string, ActionDefinition>(StringComparer.OrdinalIgnoreCase);

        try
        {
            ParseAndMerge(json, sourceName, byId);
        }
        catch (Exception ex)
        {
            AddWarning($"Failed to parse JSON '{sourceName}': {ex.Message}");
        }

        _actions.AddRange(byId.Values);
        var result = new RegistryLoadResult();
        result.Actions.AddRange(_actions);
        result.Warnings.AddRange(_warnings);
        return result;
    }

    private void ParseAndMerge(string json, string sourceName, Dictionary<string, ActionDefinition> byId)
    {
        // Support either { "actions": [...] } OR a single ActionDefinition plugin JSON
        using var doc = JsonDocument.Parse(json, new JsonDocumentOptions
        {
            CommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true
        });

        List<ActionDefinition>? candidates = null;

        if (doc.RootElement.ValueKind == JsonValueKind.Object &&
            doc.RootElement.TryGetProperty("actions", out var actionsElem) &&
            actionsElem.ValueKind == JsonValueKind.Array)
        {
            candidates = new List<ActionDefinition>();
            int idx = 0;
            foreach (var elem in actionsElem.EnumerateArray())
            {
                try
                {
                    var item = elem.Deserialize<ActionDefinition>(JsonOptions);
                    if (item != null) candidates.Add(item);
                }
                catch (Exception ex)
                {
                    AddWarning($"[{Path.GetFileName(sourceName)}] Skipping malformed action at index {idx}: {ex.Message}");
                }
                idx++;
            }
        }
        else if (doc.RootElement.ValueKind == JsonValueKind.Object &&
                 doc.RootElement.TryGetProperty("id", out _))
        {
            var single = doc.RootElement.Deserialize<ActionDefinition>(JsonOptions);
            if (single != null)
                candidates = new List<ActionDefinition> { single };
        }
        else if (doc.RootElement.ValueKind == JsonValueKind.Array)
        {
            candidates = new List<ActionDefinition>();
            int idx = 0;
            foreach (var elem in doc.RootElement.EnumerateArray())
            {
                try
                {
                    var item = elem.Deserialize<ActionDefinition>(JsonOptions);
                    if (item != null) candidates.Add(item);
                }
                catch (Exception ex)
                {
                    AddWarning($"[{Path.GetFileName(sourceName)}] Skipping malformed action at index {idx}: {ex.Message}");
                }
                idx++;
            }
        }
        else
        {
            AddWarning($"[{Path.GetFileName(sourceName)}] Unrecognized JSON structure (expected 'actions' array or single action object).");
            return;
        }

        if (candidates == null) return;

        foreach (var action in candidates)
        {
            if (!ValidateAction(action, sourceName, out string reason))
            {
                AddWarning($"[{Path.GetFileName(sourceName)}] Ignored invalid action '{action.Id}': {reason}");
                continue;
            }

            // Normalize extensions
            action.Extensions = action.Extensions
                .Select(e => e.Trim().TrimStart('.').ToLowerInvariant())
                .Where(e => !string.IsNullOrEmpty(e))
                .Distinct()
                .ToList();
            action.SourceFile = sourceName;

            byId[action.Id] = action; // Later files (user/plugins) can cleanly override by ID
        }
    }

    public static bool ValidateAction(ActionDefinition action, string sourceName, out string error)
    {
        if (string.IsNullOrWhiteSpace(action.Id))
        {
            error = "Missing required 'id'.";
            return false;
        }

        if (string.IsNullOrWhiteSpace(action.Label))
        {
            error = "Missing required 'label'.";
            return false;
        }

        if (action.Extensions == null || action.Extensions.Count == 0)
        {
            error = "Must specify at least one file extension (or '*' / 'folder').";
            return false;
        }

        if (string.IsNullOrWhiteSpace(action.Backend) || !ValidBackends.Contains(action.Backend))
        {
            error = $"Unsupported backend '{action.Backend}'. Expected one of: {string.Join(", ", ValidBackends)}.";
            return false;
        }

        bool hasDirectCommand = (action.Args != null && action.Args.Count > 0) ||
                                !string.IsNullOrWhiteSpace(action.CommandTemplate) ||
                                action.Backend.Equals("builtin", StringComparison.OrdinalIgnoreCase);

        bool hasSubOptions = action.SubOptions != null && action.SubOptions.Count > 0;

        if (!hasDirectCommand && !hasSubOptions)
        {
            error = "Action must define 'args', 'commandTemplate', or at least one 'subOptions' entry.";
            return false;
        }

        if (hasSubOptions)
        {
            foreach (var sub in action.SubOptions!)
            {
                if (string.IsNullOrWhiteSpace(sub.Id) || string.IsNullOrWhiteSpace(sub.Label))
                {
                    error = "Every subOption must have non-empty 'id' and 'label'.";
                    return false;
                }
            }
        }

        error = string.Empty;
        return true;
    }

    /// <summary>
    /// Returns all enabled actions that apply to EVERY selected file/folder.
    /// Specific actions (matching the file's extension) are placed ahead of generic '*' actions.
    /// </summary>
    private static readonly HashSet<string> VideoTokens = new(StringComparer.OrdinalIgnoreCase)
    {
        "mp4", "mov", "mkv", "avi", "webm"
    };

    private static readonly HashSet<string> AudioTokens = new(StringComparer.OrdinalIgnoreCase)
    {
        "mp3", "wav", "flac", "m4a", "ogg", "aac"
    };

    public List<ActionDefinition> GetActionsForFiles(
        IReadOnlyList<string> filePaths,
        ISet<string>? disabledActionIds = null)
    {
        if (filePaths.Count == 0)
            return new List<ActionDefinition>();

        var itemTokens = filePaths.Select(GetFileMatchToken).ToList();
        bool hasVideo = itemTokens.Any(t => VideoTokens.Contains(t));
        bool hasAudio = itemTokens.Any(t => AudioTokens.Contains(t));

        var specific = new List<ActionDefinition>();
        var generic = new List<ActionDefinition>();

        foreach (var action in _actions)
        {
            if (disabledActionIds != null && disabledActionIds.Contains(action.Id))
                continue;

            if (filePaths.Count < Math.Max(1, action.MinInputs))
                continue;

            if (action.RequiresMixedAudioVideo && (!hasVideo || !hasAudio))
                continue;

            bool matchesAll = itemTokens.All(tok => MatchesToken(action.Extensions, tok));
            if (!matchesAll)
                continue;

            bool isGeneric = action.Extensions.Contains("*");
            if (isGeneric)
                generic.Add(action);
            else
                specific.Add(action);
        }

        specific.AddRange(generic);
        return specific;
    }

    public ActionDefinition? FindById(string id) =>
        _actions.FirstOrDefault(a => a.Id.Equals(id, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Applies user-configured <see cref="AppSettings.TargetSizePresetsMb"/> to the built-in
    /// <c>video_target_size</c> action so custom MB limits in settings.json work live.
    /// </summary>
    public void ApplyTargetSizePresets(IReadOnlyList<int>? presetsMb)
    {
        if (presetsMb == null || presetsMb.Count == 0) return;

        var valid = presetsMb.Where(mb => mb is > 0 and <= 10000).Distinct().ToList();
        if (valid.Count == 0) return;

        var targetAction = FindById("video_target_size");
        if (targetAction == null || targetAction.SubOptions.Count == 0) return;

        var templateArgs = targetAction.SubOptions[0].Args.ToList();
        if (templateArgs.Count == 0) return;

        var existingByMb = targetAction.SubOptions
            .Where(o => o.TargetSizeMb.HasValue)
            .ToDictionary(o => (int)Math.Round(o.TargetSizeMb!.Value));

        var rebuilt = new List<ActionOption>(valid.Count);
        foreach (int mb in valid)
        {
            if (existingByMb.TryGetValue(mb, out var existing))
            {
                rebuilt.Add(existing);
            }
            else
            {
                rebuilt.Add(new ActionOption
                {
                    Id = $"{mb}mb",
                    Label = $"{mb} MB",
                    Description = $"Fit under {mb} MB (custom preset)",
                    OutputSuffix = $"_{mb}mb",
                    OutputExtension = ".mp4",
                    TargetSizeMb = mb,
                    Args = new List<string>(templateArgs)
                });
            }
        }

        targetAction.SubOptions = rebuilt;
    }

    private static string GetFileMatchToken(string path)
    {
        if (Directory.Exists(path))
            return "folder";

        var ext = Path.GetExtension(path).TrimStart('.').ToLowerInvariant();
        return string.IsNullOrEmpty(ext) ? "file" : ext;
    }

    private static bool MatchesToken(List<string> allowed, string token)
    {
        if (allowed.Contains("*")) return true;
        return allowed.Contains(token);
    }

    private void AddWarning(string msg)
    {
        _warnings.Add(msg);
        AppLogger.Instance.Warn(msg);
    }
}
