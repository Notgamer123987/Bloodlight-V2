using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using Bloodlight.Infrastructure;
using Bloodlight.Settings;

namespace Bloodlight.App;

public partial class SettingsWindow : Window
{
    private readonly AppSettings _settings;
    private readonly SettingsStore _store;
    private readonly Action<AppSettings> _onApplied;
    private readonly Action _onReindex;
    private readonly string _stats;

    private static readonly SolidColorBrush CardBg = Brush("#13151B");
    private static readonly SolidColorBrush CardBorder = Brush("#262A36");
    private static readonly SolidColorBrush DividerBrush = Brush("#1E212B");
    private static readonly SolidColorBrush TextPrimary = Brush("#F3F4F6");
    private static readonly SolidColorBrush TextMuted = Brush("#9CA3AF");
    private static readonly SolidColorBrush TextDim = Brush("#6B7280");
    private static readonly SolidColorBrush BadgeBg = Brush("#1A1D26");
    private static readonly SolidColorBrush BadgeBorder = Brush("#2C3140");
    private static readonly SolidColorBrush CrimsonText = Brush("#FF5A78");

    public SettingsWindow(AppSettings settings, SettingsStore store, string stats, Action<AppSettings> onApplied, Action onReindex)
    {
        InitializeComponent();
        _settings = settings;
        _store = store;
        _stats = stats;
        _onApplied = onApplied;
        _onReindex = onReindex;
        RenderSection(0);
    }

