using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading.Tasks;
using SliceRing.Core.Configuration;
using SliceRing.Core.Execution;
using SliceRing.Core.Features;
using SliceRing.Core.Registry;

namespace SliceRing.Tests;

public sealed class AuditFixTests
{
    private static string DefaultActionsPath =>
        Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "config", "actions.default.json"));

    [Fact]
    public async Task ArchiveExtractHere_Zip_DoesNotRecordParentFolder_AndUndoKeepsSiblingFiles()
    {
        var root = Path.Combine(Path.GetTempPath(), $"slicering_audit_zip_{Guid.NewGuid():N}");
        Directory.CreateDirectory(root);
        var undoPath = Path.Combine(Path.GetTempPath(), $"slicering_undo_{Guid.NewGuid():N}.json");

        try
        {
            var siblingFile = Path.Combine(root, "important_existing.txt");
            File.WriteAllText(siblingFile, "do not delete me");

            var zipPath = Path.Combine(root, "bundle.zip");
            using (var z = ZipFile.Open(zipPath, ZipArchiveMode.Create))
            {
                var e1 = z.CreateEntry("extracted.txt");
                using (var sw = new StreamWriter(e1.Open())) sw.Write("hello");
                var e2 = z.CreateEntry("sub/nested.txt");
                using (var sw = new StreamWriter(e2.Open())) sw.Write("nested");
            }

            var settings = new AppSettings();
            var locator = new BackendLocator(settings);
            var analyzer = new MediaAnalyzer(locator);
            var undoStore = new UndoHistoryStore(undoPath);
            using var queue = new JobQueue(settings, locator, analyzer, undoStore);

            var action = new ActionDefinition
            {
                Id = "archive_extract_here",
                Label = "Extract Here",
                Extensions = new List<string> { "zip" },
                Backend = "builtin"
            };

            var batch = await queue.RunSynchronouslyAsync(new JobExecutionRequest
            {
                Action = action,
                InputPaths = new[] { zipPath }
            });

            Assert.Equal(JobStatus.Completed, batch.Status);
            Assert.DoesNotContain(batch.OutputPaths, p =>
                string.Equals(Path.GetFullPath(p).TrimEnd('\\'), Path.GetFullPath(root).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase));
            Assert.True(File.Exists(Path.Combine(root, "extracted.txt")));
            Assert.True(File.Exists(Path.Combine(root, "sub", "nested.txt")));

            var (deleted, error) = undoStore.DeleteBatchOutputs(batch.BatchId);
            Assert.Null(error);
            Assert.Equal(2, deleted);
            Assert.True(Directory.Exists(root));
            Assert.True(File.Exists(siblingFile));
            Assert.True(File.Exists(zipPath));
            Assert.False(File.Exists(Path.Combine(root, "extracted.txt")));
            Assert.False(Directory.Exists(Path.Combine(root, "sub")));
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
            if (File.Exists(undoPath)) File.Delete(undoPath);
        }
    }

    [Fact]
    public async Task ArchiveExtractHere_ZipCollision_AutoRenamesInsteadOfOverwritingOrFailing()
    {
        var root = Path.Combine(Path.GetTempPath(), $"slicering_audit_col_{Guid.NewGuid():N}");
        Directory.CreateDirectory(root);
        var undoPath = Path.Combine(Path.GetTempPath(), $"slicering_undo_{Guid.NewGuid():N}.json");

        try
        {
            var existing = Path.Combine(root, "doc.txt");
            File.WriteAllText(existing, "original content");

            var zipPath = Path.Combine(root, "dup.zip");
            using (var z = ZipFile.Open(zipPath, ZipArchiveMode.Create))
            {
                var e = z.CreateEntry("doc.txt");
                using var sw = new StreamWriter(e.Open());
                sw.Write("from archive");
            }

            var settings = new AppSettings();
            var locator = new BackendLocator(settings);
            var analyzer = new MediaAnalyzer(locator);
            var undoStore = new UndoHistoryStore(undoPath);
            using var queue = new JobQueue(settings, locator, analyzer, undoStore);

            var batch = await queue.RunSynchronouslyAsync(new JobExecutionRequest
            {
                Action = new ActionDefinition
                {
                    Id = "archive_extract_here",
                    Label = "Extract Here",
                    Extensions = new List<string> { "zip" },
                    Backend = "builtin"
                },
                InputPaths = new[] { zipPath }
            });

            Assert.Equal(JobStatus.Completed, batch.Status);
            Assert.Equal("original content", File.ReadAllText(existing));
            var renamed = Path.Combine(root, "doc (2).txt");
            Assert.True(File.Exists(renamed));
            Assert.Equal("from archive", File.ReadAllText(renamed));
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
            if (File.Exists(undoPath)) File.Delete(undoPath);
        }
    }

    [Fact]
    public async Task ArchiveExtractHere_ZipSlip_IsRejected()
    {
        var root = Path.Combine(Path.GetTempPath(), $"slicering_audit_slip_{Guid.NewGuid():N}");
        var inner = Path.Combine(root, "inside");
        Directory.CreateDirectory(inner);
        var undoPath = Path.Combine(Path.GetTempPath(), $"slicering_undo_{Guid.NewGuid():N}.json");

        try
        {
            var zipPath = Path.Combine(inner, "evil.zip");
            using (var z = ZipFile.Open(zipPath, ZipArchiveMode.Create))
            {
                var e = z.CreateEntry("../escaped.txt");
                using var sw = new StreamWriter(e.Open());
                sw.Write("bad");
            }

            var settings = new AppSettings();
            var locator = new BackendLocator(settings);
            var analyzer = new MediaAnalyzer(locator);
            var undoStore = new UndoHistoryStore(undoPath);
            using var queue = new JobQueue(settings, locator, analyzer, undoStore);

            var batch = await queue.RunSynchronouslyAsync(new JobExecutionRequest
            {
                Action = new ActionDefinition
                {
                    Id = "archive_extract_here",
                    Label = "Extract Here",
                    Extensions = new List<string> { "zip" },
                    Backend = "builtin"
                },
                InputPaths = new[] { zipPath }
            });

            Assert.Equal(JobStatus.Failed, batch.Status);
            Assert.False(File.Exists(Path.Combine(root, "escaped.txt")));
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
            if (File.Exists(undoPath)) File.Delete(undoPath);
        }
    }

    [Fact]
    public void UndoHistoryStore_ProtectedDirectoryGuard_ProtectsRootsAndUserFolders()
    {
        Assert.True(UndoHistoryStore.IsProtectedDirectory(Path.GetPathRoot(Environment.SystemDirectory)!));
        Assert.True(UndoHistoryStore.IsProtectedDirectory(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)));
        Assert.True(UndoHistoryStore.IsProtectedDirectory(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)));
        Assert.False(UndoHistoryStore.IsProtectedDirectory(Path.Combine(Path.GetTempPath(), "slicering_safe_temp_dir")));
    }

    [Fact]
    public void JobQueue_UpdateMaxConcurrency_AppliesLiveAndClamps()
    {
        var settings = new AppSettings { MaxConcurrentJobs = 2 };
        var locator = new BackendLocator(settings);
        var analyzer = new MediaAnalyzer(locator);
        var undoPath = Path.Combine(Path.GetTempPath(), $"slicering_undo_{Guid.NewGuid():N}.json");
        try
        {
            using var queue = new JobQueue(settings, locator, analyzer, new UndoHistoryStore(undoPath));
            Assert.Equal(2, queue.MaxConcurrency);

            queue.UpdateMaxConcurrency(5);
            Assert.Equal(5, queue.MaxConcurrency);

            queue.UpdateMaxConcurrency(0);
            Assert.Equal(1, queue.MaxConcurrency);

            queue.UpdateMaxConcurrency(99);
            Assert.Equal(8, queue.MaxConcurrency);
        }
        finally
        {
            if (File.Exists(undoPath)) File.Delete(undoPath);
        }
    }

    [Fact]
    public void ActionRegistry_ApplyTargetSizePresets_UpdatesVideoTargetSizeOptions()
    {
        var registry = new ActionRegistry();
        registry.LoadFromFiles(new[] { DefaultActionsPath });

        registry.ApplyTargetSizePresets(new[] { 8, 50, 200 });

        var action = registry.FindById("video_target_size");
        Assert.NotNull(action);
        Assert.Equal(3, action!.SubOptions.Count);
        Assert.Equal(new[] { "8mb", "50mb", "200mb" }, action.SubOptions.Select(o => o.Id).ToArray());
        Assert.Equal(50, action.SubOptions[1].TargetSizeMb);
        Assert.NotEmpty(action.SubOptions[1].Args);
    }

    [Fact]
    public void ActionRegistry_PdfMerge_RequiresAtLeastTwoInputs()
    {
        var registry = new ActionRegistry();
        registry.LoadFromFiles(new[] { DefaultActionsPath });

        var single = registry.GetActionsForFiles(new[] { "a.pdf" });
        Assert.DoesNotContain(single, a => a.Id == "pdf_merge");

        var multi = registry.GetActionsForFiles(new[] { "a.pdf", "b.pdf" });
        Assert.Contains(multi, a => a.Id == "pdf_merge");
    }

    [Fact]
    public void BackendLocator_GetEffectiveBackend_MapsFfmpegBuiltins()
    {
        var registry = new ActionRegistry();
        registry.LoadFromFiles(new[] { DefaultActionsPath });

        Assert.Equal("ffmpeg", BackendLocator.GetEffectiveBackend(registry.FindById("audio_split_silence")!));
        Assert.Equal("ffmpeg", BackendLocator.GetEffectiveBackend(registry.FindById("audio_concat")!));
        Assert.Equal("ffmpeg", BackendLocator.GetEffectiveBackend(registry.FindById("video_concat")!));
        Assert.Equal("ffmpeg", BackendLocator.GetEffectiveBackend(registry.FindById("media_mux_av")!));
        Assert.Equal("builtin", BackendLocator.GetEffectiveBackend(registry.FindById("generic_zip")!));
    }

    [Fact]
    public async Task VideoCopyFfmpegCmd_AudioInput_ProducesAudioCommand()
    {
        var settings = new AppSettings();
        var locator = new BackendLocator(settings);
        var analyzer = new MediaAnalyzer(locator);
        var undoPath = Path.Combine(Path.GetTempPath(), $"slicering_undo_{Guid.NewGuid():N}.json");

        try
        {
            using var queue = new JobQueue(settings, locator, analyzer, new UndoHistoryStore(undoPath));
            var batch = await queue.RunSynchronouslyAsync(new JobExecutionRequest
            {
                Action = new ActionDefinition
                {
                    Id = "video_copy_ffmpeg_cmd",
                    Label = "Copy FFmpeg Cmd",
                    Extensions = new List<string> { "mp4", "wav", "mp3" },
                    Backend = "builtin"
                },
                InputPaths = new[] { @"C:\temp\vocal_take.wav" }
            });

            Assert.Equal(JobStatus.Completed, batch.Status);
            Assert.NotNull(batch.ClipboardTextResult);
            Assert.Contains("libmp3lame", batch.ClipboardTextResult);
            Assert.DoesNotContain("libx264", batch.ClipboardTextResult);
        }
        finally
        {
            if (File.Exists(undoPath)) File.Delete(undoPath);
        }
    }

    [Fact]
    public void ProfileManager_Reload_PicksUpExternalEdits()
    {
        var path = Path.Combine(Path.GetTempPath(), $"slicering_profiles_{Guid.NewGuid():N}.json");
        try
        {
            var mgr = new ProfileManager(path);
            Assert.NotEmpty(mgr.Profiles);

            File.WriteAllText(path, """
            [
              {
                "Name": "StudioAudio",
                "FolderContains": "VocalTakes",
                "PinnedActionIds": ["audio_trim"]
              }
            ]
            """);

            mgr.Reload();
            var matched = mgr.MatchProfile(@"D:\Projects\VocalTakes\Song1", "explorer");
            Assert.NotNull(matched);
            Assert.Equal("StudioAudio", matched!.Name);
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Fact]
    public void SettingsStore_Load_PreservesCaseInsensitiveCollections()
    {
        var path = Path.Combine(Path.GetTempPath(), $"slicering_settings_{Guid.NewGuid():N}.json");
        try
        {
            var store = new SettingsStore(path);
            var initial = new AppSettings();
            initial.DisabledActionIds.Add("video_trim");
            initial.BackendPaths["ffmpeg"] = @"C:\tools\ffmpeg.exe";
            store.Save(initial);

            var reloaded = store.Load();
            Assert.Contains("VIDEO_TRIM", reloaded.DisabledActionIds);
            Assert.True(reloaded.BackendPaths.ContainsKey("FFMPEG"));
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }
}
