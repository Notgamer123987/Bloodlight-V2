namespace Bloodlight.Search;

/// <summary>
/// High-performance fuzzy matcher featuring:
/// - Exact, prefix, word-boundary, substring, and acronym/abbreviation matching
/// - Multi-token matching
/// - Damerau-Levenshtein edit distance for typo correction ("chorme" -> "Chrome", "notepd" -> "Notepad")
/// - Built-in alias expansion ("vscode" -> "Visual Studio Code", "downlods" -> "Downloads")
/// </summary>
public static class FuzzyMatcher
{
    private static readonly Dictionary<string, string[]> KnownAliases = new(StringComparer.OrdinalIgnoreCase)
    {
        ["vscode"] = ["visual studio code", "code"],
        ["vs"] = ["visual studio"],
        ["cmd"] = ["command prompt"],
        ["ps"] = ["powershell", "windows powershell"],
        ["wt"] = ["windows terminal", "terminal"],
        ["calc"] = ["calculator"],
        ["tm"] = ["task manager"],
        ["taskmgr"] = ["task manager"],
        ["explorer"] = ["file explorer"],
        ["chrome"] = ["google chrome"],
        ["edge"] = ["microsoft edge"],
        ["ff"] = ["firefox", "mozilla firefox"],
        ["np"] = ["notepad"],
        ["npp"] = ["notepad++"],
        ["docs"] = ["documents"],
        ["dl"] = ["downloads"],
        ["pics"] = ["pictures"],
        ["py"] = ["python"],
    };

    public readonly record struct MatchResult(double Score, bool IsTypoCorrection, string? Hint);

    public static MatchResult Score(string queryLower, string candidateName, string? extraAliases = null)
    {
        if (string.IsNullOrWhiteSpace(queryLower))
            return new MatchResult(1.0, false, null);

        var nameLower = candidateName.ToLowerInvariant();

        // 1. Exact match
        if (nameLower == queryLower)
            return new MatchResult(10000, false, null);

        // 2. Alias expansion ("vscode" -> "Visual Studio Code")
        if (KnownAliases.TryGetValue(queryLower, out var aliases))
        {
            foreach (var alias in aliases)
            {
                if (nameLower == alias)
                    return new MatchResult(9400, false, null);
                if (nameLower.Contains(alias, StringComparison.Ordinal))
                    return new MatchResult(8600 - nameLower.Length, false, null);
            }
        }
        if (!string.IsNullOrEmpty(extraAliases))
        {
            var alLower = extraAliases.ToLowerInvariant();
            if (alLower.Contains(queryLower, StringComparison.Ordinal))
                return new MatchResult(8400 - nameLower.Length, false, null);
        }

        // 3. Prefix match
        if (nameLower.StartsWith(queryLower, StringComparison.Ordinal))
            return new MatchResult(8000 - (nameLower.Length - queryLower.Length) * 2.0, false, null);

        // 4. Word-boundary or substring match
        var subIdx = nameLower.IndexOf(queryLower, StringComparison.Ordinal);
        if (subIdx >= 0)
        {
            var boundary = IsWordBoundary(nameLower, subIdx);
            var baseScore = boundary ? 6800.0 : 5200.0;
            return new MatchResult(baseScore - subIdx * 4.0 - nameLower.Length * 1.5, false, null);
        }

        // 5. Acronym match ("vsc" -> "Visual Studio Code")
        var acronym = BuildAcronym(nameLower);
        if (acronym.Length >= 2 && acronym.StartsWith(queryLower, StringComparison.Ordinal))
            return new MatchResult(6200 - acronym.Length * 10.0, false, null);

        // 6. Multi-token match ("vis stud" -> "Visual Studio Code")
        var tokens = queryLower.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (tokens.Length > 1)
        {
            double tokenTotal = 0;
            bool allMatched = true;
            foreach (var tok in tokens)
            {
                var r = ScoreSingleToken(tok, nameLower);
                if (r <= 0)
                {
                    allMatched = false;
                    break;
                }
                tokenTotal += r;
            }
            if (allMatched)
                return new MatchResult(5000 + tokenTotal / tokens.Length, false, null);
        }

        // 7. Typo correction via Damerau-Levenshtein edit distance (supports transpositions like "chorme" -> "chrome")
        if (queryLower.Length >= 3)
        {
            var bestDist = int.MaxValue;
            var bestWord = string.Empty;

            // Compare against whole name (if reasonably close in length)
            if (Math.Abs(nameLower.Length - queryLower.Length) <= 3)
            {
                var d = DamerauLevenshtein(queryLower, nameLower);
                if (d < bestDist) { bestDist = d; bestWord = nameLower; }
            }

            // Compare against individual words inside candidate name
            // Avoid matching tiny generic domain suffixes like "com" / "org" / "net" unless exact
            var words = nameLower.Split([' ', '-', '_', '.', '\\', '/'], StringSplitOptions.RemoveEmptyEntries);
            foreach (var w in words)
            {
                if (w.Length <= 3 && queryLower.Length >= 4 && w is "com" or "org" or "net" or "url" or "exe" or "lnk" or "www")
                    continue;
                if (Math.Abs(w.Length - queryLower.Length) <= 2)
                {
                    var d = DamerauLevenshtein(queryLower, w);
                    if (d < bestDist) { bestDist = d; bestWord = w; }
                }
            }

            // Also check full phrase vs query when multi-word typo ("vissual studio" -> "visual studio")
            if (tokens.Length > 1 && nameLower.Length >= queryLower.Length - 2)
            {
                var prefix = nameLower.Length > queryLower.Length + 2
                    ? nameLower[..Math.Min(nameLower.Length, queryLower.Length + 2)].TrimEnd()
                    : nameLower;
                var d = DamerauLevenshtein(queryLower, prefix);
                if (d < bestDist) { bestDist = d; bestWord = prefix; }
            }

            var maxAllowed = queryLower.Length <= 4 ? 1 : queryLower.Length <= 8 ? 2 : 3;
            if (bestDist <= maxAllowed)
            {
                // Reward matching leading characters strongly ("chom" vs "chrome" shares "cho" prefix)
                int prefixMatch = 0;
                int pLen = Math.Min(queryLower.Length, bestWord.Length);
                while (prefixMatch < pLen && queryLower[prefixMatch] == bestWord[prefixMatch])
                    prefixMatch++;

                // Prefer concise, canonical names (e.g. "Google Chrome" over "Chrome Remote Desktop")
                // and reward matches on the primary/final word ("Chrome" in "Google Chrome").
                bool isLastWord = words.Length > 0 && words[^1] == bestWord;
                double brevityBonus = isLastWord ? 180.0 : 0.0;
                var score = 4800.0 - bestDist * 850.0 + prefixMatch * 160.0 + brevityBonus
                            - Math.Abs(bestWord.Length - queryLower.Length) * 40.0
                            - nameLower.Length * 8.0;
                return new MatchResult(score, true, null);
            }

            // 7b. Prefix-with-typo match against longer words (e.g. "chom" vs "chrom" of "chrome")
            if (queryLower.Length >= 4)
            {
                double bestPrefixScore = 0;
                foreach (var w in words)
                {
                    if (w.Length >= queryLower.Length + 1 && w.Length <= queryLower.Length + 4 && w[0] == queryLower[0])
                    {
                        var wPrefix = w[..Math.Min(w.Length, queryLower.Length + 1)];
                        var d = DamerauLevenshtein(queryLower, wPrefix);
                        if (d <= 1)
                        {
                            bool isLastWord = words.Length > 0 && words[^1] == w;
                            double s = 5600.0 - d * 500.0 + (isLastWord ? 220.0 : 0.0) - nameLower.Length * 8.0;
                            if (s > bestPrefixScore) bestPrefixScore = s;
                        }
                    }
                }
                if (bestPrefixScore > 0)
                    return new MatchResult(bestPrefixScore, true, null);
            }
        }

        // 8. Tight subsequence fuzzy match (only when characters are clustered tightly on a real word boundary)
        if (queryLower.Length >= 3)
        {
            var qi = 0;
            var ni = 0;
            double streak = 0;
            double fuzzy = 0;
            int firstIdx = -1;
            int lastIdx = -1;
            while (qi < queryLower.Length && ni < nameLower.Length)
            {
                if (nameLower[ni] == queryLower[qi])
                {
                    if (firstIdx < 0) firstIdx = ni;
                    lastIdx = ni;
                    fuzzy += 30 + streak * 18 + (IsWordBoundary(nameLower, ni) ? 40 : 0);
                    streak += 1;
                    qi += 1;
                }
                else
                {
                    streak = 0;
                }
                ni += 1;
            }
            if (qi == queryLower.Length && firstIdx >= 0 && IsWordBoundary(nameLower, firstIdx))
            {
                int span = lastIdx - firstIdx + 1;
                if (span <= queryLower.Length + 3)
                    return new MatchResult(1400 + fuzzy - span * 30.0 - nameLower.Length * 2.0, false, null);
            }
        }

        return new MatchResult(0, false, null);
    }

