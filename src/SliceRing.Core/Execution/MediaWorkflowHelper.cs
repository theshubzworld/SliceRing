using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace SliceRing.Core.Execution;

public readonly record struct TimeRange(double StartSeconds, double EndSeconds)
{
    public double Duration => Math.Max(0, EndSeconds - StartSeconds);
}

public sealed class PartitionSettings
{
    public double ChunkDurationSeconds { get; init; }
    public double OverlapSeconds { get; init; }
}

/// <summary>
/// Pure, unit-testable math & parsing helpers for custom partitioning (with overlap),
/// silence-based vocal splitting, and natural file ordering for clip stitching.
/// </summary>
public static partial class MediaWorkflowHelper
{
    [GeneratedRegex(@"silence_start:\s*([0-9]+(?:\.[0-9]+)?)", RegexOptions.Compiled)]
    private static partial Regex SilenceStartRegex();

    [GeneratedRegex(@"silence_end:\s*([0-9]+(?:\.[0-9]+)?)", RegexOptions.Compiled)]
    private static partial Regex SilenceEndRegex();

    [GeneratedRegex(@"(\d+)", RegexOptions.Compiled)]
    private static partial Regex DigitsRegex();

    /// <summary>
    /// Computes exact segment ranges for partitioning a media file of totalDurationSeconds
    /// into chunks of chunkDurationSeconds with optional overlapSeconds.
    /// </summary>
    public static List<TimeRange> ComputePartitionRanges(
        double totalDurationSeconds,
        double chunkDurationSeconds,
        double overlapSeconds = 0.0)
    {
        var result = new List<TimeRange>();
        if (totalDurationSeconds <= 0.05 || chunkDurationSeconds <= 0.1)
            return result;

        double overlap = Math.Clamp(overlapSeconds, 0.0, chunkDurationSeconds * 0.75);
        double step = Math.Max(0.2, chunkDurationSeconds - overlap);

        double cursor = 0.0;
        while (cursor < totalDurationSeconds - 0.15)
        {
            double end = Math.Min(totalDurationSeconds, cursor + chunkDurationSeconds);
            if (end - cursor >= 0.2 || result.Count == 0)
                result.Add(new TimeRange(Math.Round(cursor, 3), Math.Round(end, 3)));

            if (end >= totalDurationSeconds - 0.05)
                break;

            cursor += step;
            if (result.Count >= 500)
                break;
        }

        return result;
    }

    /// <summary>
    /// Parses FFmpeg silencedetect stderr lines into non-silent vocal/phrase segment ranges,
    /// cutting at the midpoint of each detected silence pause.
    /// </summary>
    public static List<TimeRange> ParseSilencePhraseRanges(
        string stderrOutput,
        double totalDurationSeconds,
        double minSegmentSeconds = 0.8)
    {
        var cutPoints = new List<double>();
        if (!string.IsNullOrWhiteSpace(stderrOutput))
        {
            double? pendingStart = null;
            foreach (var line in stderrOutput.Split('\n'))
            {
                var ms = SilenceStartRegex().Match(line);
                if (ms.Success && double.TryParse(ms.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double s))
                {
                    pendingStart = s;
                    continue;
                }

                var me = SilenceEndRegex().Match(line);
                if (me.Success && double.TryParse(me.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double e))
                {
                    double cut = pendingStart.HasValue ? (pendingStart.Value + e) / 2.0 : e;
                    if (cut > 0.3 && (totalDurationSeconds <= 0 || cut < totalDurationSeconds - 0.3))
                        cutPoints.Add(Math.Round(cut, 3));
                    pendingStart = null;
                }
            }
        }

        var ranges = new List<TimeRange>();
        if (cutPoints.Count == 0 || totalDurationSeconds <= 0.2)
            return ranges;

        double prev = 0.0;
        foreach (var cut in cutPoints.OrderBy(c => c))
        {
            if (cut - prev >= minSegmentSeconds)
            {
                ranges.Add(new TimeRange(prev, cut));
                prev = cut;
            }
        }

        if (totalDurationSeconds - prev >= minSegmentSeconds)
            ranges.Add(new TimeRange(prev, Math.Round(totalDurationSeconds, 3)));

        return ranges;
    }

    /// <summary>
    /// Sorts file paths in natural human order (e.g. part_2 before part_10) for stitching clips.
    /// </summary>
    public static List<string> OrderPathsNaturally(IEnumerable<string> paths)
    {
        return paths
            .OrderBy(p => DigitsRegex().Replace(p, m => m.Value.PadLeft(10, '0')), StringComparer.OrdinalIgnoreCase)
            .ToList();
    }
}
