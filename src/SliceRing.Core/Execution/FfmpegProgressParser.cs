using System;
using System.Globalization;
using System.Text.RegularExpressions;

namespace SliceRing.Core.Execution;

/// <summary>
/// Parses FFmpeg stderr progress lines (time=HH:MM:SS.ff) into normalized 0..100% progress.
/// </summary>
public static partial class FfmpegProgressParser
{
    [GeneratedRegex(@"time=(\d{2}):(\d{2}):(\d{2}(?:\.\d+)?)", RegexOptions.Compiled)]
    private static partial Regex TimeRegex();

    [GeneratedRegex(@"Duration:\s*(\d{2}):(\d{2}):(\d{2}(?:\.\d+)?)", RegexOptions.Compiled)]
    private static partial Regex DurationRegex();

    public static bool TryParseTimeSeconds(string stderrLine, out double seconds)
    {
        seconds = 0;
        if (string.IsNullOrEmpty(stderrLine)) return false;

        var m = TimeRegex().Match(stderrLine);
        if (!m.Success) return false;

        return ParseHms(m, out seconds);
    }

    public static bool TryParseDurationSeconds(string stderrLine, out double seconds)
    {
        seconds = 0;
        if (string.IsNullOrEmpty(stderrLine)) return false;

        var m = DurationRegex().Match(stderrLine);
        if (!m.Success) return false;

        return ParseHms(m, out seconds);
    }

    public static double ComputePercent(double currentSeconds, double totalSeconds)
    {
        if (totalSeconds <= 0) return 0;
        return Math.Clamp((currentSeconds / totalSeconds) * 100.0, 0.0, 99.5);
    }

    private static bool ParseHms(Match m, out double seconds)
    {
        seconds = 0;
        if (int.TryParse(m.Groups[1].Value, out int h) &&
            int.TryParse(m.Groups[2].Value, out int min) &&
            double.TryParse(m.Groups[3].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double sec))
        {
            seconds = (h * 3600.0) + (min * 60.0) + sec;
            return true;
        }
        return false;
    }
}
