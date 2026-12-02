using System.Runtime.InteropServices;

namespace Cumba.Interop;

/// <summary>
/// Power requests (documented, kernel32): keep the system and the display awake under a name
/// that powercfg /requests shows. Windows ends them when the handle closes or Cumba quits.
/// </summary>
internal static class KeepAwakeNative
{
    public const uint POWER_REQUEST_CONTEXT_VERSION = 0;
    public const uint POWER_REQUEST_CONTEXT_SIMPLE_STRING = 0x1;

    public enum PowerRequestType
    {
        DisplayRequired = 0,
        SystemRequired = 1,
    }

    /// <summary>REASON_CONTEXT with its simple string; the padding covers the union's detailed form.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct ReasonContext
    {
        public uint Version;
        public uint Flags;
        public IntPtr SimpleReasonString;
        public IntPtr Padding1;
        public IntPtr Padding2;
    }

    /// <summary>Returns INVALID_HANDLE_VALUE when it fails.</summary>
    [DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)]
    public static extern IntPtr PowerCreateRequest(ref ReasonContext context);

    [DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool PowerSetRequest(IntPtr request, PowerRequestType type);

    [DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool PowerClearRequest(IntPtr request, PowerRequestType type);

    [DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool CloseHandle(IntPtr handle);
}
