using SliceRing.Core.Execution;
using SliceRing.Core.Registry;
using Xunit;

namespace SliceRing.Tests;

public class CommandAndMediaTests
{
    [Fact]
    public void CommandBuilder_ExpandsPlaceholdersAndInList()
    {
        var action = new ActionDefinition
        {
            Id = "merge",
            Label = "Merge",
            Backend = "magick",
            Extensions = new() { "png" },
            Args = new() { "{in_list}", "-quality", "90", "{out}" }
        };

        var ctx = new CommandContext
        {
            InputPath = @"C:\My Photos\a 1.png",
            AllInputPaths = new[] { @"C:\My Photos\a 1.png", @"C:\My Photos\b 2.png" },
            OutputPath = @"C:\My Photos\a 1_combined.pdf"
        };

        var args = CommandBuilder.BuildArguments(action, null, ctx);
        Assert.Equal(5, args.Count);
        Assert.Equal(@"C:\My Photos\a 1.png", args[0]);
        Assert.Equal(@"C:\My Photos\b 2.png", args[1]);
        Assert.Equal("-quality", args[2]);
        Assert.Equal("90", args[3]);
        Assert.Equal(@"C:\My Photos\a 1_combined.pdf", args[4]);

        var display = CommandBuilder.FormatDisplayCommand("magick", args);
        Assert.Contains("\"C:\\My Photos\\a 1.png\"", display);
    }

    [Fact]
    public void CommandBuilder_SplitsSingleStringCommandTemplate()
    {
        var tokens = CommandBuilder.SplitCommandTemplate("-i \"{in}\" -vf \"scale=-2:720\" \"{out}\"");
        Assert.Equal(new[] { "-i", "{in}", "-vf", "scale=-2:720", "{out}" }, tokens);
    }

    [Fact]
    public void TargetBitrateCalculation_ProducesSensibleKbps()
    {
        // 8 MB over 60 seconds with 96k audio -> ~930 kbps video
        int kbps = MediaAnalyzer.CalculateTargetVideoBitrateKbps(8.0, 60.0, 96);
        Assert.InRange(kbps, 850, 1050);

        // Very long video clamps cleanly at minimum floor 120 kbps
        int minKbps = MediaAnalyzer.CalculateTargetVideoBitrateKbps(8.0, 3600.0, 96);
        Assert.Equal(120, minKbps);
    }

    [Fact]
    public void FfmpegProgressParser_ParsesDurationAndTime()
    {
        Assert.True(FfmpegProgressParser.TryParseDurationSeconds("  Duration: 00:01:40.00, start: 0.000000", out double dur));
        Assert.Equal(100.0, dur, precision: 2);

        Assert.True(FfmpegProgressParser.TryParseTimeSeconds("frame= 1200 fps=60 q=28.0 size= 2048kB time=00:00:50.00 bitrate= 335.5kbits/s", out double cur));
        Assert.Equal(50.0, cur, precision: 2);

        double pct = FfmpegProgressParser.ComputePercent(cur, dur);
        Assert.Equal(50.0, pct, precision: 1);
    }
}
