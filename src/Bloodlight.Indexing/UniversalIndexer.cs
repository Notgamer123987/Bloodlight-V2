using System.Diagnostics;
using System.Text.Json;
using Bloodlight.Core.Models;
using Bloodlight.Settings;

namespace Bloodlight.Indexing;

/// <summary>
/// Discovers installed apps (Start Menu, Desktop, built-ins), files/folders across common directories,
/// recent files, browser bookmarks (Chrome/Edge/Brave), and running desktop applications.
/// </summary>
public sealed class UniversalIndexer
{
    private static readonly HashSet<string> ImageExts = new(StringComparer.OrdinalIgnoreCase) { ".png", ".jpg", ".jpeg", ".gif", ".bmp", ".webp", ".svg", ".ico" };
    private static readonly HashSet<string> VideoExts = new(StringComparer.OrdinalIgnoreCase) { ".mp4", ".mkv", ".avi", ".mov", ".wmv", ".webm" };
    private static readonly HashSet<string> AudioExts = new(StringComparer.OrdinalIgnoreCase) { ".mp3", ".wav", ".flac", ".m4a", ".ogg", ".aac" };
    private static readonly HashSet<string> CodeExts = new(StringComparer.OrdinalIgnoreCase) { ".cs", ".swift", ".blood", ".py", ".js", ".ts", ".rs", ".go", ".cpp", ".c", ".h", ".java", ".kt", ".json", ".xml", ".yaml", ".yml", ".toml", ".sql", ".ps1", ".sh" };
    private static readonly HashSet<string> DocExts = new(StringComparer.OrdinalIgnoreCase) { ".pdf", ".doc", ".docx", ".xls", ".xlsx", ".ppt", ".pptx", ".txt", ".md", ".rtf", ".csv" };

    public List<IndexEntry> BuildIndex(AppSettings settings, CancellationToken ct = default)
    {
        var results = new List<IndexEntry>(2048);
        var seenApps = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var excluded = new HashSet<string>(settings.ExcludedFolders, StringComparer.OrdinalIgnoreCase);

        if (settings.SearchApps)
        {
            IndexApps(seenApps, results, ct);
        }
        if (settings.SearchBookmarks)
        {
            IndexChromiumBookmarks(results, ct);
        }
        if (settings.SearchFiles || settings.SearchFolders)
        {
            IndexUserFiles(settings, excluded, results, ct);
        }
        if (settings.SearchRunningApps)
        {
            IndexRunningApps(results);
        }

        return results;
    }

    private static void IndexApps(HashSet<string> seen, List<IndexEntry> outList, CancellationToken ct)
    {
        var roots = new[]
        {
            Environment.GetFolderPath(Environment.SpecialFolder.Programs),
            Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms),
            Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
        };

        foreach (var root in roots)
        {
            if (string.IsNullOrEmpty(root) || !Directory.Exists(root)) continue;
            WalkApps(root, 0, 3, seen, outList, ct);
        }

