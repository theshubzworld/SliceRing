namespace SliceRing.Core.Configuration;

/// <summary>
/// The allowed range of the "wheel size" setting, defined once. The minimum exists for legibility: wheel labels are 11.5 px at
/// 100%, so at 90% they still render at about 10.4 px. At 80% they rendered at 8.8 px, which is too small to read at a glance.
/// (MainWindow.xaml's slider Minimum/Maximum must match; a test checks that.)
/// </summary>
public static class WheelSize
{
    public const double Min = 0.90;
    public const double Max = 1.25;

    public static double Clamp(double value) => value < Min ? Min : value > Max ? Max : value;
}
