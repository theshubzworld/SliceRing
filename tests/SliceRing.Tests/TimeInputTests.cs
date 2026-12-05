using SliceRing.Core.Execution;
using Xunit;

namespace SliceRing.Tests;

public class TimeInputTests
{
    [Theory]
    [InlineData("10", 10)]            // seconds, NOT ten days (the TimeSpan.TryParse trap)
    [InlineData("90", 90)]
    [InlineData("12.5", 12.5)]
    [InlineData("1:30", 90)]
    [InlineData("00:01:10", 70)]
    [InlineData("1:02:03", 3723)]
    [InlineData("  0:45  ", 45)]
    [InlineData("100:00", 6000)]      // a leading part may exceed 59
    public void Parses_ValidTimes(string text, double expectedSeconds)
    {
        Assert.True(TimeInput.TryParseSeconds(text, out double s));
        Assert.Equal(expectedSeconds, s, 3);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    [InlineData("abc")]
    [InlineData("1:75")]              // minutes/seconds must be < 60 unless leading
    [InlineData("1:2:3:4")]
    [InlineData("-5")]
    [InlineData("1::2")]
    [InlineData("1e3")]               // no exponent notation
    public void Rejects_InvalidTimes(string? text)
    {
        Assert.False(TimeInput.TryParseSeconds(text, out _));
    }

    [Theory]
    [InlineData(0, "0:00")]
    [InlineData(65, "1:05")]
    [InlineData(3599, "59:59")]
    [InlineData(3723, "1:02:03")]
    [InlineData(-4, "0:00")]
    public void FormatClock_UsesCompactForm(double seconds, string expected)
    {
        Assert.Equal(expected, TimeInput.FormatClock(seconds));
    }
}
