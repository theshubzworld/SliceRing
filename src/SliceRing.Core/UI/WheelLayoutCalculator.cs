using System;
using System.Collections.Generic;

namespace SliceRing.Core.UI;

public enum WheelPresentationMode
{
    RadialWheel,
    CompactGrid
}

public readonly record struct Rect2D(double Left, double Top, double Width, double Height)
{
    public double Right => Left + Width;
    public double Bottom => Top + Height;

    public bool Intersects(Rect2D other) =>
        Left < other.Right && Right > other.Left && Top < other.Bottom && Bottom > other.Top;

    public bool Contains(Rect2D inner) =>
        inner.Left >= Left - 0.5 && inner.Right <= Right + 0.5 &&
        inner.Top >= Top - 0.5 && inner.Bottom <= Bottom + 0.5;
}

public sealed class SliceGeometrySlot
{
    public int Index { get; init; }
    public double StartDeg { get; init; }
    public double EndDeg { get; init; }
    public double MidDeg { get; init; }
    public double CenterX { get; init; }
    public double CenterY { get; init; }
    public double SafeWidth { get; init; }
    public Rect2D IconBounds { get; init; }
    public Rect2D LabelBounds { get; init; }
}

public sealed class WheelLayoutSpec
{
    public WheelPresentationMode Mode { get; init; }
    public double ViewportWidth { get; init; }
    public double ViewportHeight { get; init; }
    public double Margin { get; init; }

    public double WindowLeft { get; init; }
    public double WindowTop { get; init; }
    public double WindowWidth { get; init; }
    public double WindowHeight { get; init; }

    // Radial metrics (used when Mode == RadialWheel)
    public double WheelCanvasWidth { get; init; }
    public double WheelCanvasHeight { get; init; }
    public double CenterX { get; init; }
    public double CenterY { get; init; }
    public double HubRadius { get; init; }
    public double InnerRadius { get; init; }
    public double OuterRadius { get; init; }
    public double GapDeg { get; init; }
    public double IconFontSize { get; init; }
    public double LabelFontSize { get; init; }

    // Grid metrics (used when Mode == CompactGrid)
    public int GridColumns { get; init; }
    public double GridCellWidth { get; init; }
    public double GridCellHeight { get; init; }

    // Description panel (always below wheel/grid with guaranteed clearance)
    public Rect2D DescriptionBounds { get; init; }
    public double WheelToDescriptionGap { get; init; }

    // Computed radial slice slots for hit-testing & QA collision checks
    public IReadOnlyList<SliceGeometrySlot> SliceSlots { get; init; } = Array.Empty<SliceGeometrySlot>();
}

/// <summary>
/// Pure, DPI-independent viewport & radial wheel geometry calculator.
/// Enforces 24px screen margins, clear centre clearance, readable 14-16px labels & 24-28px icons,
/// zero overlap with the description panel, and responsive grid fallback on smaller viewports.
/// </summary>
public static class WheelLayoutCalculator
{
    public const double ScreenMarginDip = 24.0;
    public const int MaxSlicesPerRadialPage = 8;
    public const double MinRadialDiameter = 460.0;
    public const double MaxRadialDiameter = 540.0;
    public const double DescriptionPanelHeight = 76.0;
    public const double DescriptionGap = 16.0;

    public static WheelLayoutSpec Compute(
        double workLeft,
        double workTop,
        double workWidth,
        double workHeight,
        double cursorX,
        double cursorY,
        int sliceCount,
        double userScale = 1.0)
    {
        double availW = Math.Max(200, workWidth - (ScreenMarginDip * 2.0));
        double availH = Math.Max(200, workHeight - (ScreenMarginDip * 2.0));

        // Max diameter that fits inside available viewport while leaving room for description panel below
        double maxWheelForHeight = availH - DescriptionPanelHeight - DescriptionGap;
        double maxWheelForWidth = availW;
        double maxFittingDiameter = Math.Min(maxWheelForWidth, maxWheelForHeight);

        int visibleRadialCount = Math.Clamp(sliceCount, 1, MaxSlicesPerRadialPage);

        // Determine if radial wheel can display readable 14px labels + 24px icons cleanly
        bool canUseRadial = maxFittingDiameter >= MinRadialDiameter && availW >= 500;

        if (canUseRadial)
        {
            return ComputeRadialLayout(
                workLeft, workTop, workWidth, workHeight,
                cursorX, cursorY,
                availW, maxFittingDiameter,
                visibleRadialCount, userScale);
        }

        return ComputeCompactGridLayout(
            workLeft, workTop, workWidth, workHeight,
            cursorX, cursorY,
            availW, availH,
            sliceCount);
    }