    private static double ScoreSingleToken(string token, string nameLower)
    {
        var idx = nameLower.IndexOf(token, StringComparison.Ordinal);
        if (idx >= 0)
            return IsWordBoundary(nameLower, idx) ? 1200 : 800;

        if (token.Length >= 3)
        {
            var words = nameLower.Split([' ', '-', '_', '.', '\\', '/'], StringSplitOptions.RemoveEmptyEntries);
            foreach (var w in words)
            {
                if (Math.Abs(w.Length - token.Length) <= 2)
                {
                    var d = DamerauLevenshtein(token, w);
                    if (d <= (token.Length <= 4 ? 1 : 2))
                        return 700 - d * 200;
                }
            }
        }
        return 0;
    }

    private static bool IsWordBoundary(string s, int index)
    {
        if (index == 0) return true;
        var prev = s[index - 1];
        return prev is ' ' or '-' or '_' or '.' or '\\' or '/';
    }

    private static string BuildAcronym(string s)
    {
        var chars = new List<char>(8);
        for (int i = 0; i < s.Length; i++)
        {
            if (char.IsLetterOrDigit(s[i]) && IsWordBoundary(s, i))
                chars.Add(s[i]);
        }
        return new string(chars.ToArray());
    }

    public static int DamerauLevenshtein(string a, string b)
    {
        int n = a.Length, m = b.Length;
        if (n == 0) return m;
        if (m == 0) return n;

        var d = new int[n + 1, m + 1];
        for (int i = 0; i <= n; i++) d[i, 0] = i;
        for (int j = 0; j <= m; j++) d[0, j] = j;

        for (int i = 1; i <= n; i++)
        {
            for (int j = 1; j <= m; j++)
            {
                int cost = a[i - 1] == b[j - 1] ? 0 : 1;
                d[i, j] = Math.Min(
                    Math.Min(d[i - 1, j] + 1, d[i, j - 1] + 1),
                    d[i - 1, j - 1] + cost);

                if (i > 1 && j > 1 && a[i - 1] == b[j - 2] && a[i - 2] == b[j - 1])
                    d[i, j] = Math.Min(d[i, j], d[i - 2, j - 2] + cost);
            }
        }
        return d[n, m];
    }
}
