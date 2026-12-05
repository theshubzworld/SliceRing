using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using SliceRing.App.Themes;
using SliceRing.App.UI;
using SliceRing.Core.Configuration;
using SliceRing.Core.Execution;
using SliceRing.Core.Registry;

namespace SliceRing.UiSnapshots;

/// <summary>Drives the real windows into each state worth reviewing, snapshots them, and runs the checks on each.</summary>
public sealed class Scenarios
{
    private static readonly Color DarkBackdrop = Color.FromRgb(0x2B, 0x2F, 0x36);
    private static readonly Color LightBackdrop = Color.FromRgb(0xF3, 0xF4, 0xF6);

    private readonly Env _env;
    private readonly Options _opt;
    private readonly Report _report;
    private readonly string _outDir;

    public Scenarios(Env env, Options opt, Report report, string outDir)
    {
        _env = env;
        _opt = opt;
        _report = report;
        _outDir = outDir;
    }

    public void RunAll()
    {
        // Deterministic frames: no animation, the count-up shows its final value, the wheel appears fully formed.
        Motion.Override = false;

        Dashboard();
        MissingToolsDashboard();
        Wheels();
        Toasts();
        TrimDialogs();
    }

    // ================================================================ dashboard

    private void Dashboard()
    {
        var sizes = new (int W, int H, string Name)[] { (860, 580, "min"), (980, 660, "default"), (1400, 900, "large") };
        string[] pages = { "Overview", "Designs", "Shortcuts", "Actions", "Output" };

        foreach (var (w, h, sizeName) in sizes)
        {
            var settings = _env.ToolsPresentSettings();
            var win = new MainWindow(settings, _env.LoadRegistry(), new BackendLocator(settings), () => "Ctrl+Alt+Space");
            Render.ShowOffscreen(win, w, h);

            foreach (var page in pages)
            {
                GoTo(win, page);
                Capture(win, $"dashboard/{page}_{sizeName}_{w}x{h}", $"dashboard {page} @{w}x{h}", dpiList: sizeName == "default" ? _opt.Dpi : new[] { 1.0 });
            }

            if (sizeName != "large")
            {
                // Actions: custom builder open, then the empty state
                GoTo(win, "Actions");
                ((UIElement)win.FindName("CustomActionForm")).Visibility = Visibility.Visible;
                Render.Pump(win, 40);
                Capture(win, $"dashboard/Actions_builder_{sizeName}_{w}x{h}", $"dashboard Actions (builder open) @{w}x{h}");
                ((UIElement)win.FindName("CustomActionForm")).Visibility = Visibility.Collapsed;

                ((System.Windows.Controls.TextBox)win.FindName("ActionSearchBox")).Text = "zzzz";
                Render.Pump(win, 40);
                Capture(win, $"dashboard/Actions_empty_{sizeName}_{w}x{h}", $"dashboard Actions (empty search) @{w}x{h}");
                ((System.Windows.Controls.TextBox)win.FindName("ActionSearchBox")).Text = string.Empty;

                // Actions: a couple of groups collapsed
                var field = typeof(MainWindow).GetField("_collapsedCategories", BindingFlags.NonPublic | BindingFlags.Instance);
                if (field?.GetValue(win) is HashSet<string> set)
                {
                    set.Add("Archive");
                    set.Add("Audio");
                    typeof(MainWindow).GetMethod("RebuildActionsList", BindingFlags.NonPublic | BindingFlags.Instance)?.Invoke(win, null);
                    Render.Pump(win, 40);
                    Capture(win, $"dashboard/Actions_grouped_{sizeName}_{w}x{h}", $"dashboard Actions (collapsed groups) @{w}x{h}");
                }
            }

            win.PrepareForRealShutdown();
            win.Close();
        }
    }

    /// <summary>The banner and amber states, only when this machine genuinely lacks a tool (we never fake a missing tool).</summary>
    private void MissingToolsDashboard()
    {
        if (!Env.ToolsReallyMissing())
        {
            _report.Add(Severity.Info, "snapshots", "dashboard (missing tools)",
                "skipped: Ghostscript and ImageMagick are installed on this machine, so the missing-tool states can't be shown honestly.");
            return;
        }

        var settings = new AppSettings();
        var win = new MainWindow(settings, _env.LoadRegistry(), new BackendLocator(settings), () => "Ctrl+Alt+Space");
        Render.ShowOffscreen(win, 980, 660);
        foreach (var page in new[] { "Overview", "Output" })
        {
            GoTo(win, page);
            Capture(win, $"dashboard/{page}_missing-tools_980x660", $"dashboard {page} (missing tools)");
        }
        win.PrepareForRealShutdown();
        win.Close();
    }

