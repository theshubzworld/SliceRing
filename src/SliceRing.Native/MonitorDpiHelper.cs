using System;
using System.Runtime.InteropServices;

namespace SliceRing.Native;

public readonly struct MonitorWorkAreaDip
{
    public double WorkLeft { get; init; }
    public double WorkTop { get; init; }
    public double WorkWidth { get; init; }
    public double WorkHeight { get; init; }
    public double CursorX { get; init; }
    public double CursorY { get; init; }
    public double DpiScale { get; init; }
}

/// <summary>
/// Provides Per-Monitor V2 DPI-aware work-area metrics and edge-clamped placement.
/// </summary>
public static class MonitorDpiHelper
{
    public static MonitorWorkAreaDip GetMonitorWorkAreaDip(int cursorPhysicalX, int cursorPhysicalY)
    {
        var pt = new Win32Interop.POINT { X = cursorPhysicalX, Y = cursorPhysicalY };
        IntPtr hMonitor = Win32Interop.MonitorFromPoint(pt, Win32Interop.MONITOR_DEFAULTTONEAREST);

        double dpiScale = 1.0;
        if (hMonitor != IntPtr.Zero &&
            Win32Interop.GetDpiForMonitor(hMonitor, Win32Interop.MDT_EFFECTIVE_DPI, out uint dpiX, out _) == 0 &&
            dpiX > 0)
        {
            dpiScale = dpiX / 96.0;
        }

        double cursorX = cursorPhysicalX / dpiScale;
        double cursorY = cursorPhysicalY / dpiScale;

        var mi = new Win32Interop.MONITORINFO { cbSize = Marshal.SizeOf<Win32Interop.MONITORINFO>() };
        if (hMonitor != IntPtr.Zero && Win32Interop.GetMonitorInfo(hMonitor, ref mi))
        {
            double workLeft = mi.rcWork.Left / dpiScale;
            double workTop = mi.rcWork.Top / dpiScale;
            double workRight = mi.rcWork.Right / dpiScale;
            double workBottom = mi.rcWork.Bottom / dpiScale;

            return new MonitorWorkAreaDip
            {
                WorkLeft = workLeft,
                WorkTop = workTop,
                WorkWidth = Math.Max(320, workRight - workLeft),
                WorkHeight = Math.Max(320, workBottom - workTop),
                CursorX = cursorX,
                CursorY = cursorY,
                DpiScale = dpiScale
            };
        }

        return new MonitorWorkAreaDip
        {
            WorkLeft = 0,
            WorkTop = 0,
            WorkWidth = 1440,
            WorkHeight = 900,
            CursorX = cursorX,
            CursorY = cursorY,
            DpiScale = dpiScale
        };
    }

    public static (double LeftDip, double TopDip, double DpiScale) ComputeClampedWindowOrigin(
        int cursorPhysicalX,
        int cursorPhysicalY,
        double windowWidthDip,
        double windowHeightDip,
        double edgeMarginDip = 24.0)
    {
        var area = GetMonitorWorkAreaDip(cursorPhysicalX, cursorPhysicalY);

        double left = area.CursorX - (windowWidthDip / 2.0);
        double top = area.CursorY - (windowHeightDip / 2.0);

        double minLeft = area.WorkLeft + edgeMarginDip;
        double maxLeft = Math.Max(minLeft, area.WorkLeft + area.WorkWidth - windowWidthDip - edgeMarginDip);
        double minTop = area.WorkTop + edgeMarginDip;
        double maxTop = Math.Max(minTop, area.WorkTop + area.WorkHeight - windowHeightDip - edgeMarginDip);

        return (Math.Clamp(left, minLeft, maxLeft), Math.Clamp(top, minTop, maxTop), area.DpiScale);
    }

    public static void ApplyNonActivatingStyle(IntPtr hwnd) => Win32Interop.MakeNonActivatingToolWindow(hwnd);
}
