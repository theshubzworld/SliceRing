using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace SliceRing.Core.Execution;

public sealed class ImageCompressSettings
{
    /// <summary>Compression quality / strength from 10 (smallest) to 100 (highest quality).</summary>
    public int Quality { get; init; } = 80;

    /// <summary>Resize scale percentage from 25 to 100.</summary>
    public int ScalePercent { get; init; } = 100;

    /// <summary>Output format: "same", "webp", "jpg", or "png".</summary>
    public string OutputFormat { get; init; } = "same";

    /// <summary>Strip EXIF / camera / ICC-unrelated profile metadata for smaller files.</summary>
    public bool StripMetadata { get; init; } = true;

    /// <summary>Optional target maximum size in KB (used by CLI / batch auto-fit).</summary>
    public int? TargetMaxKb { get; init; }
}

public sealed record TargetFitResult(int Quality, byte[] Bytes, bool MetTarget);

/// <summary>
/// Real, exact-byte image compression engine backed by local ImageMagick.
/// Encodes in-memory to stdout so the UI displays the exact real output KB — never a guess.
/// </summary>
public static class ImageCompressHelper
{
    public static string ResolveOutputExtension(string inputPath, string outputFormat)
    {
        var fmt = (outputFormat ?? "same").Trim().ToLowerInvariant();
        if (fmt == "webp") return ".webp";
        if (fmt is "jpg" or "jpeg") return ".jpg";
        if (fmt == "png") return ".png";

        var ext = Path.GetExtension(inputPath).ToLowerInvariant();
        return ext switch
        {
            ".jpg" or ".jpeg" => ".jpg",
            ".png" => ".png",
            ".webp" => ".webp",
            ".gif" => ".gif",
            ".bmp" => ".bmp",
            ".tif" or ".tiff" => ".tiff",
            // HEIC/unknown defaults cleanly to JPG when "same" is requested so encoding always succeeds
            _ => ".jpg"
        };
    }

    public static string ResolveMagickFormatPrefix(string outputExtension) =>
        outputExtension.TrimStart('.').ToLowerInvariant() switch
        {
            "jpg" or "jpeg" => "jpeg",
            "webp" => "webp",
            "png" => "png",
            "gif" => "gif",
            "bmp" => "bmp",
            "tif" or "tiff" => "tiff",
            _ => "jpeg"
        };

    public static List<string> BuildMagickArguments(
        string inputPath,
        string outputTarget,
        ImageCompressSettings settings,
        bool toStdout = false)
    {
        int q = Math.Clamp(settings.Quality, 10, 100);
        int scale = Math.Clamp(settings.ScalePercent, 25, 100);
        string outExt = ResolveOutputExtension(inputPath, settings.OutputFormat);
        string prefix = ResolveMagickFormatPrefix(outExt);

        var args = new List<string> { inputPath };

        if (scale < 100)
        {
            args.Add("-resize");
            args.Add($"{scale}%");
        }

        if (settings.StripMetadata)
        {
            args.Add("-strip");
        }

        if (prefix == "png")
        {
            // PNG is lossless unless palette-quantized; map quality < 95 to smooth Floyd-Steinberg color counts
            // so dragging the Quality slider visibly & meaningfully shrinks PNG file size in KB.
            if (q < 95)
            {
                int colors = MapQualityToPngColors(q);
                args.Add("-dither");
                args.Add("FloydSteinberg");
                args.Add("-colors");
                args.Add(colors.ToString(CultureInfo.InvariantCulture));
            }
            args.Add("-define");
            args.Add("png:compression-level=9");
            args.Add("-define");
            args.Add("png:compression-strategy=1");
        }
        else if (prefix == "jpeg")
        {
            args.Add("-sampling-factor");
            args.Add("4:2:0");
            args.Add("-interlace");
            args.Add("Plane");
            args.Add("-quality");
            args.Add(q.ToString(CultureInfo.InvariantCulture));
        }
        else if (prefix == "webp")
        {
            args.Add("-quality");
            args.Add(q.ToString(CultureInfo.InvariantCulture));
            args.Add("-define");
            args.Add("webp:method=4");
        }
        else
        {
            args.Add("-quality");
            args.Add(q.ToString(CultureInfo.InvariantCulture));
        }

        args.Add(toStdout ? $"{prefix}:-" : outputTarget);
        return args;
    }

    public static int MapQualityToPngColors(int quality)
    {
        int q = Math.Clamp(quality, 10, 94);
        // 10 -> 16 colors, 50 -> 128 colors, 94 -> 256 colors
        double t = (q - 10) / 84.0;
        return Math.Clamp((int)Math.Round(16 + (t * 240)), 16, 256);
    }

    public static async Task<(int Width, int Height)> ProbeDimensionsAsync(
        string magickExe,
        string inputPath,
        CancellationToken ct)
    {
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = magickExe,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };
            psi.ArgumentList.Add("identify");
            psi.ArgumentList.Add("-format");
            psi.ArgumentList.Add("%w %h");
            psi.ArgumentList.Add($"{inputPath}[0]");

