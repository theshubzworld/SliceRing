using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using SliceRing.Core.Configuration;
using SliceRing.Core.Execution;
using SliceRing.Core.Features;
using SliceRing.Core.Registry;
using Xunit;

namespace SliceRing.Tests;

public class FeaturesAndQueueTests
{
    [Fact]
    public void SmartOrderEngine_PromotesMostUsedActionToFront()
    {
        var usageFile = Path.Combine(Path.GetTempPath(), "SliceRing_Usage_" + Path.GetRandomFileName() + ".json");
        try
        {
            var engine = new SmartOrderEngine(usageFile);
            var files = new[] { @"C:\test\demo.mp4" };
            var actions = new List<ActionDefinition>
            {
                new() { Id = "a1", Label = "First" },
                new() { Id = "a2", Label = "Second" },
                new() { Id = "a3", Label = "Third" }
            };

            engine.RecordUsage(files, "a3");
            engine.RecordUsage(files, "a3");
            engine.RecordUsage(files, "a2");

            var ordered = engine.OrderActions(files, actions, enabled: true);
            Assert.Equal("a3", ordered[0].Id);
            Assert.Equal("a2", ordered[1].Id);
            Assert.Equal("a1", ordered[2].Id);
        }
        finally
        {
            if (File.Exists(usageFile)) File.Delete(usageFile);
        }
    }

    [Fact]
    public void ProfileManager_MatchesDownloadsFolderAndPinsActions()
    {
        var profFile = Path.Combine(Path.GetTempPath(), "SliceRing_Prof_" + Path.GetRandomFileName() + ".json");
        try
        {
            var pm = new ProfileManager(profFile);
            var matched = pm.MatchProfile(@"C:\Users\Alice\Downloads", "explorer");
            Assert.NotNull(matched);
            Assert.Equal("Downloads", matched!.Name);

            var actions = new List<ActionDefinition>
            {
                new() { Id = "generic_copy_path", Label = "Copy" },
                new() { Id = "archive_extract_folder", Label = "Extract" }
            };
            var applied = pm.ApplyProfile(matched, actions);
            Assert.Equal("archive_extract_folder", applied[0].Id);
        }
        finally
        {
            if (File.Exists(profFile)) File.Delete(profFile);
        }
    }

    [Fact]
    public async Task JobQueue_BuiltinZipAndUndo_WorksEndToEndWithoutTouchingOriginals()
    {
        var dir = Path.Combine(Path.GetTempPath(), "SliceRing_ZipTest_" + Path.GetRandomFileName());
        var undoPath = Path.Combine(dir, "undo.json");
        Directory.CreateDirectory(dir);
        try
        {
            var f1 = Path.Combine(dir, "hello world.txt");
            var f2 = Path.Combine(dir, "notes.md");
            File.WriteAllText(f1, "Hello SliceRing!");
            File.WriteAllText(f2, "# Notes");

            var settings = new AppSettings();
            var locator = new BackendLocator(settings);
            var analyzer = new MediaAnalyzer(locator);
            var undo = new UndoHistoryStore(undoPath);
            using var queue = new JobQueue(settings, locator, analyzer, undo);

            var zipAction = new ActionDefinition
            {
                Id = "generic_zip",
                Label = "Zip",
                Backend = "builtin",
                CombineInputs = true,
                Extensions = new() { "*" }
            };

            var batch = await queue.RunSynchronouslyAsync(new JobExecutionRequest
            {
                Action = zipAction,
                InputPaths = new[] { f1, f2 }
            });

            Assert.Equal(JobStatus.Completed, batch.Status);
            Assert.Single(batch.OutputPaths);
            Assert.True(File.Exists(batch.OutputPaths[0]));

            // Originals are untouched
            Assert.True(File.Exists(f1));
            Assert.True(File.Exists(f2));

            // Undo deletes ONLY the created zip
            var (deleted, err) = undo.DeleteBatchOutputs(batch.BatchId);
            Assert.Null(err);
            Assert.Equal(1, deleted);
            Assert.False(File.Exists(batch.OutputPaths[0]));
            Assert.True(File.Exists(f1));
            Assert.True(File.Exists(f2));
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void SettingsStore_PersistsWheelDesignScaleAndAnimation()
    {
        var path = Path.Combine(Path.GetTempPath(), "SliceRing_Settings_" + Path.GetRandomFileName() + ".json");
        try
        {
            var store = new SettingsStore(path);
            var cfg = new AppSettings
            {
                WheelDesign = WheelDesignStyle.CyberGlow,
                WheelAnimation = WheelAnimationStyle.Bouncy,
                WheelScale = 1.15,
                TriggerKeyName = "CapsLock",
                TriggerVirtualKey = 0x14
            };
            store.Save(cfg);

            var reloaded = store.Load();
            Assert.Equal(WheelDesignStyle.CyberGlow, reloaded.WheelDesign);
            Assert.Equal(WheelAnimationStyle.Bouncy, reloaded.WheelAnimation);
            Assert.Equal(1.15, reloaded.WheelScale, precision: 2);
            Assert.Equal("CapsLock", reloaded.TriggerKeyName);
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }
}
