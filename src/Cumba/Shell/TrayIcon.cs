using System.Runtime.InteropServices;
using Cumba.Interop;

namespace Cumba.Shell;

internal enum TrayCommand
{
    Settings = 1,
    Pause = 2,
    ResetPanel = 3,
    Quit = 4,
}

/// <summary>
/// Cumba's icon in the notification area, Windows' counterpart of the Mac's menu bar icon,
/// with its menu: Settings…, Pause, Reset Panel, Quit Cumba. Its hidden top-level window
/// also hears the system broadcasts the notch follows (settings, displays, power, session).
/// </summary>
internal sealed class TrayIcon : IDisposable
{
    private const string WindowClass = "Cumba.Tray";
    private const uint IconId = 1;
    private const uint CallbackMessage = Native.WM_APP + 2;

    private readonly Native.WndProc windowProc;
    private readonly uint taskbarCreated;
    private readonly IntPtr hwnd;
    private IntPtr icon;
    private bool added;
    private bool isLight;
    private bool isPaused;
    private string tooltip = "Cumba";

    public TrayIcon()
    {
        windowProc = WindowProc;
        var instance = Native.GetModuleHandleW(null);
        var windowClass = new Native.WNDCLASSEXW
        {
            cbSize = (uint)Marshal.SizeOf<Native.WNDCLASSEXW>(),
            lpfnWndProc = Marshal.GetFunctionPointerForDelegate(windowProc),
            hInstance = instance,
            lpszClassName = WindowClass,
        };
        Native.RegisterClassExW(ref windowClass);
        // A real top-level window (never shown), not a message-only one: only these get the
        // WM_SETTINGCHANGE and TaskbarCreated broadcasts.
        hwnd = Native.CreateWindowExW((uint)Native.WS_EX_TOOLWINDOW, WindowClass, "Cumba", 0, 0, 0, 0, 0,
            IntPtr.Zero, IntPtr.Zero, instance, IntPtr.Zero);
        taskbarCreated = Native.RegisterWindowMessageW("TaskbarCreated");
        Native.WTSRegisterSessionNotification(hwnd, 0);
    }

    public IntPtr Handle => hwnd;

    /// <summary>A click on a menu item.</summary>
    public event Action<TrayCommand>? Command;

    /// <summary>Settings, the displays, the scale, power or the session changed.</summary>
    public event Action<uint>? SystemChanged;

    /// <summary>Menu item text, in the app's language, and the tooltip.</summary>
    public Func<TrayCommand, string> Text { get; set; } = c => c.ToString();

    public void Show(bool light, bool paused, string tip)
    {
        isLight = light;
        isPaused = paused;
        tooltip = tip;
        LoadIcon();
        var data = Data();
        if (!added)
        {
            added = Native.Shell_NotifyIconW(Native.NIM_ADD, ref data);
            data.uVersion = Native.NOTIFYICON_VERSION_4;
            Native.Shell_NotifyIconW(Native.NIM_SETVERSION, ref data);
        }
        else
        {
            Native.Shell_NotifyIconW(Native.NIM_MODIFY, ref data);
        }
    }

    /// <summary>The menu, at a screen point; returns after the user picks or dismisses it.</summary>
    public void ShowMenu(int x, int y)
    {
        var menu = Native.CreatePopupMenu();
        Native.AppendMenuW(menu, Native.MF_STRING, (UIntPtr)(uint)TrayCommand.Settings, Text(TrayCommand.Settings));
        Native.AppendMenuW(menu, Native.MF_SEPARATOR, UIntPtr.Zero, null);
        Native.AppendMenuW(menu, Native.MF_STRING | (isPaused ? Native.MF_CHECKED : 0), (UIntPtr)(uint)TrayCommand.Pause, Text(TrayCommand.Pause));
        Native.AppendMenuW(menu, Native.MF_STRING, (UIntPtr)(uint)TrayCommand.ResetPanel, Text(TrayCommand.ResetPanel));
        Native.AppendMenuW(menu, Native.MF_SEPARATOR, UIntPtr.Zero, null);
        Native.AppendMenuW(menu, Native.MF_STRING, (UIntPtr)(uint)TrayCommand.Quit, Text(TrayCommand.Quit));
        // The menu closes on a click elsewhere only if its owner is in front. Afterwards the
        // app that was in front gets the keyboard back, unless Settings opens.
        var previous = Native.GetForegroundWindow();
        Native.SetForegroundWindow(hwnd);
        var picked = Native.TrackPopupMenuEx(menu,
            Native.TPM_RIGHTBUTTON | Native.TPM_RETURNCMD | Native.TPM_NONOTIFY, x, y, hwnd, IntPtr.Zero);
        Native.PostMessageW(hwnd, Native.WM_NULL, IntPtr.Zero, IntPtr.Zero);
        Native.DestroyMenu(menu);
        if (picked != (int)TrayCommand.Settings && previous != IntPtr.Zero && previous != hwnd)
        {
            Native.SetForegroundWindow(previous);
        }
        if (picked != 0)
        {
            Command?.Invoke((TrayCommand)picked);
        }
    }

