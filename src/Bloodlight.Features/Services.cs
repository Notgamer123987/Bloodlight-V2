using System.Diagnostics;
using System.IO;
using Bloodlight.Core.Models;
using Bloodlight.Infrastructure;

namespace Bloodlight.Features;

public sealed class SystemMonitorService
{
    public sealed record SystemSnapshot(
        int RamPercent,
        double RamUsedGb,
        double RamTotalGb,
        int DiskPercent,
        double DiskFreeGb,
        int ProcessCount,
        int? BatteryPercent,
        bool? IsCharging
    );

    public SystemSnapshot Capture()
    {
        var mem = new NativeMethods.MEMORYSTATUSEX { dwLength = (uint)System.Runtime.InteropServices.Marshal.SizeOf<NativeMethods.MEMORYSTATUSEX>() };
        NativeMethods.GlobalMemoryStatusEx(ref mem);
        double totalGb = mem.ullTotalPhys / 1_073_741_824.0;
        double usedGb = (mem.ullTotalPhys - mem.ullAvailPhys) / 1_073_741_824.0;

        int diskPct = 0;
        double diskFreeGb = 0;
        try
        {
            var drive = new DriveInfo("C");
            if (drive.IsReady && drive.TotalSize > 0)
            {
                diskFreeGb = drive.AvailableFreeSpace / 1_073_741_824.0;
                diskPct = (int)Math.Round((drive.TotalSize - drive.AvailableFreeSpace) / (double)drive.TotalSize * 100.0);
            }
        }
        catch { }

        int? batPct = null;
        bool? charging = null;
        try
        {
            var ps = System.Windows.Forms.SystemInformation.PowerStatus;
            if (ps.BatteryChargeStatus != System.Windows.Forms.BatteryChargeStatus.NoSystemBattery)
            {
                batPct = (int)Math.Round(ps.BatteryLifePercent * 100);
                charging = ps.PowerLineStatus == System.Windows.Forms.PowerLineStatus.Online;
            }
        }
        catch { }

        return new SystemSnapshot((int)mem.dwMemoryLoad, usedGb, totalGb, diskPct, diskFreeGb, Process.GetProcesses().Length, batPct, charging);
    }

    public IReadOnlyList<SearchResultItem> TopMemoryProcesses(int count = 5)
    {
        var list = new List<(string Name, long Bytes, int Pid)>();
        foreach (var p in Process.GetProcesses())
        {
            try { list.Add((p.ProcessName, p.WorkingSet64, p.Id)); }
            catch { }
            finally { p.Dispose(); }
        }
        return list
            .OrderByDescending(x => x.Bytes)
            .Take(count)
            .Select(x => new SearchResultItem(
                $"proc:{x.Pid}",
                ResultKind.SystemStat,
                $"{x.Name} — {x.Bytes / 1_048_576.0:0} MB",
                $"PID {x.Pid} • Enter opens Task Manager",
                "taskmgr.exe",
                8500,
                "System"))
            .ToList();
    }
}

public sealed record ClipboardEntry(string Text, DateTime Timestamp, bool Pinned = false);

public sealed class ClipboardHistoryService
{
    private readonly List<ClipboardEntry> _items = new();
    private string _last = string.Empty;

    public IReadOnlyList<ClipboardEntry> Items => _items;

    public void Record(string text, int maxItems = 100)
    {
        var clean = text.Trim();
        if (string.IsNullOrEmpty(clean) || clean.Length > 4096 || clean == _last) return;
        _last = clean;
        _items.RemoveAll(x => x.Text == clean && !x.Pinned);
        _items.Insert(0, new ClipboardEntry(clean, DateTime.Now));
        while (_items.Count > maxItems)
        {
            var idx = _items.FindLastIndex(x => !x.Pinned);
            if (idx < 0) break;
            _items.RemoveAt(idx);
        }
    }

    public IReadOnlyList<SearchResultItem> Search(string filter)
    {
        var f = filter.Trim().ToLowerInvariant();
        return _items
            .Where(x => string.IsNullOrEmpty(f) || x.Text.ToLowerInvariant().Contains(f))
            .OrderByDescending(x => x.Pinned)
            .ThenByDescending(x => x.Timestamp)
            .Take(10)
            .Select((x, i) => new SearchResultItem(
                $"clip:{i}",
                ResultKind.Clipboard,
                x.Text.Replace('\r', ' ').Replace('\n', ' '),
                $"Copied {x.Timestamp:HH:mm:ss} — Enter copies",
                x.Text,
                9400 - i,
                "Clipboard",
                CopyValue: x.Text))
            .ToList();
    }
}

public static class EmojiCatalog
{
    private static readonly (string Name, string Glyph)[] All =
    [
        ("rocket", "🚀"), ("fire", "🔥"), ("star", "⭐"), ("heart", "❤️"), ("check", "✅"),
        ("sparkles", "✨"), ("thumbs up", "👍"), ("party", "🎉"), ("brain", "🧠"), ("bolt", "⚡"),
        ("coffee", "☕"), ("code", "💻"), ("bug", "🐛"), ("lock", "🔒"), ("key", "🔑"),
        ("folder", "📁"), ("file", "📄"), ("search", "🔍"), ("warning", "⚠️"), ("smile", "😊"),
        ("laugh", "😂"), ("eyes", "👀"), ("100", "💯"), ("clock", "⏰"), ("moon", "🌙"),
    ];

    public static IReadOnlyList<SearchResultItem> Search(string query)
    {
        var q = query.Trim().ToLowerInvariant();
        return All
            .Where(e => string.IsNullOrEmpty(q) || e.Name.Contains(q))
            .Take(8)
            .Select(e => new SearchResultItem($"emoji:{e.Name}", ResultKind.Emoji, $"{e.Glyph}  {e.Name}", "Emoji — Enter copies", e.Glyph, 9300, "Emoji", CopyValue: e.Glyph))
            .ToList();
    }
}

public sealed class FocusTimerService
{
    public DateTime? EndsAtUtc { get; private set; }
    public bool IsRunning => EndsAtUtc.HasValue && EndsAtUtc.Value > DateTime.UtcNow;
    public TimeSpan Remaining => EndsAtUtc.HasValue ? TimeSpan.FromSeconds(Math.Max(0, (EndsAtUtc.Value - DateTime.UtcNow).TotalSeconds)) : TimeSpan.Zero;
    public int CompletedSessions { get; private set; }

    public void Start(int minutes = 25) => EndsAtUtc = DateTime.UtcNow.AddMinutes(Math.Clamp(minutes, 1, 180));
    public void Stop() => EndsAtUtc = null;

    public bool CheckCompleted()
    {
        if (EndsAtUtc.HasValue && DateTime.UtcNow >= EndsAtUtc.Value)
        {
            EndsAtUtc = null;
            CompletedSessions++;
            return true;
        }
        return false;
    }
}
