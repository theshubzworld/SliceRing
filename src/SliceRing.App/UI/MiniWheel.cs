using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using SliceRing.App.Themes;
using SliceRing.Core.Design;
using WpfPath = System.Windows.Shapes.Path;

namespace SliceRing.App.UI;

/// <summary>
/// A small, interactive copy of the real wheel drawn into a Canvas (used for the Overview hero and the theme picker).
/// It shares <see cref="WheelGeometry"/>, the icon set, the palette generator and the motion spec with the real wheel,
/// so what the dashboard shows is what the wheel looks and moves like. The canvas is always laid out at 280x280;
/// wrap it in a Viewbox to scale.
/// </summary>
public sealed class MiniWheel
{
    public static readonly (string Icon, string Label, string Category)[] Samples =
    {
        (ActionIcons.Compress, "Compress", "Video"),
        (ActionIcons.Target, "Target Size", "Video"),
        (ActionIcons.Video, "To MP4", "Video"),
        (ActionIcons.Expand, "Resize", "Image"),
        (ActionIcons.Music, "Extract MP3", "Audio"),
        (ActionIcons.Sparkle, "To GIF", "Image"),
        (ActionIcons.Archive, "Zip", "Archive")
    };

    private const double Cx = 140, Cy = 140, InnerR = 44, OuterR = 118, HubR = 40, LiftPx = 4;

    private readonly Canvas _canvas;
    private readonly bool _compact;
    private WheelPalette _palette = WheelTheme.NeonOrbit;

    private readonly List<WpfPath> _paths = new();
    private readonly List<TextBlock> _icons = new();
    private readonly List<TextBlock> _labels = new();
    private readonly List<TranslateTransform> _shifts = new();
    private readonly List<ScaleTransform> _entrances = new();
    private readonly List<Canvas> _hosts = new();
    private readonly List<double> _mids = new();
    private Canvas? _hubHost;
    private ScaleTransform? _hubEntrance;
    private int _hover = -1;

    /// <summary>Raised with the hovered sample index, or -1 when the pointer leaves the ring.</summary>
    public event Action<int>? HoverChanged;

    /// <param name="compact">Compact = icons only, no labels or hub text (for small theme thumbnails).</param>
    public MiniWheel(Canvas canvas, bool compact = false)
    {
        _canvas = canvas;
        _compact = compact;
        canvas.Width = 280;
        canvas.Height = 280;
        canvas.Background = System.Windows.Media.Brushes.Transparent;
        canvas.MouseMove += OnMouseMove;
        canvas.MouseLeave += (_, _) => SetHover(-1);
    }

    public string LabelOf(int index) => index >= 0 && index < Samples.Length ? Samples[index].Label : string.Empty;

    /// <summary>Draws the wheel fully visible. Call <see cref="PlayIntro"/> separately to animate it in.</summary>
    public void Render(WheelPalette palette, string hubTitle = "clip.mp4", string hubSub = "MP4")
    {
        _palette = palette;
        _canvas.Children.Clear();
        _paths.Clear();
        _icons.Clear();
        _labels.Clear();
        _shifts.Clear();
        _entrances.Clear();
        _hosts.Clear();
        _mids.Clear();
        _hubHost = null;
        _hubEntrance = null;
        _hover = -1;

        int count = Samples.Length;
        double sweep = 360.0 / count;
        double baseStart = -90.0 - (sweep / 2.0);

        for (int i = 0; i < count; i++)
        {
            double s = baseStart + (i * sweep) + 1.6;
            double e = baseStart + ((i + 1) * sweep) - 1.6;
            double mid = (s + e) / 2.0;

            // One host per slice: hover lift and the intro animation both act on the whole slice.
            var shift = new TranslateTransform();
            var entrance = new ScaleTransform(1, 1, Cx, Cy);
            var host = new Canvas { RenderTransform = new TransformGroup { Children = { entrance, shift } }, IsHitTestVisible = false };
            _shifts.Add(shift);
            _entrances.Add(entrance);
            _hosts.Add(host);
            _mids.Add(mid);

            var path = new WpfPath
            {
                Data = WheelGeometry.RoundedSector(Cx, Cy, InnerR, OuterR, s, e, 7),
                Fill = palette.SliceFill,
                Stroke = palette.SliceStroke,
                StrokeThickness = 1.0
            };
            host.Children.Add(path);
            _paths.Add(path);

            double tabHalf = Math.Min(sweep * 0.22, 14.0);
            host.Children.Add(new WpfPath
            {
                Data = WheelGeometry.Arc(Cx, Cy, OuterR - 6, mid - tabHalf, mid + tabHalf),
                Stroke = palette.CategoryBrush(Samples[i].Category),
                StrokeThickness = 2.5,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round
            });

            double r = ((InnerR + OuterR) / 2.0) - 2.0;
            double rad = mid * Math.PI / 180.0;
            double lx = Cx + r * Math.Cos(rad);
            double ly = Cy + r * Math.Sin(rad);

            var icon = new TextBlock
            {
                Text = Samples[i].Icon,
                FontFamily = new System.Windows.Media.FontFamily(ActionIcons.FontFamilyName),
                FontSize = _compact ? 24 : 16,
                Foreground = palette.PrimaryText,
                TextAlignment = TextAlignment.Center,
                Width = 58
            };
            Canvas.SetLeft(icon, lx - 29);
            Canvas.SetTop(icon, _compact ? ly - 16 : ly - 17);
            host.Children.Add(icon);
            _icons.Add(icon);

            if (!_compact)
            {
                var label = new TextBlock
                {
                    Text = Samples[i].Label,
                    FontSize = 11,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = palette.PrimaryText,
                    TextAlignment = TextAlignment.Center,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    Width = 58
                };
                Canvas.SetLeft(label, lx - 29);
                Canvas.SetTop(label, ly + 4);
                host.Children.Add(label);
                _labels.Add(label);
            }

            _canvas.Children.Add(host);
        }

        var hubEntrance = new ScaleTransform(1, 1, Cx, Cy);
        var hubHost = new Canvas { RenderTransform = hubEntrance, IsHitTestVisible = false };

        var hub = new Ellipse
        {
            Width = HubR * 2, Height = HubR * 2,
            Fill = palette.HubFill, Stroke = palette.HubStroke, StrokeThickness = 1.5
        };
        Canvas.SetLeft(hub, Cx - HubR);
        Canvas.SetTop(hub, Cy - HubR);
        hubHost.Children.Add(hub);

        var ring = new Ellipse
        {
            Width = (HubR - 7) * 2, Height = (HubR - 7) * 2,
            Stroke = palette.AccentBrush, StrokeThickness = 1, Opacity = 0.22
        };
        Canvas.SetLeft(ring, Cx - (HubR - 7));
        Canvas.SetTop(ring, Cy - (HubR - 7));
        hubHost.Children.Add(ring);

        if (!_compact)
        {
            var hubText = new TextBlock
            {
                Text = hubTitle + "\n" + hubSub,
                FontSize = 11,
                FontWeight = FontWeights.SemiBold,
                Foreground = palette.PrimaryText,
                TextAlignment = TextAlignment.Center,
                Width = 68
            };
            Canvas.SetLeft(hubText, Cx - 34);
            Canvas.SetTop(hubText, Cy - 15);
            hubHost.Children.Add(hubText);
        }

        _canvas.Children.Add(hubHost);
        _hubHost = hubHost;
        _hubEntrance = hubEntrance;
    }

