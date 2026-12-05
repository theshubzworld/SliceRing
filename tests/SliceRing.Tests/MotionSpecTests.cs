using System;
using System.IO;
using System.Text.RegularExpressions;
using SliceRing.Core.Design;
using Xunit;

namespace SliceRing.Tests;

public class MotionSpecTests
{
    private static string TokensXaml()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null)
        {
            var candidate = Path.Combine(dir.FullName, "src", "SliceRing.App", "Themes", "Tokens.xaml");
            if (File.Exists(candidate)) return File.ReadAllText(candidate);
            dir = dir.Parent;
        }
        throw new FileNotFoundException("Themes/Tokens.xaml not found above the test output directory.");
    }

    private static double TokenMs(string key)
    {
        var m = Regex.Match(TokensXaml(), $@"x:Key=""{key}"">\s*0:0:([0-9.]+)\s*</Duration>");
        Assert.True(m.Success, $"Duration token {key} not found in Tokens.xaml");
        return double.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture) * 1000.0;
    }

    [Fact]
    public void XamlMotionTokens_MatchTheCoreSpec()
    {
        // If you change a duration, change it in MotionSpec.cs and Tokens.xaml together.
        Assert.Equal(MotionSpec.FastMs, TokenMs("MotionFast"), 3);
        Assert.Equal(MotionSpec.BaseMs, TokenMs("MotionBase"), 3);
        Assert.Equal(MotionSpec.SlowMs, TokenMs("MotionSlow"), 3);
    }

    [Fact]
    public void Durations_AreOrdered_AndStaggerNeverDelaysInteractionForLong()
    {
        Assert.True(MotionSpec.FastMs < MotionSpec.BaseMs && MotionSpec.BaseMs < MotionSpec.SlowMs);

        // Worst case: the last of 10 slices starts after lead + 9 staggers, then runs its duration.
        // The wheel is hoverable from frame one, but the whole open should still finish quickly.
        int snappy = MotionSpec.SliceLeadMs + 9 * MotionSpec.SnappyStaggerMs + MotionSpec.FastMs;
        int smooth = MotionSpec.SliceLeadMs + 9 * MotionSpec.SmoothStaggerMs + MotionSpec.BaseMs;
        int bouncy = MotionSpec.SliceLeadMs + 9 * MotionSpec.BouncyStaggerMs + MotionSpec.SpringMs;

        Assert.True(snappy <= 160, $"Snappy open takes {snappy} ms");
        Assert.True(smooth <= 240, $"Smooth open takes {smooth} ms");
        Assert.True(bouncy <= 330, $"Bouncy open takes {bouncy} ms");
        Assert.True(snappy < smooth && smooth < bouncy);
    }
}
