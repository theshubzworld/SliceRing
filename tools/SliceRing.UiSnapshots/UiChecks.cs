using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace SliceRing.UiSnapshots;

/// <summary>
/// Automated checks over a live, laid-out window. Each one maps to a rule in docs/DESIGN_ROADMAP.md:
/// contrast (4.5:1 text, 3:1 large text), clipped text, minimum hit target (24 px), minimum type size,
/// content overflowing its viewport, and emoji in the UI.
/// </summary>
public static class UiChecks
{
    public const double MinHitTarget = 24.0;
    public const double WarnFontPx = 11.0;     // below this effective size: warning
    public const double ErrorFontPx = 10.0;    // below this: error

    public static void Run(FrameworkElement root, string where, Report report)
    {
        report.Ran("contrast");
        report.Ran("clipped-text");
        report.Ran("hit-target");
        report.Ran("type-size");
        report.Ran("overflow");
        report.Ran("clipped-element");
        report.Ran("emoji-in-ui");

        var all = Descendants(root).ToList();
        CheckTextBlocks(root, all, where, report);
        CheckTextBoxes(all, where, report);
        CheckHitTargets(all, where, report);
        CheckOverflow(root, all, where, report);
        CheckClippedElements(root, all, where, report);
    }

    // ---------------------------------------------------------------- fits the window (scale-aware)

    /// <summary>
    /// For windows whose content is scaled by a transform on the root (the wheel's size setting): every visible text, pill and
    /// slice must lie inside the window rectangle once that scale is applied. The ordinary checks measure relative to the root,
    /// which ignores the root's own transform, so they cannot see this.
    /// </summary>
    public static void RunWindowFit(Window win, string where, Report report)
    {
        report.Ran("fits-window");
        report.Ran("hint-overlap");
        double w = win.ActualWidth, h = win.ActualHeight;
        if (w <= 0 || h <= 0) return;

        CheckHintOverlap(win, where, report);

        foreach (var el in Descendants(win).OfType<FrameworkElement>())
        {
            if (!el.IsVisible || el.ActualWidth <= 0 || el.ActualHeight <= 0) continue;
            if (el is not (TextBlock or Border or System.Windows.Shapes.Path)) continue;
            if (el.Tag is string tag && tag == "decor") continue;
            if (EffectiveOpacity(el) < 0.05) continue;                     // hidden (e.g. the collapsed sub-ring)
            if (el is TextBlock tb && string.IsNullOrWhiteSpace(tb.Text)) continue;

            // A Shape's layout rectangle starts at the canvas origin, not where it is painted, so use the painted geometry.
            Rect local = new Rect(0, 0, el.ActualWidth, el.ActualHeight);
            if (el is System.Windows.Shapes.Shape shape)
            {
                var g = shape.RenderedGeometry;
                if (g == null || g.IsEmpty()) continue;
                local = g.Bounds;
                double half = shape.StrokeThickness / 2.0;
                local.Inflate(half, half);
            }

            Rect b;
            try { b = el.TransformToAncestor(win).TransformBounds(local); }
            catch (InvalidOperationException) { continue; }

            double left = Math.Max(0, -b.Left), top = Math.Max(0, -b.Top);
            double right = Math.Max(0, b.Right - w), bottom = Math.Max(0, b.Bottom - h);
            double worst = Math.Max(Math.Max(left, right), Math.Max(top, bottom));
            if (worst > 1.0)
            {
                string side = left >= worst - 0.01 ? "left" : right >= worst - 0.01 ? "right" : top >= worst - 0.01 ? "top" : "bottom";
                report.Add(Severity.Error, "fits-window", where,
                    $"{Describe(el)} extends {worst:0}px past the {side} edge of the {w:0}x{h:0} window and is cut off.");
            }
        }
    }

