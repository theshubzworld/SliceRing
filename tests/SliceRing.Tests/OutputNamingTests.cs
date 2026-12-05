using System.IO;
using SliceRing.Core.Configuration;
using SliceRing.Core.Execution;
using Xunit;

namespace SliceRing.Tests;

public class OutputNamingTests
{
    [Fact]
    public void ResolveOutputPath_AddsSuffixAndNeverOverwritesOriginal()
    {
        var dir = Path.Combine(Path.GetTempPath(), "SliceRing_Naming_" + Path.GetRandomFileName());
        Directory.CreateDirectory(dir);
        try
        {
            var original = Path.Combine(dir, "my vacation video.mp4");
            File.WriteAllText(original, "orig");

            // Normal suffix
            var out1 = OutputNaming.ResolveOutputPath(original, "_compressed", ".mp4");
            Assert.Equal(Path.Combine(dir, "my vacation video_compressed.mp4"), out1);

            // Empty suffix + same extension -> must auto-add _copy so original is protected
            var safeOut = OutputNaming.ResolveOutputPath(original, "", ".mp4");
            Assert.NotEqual(original, safeOut);
            Assert.Equal(Path.Combine(dir, "my vacation video_copy.mp4"), safeOut);
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void ResolveOutputPath_AutoNumbersCollisionsAndSupportsUnicode()
    {
        var dir = Path.Combine(Path.GetTempPath(), "SliceRing_Collision_" + Path.GetRandomFileName());
        Directory.CreateDirectory(dir);
        try
        {
            var original = Path.Combine(dir, "日本語 動画.mp4");
            File.WriteAllText(original, "orig");

            var first = OutputNaming.ResolveOutputPath(original, "_compressed", ".mp4");
            File.WriteAllText(first, "v1");

            var second = OutputNaming.ResolveOutputPath(original, "_compressed", ".mp4");
            Assert.Equal(Path.Combine(dir, "日本語 動画_compressed (2).mp4"), second);
            File.WriteAllText(second, "v2");

            var third = OutputNaming.ResolveOutputPath(original, "_compressed", ".mp4");
            Assert.Equal(Path.Combine(dir, "日本語 動画_compressed (3).mp4"), third);
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void ResolveOutputPath_RespectsCustomOutputFolder()
    {
        var dir = Path.Combine(Path.GetTempPath(), "SliceRing_CustomOut_" + Path.GetRandomFileName());
        var customDir = Path.Combine(dir, "exports");
        Directory.CreateDirectory(dir);
        Directory.CreateDirectory(customDir);
        try
        {
            var original = Path.Combine(dir, "photo.png");
            File.WriteAllText(original, "img");

            var output = OutputNaming.ResolveOutputPath(
                original, "_small", ".jpg", OutputLocationMode.CustomFolder, customDir);

            Assert.Equal(Path.Combine(customDir, "photo_small.jpg"), output);
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }
}
