using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using SliceRing.Core.Configuration;
using SliceRing.Core.Execution;
using SliceRing.Core.Features;
using SliceRing.Core.Registry;

namespace SliceRing.Cli;

internal static class Program
{
    public static async Task<int> Main(string[] args)
    {
        SliceRingPaths.EnsureDirectoriesExist();
        var settings = new SettingsStore().Load();
        var registry = new ActionRegistry();
        var loadResult = registry.LoadFromDefaultLocations();
        registry.ApplyTargetSizePresets(settings.TargetSizePresetsMb);
        var locator = new BackendLocator(settings);
        var analyzer = new MediaAnalyzer(locator);
        var undoStore = new UndoHistoryStore();

        if (args.Length == 0 || args[0] is "-h" or "--help" or "help")
        {
            PrintHelp();
            return 0;
        }

        string cmd = args[0].ToLowerInvariant();

        switch (cmd)
        {
            case "list":
                {
                    string? filterExt = args.Length > 1 ? args[1].TrimStart('.').ToLowerInvariant() : null;
                    var actions = string.IsNullOrEmpty(filterExt)
                        ? registry.AllActions
                        : registry.GetActionsForFiles(new[] { $"sample.{filterExt}" });

                    Console.WriteLine($"SliceRing Actions ({actions.Count} loaded, {loadResult.Warnings.Count} warnings):");
                    foreach (var a in actions)
                    {
                        string subs = a.SubOptions.Count > 0
                            ? $" [options: {string.Join(", ", a.SubOptions.Select(s => s.Id))}]"
                            : "";
                        Console.WriteLine($"  {a.Id,-24} ({a.Backend,-7})  {a.Label,-16} — {a.Description}{subs}");
                    }
                    return 0;
                }

            case "backends":
                {
                    Console.WriteLine("SliceRing Backend Status:");
                    foreach (var kv in locator.GetAllStatuses())
                    {
                        Console.WriteLine($"  {kv.Key,-10}: {kv.Value ?? "NOT FOUND"}");
                    }
                    return 0;
                }

            case "undo":
                {
                    var latest = undoStore.GetLatest();
                    if (latest == null)
                    {
                        Console.WriteLine("No recent SliceRing output found to undo.");
                        return 1;
                    }
                    var (deleted, error) = undoStore.DeleteBatchOutputs(latest.BatchId);
                    if (error != null)
                    {
                        Console.Error.WriteLine($"Undo failed: {error}");
                        return 1;
                    }
                    Console.WriteLine($"Deleted {deleted} output file(s) from '{latest.ActionLabel}'. Originals untouched.");
                    return 0;
                }

            case "run":
                return await HandleRunAsync(args.Skip(1).ToArray(), settings, registry, locator, analyzer, undoStore);

            default:
                Console.Error.WriteLine($"Unknown command '{cmd}'. Run 'slicering --help' for usage.");
                return 1;
        }
    }

