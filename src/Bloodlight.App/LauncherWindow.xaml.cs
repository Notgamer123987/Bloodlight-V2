using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Bloodlight.AI;
using Bloodlight.Core.Models;
using Bloodlight.Features;
using Bloodlight.Indexing;
using Bloodlight.Infrastructure;
using Bloodlight.Search;
using Bloodlight.Settings;
using Bloodlight.Workflows;

namespace Bloodlight.App;

public sealed class DisplayResultItem
{
    public required SearchResultItem Source { get; init; }
    public string Title => Source.Title;
    public string Subtitle => Source.CorrectionHint ?? Source.Subtitle;
    public bool ShowSubtitle { get; init; }
    public bool IsSelected { get; init; }
    public ImageSource? Icon { get; init; }
    public bool ShowFallbackBadge => Icon is null;
    public string FallbackGlyph { get; init; } = "•";
    public required System.Windows.Media.Brush FallbackBadgeBrush { get; init; }
    public required System.Windows.Media.Brush RowBackground { get; init; }
    public required System.Windows.Media.Brush RowBorderBrush { get; init; }
    public required System.Windows.Media.Brush TitleBrush { get; init; }
    public required System.Windows.Media.Brush SubtitleBrush { get; init; }
    public required System.Windows.Media.Brush ChevronBrush { get; init; }
}

public partial class LauncherWindow : Window
{
    private readonly SettingsStore _settingsStore = new();
    private AppSettings _settings;
    private readonly SqliteIndexStore _indexStore;
    private readonly UniversalIndexer _indexer = new();
    private readonly SearchEngine _searchEngine = new();
    private readonly IconProvider _icons = new();
    private readonly GlobalHotkeyManager _hotkey = new();
    private readonly SystemMonitorService _sysMon = new();
    private readonly ClipboardHistoryService _clipboard = new();
    private readonly FocusTimerService _focusTimer = new();
    private readonly WorkflowEngine _workflows = new();
    private readonly DispatcherTimer _debounceTimer;
    private readonly DispatcherTimer _clipTimer;

    private List<IndexEntry> _entries = new();
    private List<SearchResultItem> _currentResults = new();
    private int _selectedIndex;
    private bool _actionsMode;
    private CancellationTokenSource? _searchCts;
    private System.Windows.Forms.NotifyIcon? _trayIcon;
    private SettingsWindow? _settingsWindow;
    private string _indexStats = "Indexing…";
    private bool _isLight;
    private System.Windows.Media.Color _accentColor = System.Windows.Media.Color.FromRgb(10, 132, 255);
    private bool _suppressNextCapture;
    private DateTime _shownAtUtc = DateTime.MinValue;

    public LauncherWindow()
    {
        InitializeComponent();

        _settings = _settingsStore.Load();
        _indexStore = new SqliteIndexStore(_settingsStore.DatabasePath);
        _searchEngine.ConfigureCache(_settings.CacheSize);

        _debounceTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(Math.Max(0, _settings.SearchDelayMs)) };
        _debounceTimer.Tick += (_, _) =>
        {
            _debounceTimer.Stop();
            RunSearchAsync(SearchBox.Text);
        };

