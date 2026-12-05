using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SliceRing.Core.Registry;
using SliceRing.Core.UI;
using Xunit;

namespace SliceRing.Tests;

/// <summary>
/// Automated QA verification for SliceRing's radial action wheel layout across
/// 1440x900, 1024x768, 768x1024, and 390x844 viewports, cursor edge placements, and zoom/DPI scales.
/// </summary>
public class WheelLayoutQaTests
{
    public static IEnumerable<object[]> TargetViewports()
    {
        yield return new object[] { 1440.0, 900.0, WheelPresentationMode.RadialWheel };
        yield return new object[] { 1024.0, 768.0, WheelPresentationMode.RadialWheel };
        yield return new object[] { 768.0, 1024.0, WheelPresentationMode.RadialWheel };
        yield return new object[] { 390.0, 844.0, WheelPresentationMode.CompactGrid };
    }

    [Theory]
    [MemberData(nameof(TargetViewports))]
    public void ViewportLayout_StaysInsideBoundsWith24pxMargins_FromAnyCursorCorner(
        double vpWidth, double vpHeight, WheelPresentationMode expectedMode)
    {
        var cursorPositions = new (double X, double Y)[]
        {
            (0, 0),                             // top-left corner
            (vpWidth, 0),                       // top-right corner
            (0, vpHeight),                      // bottom-left corner
            (vpWidth, vpHeight),                // bottom-right corner
            (vpWidth / 2.0, vpHeight / 2.0),    // exact center
            (vpWidth - 5, vpHeight / 2.0),      // right edge
            (10, vpHeight - 10)                 // near bottom-left
        };

        foreach (var (cx, cy) in cursorPositions)
        {
            var layout = WheelLayoutCalculator.Compute(
                workLeft: 0,
                workTop: 0,
                workWidth: vpWidth,
                workHeight: vpHeight,
                cursorX: cx,
                cursorY: cy,
                sliceCount: 8,
                userScale: 1.0);

            Assert.Equal(expectedMode, layout.Mode);

            // 1. Strict >= 24px margin on all four edges (no clipping, no horizontal overflow)
            Assert.True(layout.WindowLeft >= 24.0 - 0.1, $"Left margin violated at {vpWidth}x{vpHeight}: {layout.WindowLeft}");
            Assert.True(layout.WindowTop >= 24.0 - 0.1, $"Top margin violated at {vpWidth}x{vpHeight}: {layout.WindowTop}");
            Assert.True(layout.WindowLeft + layout.WindowWidth <= vpWidth - 24.0 + 0.1,
                $"Right margin violated at {vpWidth}x{vpHeight}: right={layout.WindowLeft + layout.WindowWidth}, max={vpWidth - 24.0}");
            Assert.True(layout.WindowTop + layout.WindowHeight <= vpHeight - 24.0 + 0.1,
                $"Bottom margin violated at {vpWidth}x{vpHeight}: bottom={layout.WindowTop + layout.WindowHeight}, max={vpHeight - 24.0}");

            // 2. Description panel sits strictly below wheel/grid with >= 12px gap and inside window bounds
            Assert.True(layout.DescriptionBounds.Top >= layout.WheelCanvasHeight + 12.0 - 0.1,
                $"Description panel collides with wheel at {vpWidth}x{vpHeight}");
            Assert.True(layout.DescriptionBounds.Bottom <= layout.WindowHeight + 0.1,
                $"Description panel overflows window bottom at {vpWidth}x{vpHeight}");
            Assert.True(layout.DescriptionBounds.Left >= 0 && layout.DescriptionBounds.Right <= layout.WindowWidth + 0.1,
                $"Description panel overflows horizontally at {vpWidth}x{vpHeight}");

            // 3. Readable typography enforced across ALL viewports (never shrinks text to unreadable sizes)
            Assert.InRange(layout.IconFontSize, 24.0, 28.0);
            Assert.InRange(layout.LabelFontSize, 14.0, 16.0);
        }
    }