    private static WheelLayoutSpec ComputeRadialLayout(
        double workLeft,
        double workTop,
        double workWidth,
        double workHeight,
        double cursorX,
        double cursorY,
        double availW,
        double maxFittingDiameter,
        int sliceCount,
        double userScale)
    {
        double desiredDiameter = 500.0 * SliceRing.Core.Configuration.WheelSize.Clamp(userScale);
        double diameter = Math.Clamp(desiredDiameter, MinRadialDiameter, Math.Min(MaxRadialDiameter, maxFittingDiameter));

        double outerR = Math.Floor(diameter / 2.0) - 6.0; // 6px inner canvas padding for clean anti-aliased stroke
        double hubR = Math.Round(outerR * 0.275);        // ~64-72px solid independent centre hub
        double hubClearance = 16.0;                      // Strict gap so segments never touch or overlap centre
        double innerR = hubR + hubClearance;             // ~80-88px

        double canvasSize = (outerR + 6.0) * 2.0;
        double centerX = canvasSize / 2.0;
        double centerY = canvasSize / 2.0;

        double descWidth = Math.Clamp(canvasSize * 0.88, 340.0, Math.Min(480.0, availW));
        double windowW = Math.Max(canvasSize, descWidth);
        double windowH = canvasSize + DescriptionGap + DescriptionPanelHeight;

        // Re-center canvas horizontally inside windowW
        double wheelCenterX = windowW / 2.0;
        double wheelCenterY = centerY;

        double iconSize = diameter >= 510 ? 26.0 : 24.0;
        double labelSize = diameter >= 510 ? 15.0 : 14.0;

        // Uniform visual spacing between slices (~3.2 deg gives crisp ~7-8px separation at mid-radius)
        double gapDeg = sliceCount <= 1 ? 0.0 : 3.2;

        var slots = ComputeRadialSliceSlots(
            wheelCenterX, wheelCenterY, innerR, outerR,
            sliceCount, gapDeg, iconSize, labelSize);

        var descRect = new Rect2D(
            Left: (windowW - descWidth) / 2.0,
            Top: canvasSize + DescriptionGap,
            Width: descWidth,
            Height: DescriptionPanelHeight);

        // Center wheel hub on cursor, then clamp strictly within 24px viewport margins
        double rawLeft = cursorX - wheelCenterX;
        double rawTop = cursorY - wheelCenterY;

        double minLeft = workLeft + ScreenMarginDip;
        double maxLeft = Math.Max(minLeft, workLeft + workWidth - windowW - ScreenMarginDip);
        double minTop = workTop + ScreenMarginDip;
        double maxTop = Math.Max(minTop, workTop + workHeight - windowH - ScreenMarginDip);

        return new WheelLayoutSpec
        {
            Mode = WheelPresentationMode.RadialWheel,
            ViewportWidth = workWidth,
            ViewportHeight = workHeight,
            Margin = ScreenMarginDip,
            WindowLeft = Math.Clamp(rawLeft, minLeft, maxLeft),
            WindowTop = Math.Clamp(rawTop, minTop, maxTop),
            WindowWidth = windowW,
            WindowHeight = windowH,
            WheelCanvasWidth = windowW,
            WheelCanvasHeight = canvasSize,
            CenterX = wheelCenterX,
            CenterY = wheelCenterY,
            HubRadius = hubR,
            InnerRadius = innerR,
            OuterRadius = outerR,
            GapDeg = gapDeg,
            IconFontSize = iconSize,
            LabelFontSize = labelSize,
            DescriptionBounds = descRect,
            WheelToDescriptionGap = DescriptionGap,
            SliceSlots = slots
        };
    }

