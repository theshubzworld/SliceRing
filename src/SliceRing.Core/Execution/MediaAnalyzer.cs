using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using SliceRing.Core.Registry;

namespace SliceRing.Core.Execution;

public sealed class MediaInfo
{
    public double DurationSeconds { get; init; }
    public long FileSizeBytes { get; init; }
}

/// <summary>
/// Probes media duration via ffprobe (cached & timed-out so huge files never stall the UI),
/// calculates exact video bitrates for target-size compression, and produces hover size estimates.
/// </summary>
public sealed class MediaAnalyzer
{
    private readonly BackendLocator _locator;
    private readonly ConcurrentDictionary<string, MediaInfo> _cache = new(StringComparer.OrdinalIgnoreCase);

    public MediaAnalyzer(BackendLocator locator)
    {
        _locator = locator;
    }

    public MediaInfo Probe(string filePath, int timeoutMs = 2500)
    {
        long size = File.Exists(filePath) ? new FileInfo(filePath).Length : 0;
        string cacheKey = $"{filePath}|{size}";
        if (_cache.TryGetValue(cacheKey, out var cached))
            return cached;

        double duration = 0;
        var ffprobe = _locator.Resolve("ffprobe");
        if (ffprobe != null && File.Exists(filePath))
        {
            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = ffprobe,
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true
                };
                psi.ArgumentList.Add("-v");
                psi.ArgumentList.Add("error");
                psi.ArgumentList.Add("-show_entries");
                psi.ArgumentList.Add("format=duration");
                psi.ArgumentList.Add("-of");
                psi.ArgumentList.Add("default=noprint_wrappers=1:nokey=1");
                psi.ArgumentList.Add(filePath);

                using var proc = Process.Start(psi);
                if (proc != null)
                {
                    var output = proc.StandardOutput.ReadToEnd().Trim();
                    if (!proc.WaitForExit(timeoutMs))
                    {
                        try { proc.Kill(true); } catch { }
                    }
                    else if (double.TryParse(output, NumberStyles.Float, CultureInfo.InvariantCulture, out double d) && d > 0)
                    {
                        duration = d;
                    }
                }
            }
            catch { }
        }

        var info = new MediaInfo { DurationSeconds = duration, FileSizeBytes = size };
        _cache[cacheKey] = info;
        return info;
    }

    /// <summary>
    /// Computes the target video bitrate (in kbps) to fit within targetSizeMb given durationSeconds.
    /// Reserves 6% for container muxing overhead + audioBitrateKbps.
    /// </summary>
    public static int CalculateTargetVideoBitrateKbps(double targetSizeMb, double durationSeconds, int audioBitrateKbps = 96)
    {
        if (targetSizeMb <= 0) return 500;
        if (durationSeconds <= 0.5) return 1500;

        // Usable megabits (94% of target to leave headroom for MP4 container overhead)
        double totalKilobits = targetSizeMb * 8192.0 * 0.94;
        double totalBitrateKbps = totalKilobits / durationSeconds;
        double videoBitrate = totalBitrateKbps - audioBitrateKbps;

        return (int)Math.Clamp(Math.Floor(videoBitrate), 120, 25000);
    }

    public static string? EstimateOutputSizeText(IReadOnlyList<string> filePaths, ActionDefinition action, ActionOption? option = null)
    {
        double? targetMb = option?.TargetSizeMb ?? action.TargetSizeMb;
        if (targetMb.HasValue && targetMb.Value > 0)
            return $"Target ≤ {targetMb.Value:0.#} MB";

        double? ratio = option?.EstimatedSizeRatio ?? action.EstimatedSizeRatio;
        if (!ratio.HasValue || ratio.Value <= 0 || filePaths.Count == 0)
            return null;

        long totalBytes = 0;
        foreach (var p in filePaths)
        {
            if (File.Exists(p))
                totalBytes += new FileInfo(p).Length;
        }

        if (totalBytes <= 0) return null;

        long estBytes = (long)Math.Max(1024, totalBytes * ratio.Value);
        return $"Est. ~{FormatBytes(estBytes)}";
    }

    public static string FormatBytes(long bytes)
    {
        string[] units = { "B", "KB", "MB", "GB" };
        double val = bytes;
        int idx = 0;
        while (val >= 1024 && idx < units.Length - 1)
        {
            val /= 1024.0;
            idx++;
        }
        return idx == 0 ? $"{val:0} {units[idx]}" : $"{val:0.#} {units[idx]}";
    }
}