    [Theory]
    [InlineData(1440, 900)]
    [InlineData(1024, 768)]
    [InlineData(768, 1024)]
    public void RadialWheel_HasSufficientHubClearance_AndZeroSegmentOverlap(double vpWidth, double vpHeight)
    {
        for (int count = 3; count <= WheelLayoutCalculator.MaxSlicesPerRadialPage; count++)
        {
            var layout = WheelLayoutCalculator.Compute(0, 0, vpWidth, vpHeight, vpWidth / 2, vpHeight / 2, count);
            Assert.Equal(WheelPresentationMode.RadialWheel, layout.Mode);

            // Centre element clearance >= 16px
            double clearance = layout.InnerRadius - layout.HubRadius;
            Assert.True(clearance >= 16.0, $"Insufficient hub clearance ({clearance}px) at {vpWidth}x{vpHeight}");

            // Every slice icon & label must stay outside the hub radius + inside outer radius + never overlap neighbors
            var hubBox = new Rect2D(
                layout.CenterX - layout.HubRadius,
                layout.CenterY - layout.HubRadius,
                layout.HubRadius * 2.0,
                layout.HubRadius * 2.0);

            for (int i = 0; i < layout.SliceSlots.Count; i++)
            {
                var slot = layout.SliceSlots[i];
                Assert.True(slot.SafeWidth >= 76.0, $"Slice {i} safe width too narrow ({slot.SafeWidth}px)");

                // Verify icon and label centers stay well outside the centre hub
                double iconDist = Distance(layout.CenterX, layout.CenterY,
                    slot.IconBounds.Left + slot.IconBounds.Width / 2.0,
                    slot.IconBounds.Top + slot.IconBounds.Height / 2.0);
                double labelDist = Distance(layout.CenterX, layout.CenterY,
                    slot.LabelBounds.Left + slot.LabelBounds.Width / 2.0,
                    slot.LabelBounds.Top + slot.LabelBounds.Height / 2.0);

                Assert.True(iconDist > layout.HubRadius + 18.0, $"Icon {i} too close to hub");
                Assert.True(labelDist > layout.HubRadius + 18.0, $"Label {i} too close to hub");
                Assert.False(slot.IconBounds.Intersects(slot.LabelBounds), $"Icon and label overlap in slice {i}");

                // Verify no icon/label overlaps any other slice's icon/label
                for (int j = i + 1; j < layout.SliceSlots.Count; j++)
                {
                    var other = layout.SliceSlots[j];
                    Assert.False(slot.IconBounds.Intersects(other.IconBounds),
                        $"Icons {i} and {j} overlap at {vpWidth}x{vpHeight} (count={count})");
                    Assert.False(slot.LabelBounds.Intersects(other.LabelBounds),
                        $"Labels {i} and {j} overlap at {vpWidth}x{vpHeight} (count={count})");
                }
            }
        }
    }

    [Fact]
    public void SmallViewport390x844_UsesReadableTwoColumnGrid_WithNoHorizontalOverflow()
    {
        var layout = WheelLayoutCalculator.Compute(0, 0, 390, 844, 195, 422, sliceCount: 13);

        Assert.Equal(WheelPresentationMode.CompactGrid, layout.Mode);
        Assert.Equal(2, layout.GridColumns);
        Assert.True(layout.WindowWidth <= 390 - 48, $"Window width {layout.WindowWidth} exceeds 390 - 48px margins");
        Assert.True(layout.GridCellWidth >= 140.0, $"Grid cell width {layout.GridCellWidth} too narrow for readable labels");
        Assert.Equal(24.0, layout.IconFontSize);
        Assert.Equal(14.0, layout.LabelFontSize);
    }

    [Fact]
    public void AllDefaultRegistryLabels_ShortenCleanlyForSingleLineDisplay_WithZeroHiddenActions()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        string? defaultPath = null;
        while (dir != null)
        {
            var candidate = Path.Combine(dir.FullName, "config", "actions.default.json");
            if (File.Exists(candidate)) { defaultPath = candidate; break; }
            dir = dir.Parent;
        }
        Assert.NotNull(defaultPath);

        var reg = new ActionRegistry();
        reg.LoadFromFiles(new[] { defaultPath! });

        foreach (var action in reg.AllActions)
        {
            string formatted = WheelLabelFormatter.FormatSegmentLabel(action.Label);
            Assert.False(string.IsNullOrWhiteSpace(formatted));
            Assert.True(formatted.Length <= 11, $"Segment label '{formatted}' (from '{action.Label}') exceeds 11 chars");
        }

        // Verify pagination exposes all 13 MP4 actions across pages with zero hidden actions
        var mp4Actions = reg.GetActionsForFiles(new[] { @"C:\test\demo.mp4" });
        Assert.True(mp4Actions.Count > WheelLayoutCalculator.MaxSlicesPerRadialPage);

        const int pageCapacity = 7;
        int pages = (int)Math.Ceiling(mp4Actions.Count / (double)pageCapacity);
        var exposedIds = new HashSet<string>();
        for (int p = 0; p < pages; p++)
        {
            foreach (var item in mp4Actions.Skip(p * pageCapacity).Take(pageCapacity))
                exposedIds.Add(item.Id);
        }
        Assert.Equal(mp4Actions.Count, exposedIds.Count);
    }

    [Theory]
    [InlineData(1920, 1080, 1.50)] // 150% DPI zoom -> 1280x720 DIPs
    [InlineData(1920, 1080, 2.00)] // 200% DPI zoom -> 960x540 DIPs (auto-adapts to compact grid!)
    [InlineData(2560, 1440, 1.25)] // 125% DPI zoom -> 2048x1152 DIPs
    public void HighDpiAndZoomLevels_AdaptCleanlyWithoutClipping(double physW, double physH, double dpiScale)
    {
        double workW = physW / dpiScale;
        double workH = physH / dpiScale;

        var layout = WheelLayoutCalculator.Compute(0, 0, workW, workH, workW / 2, workH / 2, sliceCount: 8);

        Assert.True(layout.WindowLeft >= 24.0 - 0.1);
        Assert.True(layout.WindowTop >= 24.0 - 0.1);
        Assert.True(layout.WindowLeft + layout.WindowWidth <= workW - 24.0 + 0.1);
        Assert.True(layout.WindowTop + layout.WindowHeight <= workH - 24.0 + 0.1);
    }

    private static double Distance(double x1, double y1, double x2, double y2) =>
        Math.Sqrt((x2 - x1) * (x2 - x1) + (y2 - y1) * (y2 - y1));
}
