using Bloodlight.Core.Models;

namespace Bloodlight.Search;

/// <summary>
/// Fast, thread-safe, cancellable universal search engine with LRU-style result caching.
/// </summary>
public sealed class SearchEngine
{
    private readonly Lock _cacheLock = new();
    private readonly Dictionary<string, IReadOnlyList<SearchResultItem>> _cache = new(StringComparer.OrdinalIgnoreCase);
    private int _maxCacheEntries = 128;

    public void ConfigureCache(int maxEntries)
    {
        lock (_cacheLock)
        {
            _maxCacheEntries = Math.Clamp(maxEntries, 16, 512);
            _cache.Clear();
        }
    }

    public void ClearCache()
    {
        lock (_cacheLock) _cache.Clear();
    }

    public IReadOnlyList<SearchResultItem> Search(
        string rawQuery,
        IReadOnlyList<IndexEntry> entries,
        int maxResults = 8,
        bool spellCorrection = true,
        IReadOnlyCollection<string>? favourites = null,
        CancellationToken ct = default)
    {
        var query = rawQuery.Trim();
        if (string.IsNullOrEmpty(query))
            return Array.Empty<SearchResultItem>();

        var cacheKey = $"{maxResults}|{spellCorrection}|{query}";
        lock (_cacheLock)
        {
            if (_cache.TryGetValue(cacheKey, out var hit))
                return hit;
        }

        var ql = query.ToLowerInvariant();
        var favSet = favourites is null ? null : new HashSet<string>(favourites, StringComparer.OrdinalIgnoreCase);
        var scored = new List<SearchResultItem>(64);

        for (int i = 0; i < entries.Count; i++)
        {
            if ((i & 511) == 0) ct.ThrowIfCancellationRequested();

            var entry = entries[i];
            var match = FuzzyMatcher.Score(ql, entry.Name, entry.Aliases);
            if (match.Score <= 0) continue;
            if (match.IsTypoCorrection && !spellCorrection) continue;

            var kindBoost = entry.Kind switch
            {
                ResultKind.Application => 450,
                ResultKind.RunningApp => 420,
                ResultKind.Command => 350,
                ResultKind.Folder => 180,
                ResultKind.Bookmark => 140,
                _ => 0
            };

            var favBoost = (favSet?.Contains(entry.Path) == true) ? 600 : 0;
            var freqBoost = Math.Min(300, entry.LaunchCount * 25);
            var total = match.Score + kindBoost + favBoost + freqBoost;

            scored.Add(new SearchResultItem(
                Id: entry.Id,
                Kind: entry.Kind,
                Title: entry.Name,
                Subtitle: entry.Description ?? BuildCompactSubtitle(entry),
                Path: entry.Path,
                Score: total,
                Section: SectionFor(entry.Kind),
                CorrectionHint: match.IsTypoCorrection ? match.Hint : null
            ));
        }

        scored.Sort((a, b) =>
        {
            var cmp = b.Score.CompareTo(a.Score);
            return cmp != 0 ? cmp : string.Compare(a.Title, b.Title, StringComparison.OrdinalIgnoreCase);
        });

        var result = scored.Count > maxResults ? scored.GetRange(0, maxResults) : scored;
        lock (_cacheLock)
        {
            if (_cache.Count >= _maxCacheEntries) _cache.Clear();
            _cache[cacheKey] = result;
        }
        return result;
    }

    public static string SectionFor(ResultKind kind) => kind switch
    {
        ResultKind.Application or ResultKind.RunningApp => "Applications",
        ResultKind.Folder => "Folders",
        ResultKind.Document or ResultKind.File or ResultKind.Code => "Documents",
        ResultKind.Image => "Images",
        ResultKind.Video => "Videos",
        ResultKind.Audio => "Audio",
        ResultKind.Bookmark => "Bookmarks",
        ResultKind.Calculator or ResultKind.UnitConversion => "Calculator",
        ResultKind.Command => "Commands",
        ResultKind.Web => "Web Search",
        ResultKind.Clipboard => "Clipboard",
        ResultKind.Snippet => "Snippets",
        ResultKind.Note => "Notes",
        ResultKind.Emoji => "Emoji",
        ResultKind.DevTool => "Developer Tools",
        ResultKind.Workflow => "Workflows",
        ResultKind.SshRdp => "SSH / RDP",
        ResultKind.Device => "Devices",
        ResultKind.Focus => "Focus Mode",
        ResultKind.Translate => "Translate",
        ResultKind.SystemStat => "System",
        ResultKind.AIAction => "AI Assistant",
        _ => "Results"
    };

    private static string BuildCompactSubtitle(IndexEntry entry)
    {
        if (entry.Kind == ResultKind.Application)
        {
            var dir = Path.GetFileName(Path.GetDirectoryName(entry.Path));
            return string.IsNullOrEmpty(dir) || dir.Equals("Programs", StringComparison.OrdinalIgnoreCase)
                ? "Application"
                : $"Application — {dir}";
        }
        if (entry.Kind == ResultKind.Bookmark)
            return $"Bookmark — {entry.Path}";

        var parent = Path.GetFileName(Path.GetDirectoryName(entry.Path));
        var label = entry.Kind.ToString();
        return string.IsNullOrEmpty(parent) ? label : $"{label} — {parent}";
    }
}
