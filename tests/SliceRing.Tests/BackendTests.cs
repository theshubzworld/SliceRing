using System;
using System.IO;
using System.Linq;
using SliceRing.Core.Configuration;
using SliceRing.Core.Execution;
using SliceRing.Core.Registry;
using Xunit;

namespace SliceRing.Tests;

public class BackendTests
{
    private static string FindDefaultRegistry()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null)
        {
            var candidate = Path.Combine(dir.FullName, "config", "actions.default.json");
            if (File.Exists(candidate)) return candidate;
            dir = dir.Parent;
        }
        throw new FileNotFoundException("config/actions.default.json not found above test output directory.");
    }

    [Fact]
    public void EveryBackendUsedByDefaultActions_HasMetadata_OrIsBuiltin()
    {
        var registry = new ActionRegistry();
        registry.LoadFromFiles(new[] { FindDefaultRegistry() });

        var unknown = registry.AllActions
            .Select(a => a.Backend)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Where(b => !b.Equals("builtin", StringComparison.OrdinalIgnoreCase) &&
                        !b.Equals("script", StringComparison.OrdinalIgnoreCase) &&
                        BackendInfo.Find(b) == null)
            .ToList();

        Assert.True(unknown.Count == 0, "Backends with no BackendInfo entry: " + string.Join(", ", unknown));
    }

    [Theory]
    [InlineData("builtin")]
    [InlineData("script")]
    public void BuiltinAndScriptBackends_AreAlwaysReady(string backend)
    {
        var locator = new BackendLocator(new AppSettings());
        Assert.True(locator.IsBackendReady(backend));
        Assert.Null(locator.GetMissingBackendHint(backend));
    }

    [Fact]
    public void MissingBackend_ProducesHint_AndHelpWithInstallCommand()
    {
        // Point the override at a file that doesn't exist and use a backend name no machine will have on PATH.
        var settings = new AppSettings();
        var locator = new BackendLocator(settings);

        Assert.False(locator.IsBackendReady("definitely_not_a_real_tool_xyz"));
        Assert.NotNull(locator.GetMissingBackendHint("definitely_not_a_real_tool_xyz"));

        string gsHelp = BackendLocator.GetMissingBackendHelp("gs");
        Assert.Contains("Ghostscript", gsHelp);

        // ImageMagick is on winget, so its help carries a real install command.
        string magickHelp = BackendLocator.GetMissingBackendHelp("magick");
        Assert.Contains("ImageMagick", magickHelp);
        Assert.Contains("winget install --id ImageMagick.ImageMagick", magickHelp);
    }

    [Fact]
    public void ConfiguredBackendPath_IsUsed_WhenFileExists()
    {
        string tmp = Path.Combine(Path.GetTempPath(), "slicering_fake_gs_" + Guid.NewGuid().ToString("N") + ".exe");
        File.WriteAllText(tmp, "stub");
        try
        {
            var settings = new AppSettings();
            settings.BackendPaths["gs"] = tmp;
            var locator = new BackendLocator(settings);

            Assert.Equal(tmp, locator.Resolve("gs"));
            Assert.True(locator.IsBackendReady("gs"));
            Assert.Null(locator.GetMissingBackendHint("gs"));
        }
        finally
        {
            File.Delete(tmp);
        }
    }

    [Fact]
    public void BackendInfo_InstallCommands_AreWellFormed()
    {
        foreach (var b in BackendInfo.All)
        {
            Assert.StartsWith("https://", b.HomepageUrl);
            if (b.WingetId != null)
                Assert.StartsWith("winget install --id ", b.InstallCommand);
            else
                Assert.Null(b.InstallCommand);
        }
    }

    [Fact]
    public void Ghostscript_HasNoWingetCommand_AndHelpPointsToDownloadPage()
    {
        // Ghostscript isn't published on winget; a made-up command would fail for users.
        var gs = BackendInfo.Find("gs")!;
        Assert.Null(gs.InstallCommand);

        string help = BackendLocator.GetMissingBackendHelp("gs");
        Assert.DoesNotContain("winget", help);
        Assert.Contains("ghostscript.com", help);
    }

    [Fact]
    public void NestedBundledBackend_IsFound_InSubfolder()
    {
        // Ghostscript ships as backends\ghostscript\bin\gswin64c.exe — the locator must find nested exes.
        string root = Path.Combine(Path.GetTempPath(), "slicering_bk_" + Guid.NewGuid().ToString("N"));
        string bin = Path.Combine(root, "ghostscript", "bin");
        Directory.CreateDirectory(bin);
        File.WriteAllText(Path.Combine(bin, "gswin64c.exe"), "stub");
        try
        {
            var settings = new AppSettings();
            settings.BackendPaths["gs"] = Path.Combine(bin, "gswin64c.exe");
            Assert.EndsWith("gswin64c.exe", new BackendLocator(settings).Resolve("gs"));
        }
        finally { Directory.Delete(root, recursive: true); }
    }
}
