# Bloodlight-CS — Native Windows Spotlight Launcher (.NET 10 / WPF)

An independent C# / .NET 10 implementation of **Bloodlight**, inspired by macOS Spotlight.

## Architecture

```text
Bloodlight-CS/
├── src/
│   ├── Bloodlight.Core/           # Models, ResultKind, MVVM base (ObservableObject, RelayCommand)
│   ├── Bloodlight.Settings/       # JSON settings store & preferences
│   ├── Bloodlight.Search/         # FuzzyMatcher (Damerau-Levenshtein, aliases, tokens), CalculatorEngine, UnitConverter, SearchEngine
│   ├── Bloodlight.Indexing/       # SQLite WAL index store + UniversalIndexer (Apps, Files, Folders, Bookmarks, Running Apps)
│   ├── Bloodlight.Infrastructure/ # Win32 interop, DWM rounded glass/blur, GlobalHotkey, Shell icons, Startup registry
│   ├── Bloodlight.Features/       # CommandPalette (>), DevToolbox, SystemMonitor, ClipboardHistory, Emoji, FocusTimer
│   ├── Bloodlight.Workflows/      # Multi-step workflow engine (wf:)
│   ├── Bloodlight.Networking/     # SSH (OpenSSH) & RDP (mstsc) profile manager
│   ├── Bloodlight.AI/             # Offline natural-language intent parser + optional OpenAI-compatible provider
│   └── Bloodlight.App/            # WPF Spotlight launcher, Quick Look preview, 12-tab Settings window, System Tray
├── tests/
│   └── Bloodlight.Tests/          # xUnit tests for fuzzy typo correction, calculator, units, AI intents, workflows
├── installer/Bloodlight-CS.iss    # Inno Setup 6 single-file Windows installer
└── scripts/build.ps1              # Build, test, publish portable zip, and compile Setup.exe
```

## Build & Test

```powershell
cd Bloodlight-CS
.\scripts\build.ps1
```

## Shortcuts & Prefixes

| Trigger | Feature |
|---|---|
| `Alt + Space` | Toggle Bloodlight (configurable in Settings) |
| `↑` / `↓` / `Enter` | Navigate and open / copy |
| `Tab` / `Ctrl + K` | Quick Actions (Open, Quick Look, Open File Location, Copy Path, Settings) |
| `Shift + Space` | Quick Look preview window |
| `Ctrl + ,` | Open Settings (12 sections) |
| `>` | Command palette (`Lock PC`, `Screenshot`, `Terminal`, `Task Manager`, `Empty Recycle Bin`, `Restart`, `Shutdown`) |
| `?` | Web search (Google / DuckDuckGo) |
| `clip:` | Clipboard history |
| `:` / `emoji:` | Emoji picker |
| `sys` / `ram` | Live system monitor & top RAM processes |
| `wf:` | Multi-step workflows (`Start Coding`, `Morning Brief`) |
| `uuid`, `ts`, `b64:`, `unb64:`, `url:`, `sha256:`, `sha512:`, `json:`, `port:`, `gh:`, `color:`, `len:` | Developer Toolbox |
