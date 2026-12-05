using System;
using System.Windows;
using System.Windows.Media.Animation;
using SliceRing.Core.Design;

namespace SliceRing.App.Themes;

/// <summary>
/// Single entry point for animation in the app: durations come from <see cref="MotionSpec"/>, easings are shared,
/// and the Windows "Show animations" accessibility setting is honoured in exactly one place.
/// </summary>
public static class Motion
{
    private static readonly CubicEase _easeOut = Frozen(new CubicEase { EasingMode = EasingMode.EaseOut });
    private static readonly CubicEase _easeIn = Frozen(new CubicEase { EasingMode = EasingMode.EaseIn });
    private static readonly BackEase _spring = Frozen(new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.24 });

    /// <summary>For tests and a future in-app "Reduce motion" option. Null = follow Windows.</summary>
    public static bool? Override { get; set; }

    /// <summary>False when the user turned off Windows animations; every animation then collapses to a 1 ms jump.</summary>
    public static bool Enabled => Override ?? SystemParameters.ClientAreaAnimation;

    /// <summary>Entrances: starts quickly and settles.</summary>
    public static IEasingFunction EaseOut => _easeOut;

    /// <summary>Exits: starts gently and leaves.</summary>
    public static IEasingFunction EaseIn => _easeIn;

    /// <summary>The one overshoot, for playful moments only.</summary>
    public static IEasingFunction Spring => _spring;

    public static Duration Dur(int ms) => new(TimeSpan.FromMilliseconds(Enabled ? ms : 1));

    public static Duration Fast => Dur(MotionSpec.FastMs);
    public static Duration Base => Dur(MotionSpec.BaseMs);
    public static Duration Slow => Dur(MotionSpec.SlowMs);

    /// <summary>
    /// Builds a DoubleAnimation. <paramref name="delayMs"/> is ignored when animations are off, so a staggered
    /// sequence collapses to an instant change instead of waiting.
    /// </summary>
    public static DoubleAnimation To(double from, double to, int ms, IEasingFunction? ease = null, int delayMs = 0, bool highRefresh = false)
    {
        var a = new DoubleAnimation(from, to, Dur(ms)) { EasingFunction = ease ?? _easeOut };
        if (Enabled && delayMs > 0) a.BeginTime = TimeSpan.FromMilliseconds(delayMs);
        if (highRefresh) Timeline.SetDesiredFrameRate(a, 120);
        return a;
    }

    private static T Frozen<T>(T freezable) where T : System.Windows.Freezable
    {
        freezable.Freeze();
        return freezable;
    }
}
