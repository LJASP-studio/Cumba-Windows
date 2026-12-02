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
/// which opens Cumba's menu (<see cref="MenuHost"/>). Its hidden top-level window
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

    /// <summary>A click or Shift+F10 on the icon asks for the menu, at this screen point.</summary>
    public event Action<int, int>? MenuRequested;

    /// <summary>A hot key registered on <see cref="Handle"/> was pressed: its id.</summary>
    public event Action<int>? HotKey;

    /// <summary>Settings, the displays, the scale, power or the session changed.</summary>
    public event Action<uint>? SystemChanged;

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

    /// <summary>
    /// A one-time notice from the icon, shown by Windows as a notification (quiet hours and
    /// Focus are respected).
    /// </summary>
    public void Notify(string title, string text)
    {
        if (!added)
        {
            return;
        }
        var data = Data();
        data.uFlags |= Native.NIF_INFO;
        data.szInfoTitle = title;
        data.szInfo = text;
        data.dwInfoFlags = Native.NIIF_RESPECT_QUIET_TIME;
        Native.Shell_NotifyIconW(Native.NIM_MODIFY, ref data);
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
                // The click gives this process the right to bring a window to the front.
                MenuRequested?.Invoke(Native.LowWord(wParam), Native.HighWord(wParam));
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
        if (message == Native.WM_HOTKEY)
        {
            HotKey?.Invoke((int)wParam.ToInt64());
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
