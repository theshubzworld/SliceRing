using System;
using System.Runtime.InteropServices;

namespace SliceRing.Native;

/// <summary>
/// Makes the native title bar match the app's dark UI (DWM attributes). Every call is best-effort:
/// older Windows builds simply ignore attributes they don't know, and the window keeps its default frame.
/// </summary>
public static class WindowChromeHelper
{
    private const int DWMWA_USE_IMMERSIVE_DARK_MODE_OLD = 19; // Windows 10 1809-1909
    private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;     // Windows 10 2004+ / 11
    private const int DWMWA_BORDER_COLOR = 34;                // Windows 11
    private const int DWMWA_CAPTION_COLOR = 35;               // Windows 11
    private const int DWMWA_TEXT_COLOR = 36;                  // Windows 11

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    /// <summary>Dark title bar, plus (on Windows 11) caption, text and border colours taken from the given RGB values.</summary>
    public static void ApplyDarkTitleBar(IntPtr hwnd, (byte R, byte G, byte B)? caption = null, (byte R, byte G, byte B)? text = null, (byte R, byte G, byte B)? border = null)
    {
        if (hwnd == IntPtr.Zero) return;
        try
        {
            int on = 1;
            if (DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref on, sizeof(int)) != 0)
                DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE_OLD, ref on, sizeof(int));

            if (caption is { } c) SetColor(hwnd, DWMWA_CAPTION_COLOR, c);
            if (text is { } t) SetColor(hwnd, DWMWA_TEXT_COLOR, t);
            if (border is { } b) SetColor(hwnd, DWMWA_BORDER_COLOR, b);
        }
        catch
        {
            // dwmapi missing or attribute unsupported: keep the default frame.
        }
    }

    private static void SetColor(IntPtr hwnd, int attribute, (byte R, byte G, byte B) rgb)
    {
        int colorRef = rgb.R | (rgb.G << 8) | (rgb.B << 16); // COLORREF is 0x00BBGGRR
        DwmSetWindowAttribute(hwnd, attribute, ref colorRef, sizeof(int));
    }
}
