using System.Runtime.InteropServices;

namespace Cumba.Interop;

/// <summary>Windows' event sounds (winmm's PlaySound, documented), for a timer or a Pomodoro round that ends.</summary>
internal static class TimerNative
{
    public const uint SND_ASYNC = 0x0001;
    public const uint SND_NODEFAULT = 0x0002;
    public const uint SND_ALIAS = 0x00010000;
    /// <summary>Plays in the system sounds' session, under their volume slider.</summary>
    public const uint SND_SYSTEM = 0x00200000;

    [DllImport("winmm.dll", EntryPoint = "PlaySoundW", CharSet = CharSet.Unicode, ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool PlaySound(string? sound, IntPtr module, uint flags);
}
