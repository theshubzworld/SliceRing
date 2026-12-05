using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using SliceRing.Core.Configuration;
using SliceRing.Core.Features;
using SliceRing.Core.Logging;
using SliceRing.Core.Registry;

namespace SliceRing.Core.Execution;

public enum JobStatus
{
    Queued,
    Running,
    Completed,
    Failed,
    Cancelled
}

public sealed class JobBatch
{
    public string BatchId { get; } = Guid.NewGuid().ToString("N")[..10];
    public required string ActionId { get; init; }
    public required string ActionLabel { get; init; }
    public required IReadOnlyList<string> InputPaths { get; init; }
    public List<string> OutputPaths { get; } = new();
    public JobStatus Status { get; set; } = JobStatus.Queued;
    public double ProgressPercent { get; set; }
    public string StatusMessage { get; set; } = "Queued...";
    public string? ErrorMessage { get; set; }
    public string? ClipboardTextResult { get; set; }
    public CancellationTokenSource Cancellation { get; } = new();
}

public sealed class JobExecutionRequest
{
    public required ActionDefinition Action { get; init; }
    public ActionOption? Option { get; init; }
    public required IReadOnlyList<string> InputPaths { get; init; }
    public string? TrimStart { get; init; }
    public string? TrimEnd { get; init; }
    public PartitionSettings? Partition { get; init; }
    public ImageCompressSettings? ImageCompress { get; init; }
    public byte[]? PreRenderedImageBytes { get; init; }
}

/// <summary>
/// Concurrency-limited background job runner with batch grouping, FFmpeg progress parsing,
/// cancellation, safe partial-output cleanup, and undo tracking.
/// </summary>
public sealed class JobQueue : IDisposable
{
    private readonly AppSettings _settings;
    private readonly BackendLocator _locator;
    private readonly MediaAnalyzer _analyzer;
    private readonly UndoHistoryStore _undoStore;
    private readonly object _gateLock = new();
    private readonly Queue<TaskCompletionSource<bool>> _waiters = new();
    private int _maxConcurrency;
    private int _activeCount;
    private readonly ConcurrentDictionary<string, JobBatch> _activeBatches = new();

    public event Action<JobBatch>? BatchUpdated;
    public event Action<JobBatch>? BatchCompleted;

    public IReadOnlyCollection<JobBatch> ActiveBatches => _activeBatches.Values.ToList();
    public int MaxConcurrency
    {
        get { lock (_gateLock) return _maxConcurrency; }
    }

    public JobQueue(AppSettings settings, BackendLocator locator, MediaAnalyzer analyzer, UndoHistoryStore undoStore)
    {
        _settings = settings;
        _locator = locator;
        _analyzer = analyzer;
        _undoStore = undoStore;
        _maxConcurrency = Math.Clamp(settings.MaxConcurrentJobs, 1, 8);
    }

    /// <summary>Updates concurrency limit live without requiring an application restart.</summary>
    public void UpdateMaxConcurrency(int maxConcurrentJobs)
    {
        int clamped = Math.Clamp(maxConcurrentJobs, 1, 8);
        List<TaskCompletionSource<bool>>? toRelease = null;

        lock (_gateLock)
        {
            _maxConcurrency = clamped;
            while (_activeCount < _maxConcurrency && _waiters.Count > 0)
            {
                var next = _waiters.Dequeue();
                if (next.Task.IsCompleted) continue;
                _activeCount++;
                toRelease ??= new List<TaskCompletionSource<bool>>();
                toRelease.Add(next);
            }
        }

        if (toRelease != null)
        {
            foreach (var tcs in toRelease)
                tcs.TrySetResult(true);
        }
    }

    private Task AcquireSlotAsync(CancellationToken ct)
    {
        TaskCompletionSource<bool> tcs;
        lock (_gateLock)
        {
            if (ct.IsCancellationRequested)
                return Task.FromCanceled(ct);

            if (_activeCount < _maxConcurrency)
            {
                _activeCount++;
                return Task.CompletedTask;
            }

            tcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            _waiters.Enqueue(tcs);
        }

        if (ct.CanBeCanceled)
        {
            ct.Register(() => tcs.TrySetCanceled(ct));
        }
        return tcs.Task;
    }

    private void ReleaseSlot()
    {
        TaskCompletionSource<bool>? toRelease = null;
        lock (_gateLock)
        {
            _activeCount = Math.Max(0, _activeCount - 1);
            while (_activeCount < _maxConcurrency && _waiters.Count > 0)
            {
                var next = _waiters.Dequeue();
                if (next.Task.IsCompleted) continue;
                _activeCount++;
                toRelease = next;
                break;
            }
        }

        toRelease?.TrySetResult(true);
    }

