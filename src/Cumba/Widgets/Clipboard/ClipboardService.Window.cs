using System.Runtime.InteropServices;
using Cumba.Interop;
using Cumba.Shell;

namespace Cumba.Widgets.ClipHistory;

internal sealed partial class ClipboardService
{
    /// <summary>A message-only window: it never shows and only hears the clipboard notification.</summary>
    private static IntPtr CreateWindow()
    {
        var instance = Native.GetModuleHandleW(null);
        var windowClass = new Native.WNDCLASSEXW
        {
            cbSize = (uint)Marshal.SizeOf<Native.WNDCLASSEXW>(),
            lpfnWndProc = Marshal.GetFunctionPointerForDelegate(Procedure),
            hInstance = instance,
            lpszClassName = WindowClass,
        };
        Native.RegisterClassExW(ref windowClass);
        return Native.CreateWindowExW(0, WindowClass, "", 0, 0, 0, 0, 0, ClipboardNative.HWND_MESSAGE, IntPtr.Zero, instance, IntPtr.Zero);
    }

    private static IntPtr WindowProc(IntPtr window, uint message, IntPtr wParam, IntPtr lParam)
    {
        if (message == ClipboardNative.WM_CLIPBOARDUPDATE)
        {
            // Read after the message, never inside it.
            if (Current is { } service)
            {
                service.queue.Post("clipboard update", service.OnClipboardUpdate);
            }
            return IntPtr.Zero;
        }
        return Native.DefWindowProcW(window, message, wParam, lParam);
    }
}
