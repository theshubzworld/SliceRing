using System;
using System.IO;

namespace SliceRing.Core.Configuration;

/// <summary>
/// Centralizes all filesystem locations used by SliceRing (100% local, offline).
/// </summary>
public static class SliceRingPaths
{
    public static string AppDataDir =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SliceRing");

    public static string LegacyAppDataDir =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "FileSpin");

    public static string LocalDataDir =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SliceRing");

    public static string LogsDir => Path.Combine(LocalDataDir, "logs");
    public static string LogFilePath => Path.Combine(LogsDir, "slicering.log");

    public static string SettingsFilePath => Path.Combine(AppDataDir, "settings.json");
    public static string UserActionsFilePath => Path.Combine(AppDataDir, "actions.json");
    public static string PluginsDir => Path.Combine(AppDataDir, "plugins");
    public static string UsageFilePath => Path.Combine(AppDataDir, "usage.json");
    public static string ProfilesFilePath => Path.Combine(AppDataDir, "profiles.json");
    public static string UndoHistoryFilePath => Path.Combine(AppDataDir, "undo_history.json");

    public static string AppBaseDir => AppContext.BaseDirectory;

    public static string DefaultActionsFilePath
    {
        get
        {
            var besideApp = Path.Combine(AppBaseDir, "config", "actions.default.json");
            if (File.Exists(besideApp))
                return besideApp;

            // Development fallback walking up to repo root
            var dir = new DirectoryInfo(AppBaseDir);
            while (dir != null)
            {
                var candidate = Path.Combine(dir.FullName, "config", "actions.default.json");
                if (File.Exists(candidate))
                    return candidate;
                dir = dir.Parent;
            }

            return besideApp;
        }
    }

    /// <summary>
    /// The bundled tools folder. The app keeps it beside SliceRing.exe; the CLI is installed in a "cli" subfolder
    /// (so its slicering.exe can never collide with SliceRing.exe on a case-insensitive file system) and shares the parent's copy.
    /// </summary>
    public static string BundledBackendsDir
    {
        get
        {
            var beside = Path.Combine(AppBaseDir, "backends");
            if (Directory.Exists(beside))
                return beside;

            var parent = Directory.GetParent(AppBaseDir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
            if (parent != null)
            {
                var shared = Path.Combine(parent.FullName, "backends");
                if (Directory.Exists(shared))
                    return shared;
            }
            return beside;
        }
    }

    public static void EnsureDirectoriesExist()
    {
        Directory.CreateDirectory(AppDataDir);
        Directory.CreateDirectory(LogsDir);
        Directory.CreateDirectory(PluginsDir);
        MigrateLegacyAppDataIfNeeded();
    }

    private static void MigrateLegacyAppDataIfNeeded()
    {
        try
        {
            if (File.Exists(SettingsFilePath) || !Directory.Exists(LegacyAppDataDir))
                return;

            foreach (var fileName in new[] { "settings.json", "actions.json", "profiles.json", "usage.json", "undo_history.json" })
            {
                var src = Path.Combine(LegacyAppDataDir, fileName);
                var dst = Path.Combine(AppDataDir, fileName);
                if (File.Exists(src) && !File.Exists(dst))
                    File.Copy(src, dst, overwrite: false);
            }

            var legacyPlugins = Path.Combine(LegacyAppDataDir, "plugins");
            if (Directory.Exists(legacyPlugins))
            {
                foreach (var src in Directory.GetFiles(legacyPlugins, "*.json"))
                {
                    var dst = Path.Combine(PluginsDir, Path.GetFileName(src));
                    if (!File.Exists(dst))
                        File.Copy(src, dst, overwrite: false);
                }
            }
        }
        catch { }
    }
}
