using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using SliceRing.App.Themes;
using SliceRing.App.UI;
using SliceRing.Core.Configuration;

namespace SliceRing.UiSnapshots;

/// <summary>
/// Opt-in (--probe): measures real compositor frame intervals while the wheel opens, per animation feel, and compares them
/// with a no-motion control. Unlike everything else in this tool the wheel is VISIBLE here (an invisible window isn't
/// composited), so it will flash on screen for a few seconds. Informational: the numbers depend on the machine.
/// </summary>
public static class Probe
{
    public static void Run(Env env, Report report)
    {
        report.Ran("frame-probe");

        var registry = env.LoadRegistry();
        var mp4 = registry.AllActions.Where(a => a.Extensions.Contains("mp4", StringComparer.OrdinalIgnoreCase)).ToList();
        var slices = mp4.Take(9).Concat(mp4.Take(1)).Select(Scenarios.MakeSlice).ToList();

        var wheel = new RadialWheelWindow();
        wheel.PreWarm();

        var rows = new List<(string Name, double Mean, double P95, double Max, int Slow, double Frames)>();
        var variants = new (string Name, bool Control, WheelAnimationStyle Style)[]
        {
            ("no motion (control)", true, WheelAnimationStyle.Smooth),
            ("Snappy", false, WheelAnimationStyle.Snappy),
            ("Smooth", false, WheelAnimationStyle.Smooth),
            ("Bouncy", false, WheelAnimationStyle.Bouncy)
        };

        foreach (var v in variants)
        {
            Motion.Override = v.Control ? false : null;
            var all = new List<double>();
            double frames = 0;
            int runs = 0;
            for (int r = 0; r < 7; r++)
            {
                var d = OneOpen(wheel, slices, v.Style);
                if (r == 0) continue;   // warm-up
                all.AddRange(d);
                frames += d.Count + 1;
                runs++;
            }
            all.Sort();
            rows.Add((v.Name, all.Average(), all[(int)Math.Min(all.Count - 1, all.Count * 0.95)], all.Max(), all.Count(x => x > 25), frames / runs));
        }
        Motion.Override = false;
        wheel.Close();

        foreach (var r in rows)
            report.Add(Severity.Info, "frame-probe", "wheel open",
                $"{r.Name}: {r.Frames:0} frames/open, mean {r.Mean:0.0} ms, p95 {r.P95:0.0} ms, max {r.Max:0.0} ms, {r.Slow} frame(s) over 25 ms");

        // The stagger must not make things worse than the no-motion control by a wide margin.
        var control = rows[0];
        foreach (var r in rows.Skip(1))
            if (r.P95 > control.P95 + 15)
                report.Add(Severity.Warn, "frame-probe", "wheel open", $"{r.Name} p95 ({r.P95:0.0} ms) is more than 15 ms worse than the no-motion control ({control.P95:0.0} ms).");
    }

    private static List<double> OneOpen(RadialWheelWindow wheel, List<WheelSliceItem> slices, WheelAnimationStyle style)
    {
        var stamps = new List<double>();
        var sw = Stopwatch.StartNew();
        EventHandler h = (_, _) => stamps.Add(sw.Elapsed.TotalMilliseconds);
        CompositionTarget.Rendering += h;

        wheel.OpenWheel(800, 500, new[] { @"C:\clips\demo.mp4" }, slices, WheelDesignStyle.NeonOrbit, style, 1.0, true);
        Render.Pump(wheel, 520);
        CompositionTarget.Rendering -= h;

        wheel.CancelAndClose();
        Render.Pump(wheel, 250);

        var d = new List<double>();
        for (int i = 1; i < stamps.Count; i++) d.Add(stamps[i] - stamps[i - 1]);
        return d;
    }
}
