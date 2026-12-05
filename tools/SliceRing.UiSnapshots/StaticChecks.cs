using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows.Media;
using SliceRing.App.Themes;
using SliceRing.Core.Configuration;

namespace SliceRing.UiSnapshots;

/// <summary>Checks that don't need a rendered window: wheel palette contrast and a scan of the source tree.</summary>
public static class StaticChecks
{
    // ---------------------------------------------------------------- wheel palettes

    /// <summary>
    /// The wheel's text sits on slice shapes (not inside a background container), so its contrast is checked here for every theme.
    /// Slice fills are translucent, so each pair is tested over both a black and a white desktop and the worst ratio is used.
    /// </summary>
    public static void WheelPalettes(Report report)
    {
        report.Ran("wheel-palette-contrast");

        foreach (WheelDesignStyle style in Enum.GetValues<WheelDesignStyle>())
        {
            var p = WheelTheme.Resolve(style);
            string where = $"wheel theme '{p.DisplayName}'";

            // text (11 px labels, 10 px hub subtitle): 4.5:1
            Pair(report, where, "label on slice", p.PrimaryText, p.SliceFill, 4.5);
            Pair(report, where, "label on sub-slice", p.PrimaryText, p.SubSliceFill, 4.5);
            Pair(report, where, "label on active slice", p.HoverText, p.SliceHoverFill, 4.5);
            Pair(report, where, "label on active sub-slice", p.HoverText, p.SubSliceHoverFill, 4.5);
            Pair(report, where, "hub title on hub", p.PrimaryText, p.HubFill, 4.5);
            Pair(report, where, "hub subtitle (accent) on hub", p.AccentBrush, p.HubFill, 4.5);
            Pair(report, where, "tooltip text on tooltip", p.PrimaryText, p.TooltipBackground, 4.5);

            // graphics (glyphs, edges, category tabs): 3:1
            Pair(report, where, "active glyph (accent) on active slice", p.AccentBrush, p.SliceHoverFill, 3.0);
            Pair(report, where, "idle glyph on slice", p.PrimaryText, p.SliceFill, 3.0);
            Pair(report, where, "active edge (accent) on idle slice", p.AccentBrush, p.SliceFill, 3.0);
            foreach (var cat in new[] { "Video", "Image", "Audio", "PDF", "Archive" })
                Pair(report, where, $"{cat} tab on slice", p.CategoryBrush(cat), p.SliceFill, 3.0);
        }
    }

    private static void Pair(Report report, string where, string what, Brush fg, Brush bg, double need)
    {
        if (fg is not SolidColorBrush f || bg is not SolidColorBrush b) return;

        double worst = double.MaxValue;
        foreach (var desktop in new[] { Color.FromRgb(0, 0, 0), Color.FromRgb(255, 255, 255) })
        {
            var fill = Contrast.Over(b.Color, b.Color.A / 255.0, desktop);
            var ink = Contrast.Over(f.Color, f.Color.A / 255.0, fill);
            worst = Math.Min(worst, Contrast.Ratio(ink, fill));
        }
        if (worst < need)
            report.Add(Severity.Error, "wheel-palette-contrast", where, $"{what} is {worst:0.0}:1 (needs {need:0.0}:1).");
    }

    // ---------------------------------------------------------------- source scan

    private static readonly Regex KeyDef = new(@"x:Key=""([^""]+)""", RegexOptions.Compiled);
    internal static readonly Regex XamlRefPattern = new(@"\{(?:Static|Dynamic)Resource\s+([A-Za-z0-9_.]+)\s*\}", RegexOptions.Compiled);
    internal static readonly Regex CodeRefPattern = new(@"\b(?:FindResource|TryFindResource|Res)\(([^()]*)\)", RegexOptions.Compiled);
    internal static readonly Regex LiteralPattern = new(@"""([A-Za-z0-9_]+)""", RegexOptions.Compiled);

    public static void Sources(Env env, Report report)
    {
        report.Ran("resource-keys");
        report.Ran("emoji-in-source");

        var appDir = Path.Combine(env.SrcDir, "SliceRing.App");
        var xamlFiles = Enumerate(appDir, "*.xaml").ToList();
        var csFiles = Enumerate(env.SrcDir, "*.cs").ToList();

        // 1) every referenced resource key must be defined somewhere
        var defined = new HashSet<string>(StringComparer.Ordinal);
        foreach (var f in xamlFiles)
            foreach (Match m in KeyDef.Matches(File.ReadAllText(f)))
                defined.Add(m.Groups[1].Value);

        foreach (var f in xamlFiles)
        {
            string[] lines = File.ReadAllLines(f);
            for (int i = 0; i < lines.Length; i++)
                foreach (Match m in XamlRefPattern.Matches(lines[i]))
                    if (!defined.Contains(m.Groups[1].Value))
                        report.Add(Severity.Error, "resource-keys", Rel(env, f) + ":" + (i + 1), $"resource '{m.Groups[1].Value}' is not defined in any XAML dictionary.");
        }

        foreach (var f in csFiles.Where(f => f.Contains(Path.Combine("src", "SliceRing.App"), StringComparison.OrdinalIgnoreCase)))
        {
            string[] lines = File.ReadAllLines(f);
            for (int i = 0; i < lines.Length; i++)
                foreach (Match call in CodeRefPattern.Matches(lines[i]))
                    foreach (Match lit in LiteralPattern.Matches(call.Groups[1].Value))
                        if (!defined.Contains(lit.Groups[1].Value))
                            report.Add(Severity.Error, "resource-keys", Rel(env, f) + ":" + (i + 1), $"code looks up resource '{lit.Groups[1].Value}', which is not defined.");
        }

        // 2) no emoji in UI source (strings, comments or markup)
        foreach (var f in xamlFiles.Concat(csFiles.Where(f => f.Contains(Path.Combine("src", "SliceRing.App"), StringComparison.OrdinalIgnoreCase))))
        {
            string[] lines = File.ReadAllLines(f);
            for (int i = 0; i < lines.Length; i++)
            {
                var e = UiChecks.FindEmoji(lines[i]);
                if (e != null)
                    report.Add(Severity.Error, "emoji-in-source", Rel(env, f) + ":" + (i + 1), $"contains '{e}'. Use an icon-font glyph escape (see Themes/ActionIcons.cs) or plain text.");
            }
        }

        // 3) the shipped action JSON still carries emoji icons for plugin compatibility; the UI ignores them (ActionIcons.For)
        if (File.Exists(env.ActionsJson))
        {
            int n = File.ReadAllLines(env.ActionsJson).Count(l => UiChecks.FindEmoji(l) != null);
            if (n > 0)
                report.Add(Severity.Info, "emoji-in-source", "config/actions.default.json",
                    $"{n} line(s) still carry emoji \"icon\" values. They are ignored by the UI (icons come from Themes/ActionIcons.cs) and kept for plugin-format compatibility.");
        }
    }

    private static IEnumerable<string> Enumerate(string root, string pattern) =>
        Directory.EnumerateFiles(root, pattern, SearchOption.AllDirectories)
            .Where(f => !f.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar) &&
                        !f.Contains(Path.DirectorySeparatorChar + "bin" + Path.DirectorySeparatorChar));

    private static string Rel(Env env, string path) => Path.GetRelativePath(env.RepoRoot, path).Replace('\\', '/');
}