    public JobBatch Enqueue(JobExecutionRequest request)
    {
        var label = request.Option != null
            ? $"{request.Action.Label} ({request.Option.Label})"
            : request.Action.Label;

        var batch = new JobBatch
        {
            ActionId = request.Action.Id,
            ActionLabel = label,
            InputPaths = request.InputPaths
        };

        _activeBatches[batch.BatchId] = batch;
        NotifyUpdate(batch);

        _ = Task.Run(() => RunBatchAsync(batch, request));
        return batch;
    }

    public async Task<JobBatch> RunSynchronouslyAsync(JobExecutionRequest request)
    {
        var label = request.Option != null
            ? $"{request.Action.Label} ({request.Option.Label})"
            : request.Action.Label;

        var batch = new JobBatch
        {
            ActionId = request.Action.Id,
            ActionLabel = label,
            InputPaths = request.InputPaths
        };

        _activeBatches[batch.BatchId] = batch;
        await RunBatchAsync(batch, request);
        return batch;
    }

    public void CancelBatch(string batchId)
    {
        if (_activeBatches.TryGetValue(batchId, out var batch))
        {
            batch.Cancellation.Cancel();
            batch.StatusMessage = "Cancelling...";
            NotifyUpdate(batch);
        }
    }

    private async Task RunBatchAsync(JobBatch batch, JobExecutionRequest request)
    {
        var ct = batch.Cancellation.Token;
        try
        {
            await AcquireSlotAsync(ct);
        }
        catch (OperationCanceledException)
        {
            FinishBatch(batch, JobStatus.Cancelled, "Cancelled before start.");
            return;
        }

        try
        {
            batch.Status = JobStatus.Running;
            batch.StatusMessage = $"Running {batch.ActionLabel}...";
            NotifyUpdate(batch);

            if (request.Partition != null)
            {
                await ExecuteCustomPartitionAsync(batch, request, ct);
            }
            else if (request.ImageCompress != null)
            {
                await ExecuteImageCompressAsync(batch, request, ct);
            }
            else if (request.Action.Backend.Equals("builtin", StringComparison.OrdinalIgnoreCase))
            {
                await ExecuteBuiltinAsync(batch, request, ct);
            }
            else if (request.Action.CombineInputs)
            {
                await ExecuteExternalUnitAsync(batch, request, request.InputPaths[0], request.InputPaths, 0, 1, ct);
            }
            else
            {
                int total = request.InputPaths.Count;
                for (int i = 0; i < total; i++)
                {
                    ct.ThrowIfCancellationRequested();
                    var input = request.InputPaths[i];
                    batch.StatusMessage = total > 1
                        ? $"{batch.ActionLabel} ({i + 1}/{total}): {Path.GetFileName(input)}"
                        : $"{batch.ActionLabel}: {Path.GetFileName(input)}";
                    NotifyUpdate(batch);

                    await ExecuteExternalUnitAsync(batch, request, input, new[] { input }, i, total, ct);
                }
            }

            if (batch.OutputPaths.Count > 0)
            {
                _undoStore.RecordOutputs(batch.BatchId, batch.ActionLabel, batch.OutputPaths);
            }

            batch.ProgressPercent = 100;
            FinishBatch(batch, JobStatus.Completed,
                batch.OutputPaths.Count > 0
                    ? $"Saved {batch.OutputPaths.Count} file(s)."
                    : (batch.StatusMessage ?? "Done."));
        }
        catch (OperationCanceledException)
        {
            FinishBatch(batch, JobStatus.Cancelled, "Cancelled by user.");
        }
        catch (Exception ex)
        {
            AppLogger.Instance.Error($"Batch {batch.BatchId} ({batch.ActionLabel}) failed", ex);
            batch.ErrorMessage = ex.Message;
            FinishBatch(batch, JobStatus.Failed, ex.Message);
        }
        finally
        {
            ReleaseSlot();
            _activeBatches.TryRemove(batch.BatchId, out _);
        }
    }