    /// <summary>The hover hint ("TooltipPill") must never sit on top of the wheel's slices.</summary>
    private static void CheckHintOverlap(Window win, string where, Report report)
    {
        var pill = Descendants(win).OfType<Border>().FirstOrDefault(b => b.Name == "TooltipPill");
        if (pill == null || !pill.IsVisible || pill.ActualWidth <= 0 || EffectiveOpacity(pill) < 0.5) return;

        Rect pillRect;
        try { pillRect = pill.TransformToAncestor(win).TransformBounds(new Rect(0, 0, pill.ActualWidth, pill.ActualHeight)); }
        catch (InvalidOperationException) { return; }

        foreach (var path in Descendants(win).OfType<System.Windows.Shapes.Path>())
        {
            if (!path.IsVisible || path.Fill == null || EffectiveOpacity(path) < 0.05) continue;   // tabs (no fill) and hidden slices don't count
            var g = path.RenderedGeometry;
            if (g == null || g.IsEmpty()) continue;

            Rect slice;
            try { slice = path.TransformToAncestor(win).TransformBounds(g.Bounds); }
            catch (InvalidOperationException) { continue; }

            slice.Inflate(-2, -2);   // tolerate touching edges and the curved corners of a sector's bounding box
            if (slice.Width <= 0 || slice.Height <= 0) continue;
            var overlap = Rect.Intersect(slice, pillRect);
            if (!overlap.IsEmpty && overlap.Width > 2 && overlap.Height > 2)
            {
                report.Add(Severity.Error, "hint-overlap", where,
                    $"the hover hint covers a slice ({overlap.Width:0}x{overlap.Height:0}px of it, near x={overlap.X:0}, y={overlap.Y:0}).");
                return;   // one finding per screen is enough
            }
        }
    }

    // ---------------------------------------------------------------- clipped elements

    /// <summary>
    /// Any element WPF is clipping to its layout slot (a button in a column that is too narrow, a panel wider than its cell).
    /// Only the outermost clipped element is reported, so one problem doesn't produce a finding per child.
    /// </summary>
    private static void CheckClippedElements(FrameworkElement root, List<DependencyObject> all, string where, Report report)
    {
        var clipped = new Dictionary<FrameworkElement, string>();
        foreach (var el in all.OfType<FrameworkElement>())
        {
            if (!el.IsVisible || el.ActualWidth <= 0 || el.ActualHeight <= 0) continue;
            if (el is TextBlock) continue;                              // handled with exact text measurements
            if (el.Tag is string tag && tag == "decor") continue;       // decorative (e.g. a glow meant to bleed past its card)
            if (el is ScrollContentPresenter or ScrollViewer or ScrollBar or Thumb) continue;
            if (IsInside<ComboBox>(el, includeSelf: true)) continue;

            var clip = LayoutInformation.GetLayoutClip(el);
            if (clip == null) continue;
            var v = clip.Bounds;
            if (v.Width < el.ActualWidth - 1.0 || v.Height < el.ActualHeight - 1.0)
                clipped[el] = $"{Describe(el)} is cut off by its container: it needs {el.ActualWidth:0}x{el.ActualHeight:0}px but only {v.Width:0}x{v.Height:0}px is visible.";
        }

        foreach (var (el, message) in clipped)
        {
            bool ancestorAlsoClipped = false;
            for (var p = VisualTreeHelper.GetParent(el); p != null; p = VisualTreeHelper.GetParent(p))
                if (p is FrameworkElement fe && clipped.ContainsKey(fe)) { ancestorAlsoClipped = true; break; }
            if (!ancestorAlsoClipped)
                report.Add(Severity.Error, "clipped-element", where, message);
        }
    }

    // ---------------------------------------------------------------- text blocks

