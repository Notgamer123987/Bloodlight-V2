using System.Text.Json;

namespace Bloodlight.Settings;

public sealed class AppSettings
{
    // General
    public string Hotkey { get; set; } = "Alt+Space";
    public bool LaunchOnStartup { get; set; } = true;
    public bool AutoFocusSearch { get; set; } = true;
    public int SearchDelayMs { get; set; } = 30;
    public int MaxResults { get; set; } = 8;

    // Appearance
    public string Theme { get; set; } = "Light"; // Light | Blood | Transparent | Dark | Aurora | System
    public string AccentHex { get; set; } = "#0A84FF";
    public int OpacityPercent { get; set; } = 94;
    public bool EnableBlur { get; set; } = true;
    public bool EnableAnimations { get; set; } = true;

    // Search & Indexing
    public bool SearchApps { get; set; } = true;
    public bool SearchFiles { get; set; } = true;
    public bool SearchFolders { get; set; } = true;
    public bool SearchBookmarks { get; set; } = true;
    public bool SearchRunningApps { get; set; } = true;
    public bool EnableSpellCorrection { get; set; } = true;
    public int MaxIndexedFiles { get; set; } = 20000;
    public List<string> IndexedFolders { get; set; } = new();
    public List<string> ExcludedFolders { get; set; } = new()
    {
        "node_modules", ".git", "bin", "obj", "target", "__pycache__", ".cache", ".venv", "$Recycle.Bin"
    };

    // Clipboard
    public bool ClipboardEnabled { get; set; } = true;
    public int ClipboardMaxItems { get; set; } = 100;
    public int ClipboardRetentionDays { get; set; } = 14;
    public List<string> ClipboardExcludedApps { get; set; } = new()
    {
        "1Password", "Bitwarden", "KeePass", "KeePassXC", "LastPass"
    };

    // Features
    public bool EnableCalculator { get; set; } = true;
    public bool EnableUnitConverter { get; set; } = true;
    public bool EnableCommandPalette { get; set; } = true;
    public bool EnableDevToolbox { get; set; } = true;
    public bool EnableSystemMonitor { get; set; } = true;
    public bool EnableFocusMode { get; set; } = true;
    public bool EnableQuickTranslate { get; set; } = true;
    public string DefaultTranslateTarget { get; set; } = "es";

    // AI (works offline with built-in NL parser when ApiKey is empty)
    public bool EnableAI { get; set; } = true;
    public string AiProvider { get; set; } = "Local"; // Local | OpenAI | Custom
    public string AiBaseUrl { get; set; } = "https://api.openai.com/v1";
    public string AiModel { get; set; } = "gpt-4o-mini";
    public string AiApiKey { get; set; } = "";

    // Devices / LAN Transfer
    public bool EnableDeviceTransfer { get; set; } = true;
    public string DeviceName { get; set; } = Environment.MachineName;
    public int TransferPort { get; set; } = 53318;

    // Performance & Advanced
    public int CacheSize { get; set; } = 128;
    public bool DebugLogging { get; set; } = false;

    // User Data
    public List<string> Favourites { get; set; } = new();
    public Dictionary<string, string> Snippets { get; set; } = new()
    {
        ["email"] = "hello@example.com",
        ["sig"] = "Sent via Bloodlight",
        ["date"] = "{DATE}"
    };
}

public sealed class SettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    public string AppDataDirectory { get; }
    public string SettingsPath { get; }
    public string DatabasePath { get; }

    public SettingsStore(string? customDirectory = null)
    {
        AppDataDirectory = customDirectory ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Bloodlight-CS");
        SettingsPath = Path.Combine(AppDataDirectory, "settings.json");
        DatabasePath = Path.Combine(AppDataDirectory, "index.db");
    }

    public AppSettings Load()
    {
        try
        {
            if (File.Exists(SettingsPath))
            {
                var json = File.ReadAllText(SettingsPath);
                var s = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions);
                if (s is not null)
                {
                    s.OpacityPercent = Math.Clamp(s.OpacityPercent, 45, 100);
                    s.SearchDelayMs = Math.Clamp(s.SearchDelayMs, 0, 300);
                    s.MaxResults = Math.Clamp(s.MaxResults, 4, 15);
                    return s;
                }
            }
        }
        catch
        {
            // Fall back to defaults on corrupt settings file
        }
        return new AppSettings();
    }

    public void Save(AppSettings settings)
    {
        Directory.CreateDirectory(AppDataDirectory);
        var json = JsonSerializer.Serialize(settings, JsonOptions);
        var tmp = SettingsPath + ".tmp";
        File.WriteAllText(tmp, json);
        File.Move(tmp, SettingsPath, overwrite: true);
    }
}