    private static async Task<int> HandleRunAsync(
        string[] runArgs,
        AppSettings settings,
        ActionRegistry registry,
        BackendLocator locator,
        MediaAnalyzer analyzer,
        UndoHistoryStore undoStore)
    {
        if (runArgs.Length < 2)
        {
            Console.Error.WriteLine("Usage: slicering run <actionId[:optionId]> <file1> [file2 ...] [--print-command] [--trim-start HH:MM:SS] [--trim-end HH:MM:SS]");
            return 1;
        }

        string actionSpec = runArgs[0];
        bool printOnly = false;
        string? trimStart = null;
        string? trimEnd = null;
        double? partitionSec = null;
        double partitionOverlap = 0;
        int? imgQuality = null;
        int imgScale = 100;
        string imgFormat = "same";
        int? imgTargetKb = null;
        var files = new List<string>();

        for (int i = 1; i < runArgs.Length; i++)
        {
            if (runArgs[i] == "--print-command")
            {
                printOnly = true;
            }
            else if (runArgs[i] == "--trim-start" && i + 1 < runArgs.Length)
            {
                trimStart = runArgs[++i];
            }
            else if (runArgs[i] == "--trim-end" && i + 1 < runArgs.Length)
            {
                trimEnd = runArgs[++i];
            }
            else if (runArgs[i] == "--partition-sec" && i + 1 < runArgs.Length)
            {
                if (!double.TryParse(runArgs[++i], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double sec) || sec < 0.5)
                {
                    Console.Error.WriteLine("Error: --partition-sec must be a number >= 0.5.");
                    return 1;
                }
                partitionSec = sec;
            }
            else if (runArgs[i] == "--partition-overlap" && i + 1 < runArgs.Length)
            {
                if (!double.TryParse(runArgs[++i], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double ov) || ov < 0)
                {
                    Console.Error.WriteLine("Error: --partition-overlap must be a number >= 0.");
                    return 1;
                }
                partitionOverlap = ov;
            }
            else if (runArgs[i] == "--quality" && i + 1 < runArgs.Length)
            {
                if (!int.TryParse(runArgs[++i], out int q) || q < 10 || q > 100)
                {
                    Console.Error.WriteLine("Error: --quality must be an integer between 10 and 100.");
                    return 1;
                }
                imgQuality = q;
            }
            else if (runArgs[i] == "--scale" && i + 1 < runArgs.Length)
            {
                if (!int.TryParse(runArgs[++i], out int sc) || sc < 25 || sc > 100)
                {
                    Console.Error.WriteLine("Error: --scale must be an integer between 25 and 100.");
                    return 1;
                }
                imgScale = sc;
            }
            else if (runArgs[i] == "--format" && i + 1 < runArgs.Length)
            {
                imgFormat = runArgs[++i].Trim().ToLowerInvariant();
            }
            else if (runArgs[i] == "--target-kb" && i + 1 < runArgs.Length)
            {
                if (!int.TryParse(runArgs[++i], out int tkb) || tkb < 4)
                {
                    Console.Error.WriteLine("Error: --target-kb must be an integer >= 4.");
                    return 1;
                }
                imgTargetKb = tkb;
            }
            else
            {
                files.Add(Path.GetFullPath(runArgs[i]));
            }
        }

        if (files.Count == 0)
        {
            Console.Error.WriteLine("Error: Please provide at least one input file or folder.");
            return 1;
        }

        foreach (var f in files)
        {
            if (!File.Exists(f) && !Directory.Exists(f))
            {
                Console.Error.WriteLine($"Error: Path not found: {f}");
                return 1;
            }
        }

        var parts = actionSpec.Split(':', 2);
        var action = registry.FindById(parts[0]);
        if (action == null)
        {
            Console.Error.WriteLine($"Error: Unknown action '{parts[0]}'. Run 'slicering list' to see available actions.");
            return 1;
        }

        ActionOption? option = null;
        if (parts.Length == 2)
        {
            option = action.SubOptions.FirstOrDefault(o => o.Id.Equals(parts[1], StringComparison.OrdinalIgnoreCase));
            if (option == null)
            {
                Console.Error.WriteLine($"Error: Unknown option '{parts[1]}' for '{action.Id}'. Available: {string.Join(", ", action.SubOptions.Select(o => o.Id))}");
                return 1;
            }
        }
        else if (action.SubOptions.Count > 0)
        {
            option = action.SubOptions[0];
            Console.WriteLine($"No option specified; defaulting to '{option.Id}' ({option.Label}).");
        }

        PartitionSettings? partition = null;
        bool needsPartition = action.RequiresPartitionDialog || option?.RequiresPartitionDialog == true;
        if (needsPartition || partitionSec.HasValue)
        {
            if (!partitionSec.HasValue)
            {
                Console.Error.WriteLine("Error: Custom partition requires --partition-sec <seconds> (e.g. --partition-sec 12 --partition-overlap 1).");
                return 1;
            }
            if (partitionOverlap >= partitionSec.Value * 0.75)
            {
                Console.Error.WriteLine($"Error: --partition-overlap must be less than {partitionSec.Value * 0.75:0.#}s.");
                return 1;
            }
            partition = new PartitionSettings
            {
                ChunkDurationSeconds = partitionSec.Value,
                OverlapSeconds = partitionOverlap
            };
        }

        ImageCompressSettings? imgCompress = null;
        bool needsImgCompress = action.RequiresImageCompressDialog || option?.RequiresImageCompressDialog == true;
        if (needsImgCompress || imgQuality.HasValue || imgTargetKb.HasValue)
        {
            imgCompress = new ImageCompressSettings
            {
                Quality = imgQuality ?? 80,
                ScalePercent = imgScale,
                OutputFormat = imgFormat,
                StripMetadata = true,
                TargetMaxKb = imgTargetKb
            };
        }

        if (printOnly)
        {
            if (partition != null)
            {
                string ffmpegExe = locator.Resolve("ffmpeg") ?? "ffmpeg";
                Console.WriteLine($"# Custom partition: {partition.ChunkDurationSeconds:0.#}s chunks (overlap {partition.OverlapSeconds:0.#}s) via {ffmpegExe}");
                return 0;
            }

            if (imgCompress != null)
            {
                string magickExe = locator.Resolve("magick") ?? "magick";
                string outExt = ImageCompressHelper.ResolveOutputExtension(files[0], imgCompress.OutputFormat);
                string outPathPreview = OutputNaming.ResolveOutputPath(files[0], $"_q{imgCompress.Quality}", outExt, settings.OutputMode, settings.CustomOutputFolder);
                var magickArgs = ImageCompressHelper.BuildMagickArguments(files[0], outPathPreview, imgCompress, toStdout: false);
                Console.WriteLine(CommandBuilder.FormatDisplayCommand(magickExe, magickArgs));
                return 0;
            }

            if (action.Backend.Equals("builtin", StringComparison.OrdinalIgnoreCase))
            {
                string eff = BackendLocator.GetEffectiveBackend(action);
                Console.WriteLine($"# Built-in SliceRing handler '{action.Id}' (runtime backend: {eff})");
                return 0;
            }

            string exe = action.Backend.Equals("script", StringComparison.OrdinalIgnoreCase)
                ? "powershell.exe"
                : (locator.Resolve(action.Backend) ?? action.Backend);
            string suffix = !string.IsNullOrEmpty(option?.OutputSuffix) ? option.OutputSuffix : action.OutputSuffix;
            string ext = !string.IsNullOrEmpty(option?.OutputExtension) ? option.OutputExtension : action.OutputExtension;
            string outPath = OutputNaming.ResolveOutputPath(files[0], suffix, ext, settings.OutputMode, settings.CustomOutputFolder, action.OutputIsDirectory);

            int? targetBitrate = null;
            double? targetMb = option?.TargetSizeMb ?? action.TargetSizeMb;
            if (targetMb.HasValue && action.Backend.Equals("ffmpeg", StringComparison.OrdinalIgnoreCase))
            {
                var info = analyzer.Probe(files[0]);
                targetBitrate = MediaAnalyzer.CalculateTargetVideoBitrateKbps(targetMb.Value, info.DurationSeconds, 96);
            }

            var builtArgs = CommandBuilder.BuildArguments(action, option, new CommandContext
            {
                InputPath = files[0],
                AllInputPaths = files,
                OutputPath = outPath,
                TargetVideoBitrateKbps = targetBitrate,
                TrimStart = trimStart,
                TrimEnd = trimEnd
            });

            if (action.Backend.Equals("script", StringComparison.OrdinalIgnoreCase) &&
                !builtArgs.Any(a => a.Equals("-ExecutionPolicy", StringComparison.OrdinalIgnoreCase)))
            {
                builtArgs.InsertRange(0, new[] { "-NoProfile", "-ExecutionPolicy", "Bypass" });
            }

            Console.WriteLine(CommandBuilder.FormatDisplayCommand(exe, builtArgs));
            return 0;
        }

        using var queue = new JobQueue(settings, locator, analyzer, undoStore);
        queue.BatchUpdated += b =>
        {
            if (b.Status == JobStatus.Running)
                Console.Write($"\r{b.StatusMessage} ({b.ProgressPercent:0}%)   ");
        };

        var batch = await queue.RunSynchronouslyAsync(new JobExecutionRequest
        {
            Action = action,
            Option = option,
            InputPaths = files,
            TrimStart = trimStart,
            TrimEnd = trimEnd,
            Partition = partition,
            ImageCompress = imgCompress
        });

        Console.WriteLine();

        if (batch.Status == JobStatus.Completed)
        {
            Console.WriteLine($"Completed: {batch.StatusMessage}");
            foreach (var o in batch.OutputPaths)
                Console.WriteLine($"  -> {o}");
            if (!string.IsNullOrEmpty(batch.ClipboardTextResult))
                Console.WriteLine(batch.ClipboardTextResult);
            return 0;
        }

        Console.Error.WriteLine($"Failed: {batch.ErrorMessage ?? batch.StatusMessage}");
        return 1;
    }

