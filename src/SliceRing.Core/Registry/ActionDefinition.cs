using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace SliceRing.Core.Registry;

public sealed class ActionRegistryDocument
{
    public string Version { get; set; } = "1.0";
    public List<ActionDefinition> Actions { get; set; } = new();
}

public sealed class ActionDefinition
{
    public string Id { get; set; } = string.Empty;
    public string Label { get; set; } = string.Empty;
    public string Icon { get; set; } = "⚙";
    public string Description { get; set; } = string.Empty;
    public string Category { get; set; } = "General";

    /// <summary>
    /// Lowercase extensions without dot (e.g. "mp4", "jpg"), "*" for any file, or "folder" for directories.
    /// </summary>
    public List<string> Extensions { get; set; } = new();

    /// <summary>
    /// Backend identifier: "ffmpeg", "7z", "magick", "gs", "builtin", "script".
    /// </summary>
    public string Backend { get; set; } = "builtin";

    /// <summary>
    /// Command arguments template (supports {in}, {out}, {name}, {dir}, {ext}, {in_list}, {out_dir}, {target_bitrate}, {trim_start}, {trim_end}).
    /// </summary>
    public List<string> Args { get; set; } = new();

    /// <summary>Optional single-string command template fallback for simple user-authored JSON actions.</summary>
    public string? CommandTemplate { get; set; }

    public string OutputSuffix { get; set; } = string.Empty;
    public string OutputExtension { get; set; } = string.Empty;

    /// <summary>If true, all selected files are passed together into a single invocation (e.g., zip, pdf merge, combine to pdf).</summary>
    public bool CombineInputs { get; set; } = false;

    /// <summary>If true, output is a directory (e.g. archive extract, PDF split).</summary>
    public bool OutputIsDirectory { get; set; } = false;

    /// <summary>If true, prompts user for start/end trim timestamps before running.</summary>
    public bool RequiresTrimDialog { get; set; } = false;

    /// <summary>If true, prompts user for custom partition length/count/overlap before running.</summary>
    public bool RequiresPartitionDialog { get; set; } = false;

    /// <summary>If true, opens the interactive live-KB image compression dialog before running.</summary>
    public bool RequiresImageCompressDialog { get; set; } = false;

    /// <summary>If true, only appears when the selection contains at least one video AND at least one audio file.</summary>
    public bool RequiresMixedAudioVideo { get; set; } = false;

    /// <summary>Minimum number of selected files required for this action to appear (default 1).</summary>
    public int MinInputs { get; set; } = 1;

    /// <summary>Estimated output size ratio relative to input size (for hover preview).</summary>
    public double? EstimatedSizeRatio { get; set; }

    /// <summary>Optional target file size in MB (triggers automatic bitrate calculation via ffprobe).</summary>
    public double? TargetSizeMb { get; set; }

    /// <summary>Optional nested sub-ring variants (e.g., Small / Balanced / High).</summary>
    public List<ActionOption> SubOptions { get; set; } = new();

    [JsonIgnore]
    public string? SourceFile { get; set; }
}

public sealed class ActionOption
{
    public string Id { get; set; } = string.Empty;
    public string Label { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public List<string> Args { get; set; } = new();
    public string? CommandTemplate { get; set; }
    public string OutputSuffix { get; set; } = string.Empty;
    public string OutputExtension { get; set; } = string.Empty;
    public double? EstimatedSizeRatio { get; set; }
    public double? TargetSizeMb { get; set; }
    public bool RequiresPartitionDialog { get; set; } = false;
    public bool RequiresImageCompressDialog { get; set; } = false;
}

public sealed class RegistryLoadResult
{
    public List<ActionDefinition> Actions { get; } = new();
    public List<string> Warnings { get; } = new();
}
