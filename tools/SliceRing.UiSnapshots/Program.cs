using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;

namespace SliceRing.UiSnapshots;

public sealed class Options
{
    public string? Out { get; private set; }
    public Severity FailOn { get; private set; } = Severity.Error;
    public double[] Dpi { get; private set; } = { 1.0, 1.25, 1.5, 2.0 };
    public bool NoSnapshots { get; private set; }
    public bool Probe { get; private set; }
    public bool Help { get; private set; }

    public static Options Parse(string[] args)
    {
        var o = new Options();
        for (int i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--out": o.Out = args[++i]; break;
                case "--fail-on":
                    o.FailOn = args[++i].Equals("warn", StringComparison.OrdinalIgnoreCase) ? Severity.Warn : Severity.Error;
                    break;
                case "--dpi":
                    o.Dpi = args[++i].Split(',', StringSplitOptions.RemoveEmptyEntries)
                        .Select(x => double.Parse(x, CultureInfo.InvariantCulture)).ToArray();
                    break;
                case "--no-snapshots": o.NoSnapshots = true; break;
                case "--probe": o.Probe = true; break;
                case "-h":
                case "--help": o.Help = true; break;
                default: throw new ArgumentException("Unknown option: " + args[i]);
            }
        }
        return o;
    }
}

public static class Program
{
    private const string Usage = @"SliceRing UI snapshots + quality checks

Usage: dotnet run --project tools/SliceRing.UiSnapshots -c Release -- [options]

  --out <dir>        Output folder (default: artifacts/ui-snapshots/<timestamp> in the repo root)
  --fail-on <level>  error (default) or warn: the lowest severity that makes the exit code 1
  --dpi <list>       Scales for the default-size dashboard pages, e.g. 1,1.25,1.5,2 (default)
  --no-snapshots     Run the checks without writing PNGs
  --probe            Also measure wheel-open frame timing (shows the wheel on screen for a few seconds)
  -h, --help

Exit code: 0 = clean, 1 = findings at/above --fail-on, 2 = the tool itself failed.";

    [STAThread]
    public static int Main(string[] args)
    {
        Options opt;
        try { opt = Options.Parse(args); }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex.Message);
            Console.Error.WriteLine(Usage);
            return 2;
        }
        if (opt.Help)
        {
            Console.WriteLine(Usage);
            return 0;
        }

        try
        {
            var env = Env.Create();
            string outDir = opt.Out != null
                ? Path.GetFullPath(opt.Out, Directory.GetCurrentDirectory())
                : Path.Combine(env.RepoRoot, "artifacts", "ui-snapshots", DateTime.Now.ToString("yyyyMMdd-HHmmss"));
            Directory.CreateDirectory(outDir);

            // Same resource dictionaries App.xaml merges at runtime (the real App object can't be used: it owns the tray and hooks).
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            foreach (var name in new[] { "Tokens", "Controls" })
                app.Resources.MergedDictionaries.Add(new ResourceDictionary
                {
                    Source = new Uri($"pack://application:,,,/SliceRing;component/Themes/{name}.xaml")
                });

            var report = new Report();

            Console.WriteLine("Self-test (do the checks still catch what they should?)...");
            report.Ran("self-test");
            var selfTestFailures = SelfTest.Run();
            foreach (var f in selfTestFailures)
                report.Add(Severity.Error, "self-test", "tool", f);
            if (selfTestFailures.Count == 0)
                report.Add(Severity.Info, "self-test", "tool", "all checks caught their deliberate violations and left the clean control alone.");

            Console.WriteLine("Static checks (source scan, wheel palettes)...");
            StaticChecks.Sources(env, report);
            StaticChecks.WheelPalettes(report);

            Console.WriteLine("Rendering windows and running UI checks...");
            try
            {
                new Scenarios(env, opt, report, outDir).RunAll();
            }
            catch (Exception ex)
            {
                report.Add(Severity.Error, "tool", "scenarios", "A scenario threw: " + ex);
            }

            if (opt.Probe)
            {
                Console.WriteLine("Frame-timing probe (the wheel will be visible briefly)...");
                try { Probe.Run(env, report); }
                catch (Exception ex) { report.Add(Severity.Warn, "frame-probe", "probe", "Probe failed: " + ex.Message); }
            }

            report.Write(outDir, "SliceRing.UiSnapshots " + string.Join(' ', args));

            Console.WriteLine();
            Console.WriteLine($"{report.Count(Severity.Error)} error(s), {report.Count(Severity.Warn)} warning(s), {report.Count(Severity.Info)} note(s); {report.SnapshotCount} snapshot(s).");
            Console.WriteLine("Report: " + Path.Combine(outDir, "report.md"));

            foreach (var f in report.Findings.Where(f => f.Severity >= Severity.Warn).OrderByDescending(f => f.Severity).Take(25))
                Console.WriteLine($"  [{f.Severity}] {f.Check}: {f.Where} — {f.Message}");
            int more = report.Findings.Count(f => f.Severity >= Severity.Warn) - 25;
            if (more > 0) Console.WriteLine($"  ... and {more} more (see report.md)");

            return report.Findings.Any(f => f.Severity >= opt.FailOn) ? 1 : 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("UI snapshot tool failed: " + ex);
            return 2;
        }
    }
}