    private static void GoTo(MainWindow win, string page)
    {
        ((System.Windows.Controls.Button)win.FindName("Nav" + page)).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Render.Pump(win, 60);
    }

    private void Capture(Window win, string relName, string where, double[]? dpiList = null)
    {
        var root = (FrameworkElement)win.Content;
        UiChecks.Run(root, where, _report);
        Snapshot(root, relName, dpiList, DarkBackdrop);
    }

    // ================================================================ wheel

    private void Wheels()
    {
        var registry = _env.LoadRegistry();
        var mp4 = registry.GetActionsForFiles(new[] { @"C:\clips\demo.mp4" });
        var slices = mp4.Select(a => MakeSlice(a)).ToList();

        var hover = typeof(RadialWheelWindow).GetMethod("UpdateHoverFromPoint", BindingFlags.NonPublic | BindingFlags.Instance)!;
        var activate = typeof(RadialWheelWindow).GetMethod("ActivateSlice", BindingFlags.NonPublic | BindingFlags.Instance)!;

        // 1. Multi-resolution QA matrix required: 1440x900, 1024x768, 768x1024, 390x844
        var viewports = new (double W, double H, string Tag)[]
        {
            (1440, 900, "1440x900"),
            (1024, 768, "1024x768"),
            (768, 1024, "768x1024"),
            (390, 844, "390x844")
        };

        foreach (var (vw, vh, vpTag) in viewports)
        {
            var vp = new SliceRing.Native.MonitorWorkAreaDip
            {
                WorkLeft = 0, WorkTop = 0, WorkWidth = vw, WorkHeight = vh,
                CursorX = vw / 2.0, CursorY = vh / 2.0, DpiScale = 1.0
            };

            foreach (var state in new[] { "idle", "hover", "submenu" })
            {
                if (vpTag == "390x844" && state == "hover") continue;

                var wheel = new RadialWheelWindow { Opacity = 0 };
                wheel.OpenWheelInViewport(vp, new[] { @"C:\clips\demo.mp4" }, slices, WheelDesignStyle.NeonOrbit, WheelAnimationStyle.Smooth, 1.0, true);
                Render.Pump(wheel, 80);

                if (state == "hover")
                {
                    // Hover slice 0 (12 o'clock)
                    var canvas = (FrameworkElement)wheel.FindName("WheelCanvas");
                    hover.Invoke(wheel, new object[] { new Point(canvas.Width / 2.0, canvas.Height / 2.0 - 150.0) });
                    Render.Pump(wheel, 50);
                }
                else if (state == "submenu")
                {
                    var targetSize = slices.FirstOrDefault(s => s.Id == "video_target_size") ?? slices[0];
                    activate.Invoke(wheel, new object[] { targetSize, new[] { @"C:\clips\demo.mp4" } });
                    Render.Pump(wheel, 60);
                }

                var root = (FrameworkElement)wheel.Content;
                UiChecks.Run(root, $"wheel {vpTag} {state}", _report);
                UiChecks.RunWindowFit(wheel, $"wheel {vpTag} {state}", _report);
                Snapshot(root, $"wheel/qa_{vpTag}_{state}", new[] { 1.0 }, DarkBackdrop);

                if (vpTag == "1440x900" && state == "hover")
                    Snapshot(root, $"wheel/qa_{vpTag}_{state}_on-light", new[] { 1.0 }, LightBackdrop);

                wheel.CancelAndClose();
                Render.Pump(wheel, 20);
                wheel.Close();
            }
        }

        // 2. Theme parity check across all 6 solid opaque designs
        var defaultVp = new SliceRing.Native.MonitorWorkAreaDip
        {
            WorkLeft = 0, WorkTop = 0, WorkWidth = 1440, WorkHeight = 900,
            CursorX = 720, CursorY = 450, DpiScale = 1.0
        };
        foreach (WheelDesignStyle design in Enum.GetValues<WheelDesignStyle>())
        {
            var palette = WheelTheme.Resolve(design);
            var wheel = new RadialWheelWindow { Opacity = 0 };
            wheel.OpenWheelInViewport(defaultVp, new[] { @"C:\clips\demo.mp4" }, slices, design, WheelAnimationStyle.Smooth, 1.0, true);
            Render.Pump(wheel, 80);

            var canvas = (FrameworkElement)wheel.FindName("WheelCanvas");
            hover.Invoke(wheel, new object[] { new Point(canvas.Width / 2.0, canvas.Height / 2.0 - 150.0) });
            Render.Pump(wheel, 50);

            var root = (FrameworkElement)wheel.Content;
            UiChecks.Run(root, $"wheel {design} hover", _report);
            UiChecks.RunWindowFit(wheel, $"wheel {design} hover", _report);
            Snapshot(root, $"wheel/{design}_hover", new[] { 1.0 }, palette.IsLight ? LightBackdrop : DarkBackdrop);

            wheel.CancelAndClose();
            Render.Pump(wheel, 20);
            wheel.Close();
        }
    }