    private static void CheckTextBlocks(FrameworkElement root, List<DependencyObject> all, string where, Report report)
    {
        var trimmed = new List<string>();
        var borderline = new List<(string Name, double Px)>();

        foreach (var tb in all.OfType<TextBlock>())
        {
            if (!tb.IsVisible || string.IsNullOrWhiteSpace(tb.Text)) continue;
            string text = tb.Text;

            // Emoji: the UI uses one icon font; emoji render differently on every Windows build.
            var emoji = FindEmoji(text);
            if (emoji != null)
                report.Add(Severity.Error, "emoji-in-ui", where, $"{Describe(tb)} contains emoji/pictograph '{emoji}'. Use an icon-font glyph or plain text.");

            bool isIcon = IsIconFont(tb);

            // Type size, measured as it appears on screen (a Viewbox can scale it).
            if (!isIcon)
            {
                double eff = tb.FontSize * ScaleTo(tb, root);
                if (eff < ErrorFontPx)
                    report.Add(Severity.Error, "type-size", where, $"{Describe(tb)} renders at {eff:0.0}px (minimum {ErrorFontPx:0}px).");
                else if (eff < WarnFontPx)
                    borderline.Add((Describe(tb), eff));   // summarised below: one line per screen, not one per label
            }

            // Clipping
            CheckClipping(tb, text, where, report, trimmed);

            // Contrast (glyph icons are checked as large/graphic text at 3:1)
            if (!tb.IsEnabled) continue;
            if (IsInside<Canvas>(tb, includeSelf: false)) continue;   // drawn on shapes: see StaticChecks.WheelPalettes
            if (tb.Foreground is not SolidColorBrush fg) continue;
            var bg = EffectiveBackground(tb);
            if (bg == null) continue;   // sits on a gradient/image/shape: covered by the palette checks instead

            double alpha = (fg.Color.A / 255.0) * fg.Opacity * EffectiveOpacity(tb);
            var shown = Contrast.Over(fg.Color, alpha, bg.Value);
            double ratio = Contrast.Ratio(shown, bg.Value);

            double eff2 = tb.FontSize * ScaleTo(tb, root);
            bool large = isIcon || eff2 >= 24.0 || (eff2 >= 18.66 && tb.FontWeight.ToOpenTypeWeight() >= 700);
            double need = large ? 3.0 : 4.5;
            if (ratio < need)
                report.Add(Severity.Error, "contrast", where,
                    $"{Describe(tb)} is {ratio:0.0}:1 ({Hex(shown)} on {Hex(bg.Value)}); needs {need:0.0}:1.");
        }

        if (borderline.Count > 0)
            report.Add(Severity.Warn, "type-size", where,
                $"{borderline.Count} text block(s) render between {ErrorFontPx:0} and {WarnFontPx:0}px (smallest {borderline.Min(b => b.Px):0.0}px, e.g. {borderline[0].Name}). Acceptable only at the minimum wheel size.");

        if (trimmed.Count > 0)
            report.Add(Severity.Info, "clipped-text", where,
                $"{trimmed.Count} text block(s) are shortened with an ellipsis (intentional): {string.Join("; ", trimmed.Take(4))}{(trimmed.Count > 4 ? "; …" : "")}");
    }