    private void LoadIcon()
    {
        var dpi = Native.GetDpiForWindow(hwnd);
        var width = Native.GetSystemMetricsForDpi(Native.SM_CXSMICON, dpi == 0 ? 96 : dpi);
        var height = Native.GetSystemMetricsForDpi(Native.SM_CYSMICON, dpi == 0 ? 96 : dpi);
        // A light taskbar takes the dark glyph and the other way round; paused is dimmed.
        var name = (isLight ? "tray-light" : "tray-dark") + (isPaused ? "-paused" : "") + ".ico";
        var next = Native.LoadImageW(IntPtr.Zero, AppPaths.Asset(name), Native.IMAGE_ICON, width, height, Native.LR_LOADFROMFILE);
        if (next == IntPtr.Zero)
        {
            return;
        }
        if (icon != IntPtr.Zero)
        {
            Native.DestroyIcon(icon);
        }
        icon = next;
    }

    private Native.NOTIFYICONDATAW Data() => new()
    {
        cbSize = (uint)Marshal.SizeOf<Native.NOTIFYICONDATAW>(),
        hWnd = hwnd,
        uID = IconId,
        uFlags = Native.NIF_MESSAGE | Native.NIF_ICON | Native.NIF_TIP | Native.NIF_SHOWTIP,
        uCallbackMessage = CallbackMessage,
        hIcon = icon,
        szTip = tooltip,
        szInfo = "",
        szInfoTitle = "",
    };

    private IntPtr WindowProc(IntPtr window, uint message, IntPtr wParam, IntPtr lParam)
    {
        if (message == CallbackMessage)
        {
            // Version 4: the event is in the low word of lParam, the anchor point in wParam.
            var e = (uint)(lParam.ToInt64() & 0xFFFF);
            if (e is Native.WM_CONTEXTMENU or Native.NIN_SELECT or Native.NIN_KEYSELECT)
            {
                ShowMenu(Native.LowWord(wParam), Native.HighWord(wParam));
            }
            return IntPtr.Zero;
        }
        if (message == taskbarCreated && taskbarCreated != 0)
        {
            // Explorer restarted: the icon has to be added again.
            added = false;
            Show(isLight, isPaused, tooltip);
            SystemChanged?.Invoke(message);
            return IntPtr.Zero;
        }
        switch (message)
        {
            case Native.WM_SETTINGCHANGE:
            case Native.WM_THEMECHANGED:
            case Native.WM_SYSCOLORCHANGE:
            case Native.WM_DISPLAYCHANGE:
            case Native.WM_DPICHANGED:
                SystemChanged?.Invoke(message);
                break;
            case Native.WM_POWERBROADCAST when wParam.ToInt64() == Native.PBT_APMRESUMEAUTOMATIC:
                SystemChanged?.Invoke(message);
                break;
            case Native.WM_WTSSESSION_CHANGE when wParam.ToInt64() == Native.WTS_SESSION_UNLOCK:
                SystemChanged?.Invoke(message);
                break;
        }
        return Native.DefWindowProcW(window, message, wParam, lParam);
    }

    public void Dispose()
    {
        if (added)
        {
            var data = Data();
            Native.Shell_NotifyIconW(Native.NIM_DELETE, ref data);
            added = false;
        }
        if (icon != IntPtr.Zero)
        {
            Native.DestroyIcon(icon);
            icon = IntPtr.Zero;
        }
        Native.WTSUnRegisterSessionNotification(hwnd);
        Native.DestroyWindow(hwnd);
    }
}
