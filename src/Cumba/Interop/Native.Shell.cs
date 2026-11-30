using System.Runtime.InteropServices;

namespace Cumba.Interop;

/// <summary>Message boxes, notification balloons and pointer tracking.</summary>
internal static partial class Native
{
    public const uint MB_OK = 0x0;
    public const uint MB_ICONERROR = 0x10;
    public const uint MB_SETFOREGROUND = 0x10000;
    public const uint MB_TOPMOST = 0x40000;

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    public static extern int MessageBoxW(IntPtr owner, string text, string caption, uint type);

    public const uint NIF_INFO = 0x10;
    public const uint NIIF_USER = 0x4;
    public const uint NIIF_LARGE_ICON = 0x20;
    public const uint NIIF_RESPECT_QUIET_TIME = 0x80;

    public const uint SWP_SHOWWINDOW = 0x0040;
}
