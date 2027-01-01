using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace Bloodlight.Infrastructure;

public static class DwmHelper
{
    public const int DWMWCP_DONOTROUND = 1;
    public const int DWMWA_COLOR_NONE = unchecked((int)0xFFFFFFFE);

    /// <summary>
    /// Removes Windows 11's sharp rectangular frame/border around WPF AllowsTransparency=True
    /// windows so our custom 26px Liquid Glass pill and drop shadow render cleanly with zero box artifacts.
    /// </summary>
    public static void ClearNativeFrame(Window window)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero) return;

        int corner = DWMWCP_DONOTROUND;
        NativeMethods.DwmSetWindowAttribute(hwnd, NativeMethods.DWMWA_WINDOW_CORNER_PREFERENCE, ref corner, sizeof(int));

        int borderNone = DWMWA_COLOR_NONE;
        NativeMethods.DwmSetWindowAttribute(hwnd, NativeMethods.DWMWA_BORDER_COLOR, ref borderNone, sizeof(int));

        int backdrop = NativeMethods.DWMSBT_NONE;
        NativeMethods.DwmSetWindowAttribute(hwnd, NativeMethods.DWMWA_SYSTEMBACKDROP_TYPE, ref backdrop, sizeof(int));
    }

    public static void ApplySpotlightGlass(Window window, bool isDark, bool enableBlur, System.Windows.Media.Color borderColor)
    {
        ClearNativeFrame(window);
    }

    public static bool SystemPrefersLight()
    {
        try
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            var val = key?.GetValue("AppsUseLightTheme");
            return val is int i && i == 1;
        }
        catch
        {
            return false;
        }
    }
}
