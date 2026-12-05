using System;
using System.IO;
using System.Linq;
using SliceRing.Core.Execution;
using SliceRing.Core.Registry;
using Xunit;

namespace SliceRing.Tests;

public class MediaWorkflowTests
{
    [Fact]
    public void ComputePartitionRanges_WithoutAndWithOverlap_ProducesExpectedClips()
    {
        var plain = MediaWorkflowHelper.ComputePartitionRanges(25.0, 10.0, 0.0);
        Assert.Equal(3, plain.Count);
        Assert.Equal(new TimeRange(0, 10), plain[0]);
        Assert.Equal(new TimeRange(10, 20), plain[1]);
        Assert.Equal(new TimeRange(20, 25), plain[2]);

        // 10s clips with 2s overlap -> step = 8s -> [0..10], [8..18], [16..25]
        var overlapped = MediaWorkflowHelper.ComputePartitionRanges(25.0, 10.0, 2.0);
        Assert.Equal(3, overlapped.Count);
        Assert.Equal(new TimeRange(0, 10), overlapped[0]);
        Assert.Equal(new TimeRange(8, 18), overlapped[1]);
        Assert.Equal(new TimeRange(16, 25), overlapped[2]);
    }

    [Fact]
    public void ParseSilencePhraseRanges_CutsAtSilenceMidpoints()
    {
        const string fakeStderr = """
            [silencedetect @ 000001] silence_start: 4.0
            [silencedetect @ 000001] silence_end: 5.0 | silence_duration: 1.0
            [silencedetect @ 000001] silence_start: 10.2
            [silencedetect @ 000001] silence_end: 11.0 | silence_duration: 0.8
            """;

        var phrases = MediaWorkflowHelper.ParseSilencePhraseRanges(fakeStderr, totalDurationSeconds: 16.0);
        Assert.Equal(3, phrases.Count);
        Assert.Equal(new TimeRange(0, 4.5), phrases[0]);
        Assert.Equal(new TimeRange(4.5, 10.6), phrases[1]);
        Assert.Equal(new TimeRange(10.6, 16.0), phrases[2]);
    }

    [Fact]
    public void OrderPathsNaturally_SortsNumericSuffixesCorrectly()
    {
        var input = new[] { "clip_part_10.wav", "clip_part_2.wav", "clip_part_1.wav" };
        var sorted = MediaWorkflowHelper.OrderPathsNaturally(input);
        Assert.Equal(new[] { "clip_part_1.wav", "clip_part_2.wav", "clip_part_10.wav" }, sorted);
    }

    [Fact]
    public void Registry_ShowsMuxOnlyForMixedAudioVideo_AndStitchOnlyForTwoOrMore()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        string? defaultPath = null;
        while (dir != null)
        {
            var c = Path.Combine(dir.FullName, "config", "actions.default.json");
            if (File.Exists(c)) { defaultPath = c; break; }
            dir = dir.Parent;
        }
        Assert.NotNull(defaultPath);

        var reg = new ActionRegistry();
        var res = reg.LoadFromFiles(new[] { defaultPath! });
        Assert.Empty(res.Warnings);

        // Single video: no stitch, no mux
        var singleVid = reg.GetActionsForFiles(new[] { @"C:\a.mp4" });
        Assert.DoesNotContain(singleVid, a => a.Id == "video_concat");
        Assert.DoesNotContain(singleVid, a => a.Id == "media_mux_av");
        Assert.Contains(singleVid, a => a.Id == "video_extract_frame");

        // Two videos: stitch appears, mux still hidden
        var twoVids = reg.GetActionsForFiles(new[] { @"C:\a.mp4", @"C:\b.mp4" });
        Assert.Contains(twoVids, a => a.Id == "video_concat");
        Assert.DoesNotContain(twoVids, a => a.Id == "media_mux_av");

        // One video + one audio: Combine A+V appears!
        var mixedAv = reg.GetActionsForFiles(new[] { @"C:\clip.mp4", @"C:\vocal.wav" });
        Assert.Contains(mixedAv, a => a.Id == "media_mux_av");
    }
}
