using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media.Imaging;

namespace Bloodlight.App;

public partial class QuickLookWindow : Window
{
    private static readonly HashSet<string> ImageExts = new(StringComparer.OrdinalIgnoreCase) { ".png", ".jpg", ".jpeg", ".bmp", ".gif", ".webp", ".ico" };
    private static readonly HashSet<string> TextExts = new(StringComparer.OrdinalIgnoreCase)
    {
        ".txt", ".md", ".cs", ".json", ".xml", ".yaml", ".yml", ".toml", ".ini", ".cfg",
        ".log", ".csv", ".py", ".js", ".ts", ".html", ".css", ".sql", ".ps1", ".sh", ".swift", ".blood", ".h", ".c", ".cpp", ".rs", ".go"
    };

    public QuickLookWindow(string filePath)
    {
        InitializeComponent();
        TitleText.Text = Path.GetFileName(filePath);
        SubtitleText.Text = filePath;
        LoadPreview(filePath);
    }

    private void LoadPreview(string path)
    {
        if (!File.Exists(path))
        {
            InfoFallback.Text = Directory.Exists(path)
                ? $"Folder: {path}\n\nPress Enter in Bloodlight to open in File Explorer."
                : "Preview not available for this item.";
            InfoFallback.Visibility = Visibility.Visible;
            return;
        }

        var ext = Path.GetExtension(path);
        try
        {
            if (ImageExts.Contains(ext))
            {
                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.UriSource = new Uri(path);
                bmp.EndInit();
                PreviewImage.Source = bmp;
                PreviewImage.Visibility = Visibility.Visible;
            }
            else if (TextExts.Contains(ext))
            {
                using var reader = new StreamReader(path);
                var buf = new char[24000];
                int n = reader.ReadBlock(buf, 0, buf.Length);
                var content = new string(buf, 0, n);
                if (!reader.EndOfStream) content += "\n\n… (truncated preview)";
                PreviewText.Text = content;
                TextScroller.Visibility = Visibility.Visible;
            }
            else
            {
                var fi = new FileInfo(path);
                InfoFallback.Text = $"{fi.Name}\nType: {ext.ToUpperInvariant()}\nSize: {fi.Length / 1024.0:N1} KB\nModified: {fi.LastWriteTime:g}\n\nPress Enter to open with default application.";
                InfoFallback.Visibility = Visibility.Visible;
            }
        }
        catch (Exception ex)
        {
            InfoFallback.Text = $"Unable to preview file:\n{ex.Message}";
            InfoFallback.Visibility = Visibility.Visible;
        }
    }

    private void OnKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key is Key.Escape or Key.Space)
        {
            Close();
            e.Handled = true;
        }
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();
}
