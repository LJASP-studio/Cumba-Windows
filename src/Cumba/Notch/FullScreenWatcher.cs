using System.Runtime.InteropServices;
using Cumba.Interop;
using Cumba.Shell;

namespace Cumba.Notch;

/// <summary>
/// Tells the notch when a full-screen app takes the screen, without polling and without a
/// mouse or keyboard hook: foreground changes (out of context) catch it at once, and the
/// shell's app bar notification (ABN_FULLSCREENAPP) is the reliable signal when it ends.
/// </summary>
internal sealed class FullScreenWatcher : IDisposable
{
    public const uint AppBarCallback = Native.WM_APP + 1;

    private readonly IntPtr hwnd;
    private readonly Native.WinEventProc foregroundProc;
    private IntPtr foregroundHook;
    private bool appBarRegistered;
    private bool shellSaysFullScreen;

    public FullScreenWatcher(IntPtr hwnd)
    {
        this.hwnd = hwnd;
        foregroundProc = OnForegroundChanged;
    }

    public event Action<bool>? Changed;

    public bool IsFullScreen { get; private set; }

    public void Start()
    {
        if (foregroundHook != IntPtr.Zero)
        {
            return;
        }
        var data = AppBarData();
        data.uCallbackMessage = AppBarCallback;
        appBarRegistered = Native.SHAppBarMessage(Native.ABM_NEW, ref data) != UIntPtr.Zero;
        foregroundHook = Native.SetWinEventHook(
            Native.EVENT_SYSTEM_FOREGROUND, Native.EVENT_SYSTEM_FOREGROUND, IntPtr.Zero, foregroundProc,
            0, 0, Native.WINEVENT_OUTOFCONTEXT | Native.WINEVENT_SKIPOWNPROCESS);
        Log.Write($"full screen watcher appbar={appBarRegistered} hook={foregroundHook != IntPtr.Zero}");
        Evaluate();
    }

    public void Stop()
    {
        if (foregroundHook != IntPtr.Zero)
        {
            Native.UnhookWinEvent(foregroundHook);
            foregroundHook = IntPtr.Zero;
        }
        if (appBarRegistered)
        {
            var data = AppBarData();
            Native.SHAppBarMessage(Native.ABM_REMOVE, ref data);
            appBarRegistered = false;
        }
        shellSaysFullScreen = false;
        if (IsFullScreen)
        {
            IsFullScreen = false;
            Changed?.Invoke(false);
        }
    }

    /// <summary>The notch window passes on the shell's app bar callback.</summary>
    public void OnAppBarMessage(IntPtr wParam, IntPtr lParam)
    {
        if (wParam.ToInt32() != Native.ABN_FULLSCREENAPP)
        {
            return;
        }
        shellSaysFullScreen = lParam != IntPtr.Zero;
        Evaluate();
    }

    private void OnForegroundChanged(
        IntPtr hook, uint eventType, IntPtr target, int idObject, int idChild, uint thread, uint time) => Evaluate();

    private void Evaluate()
    {
        var fullScreen = shellSaysFullScreen || ForegroundCoversMonitor();
        if (fullScreen == IsFullScreen)
        {
            return;
        }
        IsFullScreen = fullScreen;
        Log.Write($"full screen {fullScreen}");
        Changed?.Invoke(fullScreen);
    }

    private bool ForegroundCoversMonitor()
    {
        var foreground = Native.GetForegroundWindow();
        if (foreground == IntPtr.Zero || foreground == hwnd || foreground == Native.GetShellWindow()
            || foreground == Native.GetDesktopWindow() || Native.IsZoomed(foreground))
        {
            return false;
        }
        // The desktop and the taskbar are not apps.
        if (Native.ClassName(foreground) is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd")
        {
            return false;
        }
        if (!Native.GetWindowRect(foreground, out var rect))
        {
            return false;
        }
        // Only a window filling the notch's own display; one on another display leaves it be.
        var monitor = Native.MonitorFromWindow(foreground, Native.MONITOR_DEFAULTTOPRIMARY);
        if (monitor != Native.MonitorFromWindow(hwnd, Native.MONITOR_DEFAULTTONEAREST))
        {
            return false;
        }
        var info = new Native.MONITORINFO { cbSize = Marshal.SizeOf<Native.MONITORINFO>() };
        if (!Native.GetMonitorInfo(monitor, ref info))
        {
            return false;
        }
        var m = info.rcMonitor;
        return rect.Left <= m.Left && rect.Top <= m.Top && rect.Right >= m.Right && rect.Bottom >= m.Bottom;
    }

    private Native.APPBARDATA AppBarData() => new()
    {
        cbSize = (uint)Marshal.SizeOf<Native.APPBARDATA>(),
        hWnd = hwnd,
    };

    public void Dispose() => Stop();
}