    private async Task ExecuteExternalUnitAsync(
        JobBatch batch,
        JobExecutionRequest request,
        string primaryInput,
        IReadOnlyList<string> allInputs,
        int unitIndex,
        int totalUnits,
        CancellationToken ct)
    {
        var action = request.Action;
        var opt = request.Option;

        string? exe = ResolveBackendExecutable(action);
        if (exe == null)
            throw new InvalidOperationException(BackendLocator.GetMissingBackendHelp(action.Backend));

        string suffix = !string.IsNullOrEmpty(opt?.OutputSuffix) ? opt.OutputSuffix : action.OutputSuffix;
        string ext = !string.IsNullOrEmpty(opt?.OutputExtension) ? opt.OutputExtension : action.OutputExtension;

        string outputPath = OutputNaming.ResolveOutputPath(
            primaryInput,
            suffix,
            ext,
            _settings.OutputMode,
            _settings.CustomOutputFolder,
            action.OutputIsDirectory);

        string targetDir = action.OutputIsDirectory
            ? outputPath
            : (Path.GetDirectoryName(outputPath) ?? Environment.CurrentDirectory);

        if (!OutputNaming.IsDirectoryWritable(targetDir, out var writeErr))
            throw new IOException(writeErr);

        if (action.OutputIsDirectory)
            Directory.CreateDirectory(outputPath);

        double durationSec = 0;
        int? targetBitrateKbps = null;
        double? targetMb = opt?.TargetSizeMb ?? action.TargetSizeMb;

        if (action.Backend.Equals("ffmpeg", StringComparison.OrdinalIgnoreCase))
        {
            var info = _analyzer.Probe(primaryInput);
            durationSec = info.DurationSeconds;
            if (targetMb.HasValue && targetMb.Value > 0)
            {
                targetBitrateKbps = MediaAnalyzer.CalculateTargetVideoBitrateKbps(targetMb.Value, durationSec, 96);
                AppLogger.Instance.Info($"Target-size {targetMb} MB for {durationSec:0.1}s video -> computed video bitrate {targetBitrateKbps} kbps.");
            }
        }

        var cmdCtx = new CommandContext
        {
            InputPath = primaryInput,
            AllInputPaths = allInputs,
            OutputPath = outputPath,
            TargetVideoBitrateKbps = targetBitrateKbps,
            AudioBitrateKbps = 96,
            TrimStart = request.TrimStart,
            TrimEnd = request.TrimEnd
        };

        var args = CommandBuilder.BuildArguments(action, opt, cmdCtx);
        if (action.Backend.Equals("script", StringComparison.OrdinalIgnoreCase) &&
            !args.Any(a => a.Equals("-ExecutionPolicy", StringComparison.OrdinalIgnoreCase)))
        {
            args.InsertRange(0, new[] { "-NoProfile", "-ExecutionPolicy", "Bypass" });
        }
        AppLogger.Instance.Info($"Executing: {CommandBuilder.FormatDisplayCommand(exe, args)}");

        var psi = new ProcessStartInfo
        {
            FileName = exe,
            UseShellExecute = false,
            RedirectStandardError = true,
            RedirectStandardOutput = true,
            CreateNoWindow = true
        };
        foreach (var a in args) psi.ArgumentList.Add(a);

        var stderrTail = new Queue<string>();
        using var proc = new Process { StartInfo = psi };

        try
        {
            proc.Start();

            using var reg = ct.Register(() =>
            {
                try { if (!proc.HasExited) proc.Kill(entireProcessTree: true); } catch { }
            });

            var stdoutTask = proc.StandardOutput.ReadToEndAsync(ct);
            var stderrTask = Task.Run(async () =>
            {
                string? line;
                while ((line = await proc.StandardError.ReadLineAsync()) != null)
                {
                    if (stderrTail.Count >= 12) stderrTail.Dequeue();
                    stderrTail.Enqueue(line);

                    if (action.Backend.Equals("ffmpeg", StringComparison.OrdinalIgnoreCase))
                    {
                        if (durationSec <= 0 && FfmpegProgressParser.TryParseDurationSeconds(line, out double parsedDur))
                            durationSec = parsedDur;

                        if (durationSec > 0 && FfmpegProgressParser.TryParseTimeSeconds(line, out double curSec))
                        {
                            double unitPct = FfmpegProgressParser.ComputePercent(curSec, durationSec);
                            batch.ProgressPercent = ((unitIndex * 100.0) + unitPct) / totalUnits;
                            NotifyUpdate(batch);
                        }
                    }
                }
            }, ct);

            await proc.WaitForExitAsync(ct);
            await Task.WhenAll(stdoutTask, stderrTask);

            if (proc.ExitCode != 0)
            {
                CleanupPartialOutput(outputPath, action.OutputIsDirectory);
                string details = string.Join(" | ", stderrTail.Where(l => !string.IsNullOrWhiteSpace(l)).TakeLast(3));
                throw new InvalidOperationException(
                    string.IsNullOrWhiteSpace(details)
                        ? $"{action.Backend} exited with code {proc.ExitCode}."
                        : $"{action.Backend} failed: {details}");
            }

            batch.OutputPaths.Add(outputPath);
            batch.ProgressPercent = ((unitIndex + 1) * 100.0) / totalUnits;
            NotifyUpdate(batch);
        }
        catch (OperationCanceledException)
        {
            CleanupPartialOutput(outputPath, action.OutputIsDirectory);
            throw;
        }
    }

