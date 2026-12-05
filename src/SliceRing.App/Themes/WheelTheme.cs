using System.Windows.Media;
using SliceRing.Core.Configuration;
using Microsoft.Win32;
using MediaColor = System.Windows.Media.Color;
using MediaBrush = System.Windows.Media.Brush;
using MediaSolidColorBrush = System.Windows.Media.SolidColorBrush;

namespace SliceRing.App.Themes;

public sealed class WheelPalette
{
    public required string DisplayName { get; init; }
    public required string Tagline { get; init; }
    public bool IsLight { get; init; }
    /// <summary>Solid opaque backing plate behind segment gaps so underlying text never bleeds through.</summary>
    public required MediaBrush RingBackdropFill { get; init; }
    public required MediaBrush SliceFill { get; init; }
    public required MediaBrush SliceHoverFill { get; init; }
    public required MediaBrush SubSliceFill { get; init; }
    public required MediaBrush SubSliceHoverFill { get; init; }
    public required MediaBrush SliceStroke { get; init; }
    public required MediaBrush AccentBrush { get; init; }
    public required MediaBrush HubFill { get; init; }
    public required MediaBrush HubStroke { get; init; }
    public required MediaBrush PrimaryText { get; init; }
    public required MediaBrush SecondaryText { get; init; }
    public required MediaBrush HoverText { get; init; }
    public required MediaBrush TooltipBackground { get; init; }
    public required MediaBrush TooltipBorder { get; init; }
    public required MediaColor ShadowColor { get; init; }

    public MediaBrush CategoryBrush(string? category)
    {
        var key = (category ?? string.Empty).ToLowerInvariant();
        if (IsLight)
        {
            return key switch
            {
                "video" => WheelTheme.CatVideoLight,
                "image" => WheelTheme.CatImageLight,
                "audio" => WheelTheme.CatAudioLight,
                "pdf" => WheelTheme.CatPdfLight,
                "archive" => WheelTheme.CatArchiveLight,
                _ => AccentBrush
            };
        }

        return key switch
        {
            "video" => WheelTheme.CatVideoDark,
            "image" => WheelTheme.CatImageDark,
            "audio" => WheelTheme.CatAudioDark,
            "pdf" => WheelTheme.CatPdfDark,
            "archive" => WheelTheme.CatArchiveDark,
            _ => AccentBrush
        };
    }
}

/// <summary>
/// Solid, 100% opaque, WCAG AA high-contrast radial wheel palettes.
/// Prevents underlying UI text bleed-through while preserving SliceRing's dark slate & teal accent identity.
/// </summary>
public static class WheelTheme
{
    public static WheelPalette Resolve(WheelDesignStyle design, ThemeMode fallbackTheme = ThemeMode.Dark) => design switch
    {
        WheelDesignStyle.NeonOrbit => NeonOrbit,
        WheelDesignStyle.FrostedGlass => FrostedGlass,
        WheelDesignStyle.CyberGlow => CyberGlow,
        WheelDesignStyle.EmeraldPulse => EmeraldPulse,
        WheelDesignStyle.SunsetEmber => SunsetEmber,
        WheelDesignStyle.MinimalMono => MinimalMono,
        _ => Resolve(fallbackTheme)
    };

    public static WheelPalette Resolve(ThemeMode mode)
    {
        bool useLight = mode switch
        {
            ThemeMode.Light => true,
            ThemeMode.Dark => false,
            _ => IsSystemLightTheme()
        };

        return useLight ? FrostedGlass : NeonOrbit;
    }