            using var proc = Process.Start(psi);
            if (proc == null) return (0, 0);

            using var reg = ct.Register(() =>
            {
                try { if (!proc.HasExited) proc.Kill(true); } catch { }
            });

            var outTask = proc.StandardOutput.ReadToEndAsync(ct);
            var errTask = proc.StandardError.ReadToEndAsync(ct);
            await proc.WaitForExitAsync(ct);
            string stdout = (await outTask).Trim();
            _ = await errTask;

            var parts = stdout.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length >= 2 &&
                int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int w) &&
                int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int h))
            {
                return (w, h);
            }
        }
        catch { }

        return (0, 0);
    }

    /// <summary>
    /// Encodes the image in memory via magick stdout and returns the EXACT file bytes.
    /// </summary>
    public static async Task<byte[]> EncodeToMemoryAsync(
        string magickExe,
        string inputPath,
        ImageCompressSettings settings,
        CancellationToken ct)
    {
        var args = BuildMagickArguments(inputPath, string.Empty, settings, toStdout: true);

        var psi = new ProcessStartInfo
        {
            FileName = magickExe,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };
        foreach (var a in args) psi.ArgumentList.Add(a);

        using var proc = Process.Start(psi)
            ?? throw new InvalidOperationException("Failed to start ImageMagick.");

        using var reg = ct.Register(() =>
        {
            try { if (!proc.HasExited) proc.Kill(true); } catch { }
        });

        using var ms = new MemoryStream();
        var copyTask = proc.StandardOutput.BaseStream.CopyToAsync(ms, ct);
        var errTask = proc.StandardError.ReadToEndAsync(ct);

        await Task.WhenAll(copyTask, errTask);
        await proc.WaitForExitAsync(ct);

        if (proc.ExitCode != 0 || ms.Length == 0)
        {
            string err = (await errTask).Trim();
            throw new InvalidOperationException(string.IsNullOrWhiteSpace(err)
                ? $"ImageMagick preview failed (exit code {proc.ExitCode})."
                : err);
        }

        return ms.ToArray();
    }

    /// <summary>
    /// Binary-searches compression quality (10..98) to find the highest quality whose exact byte
    /// size fits at or under <paramref name="targetKb"/> KB.
    /// </summary>
    public static async Task<TargetFitResult> FindQualityForTargetKbAsync(
        string magickExe,
        string inputPath,
        int targetKb,
        ImageCompressSettings baseSettings,
        CancellationToken ct)
    {
        long targetBytes = Math.Max(4, targetKb) * 1024L;
        int lo = 10;
        int hi = 98;

        int bestUnderQ = -1;
        byte[]? bestUnderBytes = null;

        int smallestQ = 10;
        byte[]? smallestBytes = null;

        // 6 iterations narrow [10..98] down to ~1-2 quality points in < 1 second
        for (int step = 0; step < 6 && lo <= hi; step++)
        {
            ct.ThrowIfCancellationRequested();
            int mid = (lo + hi) / 2;
            var probeCfg = new ImageCompressSettings
            {
                Quality = mid,
                ScalePercent = baseSettings.ScalePercent,
                OutputFormat = baseSettings.OutputFormat,
                StripMetadata = baseSettings.StripMetadata
            };

            byte[] bytes = await EncodeToMemoryAsync(magickExe, inputPath, probeCfg, ct);
            if (smallestBytes == null || bytes.Length < smallestBytes.Length)
            {
                smallestBytes = bytes;
                smallestQ = mid;
            }

            if (bytes.Length <= targetBytes)
            {
                bestUnderQ = mid;
                bestUnderBytes = bytes;
                lo = mid + 1; // Try higher quality while staying under target
            }
            else
            {
                hi = mid - 1; // Need stronger compression
            }
        }

        if (bestUnderBytes != null)
            return new TargetFitResult(bestUnderQ, bestUnderBytes, MetTarget: true);

        // If even Q=10 was still above target, ensure we return Q=10's exact bytes
        if (smallestQ != 10)
        {
            var minCfg = new ImageCompressSettings
            {
                Quality = 10,
                ScalePercent = baseSettings.ScalePercent,
                OutputFormat = baseSettings.OutputFormat,
                StripMetadata = baseSettings.StripMetadata
            };
            smallestBytes = await EncodeToMemoryAsync(magickExe, inputPath, minCfg, ct);
            smallestQ = 10;
        }

        return new TargetFitResult(smallestQ, smallestBytes!, MetTarget: smallestBytes!.Length <= targetBytes);
    }

    public static string FormatExactKb(long bytes)
    {
        if (bytes < 1024)
            return $"{bytes} B";
        double kb = bytes / 1024.0;
        if (kb < 1024.0)
            return kb < 10.0 ? $"{kb:0.0} KB" : $"{kb:0} KB";
        double mb = kb / 1024.0;
        return $"{mb:0.00} MB ({kb:N0} KB)";
    }
}