        _clipTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1200) };
        _clipTimer.Tick += (_, _) => PollClipboard();
        if (_settings.ClipboardEnabled) _clipTimer.Start();

        SetupTrayIcon();
        PositionLikeSpotlight();
        ApplyTheme();

        // Instant startup: load cached SQLite entries first, then refresh in background
        _entries = _indexStore.LoadAll();
        _indexStats = $"{_entries.Count} items cached";
        _ = RefreshIndexAsync();
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        DwmHelper.ClearNativeFrame(this);
        _hotkey.Attach(this);
        _hotkey.Pressed += () => Dispatcher.Invoke(ToggleSpotlight);
        _hotkey.Register(_settings.Hotkey);
        ApplyTheme();
        if (_settings.AutoFocusSearch) SearchBox.Focus();
    }

    private void SetupTrayIcon()
    {
        System.Drawing.Icon trayIco = System.Drawing.SystemIcons.Application;
        try
        {
            var streamInfo = System.Windows.Application.GetResourceStream(new Uri("pack://application:,,,/app.ico"));
            if (streamInfo?.Stream is not null)
                trayIco = new System.Drawing.Icon(streamInfo.Stream);
        }
        catch { }

        _trayIcon = new System.Windows.Forms.NotifyIcon
        {
            Text = "Bloodlight — Alt + Space",
            Icon = trayIco,
            Visible = true
        };
        var menu = new System.Windows.Forms.ContextMenuStrip();
        menu.Items.Add("Open Bloodlight", null, (_, _) => Dispatcher.Invoke(ShowSpotlight));
        menu.Items.Add("Settings…", null, (_, _) => Dispatcher.Invoke(OpenSettings));
        menu.Items.Add("Re-index Now", null, (_, _) => _ = RefreshIndexAsync());
        menu.Items.Add("-");
        menu.Items.Add("Quit", null, (_, _) => System.Windows.Application.Current.Shutdown());
        _trayIcon.ContextMenuStrip = menu;
        _trayIcon.DoubleClick += (_, _) => Dispatcher.Invoke(ShowSpotlight);
    }

    private void PositionLikeSpotlight()
    {
        var wa = SystemParameters.WorkArea;
        Left = wa.Left + (wa.Width - Width) / 2.0;
        Top = wa.Top + Math.Max(48, wa.Height * 0.24) - 22; // compensate for 22px top shadow margin
    }

    private void CaptureBackdrop()
    {
        if (!_settings.EnableBlur || _suppressNextCapture)
        {
            BackdropImage.Source = null;
            return;
        }
        try
        {
            // Determine physical pixel rectangle behind the pill (excluding outer shadow margins)
            var source = PresentationSource.FromVisual(this);
            double dpiX = source?.CompositionTarget?.TransformToDevice.M11 ?? 1.0;
            double dpiY = source?.CompositionTarget?.TransformToDevice.M22 ?? 1.0;

            double pillLeft = Left + 28;
            double pillTop = Top + 22;
            double pillW = Width - 56;
            double maxPillH = 540;

            int px = (int)Math.Round(pillLeft * dpiX);
            int py = (int)Math.Round(pillTop * dpiY);
            int pw = Math.Max(100, (int)Math.Round(pillW * dpiX));
            int ph = Math.Max(80, (int)Math.Round(maxPillH * dpiY));

            var snap = LiquidGlassHelper.CaptureBlurredRegion(px, py, pw, ph, blurPasses: 4);
            if (snap is not null)
            {
                BackdropImage.Width = pillW;
                BackdropImage.Height = maxPillH;
                BackdropImage.Stretch = Stretch.Fill;
                BackdropImage.Source = snap.Image;
            }
        }
        catch
        {
            BackdropImage.Source = null;
        }
    }

    private void ApplyTheme()
    {
        var themeName = _settings.Theme ?? "Light";
        _isLight = themeName.Equals("Light", StringComparison.OrdinalIgnoreCase)
                   || (themeName.Equals("System", StringComparison.OrdinalIgnoreCase) && DwmHelper.SystemPrefersLight());
        bool isBlood = themeName.Equals("Blood", StringComparison.OrdinalIgnoreCase);
        bool isTransparent = themeName.Equals("Transparent", StringComparison.OrdinalIgnoreCase);
        bool isAurora = themeName.Equals("Aurora", StringComparison.OrdinalIgnoreCase)
                        || themeName.Equals("Purple", StringComparison.OrdinalIgnoreCase);

        try
        {
            _accentColor = (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(_settings.AccentHex);
        }
        catch { _accentColor = System.Windows.Media.Color.FromRgb(10, 132, 255); }

        double opFactor = Math.Clamp(_settings.OpacityPercent, 45, 100) / 100.0;
        byte glassTopA;
        byte glassBotA;

        if (isBlood)
        {
            // Signature Blood theme: deep obsidian-crimson glass with ember red specular rim
            glassTopA = (byte)Math.Round(152 * opFactor);
            glassBotA = (byte)Math.Round(186 * opFactor);
            _accentColor = System.Windows.Media.Color.FromRgb(239, 68, 68);
            GlassTintLayer.Background = new LinearGradientBrush(
                System.Windows.Media.Color.FromArgb(glassTopA, 58, 14, 22),
                System.Windows.Media.Color.FromArgb(glassBotA, 22, 8, 14),
                new System.Windows.Point(0, 0), new System.Windows.Point(0.25, 1));
            ShellBorder.BorderBrush = new LinearGradientBrush(
                System.Windows.Media.Color.FromArgb(190, 255, 110, 120),
                System.Windows.Media.Color.FromArgb(80, 155, 28, 42),
                new System.Windows.Point(0, 0), new System.Windows.Point(1, 1));
            SpecularRim.BorderBrush = new LinearGradientBrush(
                System.Windows.Media.Color.FromArgb(110, 255, 150, 158),
                System.Windows.Media.Color.FromArgb(16, 180, 24, 40),
                new System.Windows.Point(0, 0), new System.Windows.Point(0, 1));
        }
        else if (isTransparent)
        {
            // Crystal Transparent Liquid Glass: ultra see-through optical pane with crisp bright rim
            glassTopA = (byte)Math.Round(34 * opFactor);
            glassBotA = (byte)Math.Round(58 * opFactor);
            GlassTintLayer.Background = new LinearGradientBrush(
                System.Windows.Media.Color.FromArgb(glassTopA, 255, 255, 255),
                System.Windows.Media.Color.FromArgb(glassBotA, 22, 26, 36),
                new System.Windows.Point(0, 0), new System.Windows.Point(0.2, 1));
            ShellBorder.BorderBrush = new LinearGradientBrush(
                System.Windows.Media.Color.FromArgb(205, 255, 255, 255),
                System.Windows.Media.Color.FromArgb(85, 255, 255, 255),
                new System.Windows.Point(0, 0), new System.Windows.Point(1, 1));
            SpecularRim.BorderBrush = new LinearGradientBrush(
                System.Windows.Media.Color.FromArgb(140, 255, 255, 255),
                System.Windows.Media.Color.FromArgb(28, 255, 255, 255),
                new System.Windows.Point(0, 0), new System.Windows.Point(0, 1));
        }
        else if (isAurora)
        {
            // Aurora Dusk (custom pick): midnight indigo fading into deep cyan-teal sheen
            glassTopA = (byte)Math.Round(152 * opFactor);
            glassBotA = (byte)Math.Round(184 * opFactor);
            _accentColor = System.Windows.Media.Color.FromRgb(56, 189, 248);
            GlassTintLayer.Background = new LinearGradientBrush(
                System.Windows.Media.Color.FromArgb(glassTopA, 28, 34, 72),
                System.Windows.Media.Color.FromArgb(glassBotA, 12, 42, 54),
                new System.Windows.Point(0, 0), new System.Windows.Point(1, 1));
            ShellBorder.BorderBrush = new LinearGradientBrush(
                System.Windows.Media.Color.FromArgb(175, 130, 224, 255),
                System.Windows.Media.Color.FromArgb(78, 167, 118, 255),
                new System.Windows.Point(0, 0), new System.Windows.Point(1, 1));
            SpecularRim.BorderBrush = new LinearGradientBrush(
                System.Windows.Media.Color.FromArgb(100, 196, 242, 255),
                System.Windows.Media.Color.FromArgb(14, 160, 120, 255),
                new System.Windows.Point(0, 0), new System.Windows.Point(0, 1));
        }
        else if (_isLight)
        {
            // Warm frosted pearl Liquid Glass
            glassTopA = (byte)Math.Round(168 * opFactor);
            glassBotA = (byte)Math.Round(196 * opFactor);
            GlassTintLayer.Background = new LinearGradientBrush(
                System.Windows.Media.Color.FromArgb(glassTopA, 250, 246, 242),
                System.Windows.Media.Color.FromArgb(glassBotA, 240, 236, 234),
                new System.Windows.Point(0, 0), new System.Windows.Point(0.15, 1));
            ShellBorder.BorderBrush = new LinearGradientBrush(
                System.Windows.Media.Color.FromArgb(225, 255, 255, 255),
                System.Windows.Media.Color.FromArgb(110, 255, 255, 255),
                new System.Windows.Point(0, 0), new System.Windows.Point(1, 1));
            SpecularRim.BorderBrush = new LinearGradientBrush(
                System.Windows.Media.Color.FromArgb(145, 255, 255, 255),
                System.Windows.Media.Color.FromArgb(20, 0, 0, 0),
                new System.Windows.Point(0, 0), new System.Windows.Point(0, 1));
        }
        else
        {
            // Smoky dark obsidian Liquid Glass
            glassTopA = (byte)Math.Round(148 * opFactor);
            glassBotA = (byte)Math.Round(180 * opFactor);
            GlassTintLayer.Background = new LinearGradientBrush(
                System.Windows.Media.Color.FromArgb(glassTopA, 38, 38, 44),
                System.Windows.Media.Color.FromArgb(glassBotA, 20, 20, 26),
                new System.Windows.Point(0, 0), new System.Windows.Point(0.15, 1));
            ShellBorder.BorderBrush = new LinearGradientBrush(
                System.Windows.Media.Color.FromArgb(128, 255, 255, 255),
                System.Windows.Media.Color.FromArgb(46, 255, 255, 255),
                new System.Windows.Point(0, 0), new System.Windows.Point(1, 1));
            SpecularRim.BorderBrush = new LinearGradientBrush(
                System.Windows.Media.Color.FromArgb(72, 255, 255, 255),
                System.Windows.Media.Color.FromArgb(8, 255, 255, 255),
                new System.Windows.Point(0, 0), new System.Windows.Point(0, 1));
        }

        // Magnifying glass, input text, placeholder, clear pill & divider
        var fg = _isLight ? System.Windows.Media.Color.FromRgb(22, 22, 26) : System.Windows.Media.Color.FromRgb(248, 248, 252);
        var muted = _isLight
            ? System.Windows.Media.Color.FromArgb(150, 48, 48, 56)
            : isBlood
                ? System.Windows.Media.Color.FromArgb(168, 245, 206, 210)
                : isAurora
                    ? System.Windows.Media.Color.FromArgb(168, 202, 232, 248)
                    : System.Windows.Media.Color.FromArgb(160, 235, 235, 245);
        var iconCol = _isLight
            ? System.Windows.Media.Color.FromArgb(200, 36, 36, 44)
            : isBlood
                ? System.Windows.Media.Color.FromArgb(228, 252, 132, 140)
                : isAurora
                    ? System.Windows.Media.Color.FromArgb(228, 130, 220, 255)
                    : System.Windows.Media.Color.FromArgb(215, 235, 235, 245);

        MagRing.Stroke = new SolidColorBrush(iconCol);
        MagHandle.Stroke = new SolidColorBrush(iconCol);
        SearchBox.Foreground = new SolidColorBrush(fg);
        SearchBox.CaretBrush = new SolidColorBrush(_accentColor);
        PlaceholderText.Foreground = new SolidColorBrush(muted);
        NoResultsText.Foreground = new SolidColorBrush(muted);
        ClearBtn.Background = new SolidColorBrush(_isLight ? System.Windows.Media.Color.FromArgb(20, 0, 0, 0) : System.Windows.Media.Color.FromArgb(38, 255, 255, 255));
        ClearBtn.Foreground = new SolidColorBrush(fg);
        DividerLine.Fill = new SolidColorBrush(_isLight ? System.Windows.Media.Color.FromArgb(26, 0, 0, 0) : System.Windows.Media.Color.FromArgb(36, 255, 255, 255));

        DwmHelper.ClearNativeFrame(this);
        RenderResults();
    }

    private async Task RefreshIndexAsync()
    {
        try
        {
            var built = await Task.Run(() => _indexer.BuildIndex(_settings));
            await Task.Run(() => _indexStore.ReplaceAll(built));
            _entries = built;
            _searchEngine.ClearCache();
            _indexStats = $"{built.Count} items indexed";
        }
        catch { }
    }

    private void PollClipboard()
    {
        if (!_settings.ClipboardEnabled) return;
        try
        {
            if (System.Windows.Clipboard.ContainsText())
                _clipboard.Record(System.Windows.Clipboard.GetText(), _settings.ClipboardMaxItems);
        }
        catch { }
    }

    public void ToggleSpotlight()
    {
        if (IsVisible) HideSpotlight();
        else ShowSpotlight();
    }

    public void ShowSpotlight()
    {
        _actionsMode = false;
        PositionLikeSpotlight();

        // Capture live blurred backdrop BEFORE showing window so it never captures itself!
        bool wasVisible = IsVisible;
        if (!wasVisible) CaptureBackdrop();

        _shownAtUtc = DateTime.UtcNow;
        Show();
        Activate();
        NativeMethods.SetForegroundWindow(new WindowInteropHelper(this).Handle);
        if (_settings.EnableAnimations)
        {
            BeginAnimation(OpacityProperty, new DoubleAnimation(0.25, 1.0, TimeSpan.FromMilliseconds(140))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            });
        }
        else Opacity = 1.0;

        if (_settings.AutoFocusSearch)
        {
            SearchBox.Focus();
            SearchBox.CaretIndex = SearchBox.Text.Length;
        }
    }

    public void HideSpotlight()
    {
        if (!IsVisible) return;
        _actionsMode = false;
        if (_settings.EnableAnimations)
        {
            var anim = new DoubleAnimation(Opacity, 0.0, TimeSpan.FromMilliseconds(95));
            anim.Completed += (_, _) => Hide();
            BeginAnimation(OpacityProperty, anim);
        }
        else Hide();
    }

    private void OnDeactivated(object sender, EventArgs e)
    {
        if (_settingsWindow?.IsVisible == true) return;
        // Ignore stray deactivation immediately after ShowSpotlight() (e.g. startup focus race)
        if ((DateTime.UtcNow - _shownAtUtc).TotalMilliseconds < 350) return;
        HideSpotlight();
    }

    private void OnSearchTextChanged(object sender, TextChangedEventArgs e)
    {
        _actionsMode = false;
        var hasText = !string.IsNullOrEmpty(SearchBox.Text);
        PlaceholderText.Visibility = hasText ? Visibility.Collapsed : Visibility.Visible;
        ClearBtn.Visibility = hasText ? Visibility.Visible : Visibility.Collapsed;

        _debounceTimer.Stop();
        if (_settings.SearchDelayMs <= 0) RunSearchAsync(SearchBox.Text);
        else _debounceTimer.Start();
    }

    private async void RunSearchAsync(string rawQuery)
    {
        _searchCts?.Cancel();
        var cts = new CancellationTokenSource();
        _searchCts = cts;

        var trimmed = rawQuery.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            _currentResults.Clear();
            _selectedIndex = 0;
            RenderResults();
            return;
        }

        try
        {
            var local = await Task.Run(() => BuildResults(trimmed, cts.Token), cts.Token);
            if (cts.IsCancellationRequested) return;
            _currentResults = local;
            _selectedIndex = 0;
            RenderResults();
        }
        catch (OperationCanceledException) { }
    }

    private List<SearchResultItem> BuildResults(string trimmed, CancellationToken ct)
    {
        var lower = trimmed.ToLowerInvariant();
        var results = new List<SearchResultItem>(12);

        if (_settings.EnableCommandPalette && trimmed.StartsWith('>'))
            return CommandPalette.Match(trimmed[1..]).ToList();

        if (trimmed.StartsWith('?'))
        {
            var q = trimmed[1..].Trim();
            if (!string.IsNullOrEmpty(q))
            {
                var enc = Uri.EscapeDataString(q);
                results.Add(new("web:g", ResultKind.Web, $"Search Google for \"{q}\"", $"https://www.google.com/search?q={enc}", $"https://www.google.com/search?q={enc}", 9900, "Web Search"));
                results.Add(new("web:ddg", ResultKind.Web, $"Search DuckDuckGo for \"{q}\"", $"https://duckduckgo.com/?q={enc}", $"https://duckduckgo.com/?q={enc}", 9800, "Web Search"));
            }
            return results;
        }

        if (_settings.ClipboardEnabled && (lower == "clip" || lower == "clipboard" || lower.StartsWith("clip:")))
            return _clipboard.Search(lower.StartsWith("clip:") ? trimmed[5..] : "").ToList();

        if (lower.StartsWith("emoji:") || (trimmed.StartsWith(':') && trimmed.Length > 1))
            return EmojiCatalog.Search(lower.StartsWith("emoji:") ? trimmed[6..] : trimmed[1..]).ToList();

        if (_settings.EnableSystemMonitor && lower is "sys" or "system" or "ram" or "cpu" or "disk")
        {
            var snap = _sysMon.Capture();
            var bat = snap.BatteryPercent.HasValue ? $" • Battery {snap.BatteryPercent}%{(snap.IsCharging == true ? " ⚡" : "")}" : "";
            results.Add(new("sys:snap", ResultKind.SystemStat, $"RAM {snap.RamPercent}% ({snap.RamUsedGb:0.0}/{snap.RamTotalGb:0.0} GB) • Disk {snap.DiskPercent}%", $"{snap.ProcessCount} processes • C: {snap.DiskFreeGb:0} GB free{bat}", "taskmgr.exe", 9950, "System"));
            results.AddRange(_sysMon.TopMemoryProcesses(4));
            return results;
        }

        if (lower.StartsWith("wf:"))
            return _workflows.Match(trimmed[3..]).Select(wf => new SearchResultItem($"wf:{wf.Id}", ResultKind.Workflow, wf.Name, wf.Description, $"workflow:{wf.Id}", 9600, "Workflows", Payload: wf)).ToList();

        if (_settings.EnableDevToolbox)
            results.AddRange(DevToolbox.Evaluate(trimmed));

        if (_settings.EnableCalculator && CalculatorEngine.TryEvaluate(trimmed, out var calcVal))
            results.Add(new("calc:0", ResultKind.Calculator, calcVal, $"= {trimmed}", calcVal, 10500, "Calculator", CopyValue: calcVal));

        if (_settings.EnableUnitConverter && UnitConverter.TryConvert(trimmed, out var convDisp, out var convRaw))
            results.Add(new("unit:0", ResultKind.UnitConversion, convDisp, trimmed, convRaw, 10400, "Calculator", CopyValue: convRaw));

        if (_settings.EnableAI)
        {
            var intent = NaturalLanguageEngine.ParseOffline(trimmed);
            if (intent.Kind != LocalIntentKind.None)
                results.Add(new($"ai:{intent.Kind}", ResultKind.AIAction, intent.Summary, "AI Quick Action", $"ai:{intent.Kind}", 9920, "AI Assistant", Payload: intent));
        }

        results.AddRange(_searchEngine.Search(trimmed, _entries, Math.Min(_settings.MaxResults, 6), _settings.EnableSpellCorrection, _settings.Favourites, ct));

        if (results.Count < 2)
        {
            var enc = Uri.EscapeDataString(trimmed);
            results.Add(new("web:fallback", ResultKind.Web, $"Search Google for \"{trimmed}\"", "Web Search", $"https://www.google.com/search?q={enc}", 100, "Web Search"));
        }

        return results.OrderByDescending(x => x.Score).Take(Math.Min(_settings.MaxResults, 6)).ToList();
    }

    private void RenderResults()
    {
        var hasQuery = !string.IsNullOrWhiteSpace(SearchBox.Text);
        if (!hasQuery && !_actionsMode)
        {
            DividerLine.Visibility = Visibility.Collapsed;
            NoResultsText.Visibility = Visibility.Collapsed;
            ResultsList.Visibility = Visibility.Collapsed;
            ResultsList.ItemsSource = null;
            return;
        }

        DividerLine.Visibility = Visibility.Visible;
        if (_currentResults.Count == 0)
        {
            NoResultsText.Text = $"No results for \"{SearchBox.Text.Trim()}\"";
            NoResultsText.Visibility = Visibility.Visible;
            ResultsList.Visibility = Visibility.Collapsed;
            ResultsList.ItemsSource = null;
            return;
        }

        NoResultsText.Visibility = Visibility.Collapsed;
        ResultsList.Visibility = Visibility.Visible;

        // Subtle translucent Liquid Glass selection pill (NOT a loud solid flat blue bar!)
        var tn = _settings.Theme ?? "Light";
        bool isBlood = tn.Equals("Blood", StringComparison.OrdinalIgnoreCase);
        bool isAurora = tn.Equals("Aurora", StringComparison.OrdinalIgnoreCase) || tn.Equals("Purple", StringComparison.OrdinalIgnoreCase);
        System.Windows.Media.Brush selBg = _isLight
            ? new LinearGradientBrush(
                System.Windows.Media.Color.FromArgb(36, 0, 0, 0),
                System.Windows.Media.Color.FromArgb(20, 0, 0, 0),
                new System.Windows.Point(0, 0), new System.Windows.Point(0, 1))
            : isBlood
                ? new LinearGradientBrush(
                    System.Windows.Media.Color.FromArgb(95, 220, 38, 38),
                    System.Windows.Media.Color.FromArgb(52, 136, 18, 28),
                    new System.Windows.Point(0, 0), new System.Windows.Point(0, 1))
                : isAurora
                    ? new LinearGradientBrush(
                        System.Windows.Media.Color.FromArgb(80, 56, 189, 248),
                        System.Windows.Media.Color.FromArgb(46, 124, 58, 237),
                        new System.Windows.Point(0, 0), new System.Windows.Point(1, 0))
                    : new LinearGradientBrush(
                        System.Windows.Media.Color.FromArgb(52, 255, 255, 255),
                        System.Windows.Media.Color.FromArgb(28, 255, 255, 255),
                        new System.Windows.Point(0, 0), new System.Windows.Point(0, 1));

        System.Windows.Media.Brush selBorder = _isLight
            ? new LinearGradientBrush(
                System.Windows.Media.Color.FromArgb(130, 255, 255, 255),
                System.Windows.Media.Color.FromArgb(40, 0, 0, 0),
                new System.Windows.Point(0, 0), new System.Windows.Point(0, 1))
            : isBlood
                ? new SolidColorBrush(System.Windows.Media.Color.FromArgb(115, 252, 120, 128))
                : isAurora
                    ? new SolidColorBrush(System.Windows.Media.Color.FromArgb(110, 140, 225, 255))
                    : new SolidColorBrush(System.Windows.Media.Color.FromArgb(78, 255, 255, 255));

        var titleBrush = new SolidColorBrush(_isLight ? System.Windows.Media.Color.FromRgb(22, 22, 26) : System.Windows.Media.Color.FromRgb(246, 246, 250));
        var subBrush = new SolidColorBrush(_isLight ? System.Windows.Media.Color.FromArgb(168, 48, 48, 56) : System.Windows.Media.Color.FromArgb(165, 212, 212, 224));
        var chevronBrush = new SolidColorBrush(_isLight ? System.Windows.Media.Color.FromArgb(190, 26, 26, 32) : System.Windows.Media.Color.FromArgb(220, 245, 245, 252));

        var viewItems = new List<DisplayResultItem>(_currentResults.Count);
        for (int i = 0; i < _currentResults.Count; i++)
        {
            var r = _currentResults[i];
            bool sel = (i == _selectedIndex);

            ImageSource? icon = r.Kind is ResultKind.Application or ResultKind.File or ResultKind.Folder or ResultKind.Document or ResultKind.Image or ResultKind.Video or ResultKind.Audio or ResultKind.Code
                ? _icons.GetIcon(r.Path, r.Kind == ResultKind.Folder)
                : null;

            // Keep rows ultra-clean like Image 1: only show subtitle for calc/web/cmd/actions/typos
            bool showSub = _actionsMode
                           || r.CorrectionHint is not null
                           || r.Kind is ResultKind.Calculator or ResultKind.UnitConversion or ResultKind.Command or ResultKind.DevTool or ResultKind.SystemStat or ResultKind.AIAction or ResultKind.Clipboard;

            viewItems.Add(new DisplayResultItem
            {
                Source = r,
                ShowSubtitle = showSub,
                IsSelected = sel,
                Icon = icon,
                FallbackGlyph = GlyphFor(r.Kind),
                FallbackBadgeBrush = BadgeBrushFor(r.Kind),
                RowBackground = sel ? selBg : System.Windows.Media.Brushes.Transparent,
                RowBorderBrush = sel ? selBorder : System.Windows.Media.Brushes.Transparent,
                TitleBrush = titleBrush,
                SubtitleBrush = subBrush,
                ChevronBrush = chevronBrush
            });
        }

        ResultsList.ItemsSource = viewItems;
    }

    private static string GlyphFor(ResultKind k) => k switch
    {
        ResultKind.Calculator or ResultKind.UnitConversion => "=",
        ResultKind.Web or ResultKind.Bookmark => "●",
        ResultKind.Command => ">",
        ResultKind.Clipboard => "⧉",
        ResultKind.DevTool => "{}",
        ResultKind.SystemStat => "◔",
        ResultKind.AIAction => "✦",
        ResultKind.Workflow => "⚡",
        _ => "•"
    };

    private System.Windows.Media.Brush BadgeBrushFor(ResultKind k) => k switch
    {
        ResultKind.Calculator or ResultKind.UnitConversion => new SolidColorBrush(System.Windows.Media.Color.FromRgb(48, 209, 88)),
        ResultKind.Web or ResultKind.Bookmark => new SolidColorBrush(_accentColor),
        ResultKind.Command => new SolidColorBrush(System.Windows.Media.Color.FromRgb(124, 58, 237)),
        ResultKind.AIAction => new SolidColorBrush(System.Windows.Media.Color.FromRgb(168, 85, 247)),
        _ => new SolidColorBrush(System.Windows.Media.Color.FromRgb(110, 118, 136)),
    };

    private void OnPreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            if (_actionsMode) { _actionsMode = false; RunSearchAsync(SearchBox.Text); }
            else HideSpotlight();
            e.Handled = true;
        }
        else if (e.Key == Key.Down && _currentResults.Count > 0)
        {
            _selectedIndex = (_selectedIndex + 1) % _currentResults.Count;
            RenderResults();
            e.Handled = true;
        }
        else if (e.Key == Key.Up && _currentResults.Count > 0)
        {
            _selectedIndex = (_selectedIndex - 1 + _currentResults.Count) % _currentResults.Count;
            RenderResults();
            e.Handled = true;
        }
        else if (e.Key == Key.Return && _currentResults.Count > 0)
        {
            ExecuteItem(_currentResults[_selectedIndex]);
            e.Handled = true;
        }
        else if (e.Key == Key.OemComma && Keyboard.Modifiers == ModifierKeys.Control)
        {
            OpenSettings();
            e.Handled = true;
        }
        else if ((e.Key == Key.Tab || (e.Key == Key.K && Keyboard.Modifiers == ModifierKeys.Control)) && _currentResults.Count > 0)
        {
            ToggleQuickActions();
            e.Handled = true;
        }
        else if (e.Key == Key.Space && Keyboard.Modifiers == ModifierKeys.Shift && _currentResults.Count > 0)
        {
            var sel = _currentResults[_selectedIndex];
            if (File.Exists(sel.Path) || Directory.Exists(sel.Path))
                new QuickLookWindow(sel.Path).Show();
            e.Handled = true;
        }
    }

    private void ToggleQuickActions()
    {
        if (_actionsMode)
        {
            _actionsMode = false;
            RunSearchAsync(SearchBox.Text);
            return;
        }
        var sel = _currentResults[_selectedIndex];
        _actionsMode = true;
        _currentResults =
        [
            new("act:open", ResultKind.Command, "Open", sel.Title, sel.Path, 100, "Actions", Payload: sel),
            new("act:ql", ResultKind.Command, "Quick Look Preview", "Preview without leaving Bloodlight", sel.Path, 90, "Actions", Payload: sel),
            new("act:loc", ResultKind.Command, "Open File Location", "Reveal in File Explorer", sel.Path, 80, "Actions", Payload: sel),
            new("act:copy", ResultKind.Command, "Copy Path", sel.Path, sel.Path, 70, "Actions", CopyValue: sel.Path),
            new("act:settings", ResultKind.Command, "Bloodlight Settings…", "Open preferences", "command:settings", 50, "Actions"),
        ];
        _selectedIndex = 0;
        RenderResults();
    }

    private void ExecuteItem(SearchResultItem item)
    {
        if (item.Id == "act:ql" && item.Payload is SearchResultItem qlTarget)
        {
            new QuickLookWindow(qlTarget.Path).Show();
            return;
        }
        if (item.Id == "act:loc" && item.Payload is SearchResultItem locTarget)
        {
            HideSpotlight();
            Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{locTarget.Path}\"") { UseShellExecute = true });
            return;
        }
        if (item.Id == "act:open" && item.Payload is SearchResultItem openTarget)
        {
            ExecuteItem(openTarget);
            return;
        }
        if (item.CopyValue is not null)
        {
            try { System.Windows.Clipboard.SetText(item.CopyValue); } catch { }
            HideSpotlight();
            return;
        }
        if (item.Kind == ResultKind.Workflow && item.Payload is WorkflowDefinition wf)
        {
            HideSpotlight();
            _workflows.Execute(wf);
            return;
        }
        if (item.Kind == ResultKind.AIAction && item.Payload is ParsedIntent intent)
        {
            HandleAiIntent(intent);
            return;
        }
        if (item.Path.StartsWith("command:"))
        {
            RunCommand(item.Path[8..], item.RequiresConfirmation);
            return;
        }

        HideSpotlight();
        try
        {
            Process.Start(new ProcessStartInfo(item.Path) { UseShellExecute = true });
            _ = Task.Run(() => _indexStore.IncrementLaunchCount(item.Path));
        }
        catch { }
    }

    private void HandleAiIntent(ParsedIntent intent)
    {
        switch (intent.Kind)
        {
            case LocalIntentKind.TopRamProcesses:
                _currentResults = _sysMon.TopMemoryProcesses(6).ToList();
                _selectedIndex = 0;
                RenderResults();
                break;
            case LocalIntentKind.RecentPdfs:
                _currentResults = _entries
                    .Where(e => e.Path.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase))
                    .OrderByDescending(e => e.LastModifiedUtcTicks)
                    .Take(6)
                    .Select(e => new SearchResultItem(e.Id, e.Kind, e.Name, e.Path, e.Path, 9000, "Recent PDFs"))
                    .ToList();
                _selectedIndex = 0;
                RenderResults();
                break;
            case LocalIntentKind.LargestFiles:
                _currentResults = _entries
                    .Where(e => e.SizeBytes > 0)
                    .OrderByDescending(e => e.SizeBytes)
                    .Take(6)
                    .Select(e => new SearchResultItem(e.Id, e.Kind, $"{e.Name} ({e.SizeBytes / 1_048_576.0:0.0} MB)", e.Path, e.Path, 9000, "Largest Files"))
                    .ToList();
                _selectedIndex = 0;
                RenderResults();
                break;
            case LocalIntentKind.StartFocus:
                _focusTimer.Start(25);
                HideSpotlight();
                break;
            case LocalIntentKind.LockPc:
                HideSpotlight();
                NativeMethods.LockWorkStation();
                break;
            case LocalIntentKind.OpenTaskManager:
                HideSpotlight();
                Process.Start(new ProcessStartInfo("taskmgr.exe") { UseShellExecute = true });
                break;
        }
    }

    private void RunCommand(string id, bool confirm)
    {
        if (confirm)
        {
            var r = System.Windows.MessageBox.Show($"Run potentially destructive command '{id}'?", "Bloodlight — Confirm", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No);
            if (r != MessageBoxResult.Yes) return;
        }
        switch (id)
        {
            case "settings": OpenSettings(); return;
            case "lock": HideSpotlight(); NativeMethods.LockWorkStation(); return;
            case "screenshot": HideSpotlight(); Process.Start(new ProcessStartInfo("ms-screenclip:") { UseShellExecute = true }); return;
            case "terminal": HideSpotlight(); Process.Start(new ProcessStartInfo("wt.exe") { UseShellExecute = true }); return;
            case "taskmgr": HideSpotlight(); Process.Start(new ProcessStartInfo("taskmgr.exe") { UseShellExecute = true }); return;
            case "ipconfig": HideSpotlight(); Process.Start(new ProcessStartInfo("cmd.exe", "/k ipconfig /all") { UseShellExecute = true }); return;
            case "windows_settings": HideSpotlight(); Process.Start(new ProcessStartInfo("ms-settings:") { UseShellExecute = true }); return;
            case "focus": _focusTimer.Start(25); HideSpotlight(); return;
            case "empty_bin": HideSpotlight(); NativeMethods.SHEmptyRecycleBin(IntPtr.Zero, null, NativeMethods.SHERB_NOCONFIRMATION | NativeMethods.SHERB_NOSOUND); return;
            case "restart": HideSpotlight(); Process.Start(new ProcessStartInfo("shutdown.exe", "/r /t 0") { UseShellExecute = true }); return;
            case "shutdown": HideSpotlight(); Process.Start(new ProcessStartInfo("shutdown.exe", "/s /t 0") { UseShellExecute = true }); return;
        }
    }

    public void OpenSettings()
    {
        if (_settingsWindow?.IsVisible == true) { _settingsWindow.Activate(); return; }
        _settingsWindow = new SettingsWindow(_settings, _settingsStore, _indexStats, updated =>
        {
            _settings = updated;
            _hotkey.Register(updated.Hotkey);
            _searchEngine.ConfigureCache(updated.CacheSize);
            _debounceTimer.Interval = TimeSpan.FromMilliseconds(Math.Max(0, updated.SearchDelayMs));
            if (updated.ClipboardEnabled) _clipTimer.Start(); else _clipTimer.Stop();
            var exe = Environment.ProcessPath;
            if (!string.IsNullOrEmpty(exe)) StartupManager.SetEnabled(updated.LaunchOnStartup, exe);
            _suppressNextCapture = false;
            ApplyTheme();
        }, () => _ = RefreshIndexAsync());
        _settingsWindow.Show();
    }

    private void OnClearClick(object sender, RoutedEventArgs e)
    {
        SearchBox.Clear();
        SearchBox.Focus();
    }

    private void OnShellSizeChanged(object sender, SizeChangedEventArgs e)
    {
        var w = Math.Max(0, ShellBorder.ActualWidth - ShellBorder.BorderThickness.Left - ShellBorder.BorderThickness.Right);
        var h = Math.Max(0, ShellBorder.ActualHeight - ShellBorder.BorderThickness.Top - ShellBorder.BorderThickness.Bottom);
        if (w > 0 && h > 0)
        {
            var clip = new RectangleGeometry(new Rect(0, 0, w, h), 25, 25);
            clip.Freeze();
            if (BackdropImage.Parent is FrameworkElement canvas)
            {
                canvas.Clip = clip;
            }
        }
    }

    private void OnRowClick(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.DataContext is DisplayResultItem item)
            ExecuteItem(item.Source);
    }

    public void Cleanup()
    {
        _hotkey.Dispose();
        _indexStore.Dispose();
        _trayIcon?.Dispose();
    }
}
