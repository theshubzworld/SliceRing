using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using SliceRing.Core.Registry;

namespace SliceRing.Core.Execution;

public sealed class CommandContext
{
    public required string InputPath { get; init; }
    public IReadOnlyList<string> AllInputPaths { get; init; } = Array.Empty<string>();
    public required string OutputPath { get; init; }
    public int? TargetVideoBitrateKbps { get; init; }
    public int AudioBitrateKbps { get; init; } = 96;
    public string? TrimStart { get; init; }
    public string? TrimEnd { get; init; }
}

/// <summary>
/// Builds safe, properly-expanded argument lists from JSON action templates
/// and formats copyable command lines for power users.
/// </summary>
public static class CommandBuilder
{
    public static List<string> BuildArguments(ActionDefinition action, ActionOption? option, CommandContext ctx)
    {
        List<string> template = (option?.Args is { Count: > 0 })
            ? option.Args
            : (action.Args is { Count: > 0 })
                ? action.Args
                : SplitCommandTemplate(option?.CommandTemplate ?? action.CommandTemplate);

        string inputDir = Directory.Exists(ctx.InputPath)
            ? (Path.GetDirectoryName(ctx.InputPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)) ?? ctx.InputPath)
            : (Path.GetDirectoryName(ctx.InputPath) ?? Environment.CurrentDirectory);

        string fileNameNoExt = Directory.Exists(ctx.InputPath)
            ? new DirectoryInfo(ctx.InputPath).Name
            : Path.GetFileNameWithoutExtension(ctx.InputPath);

        string ext = Directory.Exists(ctx.InputPath)
            ? string.Empty
            : Path.GetExtension(ctx.InputPath).TrimStart('.');

        string outputDir = Directory.Exists(ctx.OutputPath) || action.OutputIsDirectory
            ? ctx.OutputPath
            : (Path.GetDirectoryName(ctx.OutputPath) ?? inputDir);

        string targetBitrate = $"{ctx.TargetVideoBitrateKbps ?? 1500}k";
        string maxRate = $"{(int)((ctx.TargetVideoBitrateKbps ?? 1500) * 1.15)}k";
        string bufSize = $"{(int)((ctx.TargetVideoBitrateKbps ?? 1500) * 2.0)}k";
        string audioBitrate = $"{ctx.AudioBitrateKbps}k";
        string trimStart = string.IsNullOrWhiteSpace(ctx.TrimStart) ? "00:00:00" : ctx.TrimStart;
        string trimEnd = string.IsNullOrWhiteSpace(ctx.TrimEnd) ? "00:00:10" : ctx.TrimEnd;

        var expanded = new List<string>(template.Count + ctx.AllInputPaths.Count);

        foreach (var token in template)
        {
            if (token.Equals("{in_list}", StringComparison.OrdinalIgnoreCase))
            {
                if (ctx.AllInputPaths.Count > 0)
                    expanded.AddRange(ctx.AllInputPaths);
                else
                    expanded.Add(ctx.InputPath);
                continue;
            }

            string replaced = token
                .Replace("{in}", ctx.InputPath, StringComparison.OrdinalIgnoreCase)
                .Replace("{out}", ctx.OutputPath, StringComparison.OrdinalIgnoreCase)
                .Replace("{name}", fileNameNoExt, StringComparison.OrdinalIgnoreCase)
                .Replace("{dir}", inputDir, StringComparison.OrdinalIgnoreCase)
                .Replace("{ext}", ext, StringComparison.OrdinalIgnoreCase)
                .Replace("{out_dir}", outputDir, StringComparison.OrdinalIgnoreCase)
                .Replace("{target_bitrate}", targetBitrate, StringComparison.OrdinalIgnoreCase)
                .Replace("{max_bitrate}", maxRate, StringComparison.OrdinalIgnoreCase)
                .Replace("{buf_size}", bufSize, StringComparison.OrdinalIgnoreCase)
                .Replace("{audio_bitrate}", audioBitrate, StringComparison.OrdinalIgnoreCase)
                .Replace("{trim_start}", trimStart, StringComparison.OrdinalIgnoreCase)
                .Replace("{trim_end}", trimEnd, StringComparison.OrdinalIgnoreCase);

            expanded.Add(replaced);
        }

        return expanded;
    }

    public static string FormatDisplayCommand(string executable, IReadOnlyList<string> args)
    {
        var sb = new StringBuilder();
        sb.Append(QuoteIfNeeded(executable));
        foreach (var a in args)
        {
            sb.Append(' ');
            sb.Append(QuoteIfNeeded(a));
        }
        return sb.ToString();
    }

    /// <summary>
    /// Splits a single-string commandTemplate into argv tokens respecting quoted strings.
    /// </summary>
    public static List<string> SplitCommandTemplate(string? commandTemplate)
    {
        var result = new List<string>();
        if (string.IsNullOrWhiteSpace(commandTemplate)) return result;

        var current = new StringBuilder();
        bool inQuotes = false;

        for (int i = 0; i < commandTemplate.Length; i++)
        {
            char c = commandTemplate[i];
            if (c == '"')
            {
                inQuotes = !inQuotes;
            }
            else if (char.IsWhiteSpace(c) && !inQuotes)
            {
                if (current.Length > 0)
                {
                    result.Add(current.ToString());
                    current.Clear();
                }
            }
            else
            {
                current.Append(c);
            }
        }

        if (current.Length > 0)
            result.Add(current.ToString());

        return result;
    }

    private static string QuoteIfNeeded(string arg)
    {
        if (string.IsNullOrEmpty(arg)) return "\"\"";
        if (arg.Any(c => char.IsWhiteSpace(c) || c == '"'))
            return "\"" + arg.Replace("\"", "\\\"") + "\"";
        return arg;
    }
}
