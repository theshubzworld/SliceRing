using System;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using SliceRing.Core.Configuration;
using Xunit;

namespace SliceRing.Tests;

public class WheelSizeTests
{
    [Theory]
    [InlineData(0.5, WheelSize.Min)]
    [InlineData(0.80, WheelSize.Min)]   // the old minimum, now below the legibility floor
    [InlineData(0.90, 0.90)]
    [InlineData(1.0, 1.0)]
    [InlineData(1.25, 1.25)]
    [InlineData(3.0, WheelSize.Max)]
    public void Clamp_KeepsTheValueInsideTheAllowedRange(double input, double expected)
    {
        Assert.Equal(expected, WheelSize.Clamp(input), 6);
    }

    [Fact]
    public void SettingsSlider_UsesTheSharedRange()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        string? xaml = null;
        while (dir != null && xaml == null)
        {
            var candidate = Path.Combine(dir.FullName, "src", "SliceRing.App", "UI", "MainWindow.xaml");
            if (File.Exists(candidate)) xaml = File.ReadAllText(candidate);
            dir = dir.Parent;
        }
        Assert.NotNull(xaml);

        var m = Regex.Match(xaml!, @"x:Name=""WheelScaleSlider""\s+Minimum=""([0-9.]+)""\s+Maximum=""([0-9.]+)""");
        Assert.True(m.Success, "WheelScaleSlider Minimum/Maximum not found in MainWindow.xaml");
        Assert.Equal(WheelSize.Min, double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture), 6);
        Assert.Equal(WheelSize.Max, double.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture), 6);
    }
}