    private static SolidColorBrush Brush(string hex)
    {
        var b = new SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(hex));
        b.Freeze();
        return b;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        var hwnd = new System.Windows.Interop.WindowInteropHelper(this).Handle;
        if (hwnd != IntPtr.Zero)
        {
            int dark = 1;
            NativeMethods.DwmSetWindowAttribute(hwnd, NativeMethods.DWMWA_USE_IMMERSIVE_DARK_MODE, ref dark, sizeof(int));
            int corner = NativeMethods.DWMWCP_ROUND;
            NativeMethods.DwmSetWindowAttribute(hwnd, NativeMethods.DWMWA_WINDOW_CORNER_PREFERENCE, ref corner, sizeof(int));
            int borderRef = 0x16 | (0x12 << 8) | (0x24 << 16);
            NativeMethods.DwmSetWindowAttribute(hwnd, NativeMethods.DWMWA_BORDER_COLOR, ref borderRef, sizeof(int));
        }
    }

    private void OnWindowStateChanged(object sender, EventArgs e)
    {
        OuterShell.Margin = WindowState == WindowState.Maximized ? new Thickness(7) : new Thickness(0);
    }

    private void OnMinimizeClick(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void OnMaximizeClick(object sender, RoutedEventArgs e)
        => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();

    private void SaveAndApply()
    {
        _store.Save(_settings);
        _onApplied(_settings);
    }

    private void OnNavChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ContentHost is null) return;
        RenderSection(NavList.SelectedIndex);
    }

    private void RenderSection(int index)
    {
        ContentHost.Children.Clear();
        switch (index)
        {
            case 0: // General — EXACT two-card layout requested
                Header("General", "Startup, global hotkey, and search behavior.");
                AddCard("Hotkey & Startup",
                    ComboRow("Global Shortcut", ["Alt+Space", "Ctrl+Space", "Ctrl+Alt+Space"], _settings.Hotkey, v => { _settings.Hotkey = v; SaveAndApply(); }),
                    ToggleRow("Launch on Windows startup", _settings.LaunchOnStartup, v => { _settings.LaunchOnStartup = v; SaveAndApply(); }),
                    ToggleRow("Auto-focus search box on open", _settings.AutoFocusSearch, v => { _settings.AutoFocusSearch = v; SaveAndApply(); })
                );
                AddCard("Search Tuning",
                    SliderRow("Search delay (ms)", 0, 200, _settings.SearchDelayMs, v => { _settings.SearchDelayMs = v; SaveAndApply(); }),
                    SliderRow("Max visible results", 4, 15, _settings.MaxResults, v => { _settings.MaxResults = v; SaveAndApply(); })
                );
                break;

            case 1: // Appearance
                Header("Appearance", "Choose between Light, Blood, Transparent, Dark, Aurora, or System.");
                AddCard("Theme & Glass",
                    ComboRow("Theme", ["Light", "Blood", "Transparent", "Dark", "Aurora", "System"], _settings.Theme, v => { _settings.Theme = v; SaveAndApply(); }),
                    ComboRow("Accent Color", ["#0A84FF", "#EF4444", "#38BDF8", "#7C3AED", "#EC4899", "#30D158"], _settings.AccentHex, v => { _settings.AccentHex = v; SaveAndApply(); }),
                    SliderRow("Window opacity (%)", 50, 100, _settings.OpacityPercent, v => { _settings.OpacityPercent = v; SaveAndApply(); })
                );
                AddCard("Effects",
                    ToggleRow("Enable background blur (Liquid Glass)", _settings.EnableBlur, v => { _settings.EnableBlur = v; SaveAndApply(); }),
                    ToggleRow("Smooth open/close animations", _settings.EnableAnimations, v => { _settings.EnableAnimations = v; SaveAndApply(); })
                );
                break;

            case 2: // Search & Indexing
                Header("Search & Indexing", $"SQLite index status: {_stats}");
                AddCard("Indexed Sources",
                    ToggleRow("Search installed applications", _settings.SearchApps, v => { _settings.SearchApps = v; SaveAndApply(); }),
                    ToggleRow("Search files & documents", _settings.SearchFiles, v => { _settings.SearchFiles = v; SaveAndApply(); }),
                    ToggleRow("Search folders", _settings.SearchFolders, v => { _settings.SearchFolders = v; SaveAndApply(); }),
                    ToggleRow("Search browser bookmarks (Chrome/Edge/Brave)", _settings.SearchBookmarks, v => { _settings.SearchBookmarks = v; SaveAndApply(); }),
                    ToggleRow("Search running applications", _settings.SearchRunningApps, v => { _settings.SearchRunningApps = v; SaveAndApply(); })
                );
                AddCard("Intelligence & Maintenance",
                    ToggleRow("Typo correction (Damerau-Levenshtein)", _settings.EnableSpellCorrection, v => { _settings.EnableSpellCorrection = v; SaveAndApply(); }),
                    ButtonRow("Rebuild Search Index", "Re-index Now", () => _onReindex())
                );
                break;

            case 3: // Shortcuts
                Header("Shortcuts", "Keyboard-first navigation inside Bloodlight.");
                AddCard("Global & Navigation",
                    InfoRow("Toggle Bloodlight", _settings.Hotkey),
                    InfoRow("Navigate results", "Up / Down Arrows"),
                    InfoRow("Open / Execute", "Enter"),
                    InfoRow("Quick Look preview", "Shift + Space"),
                    InfoRow("Quick Actions", "Tab / Ctrl + K"),
                    InfoRow("Open Settings", "Ctrl + ,")
                );
                AddCard("Search Prefixes",
                    InfoRow("Command Palette", ">"),
                    InfoRow("Web Search", "?"),
                    InfoRow("Clipboard History", "clip:"),
                    InfoRow("Emoji Picker", ": or emoji:"),
                    InfoRow("Workflows", "wf:")
                );
                break;

            case 4: // Clipboard
                Header("Clipboard", "Configure local clipboard history and limits.");
                AddCard("History Controls",
                    ToggleRow("Enable clipboard history", _settings.ClipboardEnabled, v => { _settings.ClipboardEnabled = v; SaveAndApply(); }),
                    SliderRow("Maximum stored entries", 20, 300, _settings.ClipboardMaxItems, v => { _settings.ClipboardMaxItems = v; SaveAndApply(); }),
                    SliderRow("Retention days", 1, 60, _settings.ClipboardRetentionDays, v => { _settings.ClipboardRetentionDays = v; SaveAndApply(); })
                );
                break;

            case 5: // Features
                Header("Features", "Enable or disable built-in productivity modules.");
                AddCard("Modules",
                    ToggleRow("Calculator", _settings.EnableCalculator, v => { _settings.EnableCalculator = v; SaveAndApply(); }),
                    ToggleRow("Unit converter", _settings.EnableUnitConverter, v => { _settings.EnableUnitConverter = v; SaveAndApply(); }),
                    ToggleRow("Command palette (>)", _settings.EnableCommandPalette, v => { _settings.EnableCommandPalette = v; SaveAndApply(); }),
                    ToggleRow("Developer toolbox (uuid, b64:, sha256:, json:, port:)", _settings.EnableDevToolbox, v => { _settings.EnableDevToolbox = v; SaveAndApply(); }),
                    ToggleRow("System monitor (sys, ram)", _settings.EnableSystemMonitor, v => { _settings.EnableSystemMonitor = v; SaveAndApply(); }),
                    ToggleRow("Focus mode (Pomodoro)", _settings.EnableFocusMode, v => { _settings.EnableFocusMode = v; SaveAndApply(); })
                );
                break;

            case 6: // AI
                Header("AI Natural-Language Control", "Works offline without an API key. Optionally connect an OpenAI-compatible endpoint.");
                AddCard("Provider Configuration",
                    ToggleRow("Enable AI natural-language parsing", _settings.EnableAI, v => { _settings.EnableAI = v; SaveAndApply(); }),
                    ComboRow("Provider", ["Local", "OpenAI", "Custom"], _settings.AiProvider, v => { _settings.AiProvider = v; SaveAndApply(); })
                );
                break;

            case 7: // Devices
                Header("Connected Devices & LAN Transfer", "Local network discovery without mandatory cloud servers.");
                AddCard("Device Identity",
                    ToggleRow("Enable device transfer service", _settings.EnableDeviceTransfer, v => { _settings.EnableDeviceTransfer = v; SaveAndApply(); }),
                    InfoRow("Device Name", _settings.DeviceName),
                    InfoRow("Transfer Port", _settings.TransferPort.ToString())
                );
                break;

            case 8: // Plugins
                Header("Plugins", "Modular extension architecture.");
                AddCard("Installed Extensions",
                    InfoRow("Plugin Directory", System.IO.Path.Combine(_store.AppDataDirectory, "plugins")),
                    InfoRow("Status", "Ready (built-in modules active)")
                );
                break;

            case 9: // Performance
                Header("Performance", "Tune memory and caching behavior.");
                AddCard("Cache & Indexing Limits",
                    SliderRow("Search result cache entries", 16, 512, _settings.CacheSize, v => { _settings.CacheSize = v; SaveAndApply(); }),
                    SliderRow("Max indexed files", 1000, 50000, _settings.MaxIndexedFiles, v => { _settings.MaxIndexedFiles = v; SaveAndApply(); })
                );
                break;

            case 10: // Advanced
                Header("Advanced", "Diagnostics and storage paths.");
                AddCard("Diagnostics",
                    ToggleRow("Debug logging", _settings.DebugLogging, v => { _settings.DebugLogging = v; SaveAndApply(); }),
                    InfoRow("Settings file", _store.SettingsPath),
                    InfoRow("SQLite index", _store.DatabasePath)
                );
                break;

            case 11: // About
                Header("About Bloodlight-CS", "Native Windows Spotlight launcher built with C# / .NET 10, WPF, DWM, and SQLite.");
                AddCard("System Information",
                    InfoRow("Version", "1.0.0 (Bloodlight-CS)"),
                    InfoRow("Runtime", Environment.Version.ToString()),
                    InfoRow("OS", Environment.OSVersion.VersionString),
                    InfoRow("Architecture", System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture.ToString())
                );
                break;
        }
    }

    // MARK: - Section Building Blocks

    private void Header(string title, string subtitle)
    {
        ContentHost.Children.Add(new TextBlock
        {
            Text = title,
            FontSize = 24,
            FontWeight = FontWeights.SemiBold,
            Foreground = TextPrimary,
            Margin = new Thickness(0, 0, 0, 4)
        });
        ContentHost.Children.Add(new TextBlock
        {
            Text = subtitle,
            FontSize = 12.5,
            Foreground = TextMuted,
            Margin = new Thickness(0, 0, 0, 22),
            TextWrapping = TextWrapping.Wrap
        });
    }

    private void AddCard(string sectionTitle, params UIElement[] rows)
    {
        // Micro uppercase section title above card
        ContentHost.Children.Add(new TextBlock
        {
            Text = sectionTitle.ToUpperInvariant(),
            FontSize = 10.5,
            FontWeight = FontWeights.SemiBold,
            Foreground = TextDim,
            Margin = new Thickness(4, 0, 0, 8)
        });

        var stack = new StackPanel();
        for (int i = 0; i < rows.Length; i++)
        {
            stack.Children.Add(rows[i]);
            if (i < rows.Length - 1)
            {
                stack.Children.Add(new Border
                {
                    Height = 1,
                    Background = DividerBrush,
                    Margin = new Thickness(0, 2, 0, 2)
                });
            }
        }

        var card = new Border
        {
            Background = CardBg,
            BorderBrush = CardBorder,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(20, 6, 20, 6),
            Margin = new Thickness(0, 0, 0, 20),
            Child = stack
        };
        ContentHost.Children.Add(card);
    }

    private UIElement ToggleRow(string label, bool value, Action<bool> onChanged)
    {
        var grid = new Grid { MinHeight = 50 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        grid.Children.Add(new TextBlock
        {
            Text = label,
            FontSize = 13,
            Foreground = TextPrimary,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 20, 0)
        });

        var toggle = new System.Windows.Controls.CheckBox
        {
            Style = (Style)FindResource("CrimsonToggleSwitch"),
            IsChecked = value,
            VerticalAlignment = VerticalAlignment.Center
        };
        toggle.Checked += (_, _) => onChanged(true);
        toggle.Unchecked += (_, _) => onChanged(false);
        Grid.SetColumn(toggle, 1);
        grid.Children.Add(toggle);
        return grid;
    }

    private UIElement ComboRow(string label, string[] options, string current, Action<string> onChanged)
    {
        var grid = new Grid { MinHeight = 54 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        grid.Children.Add(new TextBlock
        {
            Text = label,
            FontSize = 13,
            Foreground = TextPrimary,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 20, 0)
        });

        var box = new System.Windows.Controls.ComboBox
        {
            Style = (Style)FindResource("DarkComboBox"),
            ItemsSource = options,
            SelectedItem = current,
            Width = 186,
            VerticalAlignment = VerticalAlignment.Center
        };
        box.SelectionChanged += (_, _) => { if (box.SelectedItem is string s) onChanged(s); };
        Grid.SetColumn(box, 1);
        grid.Children.Add(box);
        return grid;
    }

    private UIElement SliderRow(string label, int min, int max, int value, Action<int> onChanged)
    {
        var outer = new StackPanel { Margin = new Thickness(0, 12, 0, 10) };
        var top = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };

        var lbl = new TextBlock
        {
            FontSize = 13,
            Foreground = TextPrimary,
            VerticalAlignment = VerticalAlignment.Center
        };
        var numRun = new Run(value.ToString()) { Foreground = CrimsonText, FontWeight = FontWeights.SemiBold };
        Typography.SetNumeralAlignment(numRun, FontNumeralAlignment.Tabular);
        lbl.Inlines.Add(new Run($"{label}: ") { Foreground = TextPrimary });
        lbl.Inlines.Add(numRun);
        top.Children.Add(lbl);

        var slider = new System.Windows.Controls.Slider
        {
            Style = (Style)FindResource("CrimsonSlider"),
            Minimum = min,
            Maximum = max,
            Value = value,
            IsSnapToTickEnabled = true,
            TickFrequency = 1
        };
        slider.ValueChanged += (_, _) =>
        {
            int v = (int)Math.Round(slider.Value);
            numRun.Text = v.ToString();
            onChanged(v);
        };

        outer.Children.Add(top);
        outer.Children.Add(slider);
        return outer;
    }

    private UIElement InfoRow(string key, string val)
    {
        var grid = new Grid { MinHeight = 42 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(170) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        grid.Children.Add(new TextBlock { Text = key, FontSize = 12.5, Foreground = TextMuted, VerticalAlignment = VerticalAlignment.Center });
        var valBlock = new TextBlock { Text = val, FontSize = 12.5, Foreground = TextPrimary, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap, HorizontalAlignment = System.Windows.HorizontalAlignment.Right, TextAlignment = TextAlignment.Right };
        Grid.SetColumn(valBlock, 1);
        grid.Children.Add(valBlock);
        return grid;
    }

    private UIElement ButtonRow(string label, string buttonText, Action click)
    {
        var grid = new Grid { MinHeight = 52 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        grid.Children.Add(new TextBlock { Text = label, FontSize = 13, Foreground = TextPrimary, VerticalAlignment = VerticalAlignment.Center });
        var btn = new System.Windows.Controls.Button
        {
            Style = (Style)FindResource("CrimsonButton"),
            Content = buttonText,
            VerticalAlignment = VerticalAlignment.Center
        };
        btn.Click += (_, _) => click();
        Grid.SetColumn(btn, 1);
        grid.Children.Add(btn);
        return grid;
    }
}