        // Built-in Windows apps (always searchable)
        AddBuiltin("Notepad", "notepad.exe", "np", seen, outList);
        AddBuiltin("Calculator", "calc.exe", "calc", seen, outList);
        AddBuiltin("Task Manager", "taskmgr.exe", "tm taskmgr", seen, outList);
        AddBuiltin("File Explorer", "explorer.exe", "explorer", seen, outList);
        AddBuiltin("Settings", "ms-settings:", "settings", seen, outList);
        AddBuiltin("Command Prompt", "cmd.exe", "cmd", seen, outList);
        AddBuiltin("PowerShell", "powershell.exe", "ps", seen, outList);
        AddBuiltin("Control Panel", "control.exe", "control", seen, outList);
    }

    private static void AddBuiltin(string name, string path, string aliases, HashSet<string> seen, List<IndexEntry> outList)
    {
        if (!seen.Add(name)) return;
        outList.Add(new IndexEntry($"app:{name.ToLowerInvariant()}", ResultKind.Application, name, path, "Application", aliases));
    }

    private static void WalkApps(string dir, int depth, int maxDepth, HashSet<string> seen, List<IndexEntry> outList, CancellationToken ct)
    {
        if (depth > maxDepth || outList.Count > 2500) return;
        ct.ThrowIfCancellationRequested();
        IEnumerable<string> files;
        try { files = Directory.EnumerateFiles(dir); }
        catch { return; }

        foreach (var f in files)
        {
            var ext = Path.GetExtension(f);
            if (!ext.Equals(".lnk", StringComparison.OrdinalIgnoreCase)
                && !ext.Equals(".exe", StringComparison.OrdinalIgnoreCase)
                && !ext.Equals(".appref-ms", StringComparison.OrdinalIgnoreCase)
                && !ext.Equals(".url", StringComparison.OrdinalIgnoreCase))
                continue;

            var name = Path.GetFileNameWithoutExtension(f);
            if (string.IsNullOrWhiteSpace(name) || name.Contains("uninstall", StringComparison.OrdinalIgnoreCase))
                continue;
            if (!seen.Add(name)) continue;

            outList.Add(new IndexEntry($"app:{f.ToLowerInvariant()}", ResultKind.Application, name, f));
        }

        IEnumerable<string> dirs;
        try { dirs = Directory.EnumerateDirectories(dir); }
        catch { return; }

        foreach (var d in dirs)
        {
            WalkApps(d, depth + 1, maxDepth, seen, outList, ct);
        }
    }

    private static void IndexUserFiles(AppSettings settings, HashSet<string> excluded, List<IndexEntry> outList, CancellationToken ct)
    {
        var roots = new List<string>();
        if (settings.IndexedFolders.Count > 0)
        {
            roots.AddRange(settings.IndexedFolders);
        }
        else
        {
            roots.Add(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory));
            roots.Add(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments));
            roots.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"));
            roots.Add(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures));
            roots.Add(Environment.GetFolderPath(Environment.SpecialFolder.MyMusic));
            roots.Add(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos));
        }

        int cap = Math.Clamp(settings.MaxIndexedFiles, 1000, 100000);
        int added = 0;

        foreach (var root in roots.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root)) continue;
            WalkFiles(root, 0, 4, cap, ref added, settings, excluded, outList, ct);
            if (added >= cap) break;
        }
    }

    private static void WalkFiles(
        string dir, int depth, int maxDepth, int cap, ref int added,
        AppSettings settings, HashSet<string> excluded, List<IndexEntry> outList, CancellationToken ct)
    {
        if (depth > maxDepth || added >= cap) return;
        ct.ThrowIfCancellationRequested();

        IEnumerable<string> dirs;
        try { dirs = Directory.EnumerateDirectories(dir); }
        catch { return; }

        foreach (var d in dirs)
        {
            if (added >= cap) return;
            var name = Path.GetFileName(d);
            if (string.IsNullOrEmpty(name) || excluded.Contains(name)) continue;

            if (settings.SearchFolders)
            {
                outList.Add(new IndexEntry($"dir:{d.ToLowerInvariant()}", ResultKind.Folder, name, d));
                added++;
            }
            WalkFiles(d, depth + 1, maxDepth, cap, ref added, settings, excluded, outList, ct);
        }

        if (!settings.SearchFiles) return;
        IEnumerable<string> files;
        try { files = Directory.EnumerateFiles(dir); }
        catch { return; }

        foreach (var f in files)
        {
            if (added >= cap) return;
            var name = Path.GetFileName(f);
            if (string.IsNullOrEmpty(name)) continue;
            var ext = Path.GetExtension(f);
            var kind = ClassifyFile(ext);
            long size = 0;
            long mtime = 0;
            try
            {
                var fi = new FileInfo(f);
                size = fi.Length;
                mtime = fi.LastWriteTimeUtc.Ticks;
            }
            catch { }

            outList.Add(new IndexEntry($"file:{f.ToLowerInvariant()}", kind, name, f, SizeBytes: size, LastModifiedUtcTicks: mtime));
            added++;
        }
    }

    private static ResultKind ClassifyFile(string ext)
    {
        if (ImageExts.Contains(ext)) return ResultKind.Image;
        if (VideoExts.Contains(ext)) return ResultKind.Video;
        if (AudioExts.Contains(ext)) return ResultKind.Audio;
        if (CodeExts.Contains(ext)) return ResultKind.Code;
        if (DocExts.Contains(ext)) return ResultKind.Document;
        return ResultKind.File;
    }

    private static void IndexChromiumBookmarks(List<IndexEntry> outList, CancellationToken ct)
    {
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var files = new[]
        {
            Path.Combine(local, @"Google\Chrome\User Data\Default\Bookmarks"),
            Path.Combine(local, @"Microsoft\Edge\User Data\Default\Bookmarks"),
            Path.Combine(local, @"BraveSoftware\Brave-Browser\User Data\Default\Bookmarks"),
        };

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var bm in files)
        {
            if (!File.Exists(bm)) continue;
            ct.ThrowIfCancellationRequested();
            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(bm));
                if (doc.RootElement.TryGetProperty("roots", out var roots))
                {
                    foreach (var prop in roots.EnumerateObject())
                        WalkBookmarkNode(prop.Value, seen, outList);
                }
            }
            catch { }
        }
    }

    private static void WalkBookmarkNode(JsonElement node, HashSet<string> seen, List<IndexEntry> outList)
    {
        if (node.ValueKind != JsonValueKind.Object) return;
        if (node.TryGetProperty("type", out var t) && t.GetString() == "url")
        {
            var name = node.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "";
            var url = node.TryGetProperty("url", out var u) ? u.GetString() ?? "" : "";
            if (!string.IsNullOrWhiteSpace(name) && !string.IsNullOrWhiteSpace(url) && seen.Add(url))
            {
                outList.Add(new IndexEntry($"bm:{url}", ResultKind.Bookmark, name, url, $"Bookmark — {url}"));
            }
        }
        if (node.TryGetProperty("children", out var children) && children.ValueKind == JsonValueKind.Array)
        {
            foreach (var c in children.EnumerateArray())
                WalkBookmarkNode(c, seen, outList);
        }
    }

    private static void IndexRunningApps(List<IndexEntry> outList)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var p in Process.GetProcesses())
        {
            try
            {
                if (string.IsNullOrWhiteSpace(p.MainWindowTitle)) continue;
                if (!seen.Add(p.ProcessName)) continue;
                var title = $"{p.ProcessName} — {p.MainWindowTitle}";
                outList.Add(new IndexEntry($"run:{p.Id}", ResultKind.RunningApp, p.ProcessName, $"window:{p.Id}", $"Running — {p.MainWindowTitle}"));
            }
            catch { }
            finally { p.Dispose(); }
        }
    }
}
