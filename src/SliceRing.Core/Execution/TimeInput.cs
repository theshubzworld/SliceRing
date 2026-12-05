using System;
using System.Globalization;

namespace SliceRing.Core.Execution;

/// <summary>Parsing and formatting of user-typed clip times (used by the trim dialog).</summary>
public static class TimeInput
{
    /// <summary>
    /// Accepts seconds ("90", "12.5"), MM:SS ("1:30") and HH:MM:SS(.fff). Minutes and seconds must be below 60
    /// unless they are the leading part. <see cref="TimeSpan.TryParse(string?, out TimeSpan)"/> is deliberately
    /// not used: it reads "10" as ten days.
    /// </summary>
    public static bool TryParseSeconds(string? text, out double seconds)
    {
        seconds = 0;
        if (string.IsNullOrWhiteSpace(text)) return false;

        var parts = text.Trim().Split(':');
        if (parts.Length > 3) return false;

        double total = 0;
        for (int i = 0; i < parts.Length; i++)
        {
            if (!double.TryParse(parts[i], NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out double v) ||
                double.IsNaN(v) || double.IsInfinity(v) || v < 0)
                return false;
            if (i > 0 && v >= 60) return false;
            total = total * 60 + v;
        }

        seconds = total;
        return true;
    }

    /// <summary>"1:05" under an hour, "1:02:03" otherwise.</summary>
    public static string FormatClock(double seconds)
    {
        var ts = TimeSpan.FromSeconds(Math.Max(0, seconds));
        return ts.TotalHours >= 1 ? ts.ToString(@"h\:mm\:ss", CultureInfo.InvariantCulture) : ts.ToString(@"m\:ss", CultureInfo.InvariantCulture);
    }
}