    private async Task ExecuteBuiltinAsync(JobBatch batch, JobExecutionRequest request, CancellationToken ct)
    {
        var id = request.Action.Id.ToLowerInvariant();
        var inputs = request.InputPaths;

        switch (id)
        {
            case "generic_zip":
                await Task.Run(() =>
                {
                    string outZip = OutputNaming.ResolveOutputPath(
                        inputs[0],
                        inputs.Count > 1 ? "_archive" : string.Empty,
                        ".zip",
                        _settings.OutputMode,
                        _settings.CustomOutputFolder);

                    string destDir = Path.GetDirectoryName(outZip) ?? Environment.CurrentDirectory;
                    if (!OutputNaming.IsDirectoryWritable(destDir, out var err))
                        throw new IOException(err);

                    using var archive = ZipFile.Open(outZip, ZipArchiveMode.Create);
                    int done = 0;
                    foreach (var p in inputs)
                    {
                        ct.ThrowIfCancellationRequested();
                        if (File.Exists(p))
                        {
                            archive.CreateEntryFromFile(p, Path.GetFileName(p), CompressionLevel.Optimal);
                        }
                        else if (Directory.Exists(p))
                        {
                            var rootName = new DirectoryInfo(p).Name;
                            foreach (var file in Directory.GetFiles(p, "*", SearchOption.AllDirectories))
                            {
                                ct.ThrowIfCancellationRequested();
                                var rel = Path.GetRelativePath(p, file);
                                archive.CreateEntryFromFile(file, Path.Combine(rootName, rel), CompressionLevel.Optimal);
                            }
                        }
                        done++;
                        batch.ProgressPercent = (done * 100.0) / inputs.Count;
                        NotifyUpdate(batch);
                    }
                    batch.OutputPaths.Add(outZip);
                }, ct);
                break;

            case "archive_extract_here":
            case "archive_extract_folder":
                bool toSubfolder = id == "archive_extract_folder";
                foreach (var archivePath in inputs)
                {
                    ct.ThrowIfCancellationRequested();
                    var ext = Path.GetExtension(archivePath).ToLowerInvariant();

                    string destDir = toSubfolder
                        ? OutputNaming.ResolveOutputPath(archivePath, string.Empty, string.Empty, _settings.OutputMode, _settings.CustomOutputFolder, outputIsDirectory: true)
                        : (Path.GetDirectoryName(archivePath) ?? Environment.CurrentDirectory);

                    if (!OutputNaming.IsDirectoryWritable(destDir, out var err))
                        throw new IOException(err);

                    Directory.CreateDirectory(destDir);

                    if (ext == ".zip")
                    {
                        await Task.Run(() =>
                        {
                            var createdTopLevel = ExtractZipSafely(archivePath, destDir, ct);
                            if (toSubfolder)
                            {
                                batch.OutputPaths.Add(destDir);
                            }
                            else
                            {
                                // NEVER record the pre-existing parent directory (e.g. Downloads) in Undo history!
                                batch.OutputPaths.AddRange(createdTopLevel);
                            }
                        }, ct);
                    }
                    else
                    {
                        // Delegate .7z / .rar to 7-Zip backend
                        var sevenZip = _locator.Resolve("7z")
                            ?? throw new InvalidOperationException(BackendLocator.GetMissingBackendHelp("7z"));

                        HashSet<string>? existingEntries = toSubfolder
                            ? null
                            : new HashSet<string>(Directory.EnumerateFileSystemEntries(destDir), StringComparer.OrdinalIgnoreCase);

                        var psi = new ProcessStartInfo
                        {
                            FileName = sevenZip,
                            UseShellExecute = false,
                            RedirectStandardError = true,
                            RedirectStandardOutput = true,
                            CreateNoWindow = true
                        };
                        psi.ArgumentList.Add("x");
                        psi.ArgumentList.Add(archivePath);
                        psi.ArgumentList.Add($"-o{destDir}");
                        psi.ArgumentList.Add("-aou"); // Auto-rename extracting file (never overwrite!)
                        psi.ArgumentList.Add("-y");

                        using var proc = Process.Start(psi) ?? throw new InvalidOperationException("Failed to launch 7z.");
                        using var reg = ct.Register(() =>
                        {
                            try { if (!proc.HasExited) proc.Kill(true); } catch { }
                        });
                        await proc.WaitForExitAsync(ct);
                        if (proc.ExitCode != 0)
                            throw new InvalidOperationException($"7-Zip extraction failed (exit code {proc.ExitCode}).");

                        if (toSubfolder)
                        {
                            batch.OutputPaths.Add(destDir);
                        }
                        else if (existingEntries != null)
                        {
                            // Record only newly extracted top-level files/folders, never the pre-existing parent folder.
                            foreach (var entry in Directory.EnumerateFileSystemEntries(destDir))
                            {
                                if (!existingEntries.Contains(entry))
                                    batch.OutputPaths.Add(entry);
                            }
                        }
                    }
                }
                break;

            case "generic_copy_path":
                batch.ClipboardTextResult = string.Join(Environment.NewLine, inputs);
                batch.StatusMessage = inputs.Count == 1 ? "Copied path to clipboard." : $"Copied {inputs.Count} paths to clipboard.";
                break;

            case "generic_show_in_folder":
                Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{inputs[0]}\"") { UseShellExecute = true });
                batch.StatusMessage = "Opened in File Explorer.";
                break;