    internal static WheelSliceItem MakeSlice(ActionDefinition a) => new()
    {
        Id = a.Id,
        Label = a.Label,
        Icon = ActionIcons.For(a.Id, a.Category),
        Category = a.Category,
        Description = a.Description,
        SubOptions = a.SubOptions.Select(o => new WheelSliceItem
        {
            Id = a.Id + ":" + o.Id,
            Label = o.Label,
            Icon = ActionIcons.For(a.Id, a.Category),
            Category = a.Category,
            Description = a.Description
        }).ToList()
    };

    // ================================================================ toast

    private void Toasts()
    {
        var toast = new ToastWindow { Opacity = 0 };

        JobBatch Make(JobStatus st, double pct, string msg)
        {
            var b = new JobBatch { ActionId = "video_compress", ActionLabel = "Compress (Balanced)", InputPaths = new[] { @"C:\clips\demo.mp4" } };
            b.Status = st; b.ProgressPercent = pct; b.StatusMessage = msg;
            return b;
        }

        var states = new (string Name, Action Show)[]
        {
            ("working-45", () => toast.ShowBatchProgress(Make(JobStatus.Running, 45, "Encoding demo.mp4"))),
            ("working-indeterminate", () => toast.ShowBatchProgress(Make(JobStatus.Running, 0, "Preparing"))),
            ("done", () =>
            {
                var b = Make(JobStatus.Completed, 100, "Done");
                b.OutputPaths.Add(@"C:\clips\demo_compressed.mp4");
                toast.ShowBatchCompleted(b);
            }),
            ("cancelled", () => toast.ShowBatchCompleted(Make(JobStatus.Cancelled, 30, "Cancelled"))),
            ("failed", () =>
            {
                var b = Make(JobStatus.Failed, 10, "Failed");
                b.ErrorMessage = "Ghostscript (gswin64c.exe) was not found. Download it from https://ghostscript.com/releases/gsdnld.html";
                toast.ShowBatchCompleted(b);
            }),
            ("info", () => toast.ShowInfo("SliceRing Undo", "No recent SliceRing output found to undo."))
        };

        foreach (var (name, show) in states)
        {
            show();
            Render.Pump(toast, 80);
            var root = (FrameworkElement)toast.Content;
            UiChecks.Run(root, $"toast {name}", _report);
            Snapshot(root, $"toast/{name}", new[] { 1.0, 2.0 }, DarkBackdrop);
        }
        toast.Close();
    }

    // ================================================================ trim dialog

    private void TrimDialogs()
    {
        var trim = new TrimDialog(@"C:\clips\holiday_demo_reel_final.mp4", 125.0) { Opacity = 0 };
        Render.ShowOffscreen(trim);
        trim.Opacity = 1;   // it is off-screen; opacity only matters for a visible window

        void Set(string start, string end)
        {
            ((System.Windows.Controls.TextBox)trim.FindName("StartBox")).Text = start;
            ((System.Windows.Controls.TextBox)trim.FindName("EndBox")).Text = end;
            Render.Pump(trim, 50);
        }

        Set("00:00:20", "00:01:10");
        UiChecks.Run((FrameworkElement)trim.Content, "trim dialog (valid)", _report);
        Snapshot((FrameworkElement)trim.Content, "trim/valid", new[] { 1.0, 2.0 }, DarkBackdrop);

        Set("1:30", "0:45");
        UiChecks.Run((FrameworkElement)trim.Content, "trim dialog (invalid)", _report);
        Snapshot((FrameworkElement)trim.Content, "trim/invalid", new[] { 1.0 }, DarkBackdrop);
        trim.Close();
    }

    // ================================================================ output

    private void Snapshot(FrameworkElement root, string relName, double[]? dpiList, Color backdrop)
    {
        if (_opt.NoSnapshots) return;
        foreach (double dpi in dpiList ?? new[] { 1.0 })
        {
            string suffix = Math.Abs(dpi - 1.0) < 0.001 ? string.Empty : $"_dpi{(int)Math.Round(dpi * 100)}";
            string rel = $"{relName}{suffix}.png";
            Render.Save(root, Path.Combine(_outDir, rel), dpi, backdrop);
            _report.AddSnapshot(rel.Replace('\\', '/'));
        }
    }
}