    private static bool IsSystemLightTheme()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            if (key?.GetValue("AppsUseLightTheme") is int val)
                return val != 0;
        }
        catch { }
        return false;
    }

    public static WheelPalette Dark => NeonOrbit;
    public static WheelPalette Light => FrostedGlass;

    // Dark-theme category tabs (>= 3:1 on dark slices)
    internal static MediaBrush CatVideoDark { get; } = Freeze(new MediaSolidColorBrush(MediaColor.FromRgb(45, 212, 191)));   // Teal
    internal static MediaBrush CatImageDark { get; } = Freeze(new MediaSolidColorBrush(MediaColor.FromRgb(96, 165, 250)));   // Sky Blue
    internal static MediaBrush CatAudioDark { get; } = Freeze(new MediaSolidColorBrush(MediaColor.FromRgb(192, 132, 252)));  // Violet
    internal static MediaBrush CatPdfDark { get; } = Freeze(new MediaSolidColorBrush(MediaColor.FromRgb(251, 113, 133)));    // Rose
    internal static MediaBrush CatArchiveDark { get; } = Freeze(new MediaSolidColorBrush(MediaColor.FromRgb(251, 191, 36))); // Amber

    // Light-theme category tabs (>= 4.5:1 on light alabaster slices)
    internal static MediaBrush CatVideoLight { get; } = Freeze(new MediaSolidColorBrush(MediaColor.FromRgb(15, 118, 110)));  // Deep Teal
    internal static MediaBrush CatImageLight { get; } = Freeze(new MediaSolidColorBrush(MediaColor.FromRgb(29, 78, 216)));   // Cobalt
    internal static MediaBrush CatAudioLight { get; } = Freeze(new MediaSolidColorBrush(MediaColor.FromRgb(126, 34, 206)));  // Deep Violet
    internal static MediaBrush CatPdfLight { get; } = Freeze(new MediaSolidColorBrush(MediaColor.FromRgb(190, 18, 60)));     // Crimson
    internal static MediaBrush CatArchiveLight { get; } = Freeze(new MediaSolidColorBrush(MediaColor.FromRgb(180, 83, 9)));  // Deep Amber

    public static WheelPalette NeonOrbit { get; } = new()
    {
        DisplayName = "Neon Orbit",
        Tagline = "Opaque obsidian slate with crisp teal selection accent",
        IsLight = false,
        RingBackdropFill = Freeze(new MediaSolidColorBrush(MediaColor.FromRgb(11, 17, 29))),
        SliceFill = Freeze(new MediaSolidColorBrush(MediaColor.FromRgb(22, 31, 46))),
        SliceHoverFill = Freeze(new MediaSolidColorBrush(MediaColor.FromRgb(19, 78, 74))),    // Rich deep teal (9.3:1 white text, 5.1:1 bright teal)
        SubSliceFill = Freeze(new MediaSolidColorBrush(MediaColor.FromRgb(28, 39, 58))),
        SubSliceHoverFill = Freeze(new MediaSolidColorBrush(MediaColor.FromRgb(17, 94, 89))), // Deep teal (7.5:1 white text)
        SliceStroke = Freeze(new MediaSolidColorBrush(MediaColor.FromRgb(51, 65, 85))),
        AccentBrush = Freeze(new MediaSolidColorBrush(MediaColor.FromRgb(45, 212, 191))),     // Bright teal accent
        HubFill = Freeze(new MediaSolidColorBrush(MediaColor.FromRgb(15, 23, 38))),
        HubStroke = Freeze(new MediaSolidColorBrush(MediaColor.FromRgb(45, 212, 191))),
        PrimaryText = Freeze(new MediaSolidColorBrush(MediaColor.FromRgb(241, 245, 249))),
        SecondaryText = Freeze(new MediaSolidColorBrush(MediaColor.FromRgb(148, 163, 184))),
        HoverText = Freeze(new MediaSolidColorBrush(MediaColor.FromRgb(255, 255, 255))),
        TooltipBackground = Freeze(new MediaSolidColorBrush(MediaColor.FromRgb(15, 23, 38))),
        TooltipBorder = Freeze(new MediaSolidColorBrush(MediaColor.FromRgb(45, 212, 191))),
        ShadowColor = MediaColor.FromArgb(185, 0, 0, 0)
    };

    public static WheelPalette FrostedGlass { get; } = new()
    {
        DisplayName = "Frosted Glass",
        Tagline = "Solid bright alabaster with crisp teal highlights",
        IsLight = true,
        RingBackdropFill = Freeze(new MediaSolidColorBrush(MediaColor.FromRgb(226, 232, 240))),
        SliceFill = Freeze(new MediaSolidColorBrush(MediaColor.FromRgb(248, 250, 252))),
        SliceHoverFill = Freeze(new MediaSolidColorBrush(MediaColor.FromRgb(204, 251, 241))),    // Soft solid teal wash (14.8:1 dark ink, 4.7:1 deep teal accent)
        SubSliceFill = Freeze(new MediaSolidColorBrush(MediaColor.FromRgb(241, 245, 249))),
        SubSliceHoverFill = Freeze(new MediaSolidColorBrush(MediaColor.FromRgb(153, 246, 228))), // Vibrant light teal (13.5:1 dark ink)
        SliceStroke = Freeze(new MediaSolidColorBrush(MediaColor.FromRgb(190, 203, 219))),
        AccentBrush = Freeze(new MediaSolidColorBrush(MediaColor.FromRgb(15, 118, 110))),        // Deep teal (5.4:1 on white hub)
        HubFill = Freeze(new MediaSolidColorBrush(MediaColor.FromRgb(255, 255, 255))),
        HubStroke = Freeze(new MediaSolidColorBrush(MediaColor.FromRgb(15, 118, 110))),
        PrimaryText = Freeze(new MediaSolidColorBrush(MediaColor.FromRgb(15, 23, 42))),
        SecondaryText = Freeze(new MediaSolidColorBrush(MediaColor.FromRgb(71, 85, 105))),
        HoverText = Freeze(new MediaSolidColorBrush(MediaColor.FromRgb(15, 23, 42))),
        TooltipBackground = Freeze(new MediaSolidColorBrush(MediaColor.FromRgb(255, 255, 255))),
        TooltipBorder = Freeze(new MediaSolidColorBrush(MediaColor.FromRgb(15, 118, 110))),
        ShadowColor = MediaColor.FromArgb(115, 15, 23, 42)
    };

    public static WheelPalette CyberGlow { get; } = new()
    {
        DisplayName = "Cyber Glow",
        Tagline = "Opaque void violet with neon magenta & purple energy",
        IsLight = false,
        RingBackdropFill = Freeze(new MediaSolidColorBrush(MediaColor.FromRgb(11, 7, 22))),
        SliceFill = Freeze(new MediaSolidColorBrush(MediaColor.FromRgb(26, 16, 46))),
        SliceHoverFill = Freeze(new MediaSolidColorBrush(MediaColor.FromRgb(76, 29, 149))),
        SubSliceFill = Freeze(new MediaSolidColorBrush(MediaColor.FromRgb(35, 22, 60))),
        SubSliceHoverFill = Freeze(new MediaSolidColorBrush(MediaColor.FromRgb(91, 33, 182))),
        SliceStroke = Freeze(new MediaSolidColorBrush(MediaColor.FromRgb(91, 59, 138))),
        AccentBrush = Freeze(new MediaSolidColorBrush(MediaColor.FromRgb(232, 121, 249))),
        HubFill = Freeze(new MediaSolidColorBrush(MediaColor.FromRgb(16, 10, 30))),
        HubStroke = Freeze(new MediaSolidColorBrush(MediaColor.FromRgb(232, 121, 249))),
        PrimaryText = Freeze(new MediaSolidColorBrush(MediaColor.FromRgb(250, 245, 255))),
        SecondaryText = Freeze(new MediaSolidColorBrush(MediaColor.FromRgb(216, 180, 254))),
        HoverText = Freeze(new MediaSolidColorBrush(MediaColor.FromRgb(255, 255, 255))),
        TooltipBackground = Freeze(new MediaSolidColorBrush(MediaColor.FromRgb(18, 11, 34))),
        TooltipBorder = Freeze(new MediaSolidColorBrush(MediaColor.FromRgb(232, 121, 249))),
        ShadowColor = MediaColor.FromArgb(185, 20, 0, 42)
    };

    public static WheelPalette EmeraldPulse { get; } = new()
    {
        DisplayName = "Emerald Pulse",
        Tagline = "Opaque dark forest with crisp mint-emerald glow",
        IsLight = false,
        RingBackdropFill = Freeze(new MediaSolidColorBrush(MediaColor.FromRgb(7, 17, 15))),
        SliceFill = Freeze(new MediaSolidColorBrush(MediaColor.FromRgb(16, 34, 30))),
        SliceHoverFill = Freeze(new MediaSolidColorBrush(MediaColor.FromRgb(6, 78, 59))),
        SubSliceFill = Freeze(new MediaSolidColorBrush(MediaColor.FromRgb(21, 46, 40))),
        SubSliceHoverFill = Freeze(new MediaSolidColorBrush(MediaColor.FromRgb(6, 95, 70))),
        SliceStroke = Freeze(new MediaSolidColorBrush(MediaColor.FromRgb(45, 92, 79))),
        AccentBrush = Freeze(new MediaSolidColorBrush(MediaColor.FromRgb(52, 211, 153))),
        HubFill = Freeze(new MediaSolidColorBrush(MediaColor.FromRgb(10, 23, 20))),
        HubStroke = Freeze(new MediaSolidColorBrush(MediaColor.FromRgb(52, 211, 153))),
        PrimaryText = Freeze(new MediaSolidColorBrush(MediaColor.FromRgb(236, 253, 245))),
        SecondaryText = Freeze(new MediaSolidColorBrush(MediaColor.FromRgb(167, 243, 208))),
        HoverText = Freeze(new MediaSolidColorBrush(MediaColor.FromRgb(255, 255, 255))),
        TooltipBackground = Freeze(new MediaSolidColorBrush(MediaColor.FromRgb(11, 26, 22))),
        TooltipBorder = Freeze(new MediaSolidColorBrush(MediaColor.FromRgb(52, 211, 153))),
        ShadowColor = MediaColor.FromArgb(185, 0, 20, 14)
    };

    public static WheelPalette SunsetEmber { get; } = new()
    {
        DisplayName = "Sunset Ember",
        Tagline = "Opaque warm espresso with amber-coral highlights",
        IsLight = false,
        RingBackdropFill = Freeze(new MediaSolidColorBrush(MediaColor.FromRgb(18, 12, 13))),
        SliceFill = Freeze(new MediaSolidColorBrush(MediaColor.FromRgb(35, 23, 25))),
        SliceHoverFill = Freeze(new MediaSolidColorBrush(MediaColor.FromRgb(124, 45, 18))),
        SubSliceFill = Freeze(new MediaSolidColorBrush(MediaColor.FromRgb(48, 30, 32))),
        SubSliceHoverFill = Freeze(new MediaSolidColorBrush(MediaColor.FromRgb(154, 52, 18))),
        SliceStroke = Freeze(new MediaSolidColorBrush(MediaColor.FromRgb(105, 65, 55))),
        AccentBrush = Freeze(new MediaSolidColorBrush(MediaColor.FromRgb(251, 146, 60))),
        HubFill = Freeze(new MediaSolidColorBrush(MediaColor.FromRgb(24, 15, 17))),
        HubStroke = Freeze(new MediaSolidColorBrush(MediaColor.FromRgb(251, 146, 60))),
        PrimaryText = Freeze(new MediaSolidColorBrush(MediaColor.FromRgb(255, 247, 237))),
        SecondaryText = Freeze(new MediaSolidColorBrush(MediaColor.FromRgb(253, 186, 116))),
        HoverText = Freeze(new MediaSolidColorBrush(MediaColor.FromRgb(255, 255, 255))),
        TooltipBackground = Freeze(new MediaSolidColorBrush(MediaColor.FromRgb(28, 17, 19))),
        TooltipBorder = Freeze(new MediaSolidColorBrush(MediaColor.FromRgb(251, 146, 60))),
        ShadowColor = MediaColor.FromArgb(185, 28, 8, 4)
    };

    public static WheelPalette MinimalMono { get; } = new()
    {
        DisplayName = "Minimal Mono",
        Tagline = "Opaque matte graphite with crisp high-contrast focus",
        IsLight = false,
        RingBackdropFill = Freeze(new MediaSolidColorBrush(MediaColor.FromRgb(12, 12, 14))),
        SliceFill = Freeze(new MediaSolidColorBrush(MediaColor.FromRgb(24, 24, 27))),
        SliceHoverFill = Freeze(new MediaSolidColorBrush(MediaColor.FromRgb(63, 63, 70))),
        SubSliceFill = Freeze(new MediaSolidColorBrush(MediaColor.FromRgb(39, 39, 42))),
        SubSliceHoverFill = Freeze(new MediaSolidColorBrush(MediaColor.FromRgb(82, 82, 91))),
        SliceStroke = Freeze(new MediaSolidColorBrush(MediaColor.FromRgb(82, 82, 91))),
        AccentBrush = Freeze(new MediaSolidColorBrush(MediaColor.FromRgb(244, 244, 245))),
        HubFill = Freeze(new MediaSolidColorBrush(MediaColor.FromRgb(16, 16, 19))),
        HubStroke = Freeze(new MediaSolidColorBrush(MediaColor.FromRgb(244, 244, 245))),
        PrimaryText = Freeze(new MediaSolidColorBrush(MediaColor.FromRgb(244, 244, 245))),
        SecondaryText = Freeze(new MediaSolidColorBrush(MediaColor.FromRgb(161, 161, 170))),
        HoverText = Freeze(new MediaSolidColorBrush(MediaColor.FromRgb(255, 255, 255))),
        TooltipBackground = Freeze(new MediaSolidColorBrush(MediaColor.FromRgb(20, 20, 24))),
        TooltipBorder = Freeze(new MediaSolidColorBrush(MediaColor.FromRgb(228, 228, 231))),
        ShadowColor = MediaColor.FromArgb(185, 0, 0, 0)
    };

    private static MediaSolidColorBrush Freeze(MediaSolidColorBrush brush)
    {
        brush.Freeze();
        return brush;
    }
}
