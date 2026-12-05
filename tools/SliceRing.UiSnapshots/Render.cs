using System;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace SliceRing.UiSnapshots;

/// <summary>Offscreen rendering helpers. Windows are shown far off-screen (or fully transparent) so nothing flashes on the user's desktop.</summary>
public static class Render
{
    public static void Pump(Window w, int ms)
    {
        var until = DateTime.UtcNow.AddMilliseconds(ms);
        while (DateTime.UtcNow < until)
            w.Dispatcher.Invoke(DispatcherPriority.Background, () => { });
        w.Dispatcher.Invoke(DispatcherPriority.ApplicationIdle, () => { });
    }

    /// <summary>Shows a normal window at a fixed size, parked off-screen.</summary>
    public static void ShowOffscreen(Window w, double? width = null, double? height = null)
    {
        w.WindowStartupLocation = WindowStartupLocation.Manual;
        w.Left = -32000;
        w.Top = -32000;
        w.ShowInTaskbar = false;
        w.ShowActivated = false;
        if (width.HasValue) w.Width = width.Value;
        if (height.HasValue) w.Height = height.Value;
        w.Show();
        w.UpdateLayout();
        Pump(w, 80);
    }

    /// <summary>Saves a visual to PNG. <paramref name="dpiScale"/> 1.0 = 96 dpi, 2.0 = 192 dpi (200%).</summary>
    public static void Save(FrameworkElement el, string path, double dpiScale = 1.0, Color? backdrop = null)
    {
        int w = Math.Max(1, (int)Math.Ceiling(el.ActualWidth));
        int h = Math.Max(1, (int)Math.Ceiling(el.ActualHeight));
        int pw = (int)Math.Ceiling(w * dpiScale);
        int ph = (int)Math.Ceiling(h * dpiScale);

        var rtb = new RenderTargetBitmap(pw, ph, 96 * dpiScale, 96 * dpiScale, PixelFormats.Pbgra32);

        // Render the element itself. A VisualBrush would stretch the element's *content bounds* to the target rectangle, which
        // silently shrinks any content that overflows its window (e.g. the wheel at 125%), hiding exactly the bug being looked for.
        if (backdrop.HasValue)
        {
            var back = new DrawingVisual();
            using (var dc = back.RenderOpen())
                dc.DrawRectangle(new SolidColorBrush(backdrop.Value), null, new Rect(0, 0, w, h));
            rtb.Render(back);
        }
        rtb.Render(el);
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(rtb));

        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
        using var fs = File.Create(path);
        enc.Save(fs);
    }
}