    private static void PrintHelp()
    {
        Console.WriteLine("""
SliceRing CLI — Hold. Spin. Done.

Usage:
  slicering list [extension]                  List available actions (optionally filtered by extension, e.g. mp4)
  slicering backends                          Show detected backend executables (ffmpeg, 7z, magick, gs)
  slicering run <action[:option]> <files...>  Run an action on one or more files/folders
      --print-command                        Print the exact underlying command without executing it
      --trim-start HH:MM:SS                  Start timestamp for video_trim / audio_trim
      --trim-end HH:MM:SS                    End timestamp for video_trim / audio_trim
      --partition-sec SECONDS                Custom chunk length for video_split:custom / audio_split:custom
      --partition-overlap SECONDS            Optional overlap between custom partition chunks
      --quality 10..100                      Compression quality for image_compress:live
      --scale 25..100                        Scale percentage for image_compress:live
      --format same|webp|jpg|png             Output format for image_compress:live
      --target-kb KB                         Auto-fit quality to stay under target KB for image_compress:live
  slicering undo                              Delete the outputs from the most recent SliceRing run

Examples:
  slicering list mp4
  slicering run video_compress:balanced clip.mp4
  slicering run video_target_size:8mb clip.mp4 --print-command
  slicering run generic_zip report.pdf notes.txt
""");
    }
}
