using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace SliceRing.UiSnapshots;

public enum Severity { Info = 0, Warn = 1, Error = 2 }

public sealed record Finding(Severity Severity, string Check, string Where, string Message);

/// <summary>Collects findings and snapshot paths, and writes report.md.</summary>
public sealed class Report
{
    private readonly List<Finding> _findings = new();
    private readonly List<string> _snapshots = new();
    private readonly HashSet<string> _checksRun = new(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyList<Finding> Findings => _findings;
    public int SnapshotCount => _snapshots.Count;

    public void Add(Severity severity, string check, string where, string message) =>
        _findings.Add(new Finding(severity, check, where, message));

    public void Ran(string check) => _checksRun.Add(check);

    public void AddSnapshot(string relativePath) => _snapshots.Add(relativePath);

    public int Count(Severity s) => _findings.Count(f => f.Severity == s);

    public void Write(string dir, string commandLine)
    {
        var sb = new StringBuilder();
        sb.AppendLine("# SliceRing UI quality report");
        sb.AppendLine();
        sb.AppendLine($"Generated {DateTime.Now:yyyy-MM-dd HH:mm:ss}  ");
        sb.AppendLine($"Command: `{commandLine}`");
        sb.AppendLine();
        sb.AppendLine($"**{Count(Severity.Error)} error(s), {Count(Severity.Warn)} warning(s), {Count(Severity.Info)} note(s)** · {_snapshots.Count} snapshot(s)");
        sb.AppendLine();
        sb.AppendLine("Checks run: " + string.Join(", ", _checksRun.OrderBy(x => x)));
        sb.AppendLine();

        foreach (var sev in new[] { Severity.Error, Severity.Warn, Severity.Info })
        {
            var group = _findings.Where(f => f.Severity == sev).ToList();
            if (group.Count == 0) continue;
            sb.AppendLine($"## {sev}s ({group.Count})");
            sb.AppendLine();
            foreach (var byCheck in group.GroupBy(f => f.Check).OrderBy(g => g.Key))
            {
                sb.AppendLine($"### {byCheck.Key}");
                foreach (var f in byCheck)
                    sb.AppendLine($"- `{f.Where}` — {f.Message}");
                sb.AppendLine();
            }
        }

        if (_snapshots.Count > 0)
        {
            sb.AppendLine("## Snapshots");
            sb.AppendLine();
            foreach (var s in _snapshots.OrderBy(x => x))
                sb.AppendLine($"- {s}");
        }

        File.WriteAllText(System.IO.Path.Combine(dir, "report.md"), sb.ToString());
    }
}
