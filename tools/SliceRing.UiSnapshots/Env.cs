using System;
using System.IO;
using SliceRing.Core.Configuration;
using SliceRing.Core.Execution;
using SliceRing.Core.Registry;

namespace SliceRing.UiSnapshots;

/// <summary>Locates the repo and builds deterministic settings, so snapshots don't depend on what's installed.</summary>
public sealed class Env
{
    public required string RepoRoot { get; init; }
    public string ActionsJson => System.IO.Path.Combine(RepoRoot, "config", "actions.default.json");
    public string SrcDir => System.IO.Path.Combine(RepoRoot, "src");

    public static Env Create()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null)
        {
            if (File.Exists(System.IO.Path.Combine(dir.FullName, "SliceRing.sln")))
                return new Env { RepoRoot = dir.FullName };
            dir = dir.Parent;
        }
        throw new InvalidOperationException("Could not find SliceRing.sln above " + AppContext.BaseDirectory);
    }

    /// <summary>Settings where all five backends count as "found" (pointed at any file that exists), so the dashboard shows the fully-equipped state.</summary>
    public AppSettings ToolsPresentSettings()
    {
        var s = new AppSettings();
        foreach (var key in new[] { "ffmpeg", "ffprobe", "7z", "magick", "gs" })
            s.BackendPaths[key] = Environment.ProcessPath!;
        return s;
    }

    public ActionRegistry LoadRegistry()
    {
        var registry = new ActionRegistry();
        registry.LoadFromFiles(new[] { ActionsJson });
        return registry;
    }

    /// <summary>True when this machine genuinely lacks Ghostscript or ImageMagick (so the "missing tools" banner can be shown honestly).</summary>
    public static bool ToolsReallyMissing()
    {
        var locator = new BackendLocator(new AppSettings());
        return locator.Resolve("gs") == null || locator.Resolve("magick") == null;
    }
}