            case "video_copy_ffmpeg_cmd":
                {
                    var audioExts = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
                    {
                        ".mp3", ".wav", ".flac", ".m4a", ".ogg", ".aac"
                    };
                    bool isAudioInput = audioExts.Contains(Path.GetExtension(inputs[0]));
                    List<string> args;
                    if (isAudioInput)
                    {
                        var sampleOut = OutputNaming.ResolveOutputPath(inputs[0], "_converted", ".mp3", _settings.OutputMode, _settings.CustomOutputFolder);
                        args = new List<string>
                        {
                            "-i", inputs[0],
                            "-c:a", "libmp3lame", "-q:a", "2",
                            sampleOut
                        };
                    }
                    else
                    {
                        var sampleOut = OutputNaming.ResolveOutputPath(inputs[0], "_compressed", ".mp4", _settings.OutputMode, _settings.CustomOutputFolder);
                        args = new List<string>
                        {
                            "-i", inputs[0],
                            "-c:v", "libx264", "-crf", "24", "-preset", "medium",
                            "-c:a", "aac", "-b:a", "128k",
                            "-movflags", "+faststart",
                            sampleOut
                        };
                    }
                    batch.ClipboardTextResult = CommandBuilder.FormatDisplayCommand("ffmpeg", args);
                    batch.StatusMessage = "Copied FFmpeg command to clipboard.";
                }
                break;

            case "audio_split_silence":
                await ExecuteSilenceSplitAsync(batch, request, ct);
                break;

            case "audio_concat":
            case "video_concat":
                await ExecuteConcatAsync(batch, request, isVideo: id == "video_concat", ct);
                break;

            case "media_mux_av":
                await ExecuteMuxAudioVideoAsync(batch, request, ct);
                break;

