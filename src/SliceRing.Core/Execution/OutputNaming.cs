using System;
using System.IO;
using SliceRing.Core.Configuration;

namespace SliceRing.Core.Execution;

/// <summary>
/// Collision-safe output path generator.
/// Guarantees originals are NEVER overwritten or modified; auto-numbers on collision.
/// </summary>
public static class OutputNaming
{
    public static string ResolveOutputPath(
        string inputPath,
        string outputSuffix,
        string outputExtension,
        OutputLocationMode locationMode = OutputLocationMode.NextToOriginal,
        string? customOutputFolder = null,
        bool outputIsDirectory = false)
    {
        bool inputIsDir = Directory.Exists(inputPath);
        string sourceDir = inputIsDir
            ? (Path.GetDirectoryName(inputPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)) ?? inputPath)
            : (Path.GetDirectoryName(inputPath) ?? Environment.CurrentDirectory);

        string targetDir = (locationMode == OutputLocationMode.CustomFolder && !string.IsNullOrWhiteSpace(customOutputFolder))
            ? customOutputFolder
            : sourceDir;

        string baseName = inputIsDir
            ? new DirectoryInfo(inputPath).Name
            : Path.GetFileNameWithoutExtension(inputPath);

        if (outputIsDirectory)
        {
            string dirBase = string.IsNullOrEmpty(outputSuffix) ? baseName : baseName + outputSuffix;
            return EnsureUniqueDirectoryPath(Path.Combine(targetDir, dirBase), inputPath);
        }

        string originalExt = inputIsDir ? string.Empty : Path.GetExtension(inputPath);
        string finalExt = string.IsNullOrWhiteSpace(outputExtension)
            ? originalExt
            : (outputExtension.StartsWith('.') ? outputExtension : "." + outputExtension);

        string effectiveSuffix = outputSuffix;
        // Safety guard: if extension hasn't changed and suffix is empty, force "_copy" so original is never targeted
        if (string.IsNullOrEmpty(effectiveSuffix) &&
            finalExt.Equals(originalExt, StringComparison.OrdinalIgnoreCase))
        {
            effectiveSuffix = "_copy";
        }

        string candidate = Path.Combine(targetDir, baseName + effectiveSuffix + finalExt);
        return EnsureUniqueFilePath(candidate, inputPath);
    }

    public static string EnsureUniqueFilePath(string candidatePath, string? protectedOriginalPath = null)
    {
        string dir = Path.GetDirectoryName(candidatePath) ?? string.Empty;
        string name = Path.GetFileNameWithoutExtension(candidatePath);
        string ext = Path.GetExtension(candidatePath);

        string current = candidatePath;
        int counter = 2;

        while (File.Exists(current) || Directory.Exists(current) || PathsEqual(current, protectedOriginalPath))
        {
            current = Path.Combine(dir, $"{name} ({counter}){ext}");
            counter++;
            if (counter > 10000)
                throw new IOException($"Could not find a unique output filename near '{candidatePath}'.");
        }

        return current;
    }

    public static string EnsureUniqueDirectoryPath(string candidateDir, string? protectedOriginalPath = null)
    {
        string current = candidateDir;
        int counter = 2;

        while (Directory.Exists(current) || File.Exists(current) || PathsEqual(current, protectedOriginalPath))
        {
            current = $"{candidateDir} ({counter})";
            counter++;
            if (counter > 10000)
                throw new IOException($"Could not find a unique output directory near '{candidateDir}'.");
        }

        return current;
    }

    /// <summary>
    /// Verifies that the destination directory can be written to before spawning a heavy backend job.
    /// </summary>
    public static bool IsDirectoryWritable(string directoryPath, out string? errorMessage)
    {
        try
        {
            Directory.CreateDirectory(directoryPath);
            string probe = Path.Combine(directoryPath, $".slicering_probe_{Guid.NewGuid():N}.tmp");
            using (File.Create(probe, 1, FileOptions.DeleteOnClose)) { }
            errorMessage = null;
            return true;
        }
        catch (UnauthorizedAccessException)
        {
            errorMessage = $"Folder '{directoryPath}' is read-only or requires administrator permissions. Change Output Location in Settings.";
            return false;
        }
        catch (Exception ex)
        {
            errorMessage = $"Cannot write to '{directoryPath}': {ex.Message}";
            return false;
        }
    }

    private static bool PathsEqual(string a, string? b)
    {
        if (string.IsNullOrEmpty(b)) return false;
        return string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase);
    }
}