    private static void CheckClipping(TextBlock tb, string text, string where, Report report, List<string> trimmed)
    {
        if (tb.ActualWidth <= 0 || tb.ActualHeight <= 0) return;

        // WPF keeps a TextBlock's natural ActualWidth/Height when its text doesn't fit and instead hides the overflow with a
        // layout clip, so comparing text to ActualWidth never sees the problem. The layout clip is the reliable signal.
        var clip = LayoutInformation.GetLayoutClip(tb);
        if (clip != null)
        {
            var visible = clip.Bounds;
            if (visible.Width < tb.ActualWidth - 1.0 || visible.Height < tb.ActualHeight - 1.0)
            {
                report.Add(Severity.Error, "clipped-text", where,
                    $"{Describe(tb)} is cut off: it needs {tb.ActualWidth:0}x{tb.ActualHeight:0}px but only {visible.Width:0}x{visible.Height:0}px is visible.");
                return;
            }
        }

        var typeface = new Typeface(tb.FontFamily, tb.FontStyle, tb.FontWeight, tb.FontStretch);
        double ppd = VisualTreeHelper.GetDpi(tb).PixelsPerDip;

        if (tb.TextWrapping == TextWrapping.NoWrap)
        {
            var ft = new FormattedText(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, typeface, tb.FontSize, Brushes.Black, ppd);
            if (ft.Width > tb.ActualWidth + 1.0)
            {
                if (tb.TextTrimming != TextTrimming.None)
                    trimmed.Add(Describe(tb));
                else
                    report.Add(Severity.Error, "clipped-text", where,
                        $"{Describe(tb)} needs {ft.Width:0}px but its box is {tb.ActualWidth:0}px and it has no trimming (text is cut off).");
            }
        }
        else
        {
            var ft = new FormattedText(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, typeface, tb.FontSize, Brushes.Black, ppd)
            {
                MaxTextWidth = Math.Max(1, tb.ActualWidth)
            };
            if (ft.Height > tb.ActualHeight + 2.0)
                report.Add(Severity.Error, "clipped-text", where,
                    $"{Describe(tb)} wraps to {ft.Height:0}px but its box is {tb.ActualHeight:0}px tall (last line is cut off).");
        }
    }

    // ---------------------------------------------------------------- text boxes

    private static void CheckTextBoxes(List<DependencyObject> all, string where, Report report)
    {
        foreach (var box in all.OfType<System.Windows.Controls.TextBox>())
        {
            if (!box.IsVisible || !box.IsEnabled || string.IsNullOrEmpty(box.Text)) continue;
            if (box.Foreground is not SolidColorBrush fg || box.Background is not SolidColorBrush bgb) continue;

            var under = EffectiveBackground(box) ?? Color.FromRgb(0, 0, 0);
            var bg = Contrast.Over(bgb.Color, (bgb.Color.A / 255.0) * bgb.Opacity, under);
            var shown = Contrast.Over(fg.Color, (fg.Color.A / 255.0) * fg.Opacity, bg);
            double ratio = Contrast.Ratio(shown, bg);
            if (ratio < 4.5)
                report.Add(Severity.Error, "contrast", where, $"{Describe(box)} text is {ratio:0.0}:1 on its field; needs 4.5:1.");
        }
    }

    // ---------------------------------------------------------------- hit targets

    private static void CheckHitTargets(List<DependencyObject> all, string where, Report report)
    {
        foreach (var el in all.OfType<FrameworkElement>())
        {
            if (!el.IsVisible || !el.IsEnabled) continue;
            if (el is not (Button or CheckBox or ListBoxItem or ComboBox or Slider)) continue;
            if (IsInside<ComboBox>(el, includeSelf: false)) continue;   // the combo's own internals

            if (el.ActualHeight < MinHitTarget - 0.5 || el.ActualWidth < MinHitTarget - 0.5)
                report.Add(Severity.Error, "hit-target", where,
                    $"{Describe(el)} is {el.ActualWidth:0}x{el.ActualHeight:0}px; interactive controls need at least {MinHitTarget:0}x{MinHitTarget:0}px.");
        }
    }

    // ---------------------------------------------------------------- overflow

