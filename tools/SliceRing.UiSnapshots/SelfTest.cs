using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace SliceRing.UiSnapshots;

/// <summary>
/// Proves the checks can actually fail. A synthetic window contains exactly one deliberate violation per rule (each must be
/// reported) plus a clean control (which must report nothing). Runs at the start of every run, so a check that has been
/// weakened or broken cannot let a bad UI pass as "clean".
/// </summary>
public static class SelfTest
{
    public static List<string> Run()
    {
        var failures = new List<string>();

        // ---- a window with one violation per rule
        var bad = new Report();
        var panel = new StackPanel { Background = Brushes.White, Width = 400 };

        panel.Children.Add(new TextBlock { Name = "lowContrast", Text = "Low contrast text", Foreground = new SolidColorBrush(Color.FromRgb(0xCC, 0xCC, 0xCC)), FontSize = 14 });
        panel.Children.Add(new TextBlock { Name = "clipped", Text = "This sentence is much too long for its box", Width = 30, TextWrapping = TextWrapping.NoWrap, Foreground = Brushes.Black, FontSize = 14 });
        panel.Children.Add(new TextBlock { Name = "wrappedClipped", Text = "A long sentence that wraps onto several lines but is forced into a box only one line tall.", Width = 120, Height = 18, TextWrapping = TextWrapping.Wrap, Foreground = Brushes.Black, FontSize = 14 });
        panel.Children.Add(new Button { Name = "tinyButton", Content = "x", Width = 18, Height = 18 });
        panel.Children.Add(new TextBlock { Name = "emoji", Text = "Launch \U0001F680", Foreground = Brushes.Black, FontSize = 14 });
        panel.Children.Add(new TextBlock { Name = "tinyText", Text = "Eight pixel text", Foreground = Brushes.Black, FontSize = 8 });
        panel.Children.Add(new Border { Name = "wideBorder", Width = 900, Height = 24, Background = Brushes.LightGray, Child = new TextBlock { Text = "A pill far wider than the window", Foreground = Brushes.Black, FontSize = 14 } });
        var narrow = new Grid { Height = 40, Width = 400 };
        narrow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(60) });
        narrow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        narrow.Children.Add(new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Children = { new Button { Name = "cutOffButton", Content = "A button much wider than its column", Width = 220, Height = 30 } }
        });
        panel.Children.Add(narrow);
        panel.Children.Add(new ScrollViewer
        {
            Height = 60,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = new Button { Name = "wideButton", Content = "I am far wider than the page", Width = 1200, Height = 30 }
        });

        var win1 = new Window { Content = panel, Width = 420, Height = 420, Background = Brushes.White };
        Render.ShowOffscreen(win1);
        UiChecks.Run((FrameworkElement)win1.Content, "self-test (violations)", bad);
        win1.Close();

        void Expect(string check, string element)
        {
            if (!bad.Findings.Any(f => f.Check == check && f.Severity == Severity.Error && f.Message.Contains(element, StringComparison.Ordinal)))
                failures.Add($"check '{check}' did not flag {element}");
        }
        Expect("contrast", "lowContrast");
        Expect("clipped-text", "TextBlock#clipped ");
        Expect("clipped-text", "wrappedClipped");
        Expect("hit-target", "tinyButton");
        Expect("clipped-element", "StackPanel");
        Expect("emoji-in-ui", "emoji");
        Expect("type-size", "tinyText");
        Expect("overflow", "wideButton");
        Expect("overflow", "wideBorder");

        // ---- hint overlap: a pill over a filled shape is flagged, a pill clear of it is not
        Report OverlapReport(double pillTop)
        {
            var grid = new Grid { Width = 300, Height = 300, Background = Brushes.White };
            grid.Children.Add(new System.Windows.Shapes.Path
            {
                Data = new RectangleGeometry(new Rect(100, 100, 100, 100)),
                Fill = Brushes.SteelBlue,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Top
            });
            grid.Children.Add(new Border
            {
                Name = "TooltipPill",
                Width = 160, Height = 26,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, pillTop, 0, 0),
                Background = Brushes.Black
            });
            var w = new Window { Content = grid, Width = 320, Height = 320, Background = Brushes.White };
            Render.ShowOffscreen(w);
            var r = new Report();
            UiChecks.RunWindowFit(w, "self-test (overlap)", r);
            w.Close();
            return r;
        }
        if (!OverlapReport(95).Findings.Any(f => f.Check == "hint-overlap" && f.Severity == Severity.Error)) failures.Add("hint-overlap did not flag a pill over a slice");
        if (OverlapReport(20).Findings.Any(f => f.Check == "hint-overlap")) failures.Add("hint-overlap flagged a pill that is clear of the slice");

        // ---- a clean control must report nothing
        var good = new Report();
        var clean = new StackPanel { Background = Brushes.White, Width = 400 };
        clean.Children.Add(new TextBlock { Text = "Perfectly fine text", Foreground = Brushes.Black, FontSize = 14 });
        clean.Children.Add(new Button { Content = "Fine button", Width = 120, Height = 32 });
        var win2 = new Window { Content = clean, Width = 420, Height = 200, Background = Brushes.White };
        Render.ShowOffscreen(win2);
        UiChecks.Run((FrameworkElement)win2.Content, "self-test (clean)", good);
        win2.Close();
        foreach (var f in good.Findings.Where(f => f.Severity >= Severity.Warn))
            failures.Add($"clean control was flagged: {f.Check}: {f.Message}");

        // ---- static-scan building blocks
        if (UiChecks.FindEmoji("plain text and a bullet •") != null) failures.Add("emoji detector flagged plain text");
        if (UiChecks.FindEmoji("⚠ warning") == null) failures.Add("emoji detector missed U+26A0");
        if (UiChecks.FindEmoji("✓ done") == null) failures.Add("emoji detector missed U+2713");
        if (UiChecks.FindEmoji("") != null) failures.Add("emoji detector flagged an icon-font glyph");

        if (!StaticChecks.XamlRefPattern.IsMatch("Foreground=\"{StaticResource NoSuchKey}\"")) failures.Add("XAML resource-reference pattern is broken");
        var lit = StaticChecks.CodeRefPattern.Match("var b = (Brush)FindResource(active ? \"A\" : \"B\");");
        if (!lit.Success || StaticChecks.LiteralPattern.Matches(lit.Groups[1].Value).Count != 2) failures.Add("code resource-lookup pattern is broken");

        // ---- contrast math against known WCAG values
        double bw = Contrast.Ratio(Color.FromRgb(0, 0, 0), Color.FromRgb(255, 255, 255));
        if (Math.Abs(bw - 21.0) > 0.05) failures.Add($"contrast ratio black/white should be 21:1, got {bw:0.00}");
        double g = Contrast.Ratio(Color.FromRgb(0x76, 0x76, 0x76), Color.FromRgb(255, 255, 255));   // #767676 on white is the classic 4.54:1
        if (Math.Abs(g - 4.54) > 0.05) failures.Add($"contrast ratio #767676/white should be about 4.54:1, got {g:0.00}");

        return failures;
    }
}
