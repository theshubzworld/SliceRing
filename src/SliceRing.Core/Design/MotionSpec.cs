namespace SliceRing.Core.Design;

/// <summary>
/// The motion spec: the only durations and stagger values the UI animates with.
/// Principle: motion explains what changed or where something came from; it never decorates, and it must never
/// delay interaction (the wheel is hoverable from the first frame).
/// <para>
/// <see cref="FastMs"/>, <see cref="BaseMs"/> and <see cref="SlowMs"/> are mirrored in Themes/Tokens.xaml
/// (MotionFast / MotionBase / MotionSlow). A unit test fails if the two drift apart.
/// </para>
/// </summary>
public static class MotionSpec
{
    /// <summary>Hover feedback, press, tooltips, exits.</summary>
    public const int FastMs = 90;

    /// <summary>Most entrances and state changes (toggle slide, wheel open at "Smooth").</summary>
    public const int BaseMs = 140;

    /// <summary>Page changes and toast entrance: larger movements get more time.</summary>
    public const int SlowMs = 240;

    /// <summary>The one "playful" duration, used with the spring easing (wheel open at "Bouncy").</summary>
    public const int SpringMs = 190;

    /// <summary>Delay before the first slice starts, so the hub reads as appearing first.</summary>
    public const int SliceLeadMs = 15;

    /// <summary>Delay between consecutive slices while the wheel opens, per animation feel.</summary>
    public const int SnappyStaggerMs = 5;
    public const int SmoothStaggerMs = 8;
    public const int BouncyStaggerMs = 12;

    /// <summary>Counting a headline number up from zero (a one-off reveal, not UI feedback).</summary>
    public const int CountUpMs = 650;

    /// <summary>One revolution of an indeterminate progress ring.</summary>
    public const int SpinMs = 1000;
}
