using System;
using Microsoft.Win32;
using SliceRing.Core.Logging;

namespace SliceRing.Native;

/// <summary>
/// Manages optional "Start with Windows" registration under HKCU\Software\Microsoft\Windows\CurrentVersion\Run.
/// </summary>
public static class StartupManager
{
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "SliceRing";
    private const string LegacyValueName = "FileSpin";

    public static bool IsEnabled()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: false);
            return (key?.GetValue(ValueName) is string s && !string.IsNullOrWhiteSpace(s)) ||
                   (key?.GetValue(LegacyValueName) is string ls && !string.IsNullOrWhiteSpace(ls));
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// If "Start with Windows" is enabled, ensures the HKCU Run value points to the
    /// currently running SliceRing executable and cleans up any legacy SliceRing entry.
    /// </summary>
    public static void RefreshPathIfEnabled(string? executablePath = null)
    {
        if (!IsEnabled()) return;

        var exe = executablePath ?? Environment.ProcessPath ?? string.Empty;
        if (string.IsNullOrWhiteSpace(exe)) return;

        // Avoid overwriting the Run path with dotnet.exe when launched via `dotnet run`
        if (System.IO.Path.GetFileName(exe).Equals("dotnet.exe", StringComparison.OrdinalIgnoreCase))
            return;

        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: false);
            var currentVal = key?.GetValue(ValueName) as string ?? string.Empty;
            bool hasLegacy = key?.GetValue(LegacyValueName) != null;
            var expectedVal = $"\"{exe}\" --minimized";
            if (hasLegacy || !currentVal.Equals(expectedVal, StringComparison.OrdinalIgnoreCase))
            {
                SetEnabled(true, exe);
            }
        }
        catch { }
    }

    public static void SetEnabled(bool enabled, string? executablePath = null)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: true)
                            ?? Registry.CurrentUser.CreateSubKey(RunKeyPath);

            // Always clear legacy SliceRing startup entry so Windows never launches both
            key.DeleteValue(LegacyValueName, throwOnMissingValue: false);

            if (enabled)
            {
                var exe = executablePath ?? Environment.ProcessPath ?? string.Empty;
                if (!string.IsNullOrWhiteSpace(exe))
                {
                    key.SetValue(ValueName, $"\"{exe}\" --minimized");
                    AppLogger.Instance.Info($"Enabled Start with Windows: {exe}");
                }
            }
            else
            {
                key.DeleteValue(ValueName, throwOnMissingValue: false);
                AppLogger.Instance.Info("Disabled Start with Windows.");
            }
        }
        catch (Exception ex)
        {
            AppLogger.Instance.Error("Failed to update Start with Windows registry key", ex);
        }
    }
}