    /// <summary>
    /// The same arrival as the real wheel: hub first, then slices fan in around the ring a few ms apart.
    /// Thumbnails (compact) never animate, and nothing animates when Windows animations are off.
    /// </summary>
    public void PlayIntro()
    {
        if (_compact || !Motion.Enabled || _hubHost == null || _hubEntrance == null) return;

        _hubHost.Opacity = 0;
        _hubEntrance.ScaleX = _hubEntrance.ScaleY = 0.80;
        _hubHost.BeginAnimation(UIElement.OpacityProperty, Motion.To(0, 1, MotionSpec.FastMs));
        _hubEntrance.BeginAnimation(ScaleTransform.ScaleXProperty, Motion.To(0.80, 1, MotionSpec.FastMs));
        _hubEntrance.BeginAnimation(ScaleTransform.ScaleYProperty, Motion.To(0.80, 1, MotionSpec.FastMs));

        for (int i = 0; i < _hosts.Count; i++)
        {
            int delay = MotionSpec.SliceLeadMs + (i * MotionSpec.SmoothStaggerMs);
            _hosts[i].Opacity = 0;
            _entrances[i].ScaleX = _entrances[i].ScaleY = 0.86;
            _hosts[i].BeginAnimation(UIElement.OpacityProperty, Motion.To(0, 1, MotionSpec.BaseMs, Motion.EaseOut, delay));
            _entrances[i].BeginAnimation(ScaleTransform.ScaleXProperty, Motion.To(0.86, 1, MotionSpec.BaseMs, Motion.EaseOut, delay));
            _entrances[i].BeginAnimation(ScaleTransform.ScaleYProperty, Motion.To(0.86, 1, MotionSpec.BaseMs, Motion.EaseOut, delay));
        }
    }

    private void OnMouseMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        var pt = e.GetPosition(_canvas);
        double dx = pt.X - Cx, dy = pt.Y - Cy;
        double dist = Math.Sqrt(dx * dx + dy * dy);

        int idx = -1;
        if (dist >= InnerR && dist <= OuterR + 2)
        {
            double sweep = 360.0 / Samples.Length;
            double baseStart = -90.0 - (sweep / 2.0);
            double deg = Math.Atan2(dy, dx) * 180.0 / Math.PI;
            double rel = (deg - baseStart) % 360.0;
            if (rel < 0) rel += 360.0;
            idx = Math.Clamp((int)(rel / sweep), 0, Samples.Length - 1);
        }
        SetHover(idx);
    }

    private void SetHover(int idx)
    {
        if (idx == _hover) return;
        int previous = _hover;
        _hover = idx;

        for (int i = 0; i < _paths.Count; i++)
        {
            bool active = i == idx;
            _paths[i].Fill = active ? _palette.SliceHoverFill : _palette.SliceFill;
            _paths[i].Stroke = active ? _palette.AccentBrush : _palette.SliceStroke;
            _paths[i].StrokeThickness = active ? 1.6 : 1.0;
            _icons[i].Foreground = active ? _palette.AccentBrush : _palette.PrimaryText;
            if (i < _labels.Count) _labels[i].Foreground = active ? _palette.HoverText : _palette.PrimaryText;
        }

        Lift(previous, false);
        Lift(idx, true);
        HoverChanged?.Invoke(idx);
    }

    private void Lift(int index, bool on)
    {
        if (index < 0 || index >= _shifts.Count) return;
        double rad = _mids[index] * Math.PI / 180.0;
        double tx = on ? Math.Cos(rad) * LiftPx : 0;
        double ty = on ? Math.Sin(rad) * LiftPx : 0;
        _shifts[index].BeginAnimation(TranslateTransform.XProperty, Motion.To(_shifts[index].X, tx, MotionSpec.FastMs));
        _shifts[index].BeginAnimation(TranslateTransform.YProperty, Motion.To(_shifts[index].Y, ty, MotionSpec.FastMs));
    }
}
