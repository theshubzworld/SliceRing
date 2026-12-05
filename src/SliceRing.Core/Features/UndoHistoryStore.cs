using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using SliceRing.Core.Configuration;
using SliceRing.Core.Logging;

namespace SliceRing.Core.Features;

public sealed class UndoRecord
{
    public string BatchId { get; set; } = string.Empty;
    public string ActionLabel { get; set; } = string.Empty;
    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
    public List<string> CreatedPaths { get; set; } = new();
    public bool Deleted { get; set; }
}

/// <summary>
/// Tracks output files explicitly created by SliceRing so the user can safely click
/// "Delete last result" without any risk of ever touching original files.
/// </summary>
public sealed class UndoHistoryStore
{
    private const int MaxRecords = 50;
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    private readonly string _path;
    private readonly object _lock = new();
    private List<UndoRecord> _records = new();

    public UndoHistoryStore(string? path = null)
    {
        _path = path ?? SliceRingPaths.UndoHistoryFilePath;
        Load();
    }

    public void RecordOutputs(string batchId, string actionLabel, IEnumerable<string> createdPaths)
    {
        var paths = createdPaths.Where(p => !string.IsNullOrWhiteSpace(p)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (paths.Count == 0) return;

        lock (_lock)
        {
            _records.Insert(0, new UndoRecord
            {
                BatchId = batchId,
                ActionLabel = actionLabel,
                CreatedUtc = DateTime.UtcNow,
                CreatedPaths = paths,
                Deleted = false
            });

            if (_records.Count > MaxRecords)
                _records = _records.Take(MaxRecords).ToList();

            Save();
        }
    }

    public UndoRecord? GetRecord(string batchId)
    {
        lock (_lock)
        {
            return _records.FirstOrDefault(r => r.BatchId == batchId && !r.Deleted);
        }
    }

    public UndoRecord? GetLatest()
    {
        lock (_lock)
        {
            return _records.FirstOrDefault(r => !r.Deleted);
        }
    }

    public (int DeletedCount, string? Error) DeleteBatchOutputs(string batchId)
    {
        lock (_lock)
        {
            var rec = _records.FirstOrDefault(r => r.BatchId == batchId);
            if (rec == null || rec.Deleted)
                return (0, "No recent SliceRing output found to delete.");

            int count = 0;
            try
            {
                foreach (var p in rec.CreatedPaths)
                {
                    if (File.Exists(p))
                    {
                        File.Delete(p);
                        count++;
                    }
                    else if (Directory.Exists(p))
                    {
                        if (IsProtectedDirectory(p))
                        {
                            AppLogger.Instance.Warn($"Undo refused to delete protected directory: {p}");
                            continue;
                        }
                        Directory.Delete(p, recursive: true);
                        count++;
                    }
                }

                rec.Deleted = true;
                Save();
                AppLogger.Instance.Info($"Undo deleted {count} SliceRing output(s) for batch {batchId}.");
                return (count, null);
            }
            catch (Exception ex)
            {
                AppLogger.Instance.Error($"Undo failed for batch {batchId}", ex);
                return (count, $"Could not delete output: {ex.Message}");
            }
        }
    }

    public static bool IsProtectedDirectory(string dirPath)
    {
        try
        {
            string full = Path.GetFullPath(dirPath).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string root = (Path.GetPathRoot(full) ?? string.Empty).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (string.Equals(full, root, StringComparison.OrdinalIgnoreCase))
                return true;

            var protectedFolders = new[]
            {
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),
                Environment.GetFolderPath(Environment.SpecialFolder.MyVideos),
                Environment.GetFolderPath(Environment.SpecialFolder.MyMusic),
                Environment.GetFolderPath(Environment.SpecialFolder.Windows),
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads")
            };

            foreach (var pf in protectedFolders)
            {
                if (string.IsNullOrWhiteSpace(pf)) continue;
                string norm = Path.GetFullPath(pf).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                if (string.Equals(full, norm, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
        }
        catch { }

        return false;
    }

    private void Load()
    {
        try
        {
            if (!File.Exists(_path)) return;
            var json = File.ReadAllText(_path);
            _records = JsonSerializer.Deserialize<List<UndoRecord>>(json) ?? new();
        }
        catch { _records = new(); }
    }

    private void Save()
    {
        try
        {
            var dir = Path.GetDirectoryName(_path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(_path, JsonSerializer.Serialize(_records, JsonOptions));
        }
        catch { }
    }
}
