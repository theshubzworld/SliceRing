using System.IO;
using System.Linq;
using SliceRing.Core.Registry;
using Xunit;

namespace SliceRing.Tests;

public class RegistryTests
{
    [Fact]
    public void DefaultRegistry_LoadsCleanlyWithZeroWarnings()
    {
        var defaultPath = FindRepoDefaultRegistry();
        var registry = new ActionRegistry();
        var result = registry.LoadFromFiles(new[] { defaultPath });

        Assert.Empty(result.Warnings);
        Assert.True(result.Actions.Count >= 20, $"Expected at least 20 built-in actions, got {result.Actions.Count}");
        Assert.NotNull(registry.FindById("video_compress"));
        Assert.NotNull(registry.FindById("video_target_size"));
        Assert.NotNull(registry.FindById("image_convert"));
        Assert.NotNull(registry.FindById("audio_normalize"));
        Assert.NotNull(registry.FindById("pdf_merge"));
        Assert.NotNull(registry.FindById("generic_zip"));
    }

    [Fact]
    public void InvalidEntries_AreIgnoredWithWarnings_WhileValidEntriesLoad()
    {
        const string json = """
        {
          "version": "1.0",
          "actions": [
            {
              "id": "good_action",
              "label": "Good",
              "extensions": ["mp4"],
              "backend": "ffmpeg",
              "args": ["-i", "{in}", "{out}"]
            },
            {
              "id": "",
              "label": "Missing ID",
              "extensions": ["mp4"],
              "backend": "ffmpeg",
              "args": ["-i", "{in}", "{out}"]
            },
            {
              "id": "bad_backend",
              "label": "Bad Backend",
              "extensions": ["mp4"],
              "backend": "nonexistent_tool",
              "args": ["{in}"]
            },
            {
              "id": "missing_args",
              "label": "No Args",
              "extensions": ["mp4"],
              "backend": "ffmpeg"
            }
          ]
        }
        """;

        var registry = new ActionRegistry();
        var result = registry.LoadFromJson(json, "test.json");

        Assert.Single(result.Actions);
        Assert.Equal("good_action", result.Actions[0].Id);
        Assert.Equal(3, result.Warnings.Count);
    }

    [Fact]
    public void Filtering_MatchesVideoAndGenericActionsOnly()
    {
        var registry = new ActionRegistry();
        registry.LoadFromFiles(new[] { FindRepoDefaultRegistry() });

        var videoActions = registry.GetActionsForFiles(new[] { @"C:\Videos\clip.mp4" });
        Assert.Contains(videoActions, a => a.Id == "video_compress");
        Assert.Contains(videoActions, a => a.Id == "generic_zip");
        Assert.DoesNotContain(videoActions, a => a.Id == "pdf_merge");
        Assert.DoesNotContain(videoActions, a => a.Id == "image_convert");

        // Specific actions appear before generic '*' actions
        int compressIdx = videoActions.FindIndex(a => a.Id == "video_compress");
        int zipIdx = videoActions.FindIndex(a => a.Id == "generic_zip");
        Assert.True(compressIdx < zipIdx);
    }

    [Fact]
    public void Filtering_MixedSelection_ReturnsOnlyCommonActions()
    {
        var registry = new ActionRegistry();
        registry.LoadFromFiles(new[] { FindRepoDefaultRegistry() });

        var mixed = registry.GetActionsForFiles(new[] { @"C:\a.mp4", @"C:\b.pdf" });
        Assert.DoesNotContain(mixed, a => a.Id == "video_compress");
        Assert.DoesNotContain(mixed, a => a.Id == "pdf_merge");
        Assert.Contains(mixed, a => a.Id == "generic_zip");
        Assert.Contains(mixed, a => a.Id == "generic_copy_path");
    }

    [Fact]
    public void PluginJson_CanAddOrOverrideActionWithoutRebuild()
    {
        var dir = Path.Combine(Path.GetTempPath(), "SliceRing_PluginTest_" + Path.GetRandomFileName());
        Directory.CreateDirectory(dir);
        try
        {
            var pluginPath = Path.Combine(dir, "custom_watermark.json");
            File.WriteAllText(pluginPath, """
            {
              "id": "custom_thumbnail",
              "label": "Extract Frame",
              "icon": "📸",
              "description": "Grab frame at 1s",
              "extensions": ["mp4", "mov"],
              "backend": "ffmpeg",
              "outputSuffix": "_thumb",
              "outputExtension": ".jpg",
              "args": ["-y", "-ss", "00:00:01", "-i", "{in}", "-frames:v", "1", "{out}"]
            }
            """);

            var registry = new ActionRegistry();
            var res = registry.LoadFromFiles(new[] { FindRepoDefaultRegistry(), pluginPath });
            Assert.Empty(res.Warnings);
            Assert.NotNull(registry.FindById("custom_thumbnail"));
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    private static string FindRepoDefaultRegistry()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null)
        {
            var candidate = Path.Combine(dir.FullName, "config", "actions.default.json");
            if (File.Exists(candidate)) return candidate;
            dir = dir.Parent;
        }
        throw new FileNotFoundException("Could not locate config/actions.default.json");
    }
}
