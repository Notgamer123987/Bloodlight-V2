using System.Windows;
using System.Windows.Interop;
using Microsoft.Win32;

namespace Bloodlight.Infrastructure;

public sealed class GlobalHotkeyManager : IDisposable
{
    private const int HotkeyId = 0xB101;
    private HwndSource? _source;
    private IntPtr _hwnd;
    private bool _registered;

    public string ActiveShortcut { get; private set; } = "Unavailable";
    public event Action? Pressed;

    public void Attach(Window window)
    {
        _hwnd = new WindowInteropHelper(window).EnsureHandle();
        _source = HwndSource.FromHwnd(_hwnd);
        _source?.AddHook(WndProc);
    }

    public bool Register(string shortcut)
    {
        Unregister();
        if (_hwnd == IntPtr.Zero) return false;

        var (mods, vk) = ParseShortcut(shortcut);
        if (NativeMethods.RegisterHotKey(_hwnd, HotkeyId, mods | NativeMethods.MOD_NOREPEAT, vk))
        {
            _registered = true;
            ActiveShortcut = shortcut;
            return true;
        }
        // Fallback to Ctrl+Alt+Space
        if (NativeMethods.RegisterHotKey(_hwnd, HotkeyId, NativeMethods.MOD_CONTROL | NativeMethods.MOD_ALT | NativeMethods.MOD_NOREPEAT, 0x20))
        {
            _registered = true;
            ActiveShortcut = "Ctrl+Alt+Space";
            return true;
        }
        ActiveShortcut = "In use";
        return false;
    }

    public void Unregister()
    {
        if (_registered && _hwnd != IntPtr.Zero)
        {
            NativeMethods.UnregisterHotKey(_hwnd, HotkeyId);
            _registered = false;
        }
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == NativeMethods.WM_HOTKEY && wParam.ToInt32() == HotkeyId)
        {
            Pressed?.Invoke();
            handled = true;
        }
        return IntPtr.Zero;
    }

    private static (uint Mods, uint Vk) ParseShortcut(string s)
    {
        uint mods = 0;
        uint vk = 0x20; // VK_SPACE
        foreach (var raw in s.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            switch (raw.ToLowerInvariant())
            {
                case "alt": mods |= NativeMethods.MOD_ALT; break;
                case "ctrl": case "control": mods |= NativeMethods.MOD_CONTROL; break;
                case "shift": mods |= NativeMethods.MOD_SHIFT; break;
                case "win": mods |= NativeMethods.MOD_WIN; break;
                case "space": vk = 0x20; break;
                default:
                    if (raw.Length == 1) vk = char.ToUpperInvariant(raw[0]);
                    break;
            }
        }
        if (mods == 0) mods = NativeMethods.MOD_ALT;
        return (mods, vk);
    }

    public void Dispose()
    {
        Unregister();
        _source?.RemoveHook(WndProc);
    }
}

public static class StartupManager
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "Bloodlight-CS";

    public static void SetEnabled(bool enabled, string exePath)
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKey);
            if (enabled) key.SetValue(ValueName, $"\"{exePath}\"");
            else key.DeleteValue(ValueName, throwOnMissingValue: false);
        }
        catch { }
    }
}