    private static void CheckOverflow(FrameworkElement root, List<DependencyObject> all, string where, Report report)
    {
        // Content wider than its non-scrolling viewport is silently cut off.
        foreach (var sv in all.OfType<ScrollViewer>().Where(s => s.IsVisible && s.HorizontalScrollBarVisibility == ScrollBarVisibility.Disabled))
        {
            // The viewport is the ScrollContentPresenter: it already excludes the ScrollViewer's padding and scrollbar.
            var presenter = Descendants(sv).OfType<ScrollContentPresenter>().FirstOrDefault();
            if (presenter == null || presenter.ActualWidth <= 0) continue;
            double viewport = presenter.ActualWidth;

            foreach (var el in Descendants(presenter).OfType<FrameworkElement>())
            {
                if (!el.IsVisible || el.ActualWidth <= 0) continue;
                if (el is not (TextBlock or Button or System.Windows.Controls.TextBox or ListBox or Slider or ComboBox)) continue;
                if (IsInside<ComboBox>(el, includeSelf: false)) continue;

                var b = BoundsIn(el, presenter);
                if (b == null) continue;
                if (b.Value.Right > viewport + 1.0)
                    report.Add(Severity.Error, "overflow", where,
                        $"{Describe(el)} extends {b.Value.Right - viewport:0}px past the right edge of its page (cut off).");
            }
        }

        // Anything poking outside the window itself
        foreach (var el in all.OfType<FrameworkElement>())
        {
            if (!el.IsVisible || el.ActualWidth <= 0 || el is not (Button or System.Windows.Controls.TextBox or ListBox or Slider or TextBlock or Border)) continue;
            if (el.Tag is string decorTag && decorTag == "decor") continue;
            if (el is Border && Math.Abs(el.ActualWidth - root.ActualWidth) < 1.0) continue;   // exactly window-wide: the window's own chrome (wider than the window is the bug)
            var b = BoundsIn(el, root);
            if (b == null) continue;
            if (b.Value.Right > root.ActualWidth + 1.0 || b.Value.Left < -1.0)
                report.Add(Severity.Error, "overflow", where, $"{Describe(el)} is positioned outside the window ({b.Value.Left:0}..{b.Value.Right:0} of {root.ActualWidth:0}px).");
        }
    }

    // ---------------------------------------------------------------- helpers

