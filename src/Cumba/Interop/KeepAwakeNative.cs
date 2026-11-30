using System.Runtime.InteropServices;

namespace Cumba.Interop;

/// <summary>
/// SetThreadExecutionState (documented, kernel32): asks Windows to keep the system and the
/// display awake. The request belongs to the thread that makes it and ends with that thread.
/// </summary>
internal static class KeepAwakeNative
{
    public const uint ES_SYSTEM_REQUIRED = 0x00000001;
    public const uint ES_DISPLAY_REQUIRED = 0x00000002;
    public const uint ES_CONTINUOUS = 0x80000000;

    /// <summary>Returns the thread's previous state, or 0 when it failed.</summary>
    [DllImport("kernel32.dll", ExactSpelling = true)]
    public static extern uint SetThreadExecutionState(uint flags);
}
