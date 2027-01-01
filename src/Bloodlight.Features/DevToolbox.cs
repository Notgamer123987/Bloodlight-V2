using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Bloodlight.Core.Models;

namespace Bloodlight.Features;

/// <summary>
/// Developer Toolbox utilities triggered directly from Spotlight:
/// uuid, ts, b64:text, unb64:text, url:text, unurl:text, sha256:text, sha512:text,
/// json:{...}, ts:1700000000, port:8080, gh:query, color:#0A84FF, len:text
/// </summary>
public static class DevToolbox
{
    public static IReadOnlyList<SearchResultItem> Evaluate(string input)
    {
        var s = input.Trim();
        var lower = s.ToLowerInvariant();
        var list = new List<SearchResultItem>();

        if (lower is "uuid" or "guid")
        {
            var val = Guid.NewGuid().ToString();
            list.Add(Tool("UUID v4", val, "Enter copies new UUID"));
        }
        else if (lower is "ts" or "timestamp" or "now")
        {
            var val = DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString();
            list.Add(Tool("Unix Timestamp (UTC)", val, $"{DateTimeOffset.UtcNow:yyyy-MM-dd HH:mm:ss} UTC — Enter copies"));
        }
        else if (lower.StartsWith("b64:"))
        {
            var raw = s[4..];
            var enc = Convert.ToBase64String(Encoding.UTF8.GetBytes(raw));
            list.Add(Tool(enc, enc, "Base64 encoded — Enter copies"));
        }
        else if (lower.StartsWith("unb64:"))
        {
            try
            {
                var dec = Encoding.UTF8.GetString(Convert.FromBase64String(s[6..].Trim()));
                list.Add(Tool(dec, dec, "Base64 decoded — Enter copies"));
            }
            catch { list.Add(Tool("Invalid Base64", "", "Could not decode input")); }
        }
        else if (lower.StartsWith("url:"))
        {
            var enc = Uri.EscapeDataString(s[4..]);
            list.Add(Tool(enc, enc, "URL encoded — Enter copies"));
        }
        else if (lower.StartsWith("unurl:"))
        {
            var dec = Uri.UnescapeDataString(s[6..]);
            list.Add(Tool(dec, dec, "URL decoded — Enter copies"));
        }
        else if (lower.StartsWith("sha256:"))
        {
            var hash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(s[7..])));
            list.Add(Tool(hash, hash, "SHA-256 digest — Enter copies"));
        }
        else if (lower.StartsWith("sha512:"))
        {
            var hash = Convert.ToHexStringLower(SHA512.HashData(Encoding.UTF8.GetBytes(s[7..])));
            list.Add(Tool(hash[..36] + "…", hash, "SHA-512 digest — Enter copies full hash"));
        }
        else if (lower.StartsWith("json:"))
        {
            try
            {
                using var doc = JsonDocument.Parse(s[5..]);
                var pretty = JsonSerializer.Serialize(doc, new JsonSerializerOptions { WriteIndented = true });
                list.Add(Tool("Formatted JSON (Enter copies)", pretty, $"{pretty.Split('\n').Length} lines"));
            }
            catch (Exception ex) { list.Add(Tool("Invalid JSON", "", ex.Message)); }
        }
        else if (lower.StartsWith("ts:") && long.TryParse(s[3..].Trim(), out var epoch))
        {
            try
            {
                var dt = epoch > 10_000_000_000
                    ? DateTimeOffset.FromUnixTimeMilliseconds(epoch)
                    : DateTimeOffset.FromUnixTimeSeconds(epoch);
                var fmt = dt.ToString("yyyy-MM-dd HH:mm:ss 'UTC'");
                list.Add(Tool(fmt, fmt, "Converted timestamp — Enter copies"));
            }
            catch { }
        }
        else if (lower.StartsWith("port:") && int.TryParse(s[5..].Trim(), out var port) && port is > 0 and <= 65535)
        {
            bool open = IsPortOpen("127.0.0.1", port);
            list.Add(Tool(
                $"localhost:{port} — {(open ? "OPEN (listening)" : "Closed")}",
                $"http://localhost:{port}",
                open ? "Enter opens http://localhost:" + port : "No service listening on 127.0.0.1"));
        }
        else if (lower.StartsWith("gh:"))
        {
            var q = Uri.EscapeDataString(s[3..].Trim());
            var url = $"https://github.com/search?q={q}";
            list.Add(new SearchResultItem($"dev:gh:{q}", ResultKind.Web, $"Search GitHub for \"{s[3..].Trim()}\"", url, url, 9600, "Web Search"));
        }
        else if (lower.StartsWith("color:") && Regex.IsMatch(s[6..].Trim(), "^#?[0-9a-fA-F]{6}$"))
        {
            var hex = s[6..].Trim().TrimStart('#');
            int r = Convert.ToInt32(hex[..2], 16);
            int g = Convert.ToInt32(hex[2..4], 16);
            int b = Convert.ToInt32(hex[4..6], 16);
            var rgb = $"rgb({r}, {g}, {b})";
            list.Add(Tool($"#{hex.ToUpperInvariant()}  →  {rgb}", rgb, "Color converter — Enter copies RGB"));
        }
        else if (lower.StartsWith("len:"))
        {
            var len = s[4..].Length.ToString();
            list.Add(Tool($"{len} characters", len, "Length calculator — Enter copies"));
        }

        return list;
    }

    private static bool IsPortOpen(string host, int port)
    {
        try
        {
            using var client = new TcpClient();
            var ar = client.BeginConnect(host, port, null, null);
            return ar.AsyncWaitHandle.WaitOne(120) && client.Connected;
        }
        catch { return false; }
    }

    private static SearchResultItem Tool(string title, string copyValue, string subtitle)
        => new($"dev:{Guid.NewGuid():N}", ResultKind.DevTool, title, subtitle, copyValue, 9800, "Developer Tools", CopyValue: copyValue);
}