    public static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        int n = VisualTreeHelper.GetChildrenCount(root);
        for (int i = 0; i < n; i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            yield return child;
            foreach (var d in Descendants(child)) yield return d;
        }
    }

    private static bool IsInside<T>(DependencyObject el, bool includeSelf) where T : DependencyObject
    {
        var p = includeSelf ? el : VisualTreeHelper.GetParent(el);
        while (p != null)
        {
            if (p is T) return true;
            p = VisualTreeHelper.GetParent(p);
        }
        return false;
    }

    private static Rect? BoundsIn(FrameworkElement el, Visual ancestor)
    {
        try
        {
            var t = el.TransformToAncestor(ancestor);
            return t.TransformBounds(new Rect(0, 0, el.ActualWidth, el.ActualHeight));
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>Uniform scale from an element to the root (Viewbox, ScaleTransform), so font sizes can be judged as seen.</summary>
    private static double ScaleTo(FrameworkElement el, Visual root)
    {
        try
        {
            var t = el.TransformToAncestor(root);
            var a = t.Transform(new Point(0, 0));
            var b = t.Transform(new Point(1, 0));
            double s = Math.Sqrt(((b.X - a.X) * (b.X - a.X)) + ((b.Y - a.Y) * (b.Y - a.Y)));
            return s > 0 ? s : 1.0;
        }
        catch (InvalidOperationException)
        {
            return 1.0;
        }
    }

    private static bool IsIconFont(TextBlock tb)
    {
        string src = tb.FontFamily?.Source ?? string.Empty;
        return src.Contains("Icons", StringComparison.OrdinalIgnoreCase) || src.Contains("MDL2", StringComparison.OrdinalIgnoreCase);
    }

    private static double EffectiveOpacity(DependencyObject el)
    {
        double o = 1.0;
        for (var p = el; p != null; p = VisualTreeHelper.GetParent(p))
        {
            // Window.Opacity is the native window alpha. This tool sets it to 0 to keep offscreen toasts/wheels from
            // flashing on screen; it is not part of the design, so it must not count.
            if (p is Window) break;
            if (p is UIElement ui) o *= ui.Opacity;
        }
        return o;
    }

    /// <summary>
    /// The solid colour a child actually sits on: nearest ancestor backgrounds composited until one is opaque.
    /// Returns null when the nearest background is a gradient or image (those are checked elsewhere).
    /// </summary>
    private static Color? EffectiveBackground(DependencyObject el)
    {
        var layers = new List<Color>();
        for (var p = VisualTreeHelper.GetParent(el); p != null; p = VisualTreeHelper.GetParent(p))
        {
            Brush? b = p switch
            {
                Border bd => bd.Background,
                Panel pn => pn.Background,
                Window win => win.Background,
                _ => null
            };
            if (b == null) continue;
            if (b is not SolidColorBrush s) return null;

            double a = (s.Color.A / 255.0) * s.Opacity;
            if (a < 0.01) continue;
            layers.Add(Color.FromArgb((byte)Math.Round(a * 255), s.Color.R, s.Color.G, s.Color.B));
            if (a >= 0.99) break;
        }
        if (layers.Count == 0) return null;

        // composite from the outermost layer inwards
        var result = Color.FromRgb(layers[^1].R, layers[^1].G, layers[^1].B);
        if (layers[^1].A < 250) result = Contrast.Over(layers[^1], layers[^1].A / 255.0, Color.FromRgb(0, 0, 0));
        for (int i = layers.Count - 2; i >= 0; i--)
            result = Contrast.Over(layers[i], layers[i].A / 255.0, result);
        return result;
    }

    public static string? FindEmoji(string text)
    {
        foreach (var rune in text.EnumerateRunes())
        {
            int v = rune.Value;
            bool emoji = (v >= 0x1F000 && v <= 0x1FAFF)   // pictographs, emoticons, transport, symbols
                      || (v >= 0x2600 && v <= 0x27BF)     // misc symbols + dingbats (⚠ ✓ ⭐ ...)
                      || v == 0x2B50 || v == 0x2B55 || v == 0x2B1B || v == 0x2B1C
                      || v == 0xFE0F;                      // emoji variation selector
            if (emoji) return rune.ToString();
        }
        return null;
    }

    public static string Describe(DependencyObject el)
    {
        string type = el.GetType().Name;
        string name = (el as FrameworkElement)?.Name ?? string.Empty;
        string text = el switch
        {
            TextBlock t => Shorten(t.Text),
            ContentControl c => Shorten(c.Content as string),
            System.Windows.Controls.TextBox tb => Shorten(tb.Text),
            _ => string.Empty
        };
        var sb = new StringBuilder(type);
        if (name.Length > 0) sb.Append('#').Append(name);
        if (text.Length > 0) sb.Append(" \"").Append(text).Append('"');
        return sb.ToString();
    }

    private static string Shorten(string? s)
    {
        if (string.IsNullOrEmpty(s)) return string.Empty;
        s = s.Replace("\r", " ").Replace("\n", " ");
        return s.Length <= 36 ? s : s[..33] + "…";
    }

    private static string Hex(Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";
}

/// <summary>WCAG 2.x relative luminance and contrast ratio.</summary>
public static class Contrast
{
    public static double Luminance(Color c)
    {
        static double Lin(byte v)
        {
            double s = v / 255.0;
            return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
        }
        return (0.2126 * Lin(c.R)) + (0.7152 * Lin(c.G)) + (0.0722 * Lin(c.B));
    }

    public static double Ratio(Color a, Color b)
    {
        double la = Luminance(a), lb = Luminance(b);
        double hi = Math.Max(la, lb), lo = Math.Min(la, lb);
        return (hi + 0.05) / (lo + 0.05);
    }

    /// <summary>Foreground colour at the given alpha composited over an opaque background.</summary>
    public static Color Over(Color fg, double alpha, Color bg)
    {
        alpha = Math.Clamp(alpha, 0, 1);
        return Color.FromRgb(
            (byte)Math.Round((fg.R * alpha) + (bg.R * (1 - alpha))),
            (byte)Math.Round((fg.G * alpha) + (bg.G * (1 - alpha))),
            (byte)Math.Round((fg.B * alpha) + (bg.B * (1 - alpha))));
    }
}
