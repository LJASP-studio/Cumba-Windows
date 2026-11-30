using System.Runtime.InteropServices;

namespace Cumba.Interop;

/// <summary>
/// Leaving a window out of screen sharing and recordings: SetWindowDisplayAffinity with
/// WDA_EXCLUDEFROMCAPTURE (Windows 10 2004 and later). The window stays on the screen.
/// </summary>
internal static class TeleprompterNative
{
    public const uint WDA_NONE = 0x00000000;
    public const uint WDA_EXCLUDEFROMCAPTURE = 0x00000011;

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool SetWindowDisplayAffinity(IntPtr hwnd, uint affinity);
}
