using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace Bloodlight.AI;

public enum LocalIntentKind { None, TopRamProcesses, LargestFiles, RecentPdfs, StartFocus, LockPc, OpenTaskManager }

public sealed record ParsedIntent(LocalIntentKind Kind, string Summary, string? DriveLetter = null, int Minutes = 25);

/// <summary>
/// Offline natural-language intent parser + optional OpenAI-compatible HTTP client.
/// Bloodlight works completely without any AI API key.
/// </summary>
public sealed class NaturalLanguageEngine
{
    public static ParsedIntent ParseOffline(string query)
    {
        var q = query.Trim().ToLowerInvariant();
        if (string.IsNullOrEmpty(q) || q.Length < 5)
            return new(LocalIntentKind.None, "");

        if ((q.Contains("ram") || q.Contains("memory")) && (q.Contains("most") || q.Contains("top") || q.Contains("using") || q.Contains("consuming")))
            return new(LocalIntentKind.TopRamProcesses, "Show applications consuming the most RAM");

        if (q.Contains("largest") && q.Contains("file"))
        {
            string? drive = q.Contains(" d ") || q.Contains("d drive") ? "D" : q.Contains("c drive") ? "C" : null;
            return new(LocalIntentKind.LargestFiles, $"Find largest files on {(drive ?? "user folders")}", drive);
        }

        if (q.Contains("recent") && q.Contains("pdf"))
            return new(LocalIntentKind.RecentPdfs, "Find recently modified PDFs");

        if (q.Contains("focus") || q.Contains("pomodoro"))
            return new(LocalIntentKind.StartFocus, "Start a 25-minute Focus session");

        if (q.Contains("lock") && (q.Contains("pc") || q.Contains("screen") || q.Contains("computer")))
            return new(LocalIntentKind.LockPc, "Lock this Windows PC");

        if (q.Contains("task manager") || (q.Contains("open") && q.Contains("processes")))
            return new(LocalIntentKind.OpenTaskManager, "Open Windows Task Manager");

        return new(LocalIntentKind.None, "");
    }

    public static async Task<string?> AskOpenAiCompatibleAsync(
        string baseUrl, string model, string apiKey, string prompt, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(apiKey) || string.IsNullOrWhiteSpace(baseUrl))
            return null;

        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(12) };
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);

        var body = JsonSerializer.Serialize(new
        {
            model,
            messages = new[]
            {
                new { role = "system", content = "You are Bloodlight, a concise Windows launcher assistant. Answer in 1-2 sentences." },
                new { role = "user", content = prompt }
            },
            max_tokens = 180
        });

        using var content = new StringContent(body, Encoding.UTF8, "application/json");
        var url = $"{baseUrl.TrimEnd('/')}/chat/completions";
        using var resp = await http.PostAsync(url, content, ct).ConfigureAwait(false);
        if (!resp.IsSuccessStatusCode) return null;

        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false));
        return doc.RootElement
            .GetProperty("choices")[0]
            .GetProperty("message")
            .GetProperty("content")
            .GetString();
    }
}
