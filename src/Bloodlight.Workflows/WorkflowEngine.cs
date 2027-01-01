using System.Diagnostics;
using System.Text.Json;

namespace Bloodlight.Workflows;

public sealed record WorkflowStep(string Action, string Target, string? Arguments = null);

public sealed record WorkflowDefinition(string Id, string Name, string Description, List<WorkflowStep> Steps);

public sealed class WorkflowEngine
{
    private readonly List<WorkflowDefinition> _workflows = new()
    {
        new("start-coding", "Start Coding", "Open VS Code and a terminal in your workspace",
        [
            new("open", "code", null),
            new("open", "wt.exe", null)
        ]),
        new("morning-brief", "Morning Brief", "Open Task Manager and your browser",
        [
            new("open", "taskmgr.exe", null),
            new("url", "https://github.com", null)
        ])
    };

    public IReadOnlyList<WorkflowDefinition> Workflows => _workflows;

    public void LoadFromDisk(string path)
    {
        try
        {
            if (!File.Exists(path)) return;
            var loaded = JsonSerializer.Deserialize<List<WorkflowDefinition>>(File.ReadAllText(path));
            if (loaded is { Count: > 0 })
            {
                _workflows.Clear();
                _workflows.AddRange(loaded);
            }
        }
        catch { }
    }

    public void SaveToDisk(string path)
    {
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        File.WriteAllText(path, JsonSerializer.Serialize(_workflows, new JsonSerializerOptions { WriteIndented = true }));
    }

    public IReadOnlyList<WorkflowDefinition> Match(string query)
    {
        var q = query.Trim().ToLowerInvariant();
        if (string.IsNullOrEmpty(q)) return _workflows;
        return _workflows.Where(w => w.Name.ToLowerInvariant().Contains(q) || w.Id.ToLowerInvariant().Contains(q)).ToList();
    }

    public (int Succeeded, int Failed) Execute(WorkflowDefinition workflow)
    {
        int ok = 0, fail = 0;
        foreach (var step in workflow.Steps)
        {
            try
            {
                var psi = new ProcessStartInfo(step.Target, step.Arguments ?? "") { UseShellExecute = true };
                Process.Start(psi);
                ok++;
            }
            catch { fail++; }
        }
        return (ok, fail);
    }
}