    private static WheelLayoutSpec ComputeCompactGridLayout(
        double workLeft,
        double workTop,
        double workWidth,
        double workHeight,
        double cursorX,
        double cursorY,
        double availW,
        double availH,
        int sliceCount)
    {
        int cols = availW >= 460 ? 3 : 2;
        double windowW = Math.Min(availW, cols == 3 ? 500.0 : 350.0);
        double pad = 14.0;
        double cellGap = 10.0;
        double cellW = Math.Floor((windowW - (pad * 2) - (cellGap * (cols - 1))) / cols);
        double cellH = 82.0;

        int effectiveItems = Math.Clamp(sliceCount, 1, MaxSlicesPerRadialPage);
        int rows = (int)Math.Ceiling(effectiveItems / (double)cols);
        double headerH = 66.0;
        double gridNaturalH = headerH + (pad * 2) + (rows * cellH) + (Math.Max(0, rows - 1) * cellGap) + 12.0;
        double maxGridH = Math.Max(200.0, availH - DescriptionGap - DescriptionPanelHeight);
        double gridPanelH = Math.Min(gridNaturalH, maxGridH);

        double windowH = gridPanelH + DescriptionGap + DescriptionPanelHeight;

        var descRect = new Rect2D(
            Left: 0,
            Top: gridPanelH + DescriptionGap,
            Width: windowW,
            Height: DescriptionPanelHeight);

        double rawLeft = cursorX - (windowW / 2.0);
        double rawTop = cursorY - (windowH / 2.0);

        double minLeft = workLeft + ScreenMarginDip;
        double maxLeft = Math.Max(minLeft, workLeft + workWidth - windowW - ScreenMarginDip);
        double minTop = workTop + ScreenMarginDip;
        double maxTop = Math.Max(minTop, workTop + workHeight - windowH - ScreenMarginDip);

        return new WheelLayoutSpec
        {
            Mode = WheelPresentationMode.CompactGrid,
            ViewportWidth = workWidth,
            ViewportHeight = workHeight,
            Margin = ScreenMarginDip,
            WindowLeft = Math.Clamp(rawLeft, minLeft, maxLeft),
            WindowTop = Math.Clamp(rawTop, minTop, maxTop),
            WindowWidth = windowW,
            WindowHeight = windowH,
            WheelCanvasWidth = windowW,
            WheelCanvasHeight = gridPanelH,
            CenterX = windowW / 2.0,
            CenterY = gridPanelH / 2.0,
            IconFontSize = 24.0,
            LabelFontSize = 14.0,
            GridColumns = cols,
            GridCellWidth = cellW,
            GridCellHeight = cellH,
            DescriptionBounds = descRect,
            WheelToDescriptionGap = DescriptionGap
        };
    }

    private static List<SliceGeometrySlot> ComputeRadialSliceSlots(
        double cx,
        double cy,
        double innerR,
        double outerR,
        int count,
        double gapDeg,
        double iconSize,
        double labelSize)
    {
        var list = new List<SliceGeometrySlot>(count);
        if (count <= 0) return list;

        double sweep = 360.0 / count;
        double baseStart = -90.0 - (sweep / 2.0);

        // Place icon+label slightly outward of midpoint (55% across band) where chord width is wider
        double midR = innerR + (outerR - innerR) * 0.54;
        double effectiveSweepRad = Math.Max(0.1, (sweep - gapDeg) * Math.PI / 180.0);

        // Inscribed chord width at label radius minus side safety margin
        double chordWidth = 2.0 * midR * Math.Sin(effectiveSweepRad / 2.0);
        double safeWidth = Math.Clamp(Math.Floor(chordWidth - 14.0), 76.0, 122.0);

        double iconH = iconSize + 4.0;
        double labelH = labelSize + 6.0;
        double stackGap = 3.0;
        double totalStackH = iconH + stackGap + labelH;

        for (int i = 0; i < count; i++)
        {
            double startDeg = baseStart + (i * sweep) + (gapDeg / 2.0);
            double endDeg = baseStart + ((i + 1) * sweep) - (gapDeg / 2.0);
            double midDeg = (startDeg + endDeg) / 2.0;
            double rad = midDeg * Math.PI / 180.0;

            double sx = cx + midR * Math.Cos(rad);
            double sy = cy + midR * Math.Sin(rad);

            double topY = sy - (totalStackH / 2.0);

            var iconRect = new Rect2D(sx - (iconH / 2.0), topY, iconH, iconH);
            var labelRect = new Rect2D(sx - (safeWidth / 2.0), topY + iconH + stackGap, safeWidth, labelH);

            list.Add(new SliceGeometrySlot
            {
                Index = i,
                StartDeg = startDeg,
                EndDeg = endDeg,
                MidDeg = midDeg,
                CenterX = sx,
                CenterY = sy,
                SafeWidth = safeWidth,
                IconBounds = iconRect,
                LabelBounds = labelRect
            });
        }

        return list;
    }
}
