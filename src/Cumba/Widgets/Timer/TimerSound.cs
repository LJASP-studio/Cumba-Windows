using Cumba.Interop;
using Cumba.Shell;

namespace Cumba.Widgets;

/// <summary>
/// The short sound when a timer or a Pomodoro round ends (the Mac plays "Glass"): Windows'
/// own Calendar Reminder sound, so it follows the user's sound scheme and the system sounds'
/// volume, and stays quiet when they set that sound to none. Played off the UI thread.
/// </summary>
internal static class TimerSound
{
    private const string Alias = "Notification.Reminder";

    public static void Play(TimerOptions options)
    {
        if (!options.PlaysSounds)
        {
            return;
        }
        Task.Run(() =>
        {
            try
            {
                var flags = TimerNative.SND_ALIAS | TimerNative.SND_ASYNC | TimerNative.SND_NODEFAULT | TimerNative.SND_SYSTEM;
                if (!TimerNative.PlaySound(Alias, IntPtr.Zero, flags))
                {
                    Log.Write($"timer sound not played");
                }
            }
            catch (Exception e)
            {
                Log.Write($"timer sound failed: {e.GetType().Name} {e.Message}");
            }
        });
    }
}
