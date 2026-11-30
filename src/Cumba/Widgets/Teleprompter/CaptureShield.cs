using System.Runtime.InteropServices;
using Cumba.Interop;
using Cumba.Shell;

namespace Cumba.Widgets.Teleprompter;

/// <summary>
/// Keeps a window out of screen sharing and recordings while anything holds it (a
/// teleprompter in each tab can), and lets it back in when the last one lets go. UI thread.
/// </summary>
internal static class CaptureShield
{
    private static readonly Dictionary<IntPtr, int> Holds = [];

    public static void Hold(IntPtr window)
    {
        if (window == IntPtr.Zero)
        {
            return;
        }
        var count = Holds.GetValueOrDefault(window) + 1;
        Holds[window] = count;
        if (count == 1)
        {
            Apply(window, TeleprompterNative.WDA_EXCLUDEFROMCAPTURE);
        }
    }

    public static void Release(IntPtr window)
    {
        if (!Holds.TryGetValue(window, out var count))
        {
            return;
        }
        if (count > 1)
        {
            Holds[window] = count - 1;
            return;
        }
        Holds.Remove(window);
        Apply(window, TeleprompterNative.WDA_NONE);
    }

    private static void Apply(IntPtr window, uint affinity)
    {
        if (TeleprompterNative.SetWindowDisplayAffinity(window, affinity))
        {
            Log.Write($"capture {(affinity == TeleprompterNative.WDA_NONE ? "allowed" : "excluded")}");
        }
        else
        {
            Log.Write($"display affinity failed: {Marshal.GetLastWin32Error()}");
        }
    }
}
