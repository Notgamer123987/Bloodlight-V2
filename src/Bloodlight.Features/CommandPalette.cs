using Bloodlight.Core.Models;

namespace Bloodlight.Features;

public sealed record PaletteCommand(
    string Id,
    string Name,
    string Description,
    string Keywords,
    bool RequiresConfirmation = false
);

public static class CommandPalette
{
    public static readonly IReadOnlyList<PaletteCommand> Commands =
    [
        new("lock", "Lock PC", "Lock the current Windows session", "lock screen secure"),
        new("screenshot", "Take Screenshot", "Open Windows Snipping Tool capture", "snip capture screen"),
        new("terminal", "Open Terminal", "Launch Windows Terminal or PowerShell", "wt powershell cmd shell"),
        new("taskmgr", "Open Task Manager", "Monitor running apps and performance", "processes cpu ram"),
        new("ipconfig", "Network Info (ipconfig)", "Show IP configuration in terminal", "ip network dns"),
        new("settings", "Bloodlight Settings", "Customize theme, shortcuts, and features", "preferences config theme"),
        new("windows_settings", "Windows Settings", "Open system settings", "control panel"),
        new("focus", "Start Focus Session (25m)", "Begin a 25-minute Pomodoro timer", "pomodoro timer concentrate"),
        new("empty_bin", "Empty Recycle Bin", "Permanently delete items in Recycle Bin", "trash clean delete", RequiresConfirmation: true),
        new("restart", "Restart PC", "Restart Windows immediately", "reboot power", RequiresConfirmation: true),
        new("shutdown", "Shut Down PC", "Power off this computer", "power off", RequiresConfirmation: true),
    ];

    public static IReadOnlyList<SearchResultItem> Match(string queryAfterPrefix)
    {
        var q = queryAfterPrefix.Trim().ToLowerInvariant();
        var list = new List<SearchResultItem>();
        foreach (var c in Commands)
        {
            double score = 0;
            if (string.IsNullOrEmpty(q)) score = 1000;
            else if (c.Name.ToLowerInvariant().StartsWith(q)) score = 9000;
            else if (c.Name.ToLowerInvariant().Contains(q) || c.Keywords.Contains(q)) score = 7000;

            if (score > 0)
            {
                list.Add(new SearchResultItem(
                    Id: $"cmd:{c.Id}",
                    Kind: ResultKind.Command,
                    Title: c.Name,
                    Subtitle: c.RequiresConfirmation ? $"{c.Description} (confirmation required)" : c.Description,
                    Path: $"command:{c.Id}",
                    Score: score,
                    Section: "Commands",
                    RequiresConfirmation: c.RequiresConfirmation
                ));
            }
        }
        return list.OrderByDescending(x => x.Score).ThenBy(x => x.Title).ToList();
    }
}