            default:
                throw new NotSupportedException($"Unknown built-in action '{request.Action.Id}'.");
        }
    }

    private async Task ExecuteCustomPartitionAsync(JobBatch batch, JobExecutionRequest request, CancellationToken ct)
    {
        var ffmpeg = _locator.Resolve("ffmpeg")
            ?? throw new InvalidOperationException(BackendLocator.GetMissingBackendHelp("ffmpeg"));

        var partCfg = request.Partition!;
        bool isAudio = request.Action.Category.Equals("Audio", StringComparison.OrdinalIgnoreCase);

        foreach (var input in request.InputPaths)
        {
            ct.ThrowIfCancellationRequested();
            var info = _analyzer.Probe(input);
            if (info.DurationSeconds <= 0.1)
                throw new InvalidOperationException($"Could not read duration of '{Path.GetFileName(input)}'.");

            var ranges = MediaWorkflowHelper.ComputePartitionRanges(
                info.DurationSeconds, partCfg.ChunkDurationSeconds, partCfg.OverlapSeconds);
            if (ranges.Count == 0)
                throw new InvalidOperationException("Partition settings produced no clips.");

            string suffix = partCfg.OverlapSeconds > 0
                ? $"_{partCfg.ChunkDurationSeconds:0.#}s_ov{partCfg.OverlapSeconds:0.#}s_parts"
                : $"_{partCfg.ChunkDurationSeconds:0.#}s_parts";

            string outDir = OutputNaming.ResolveOutputPath(
                input, suffix, string.Empty, _settings.OutputMode, _settings.CustomOutputFolder, outputIsDirectory: true);

            if (!OutputNaming.IsDirectoryWritable(outDir, out var err))
                throw new IOException(err);
            Directory.CreateDirectory(outDir);

            string baseName = Path.GetFileNameWithoutExtension(input);
            string ext = Path.GetExtension(input);

            for (int i = 0; i < ranges.Count; i++)
            {
                ct.ThrowIfCancellationRequested();
                var r = ranges[i];
                string partFile = Path.Combine(outDir, $"{baseName}_part_{i + 1:D3}{ext}");

                batch.StatusMessage = $"Partitioning {Path.GetFileName(input)} ({i + 1}/{ranges.Count})";
                NotifyUpdate(batch);

                var args = new List<string>
                {
                    "-y",
                    "-ss", r.StartSeconds.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture),
                    "-to", r.EndSeconds.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture),
                    "-i", input,
                    isAudio ? "-c:a" : "-c", "copy",
                    partFile
                };

                await RunSimpleProcessAsync(ffmpeg, args, ct);
                batch.ProgressPercent = ((i + 1) * 100.0) / ranges.Count;
                NotifyUpdate(batch);
            }

            batch.OutputPaths.Add(outDir);
        }
    }

    private async Task ExecuteImageCompressAsync(JobBatch batch, JobExecutionRequest request, CancellationToken ct)
    {
        var magick = _locator.Resolve("magick")
            ?? throw new InvalidOperationException(BackendLocator.GetMissingBackendHelp("magick"));

        var cfg = request.ImageCompress!;
        int total = request.InputPaths.Count;

        for (int i = 0; i < total; i++)
        {
            ct.ThrowIfCancellationRequested();
            string input = request.InputPaths[i];
            string outExt = ImageCompressHelper.ResolveOutputExtension(input, cfg.OutputFormat);
            string suffix = cfg.ScalePercent < 100
                ? $"_q{cfg.Quality}_{cfg.ScalePercent}pct"
                : $"_q{cfg.Quality}";

            string outPath = OutputNaming.ResolveOutputPath(
                input, suffix, outExt, _settings.OutputMode, _settings.CustomOutputFolder);

            string targetDir = Path.GetDirectoryName(outPath) ?? Environment.CurrentDirectory;
            if (!OutputNaming.IsDirectoryWritable(targetDir, out var err))
                throw new IOException(err);

            batch.StatusMessage = total > 1
                ? $"Compressing ({i + 1}/{total}): {Path.GetFileName(input)}"
                : $"Saving compressed image: {Path.GetFileName(outPath)}";
            NotifyUpdate(batch);

            // Fast path: single image already encoded in memory during live preview — write exact bytes!
            if (total == 1 && request.PreRenderedImageBytes is { Length: > 0 } cachedBytes)
            {
                await File.WriteAllBytesAsync(outPath, cachedBytes, ct);
            }
            else if (cfg.TargetMaxKb.HasValue && cfg.TargetMaxKb.Value > 0)
            {
                var fit = await ImageCompressHelper.FindQualityForTargetKbAsync(magick, input, cfg.TargetMaxKb.Value, cfg, ct);
                await File.WriteAllBytesAsync(outPath, fit.Bytes, ct);
            }
            else
            {
                var args = ImageCompressHelper.BuildMagickArguments(input, outPath, cfg, toStdout: false);
                await RunSimpleProcessAsync(magick, args, ct);
            }

            batch.OutputPaths.Add(outPath);
            batch.ProgressPercent = ((i + 1) * 100.0) / total;
            NotifyUpdate(batch);
        }
    }

    private async Task ExecuteSilenceSplitAsync(JobBatch batch, JobExecutionRequest request, CancellationToken ct)
    {
        var ffmpeg = _locator.Resolve("ffmpeg")
            ?? throw new InvalidOperationException(BackendLocator.GetMissingBackendHelp("ffmpeg"));

        foreach (var input in request.InputPaths)
        {
            ct.ThrowIfCancellationRequested();
            var info = _analyzer.Probe(input);
            if (info.DurationSeconds <= 0.1)
                throw new InvalidOperationException($"Could not read duration of '{Path.GetFileName(input)}'.");

            batch.StatusMessage = $"Detecting silent pauses in {Path.GetFileName(input)}...";
            NotifyUpdate(batch);

            var detectArgs = new List<string>
            {
                "-hide_banner", "-i", input,
                "-af", "silencedetect=noise=-35dB:d=0.45",
                "-f", "null", "-"
            };
            var (_, stderr) = await RunSimpleProcessAsync(ffmpeg, detectArgs, ct);

            var ranges = MediaWorkflowHelper.ParseSilencePhraseRanges(stderr, info.DurationSeconds, minSegmentSeconds: 0.8);
            if (ranges.Count <= 1)
                throw new InvalidOperationException("No distinct silent pauses were found to split on.");

            string outDir = OutputNaming.ResolveOutputPath(
                input, "_phrases", string.Empty, _settings.OutputMode, _settings.CustomOutputFolder, outputIsDirectory: true);

            if (!OutputNaming.IsDirectoryWritable(outDir, out var err))
                throw new IOException(err);
            Directory.CreateDirectory(outDir);

            string baseName = Path.GetFileNameWithoutExtension(input);
            string ext = Path.GetExtension(input);

            for (int i = 0; i < ranges.Count; i++)
            {
                ct.ThrowIfCancellationRequested();
                var r = ranges[i];
                string outFile = Path.Combine(outDir, $"{baseName}_phrase_{i + 1:D3}{ext}");

                batch.StatusMessage = $"Exporting phrase {i + 1}/{ranges.Count}...";
                NotifyUpdate(batch);

                var cutArgs = new List<string>
                {
                    "-y",
                    "-ss", r.StartSeconds.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture),
                    "-to", r.EndSeconds.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture),
                    "-i", input,
                    "-c:a", "copy",
                    outFile
                };
                await RunSimpleProcessAsync(ffmpeg, cutArgs, ct);
                batch.ProgressPercent = ((i + 1) * 100.0) / ranges.Count;
                NotifyUpdate(batch);
            }

            batch.OutputPaths.Add(outDir);
        }
    }

    private async Task ExecuteConcatAsync(JobBatch batch, JobExecutionRequest request, bool isVideo, CancellationToken ct)
    {
        var ffmpeg = _locator.Resolve("ffmpeg")
            ?? throw new InvalidOperationException(BackendLocator.GetMissingBackendHelp("ffmpeg"));

        var ordered = MediaWorkflowHelper.OrderPathsNaturally(request.InputPaths);
        if (ordered.Count < 2)
            throw new InvalidOperationException("Select at least 2 files to stitch together.");

        string first = ordered[0];
        string ext = Path.GetExtension(first);
        string outPath = OutputNaming.ResolveOutputPath(
            first, "_stitched", ext, _settings.OutputMode, _settings.CustomOutputFolder);

        string targetDir = Path.GetDirectoryName(outPath) ?? Environment.CurrentDirectory;
        if (!OutputNaming.IsDirectoryWritable(targetDir, out var err))
            throw new IOException(err);

        string listFile = Path.Combine(Path.GetTempPath(), $"slicering_concat_{Guid.NewGuid():N}.txt");
        try
        {
            var sb = new StringBuilder();
            foreach (var p in ordered)
            {
                string escaped = p.Replace("'", "'\\''");
                sb.AppendLine($"file '{escaped}'");
            }
            File.WriteAllText(listFile, sb.ToString(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

            batch.StatusMessage = $"Stitching {ordered.Count} clips...";
            NotifyUpdate(batch);

            // Try fast lossless stream copy first
            var copyArgs = new List<string> { "-y", "-f", "concat", "-safe", "0", "-i", listFile, "-c", "copy", outPath };
            try
            {
                await RunSimpleProcessAsync(ffmpeg, copyArgs, ct);
            }
            catch when (!ct.IsCancellationRequested)
            {
                // Fallback: re-encode cleanly when input codecs/parameters differ
                CleanupPartialOutput(outPath, false);
                var reencodeArgs = isVideo
                    ? new List<string> { "-y", "-f", "concat", "-safe", "0", "-i", listFile, "-c:v", "libx264", "-crf", "20", "-c:a", "aac", "-b:a", "192k", "-movflags", "+faststart", outPath }
                    : new List<string> { "-y", "-f", "concat", "-safe", "0", "-i", listFile, outPath };
                await RunSimpleProcessAsync(ffmpeg, reencodeArgs, ct);
            }

            batch.OutputPaths.Add(outPath);
        }
        finally
        {
            try { if (File.Exists(listFile)) File.Delete(listFile); } catch { }
        }
    }

    private async Task ExecuteMuxAudioVideoAsync(JobBatch batch, JobExecutionRequest request, CancellationToken ct)
    {
        var ffmpeg = _locator.Resolve("ffmpeg")
            ?? throw new InvalidOperationException(BackendLocator.GetMissingBackendHelp("ffmpeg"));

        var videoExts = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".mp4", ".mov", ".mkv", ".avi", ".webm" };
        var audioExts = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".mp3", ".wav", ".flac", ".m4a", ".ogg", ".aac" };

        string? videoPath = request.InputPaths.FirstOrDefault(p => videoExts.Contains(Path.GetExtension(p)));
        string? audioPath = request.InputPaths.FirstOrDefault(p => audioExts.Contains(Path.GetExtension(p)));

        if (videoPath == null || audioPath == null)
            throw new InvalidOperationException("Select one video file and one audio file together to combine them.");

        string outPath = OutputNaming.ResolveOutputPath(
            videoPath, "_with_audio", ".mp4", _settings.OutputMode, _settings.CustomOutputFolder);

        string targetDir = Path.GetDirectoryName(outPath) ?? Environment.CurrentDirectory;
        if (!OutputNaming.IsDirectoryWritable(targetDir, out var err))
            throw new IOException(err);

        batch.StatusMessage = $"Combining {Path.GetFileName(videoPath)} + {Path.GetFileName(audioPath)}...";
        NotifyUpdate(batch);

        var args = new List<string>
        {
            "-y",
            "-i", videoPath,
            "-i", audioPath,
            "-map", "0:v:0",
            "-map", "1:a:0",
            "-c:v", "copy",
            "-c:a", "aac", "-b:a", "192k",
            "-shortest",
            "-movflags", "+faststart",
            outPath
        };

        await RunSimpleProcessAsync(ffmpeg, args, ct);
        batch.OutputPaths.Add(outPath);
    }

    private static async Task<(string StdOut, string StdErr)> RunSimpleProcessAsync(
        string exe, IReadOnlyList<string> args, CancellationToken ct)
    {
        var psi = new ProcessStartInfo
        {
            FileName = exe,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };
        foreach (var a in args) psi.ArgumentList.Add(a);

        using var proc = Process.Start(psi) ?? throw new InvalidOperationException($"Could not start {Path.GetFileName(exe)}.");
        using var reg = ct.Register(() =>
        {
            try { if (!proc.HasExited) proc.Kill(true); } catch { }
        });

        var outTask = proc.StandardOutput.ReadToEndAsync(ct);
        var errTask = proc.StandardError.ReadToEndAsync(ct);
        await proc.WaitForExitAsync(ct);
        string stdOut = await outTask;
        string stdErr = await errTask;

        if (proc.ExitCode != 0)
        {
            string tail = string.Join(" | ", stdErr.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).TakeLast(3));
            throw new InvalidOperationException(string.IsNullOrWhiteSpace(tail)
                ? $"{Path.GetFileName(exe)} exited with code {proc.ExitCode}."
                : tail);
        }

        return (stdOut, stdErr);
    }

    private string? ResolveBackendExecutable(ActionDefinition action)
    {
        if (action.Backend.Equals("script", StringComparison.OrdinalIgnoreCase))
        {
            // Script plugins run via PowerShell or cmd
            return "powershell.exe";
        }
        return _locator.Resolve(action.Backend);
    }

    private static void CleanupPartialOutput(string outputPath, bool isDir)
    {
        try
        {
            if (isDir && Directory.Exists(outputPath) && !Directory.EnumerateFileSystemEntries(outputPath).Any())
                Directory.Delete(outputPath);
            else if (!isDir && File.Exists(outputPath))
                File.Delete(outputPath);
        }
        catch { }
    }

    private void NotifyUpdate(JobBatch batch) => BatchUpdated?.Invoke(batch);

    private void FinishBatch(JobBatch batch, JobStatus status, string message)
    {
        batch.Status = status;
        batch.StatusMessage = message;
        NotifyUpdate(batch);
        BatchCompleted?.Invoke(batch);
    }

    /// <summary>
    /// Safely extracts a ZIP archive entry-by-entry with Zip-Slip path traversal protection
    /// and collision auto-renaming. Returns only newly created top-level entries inside <paramref name="destDir"/>.
    /// </summary>
    private static List<string> ExtractZipSafely(string archivePath, string destDir, CancellationToken ct)
    {
        string baseFull = Path.GetFullPath(destDir);
        string basePrefix = baseFull.EndsWith(Path.DirectorySeparatorChar)
            ? baseFull
            : baseFull + Path.DirectorySeparatorChar;

        var preExistingTopLevel = new HashSet<string>(
            Directory.EnumerateFileSystemEntries(baseFull),
            StringComparer.OrdinalIgnoreCase);

        var createdTopLevel = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        using var archive = ZipFile.OpenRead(archivePath);
        foreach (var entry in archive.Entries)
        {
            ct.ThrowIfCancellationRequested();
            if (string.IsNullOrEmpty(entry.FullName)) continue;

            string normalizedRel = entry.FullName.Replace('/', Path.DirectorySeparatorChar).TrimStart(Path.DirectorySeparatorChar);
            if (string.IsNullOrEmpty(normalizedRel)) continue;

            string rawDest = Path.GetFullPath(Path.Combine(baseFull, normalizedRel));
            if (!rawDest.StartsWith(basePrefix, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException($"Archive entry '{entry.FullName}' points outside the destination folder.");

            bool isDirectoryEntry = entry.FullName.EndsWith('/') || entry.FullName.EndsWith('\\') || string.IsNullOrEmpty(entry.Name);
            if (isDirectoryEntry)
            {
                Directory.CreateDirectory(rawDest);
                TrackNewTopLevel(rawDest, baseFull, preExistingTopLevel, createdTopLevel);
                continue;
            }

            string? parent = Path.GetDirectoryName(rawDest);
            if (!string.IsNullOrEmpty(parent))
                Directory.CreateDirectory(parent);

            string safeDest = OutputNaming.EnsureUniqueFilePath(rawDest, archivePath);
            entry.ExtractToFile(safeDest, overwrite: false);
            TrackNewTopLevel(safeDest, baseFull, preExistingTopLevel, createdTopLevel);
        }

        return createdTopLevel.ToList();
    }

    private static void TrackNewTopLevel(
        string createdFullPath,
        string baseFull,
        HashSet<string> preExistingTopLevel,
        HashSet<string> createdTopLevel)
    {
        string rel = Path.GetRelativePath(baseFull, createdFullPath);
        string firstSegment = rel.Split(new[] { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar }, StringSplitOptions.RemoveEmptyEntries)[0];
        string topPath = Path.Combine(baseFull, firstSegment);
        if (!preExistingTopLevel.Contains(topPath))
        {
            createdTopLevel.Add(topPath);
        }
        else if (File.Exists(createdFullPath))
        {
            // File was extracted inside an already-existing directory; record the specific file, never the pre-existing folder.
            createdTopLevel.Add(createdFullPath);
        }
    }

    public void Dispose()
    {
        foreach (var b in _activeBatches.Values)
            b.Cancellation.Cancel();
        lock (_gateLock)
        {
            while (_waiters.Count > 0)
                _waiters.Dequeue().TrySetCanceled();
        }
    }
}
