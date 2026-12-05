using System;
using System.Windows;
using WpfPoint = System.Windows.Point;
using WpfSize = System.Windows.Size;
using System.Windows.Media;

namespace SliceRing.App.UI;

/// <summary>Shared radial geometry for the wheel and the dashboard's live preview.</summary>
public static class WheelGeometry
{
    public static WpfPoint Polar(double cx, double cy, double r, double deg)
    {
        double rad = deg * Math.PI / 180.0;
        return new WpfPoint(cx + r * Math.Cos(rad), cy + r * Math.Sin(rad));
    }

    /// <summary>
    /// Annular sector with straight radial edges and rounded corners of radius <paramref name="corner"/>.
    /// Each corner is a circle tangent to both the radial edge and the arc, so the outline stays smooth.
    /// Angles are degrees, increasing clockwise on screen. Falls back to square corners if the slice is too small.
    /// </summary>
    public static PathGeometry RoundedSector(double cx, double cy, double rIn, double rOut, double startDeg, double endDeg, double corner)
    {
        double sweep = endDeg - startDeg;
        double ringHalf = (rOut - rIn) / 2.0 - 0.5;
        double innerArcLen = sweep * Math.PI / 180.0 * rIn;
        double c = Math.Min(corner, Math.Min(ringHalf, innerArcLen / 2.0 - 0.5));

        // Very wide slices (a wheel with 1-2 actions) can't be described by four tangent corners; keep them plain.
        if (c < 0.75 || sweep > 170.0)
            return PlainSector(cx, cy, rIn, rOut, startDeg, endDeg);

        double toDeg = 180.0 / Math.PI;
        double dOut = Math.Asin(c / (rOut - c)) * toDeg;   // angular inset of the outer corner centres
        double dIn = Math.Asin(c / (rIn + c)) * toDeg;     // angular inset of the inner corner centres
        double lOut = Math.Sqrt((rOut - c) * (rOut - c) - c * c);  // distance along the radial edge where the outer corner ends
        double lIn = Math.Sqrt((rIn + c) * (rIn + c) - c * c);     // ...and the inner corner

        var p1 = Polar(cx, cy, rOut, startDeg + dOut);
        var p2 = Polar(cx, cy, rOut, endDeg - dOut);
        var p3 = Polar(cx, cy, lOut, endDeg);
        var p4 = Polar(cx, cy, lIn, endDeg);
        var p5 = Polar(cx, cy, rIn, endDeg - dIn);
        var p6 = Polar(cx, cy, rIn, startDeg + dIn);
        var p7 = Polar(cx, cy, lIn, startDeg);
        var p8 = Polar(cx, cy, lOut, startDeg);

        var corn = new WpfSize(c, c);
        var fig = new PathFigure { StartPoint = p1, IsClosed = true };
        fig.Segments.Add(new ArcSegment(p2, new WpfSize(rOut, rOut), 0, false, SweepDirection.Clockwise, true));
        fig.Segments.Add(new ArcSegment(p3, corn, 0, false, SweepDirection.Clockwise, true));
        fig.Segments.Add(new LineSegment(p4, true));
        fig.Segments.Add(new ArcSegment(p5, corn, 0, false, SweepDirection.Clockwise, true));
        fig.Segments.Add(new ArcSegment(p6, new WpfSize(rIn, rIn), 0, false, SweepDirection.Counterclockwise, true));
        fig.Segments.Add(new ArcSegment(p7, corn, 0, false, SweepDirection.Clockwise, true));
        fig.Segments.Add(new LineSegment(p8, true));
        fig.Segments.Add(new ArcSegment(p1, corn, 0, false, SweepDirection.Clockwise, true));

        var g = new PathGeometry();
        g.Figures.Add(fig);
        g.Freeze();
        return g;
    }

    public static PathGeometry PlainSector(double cx, double cy, double rIn, double rOut, double startDeg, double endDeg)
    {
        bool large = (endDeg - startDeg) > 180.0;
        var fig = new PathFigure { StartPoint = Polar(cx, cy, rOut, startDeg), IsClosed = true };
        fig.Segments.Add(new ArcSegment(Polar(cx, cy, rOut, endDeg), new WpfSize(rOut, rOut), 0, large, SweepDirection.Clockwise, true));
        fig.Segments.Add(new LineSegment(Polar(cx, cy, rIn, endDeg), true));
        fig.Segments.Add(new ArcSegment(Polar(cx, cy, rIn, startDeg), new WpfSize(rIn, rIn), 0, large, SweepDirection.Counterclockwise, true));
        var g = new PathGeometry();
        g.Figures.Add(fig);
        g.Freeze();
        return g;
    }

    /// <summary>An open arc along a circle, for stroke-only details (category tab, active edge).</summary>
    public static PathGeometry Arc(double cx, double cy, double r, double startDeg, double endDeg)
    {
        var fig = new PathFigure { StartPoint = Polar(cx, cy, r, startDeg), IsClosed = false };
        fig.Segments.Add(new ArcSegment(Polar(cx, cy, r, endDeg), new WpfSize(r, r), 0, (endDeg - startDeg) > 180.0, SweepDirection.Clockwise, true));
        var g = new PathGeometry();
        g.Figures.Add(fig);
        g.Freeze();
        return g;
    }
}
