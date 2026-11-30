using Cumba.Interop;

namespace Cumba.Shell;

/// <summary>
/// When Cumba can't start, it says so instead of quitting silently (or, worse, staying alive
/// without a window and holding the single-instance lock): a message box with the log's path,
/// then the process ends, which lets the next start through.
/// </summary>
internal static class StartFailure
{
    private const string Fallback = "Cumba couldn't start. The log file may say why: {0}";

    public static void Show(Exception error)
    {
        Log.Write($"start failed {error}");
        Log.Finish();
        var path = Path.Combine(AppPaths.Logs, "cumba.log");
        string text;
        try
        {
            text = AppHost.Strings?.Format("win-start-failed", path) ?? string.Format(Fallback, path);
        }
        catch (FormatException)
        {
            text = string.Format(Fallback, path);
        }
        Native.MessageBoxW(IntPtr.Zero, text, "Cumba",
            Native.MB_OK | Native.MB_ICONERROR | Native.MB_SETFOREGROUND | Native.MB_TOPMOST);
        Environment.Exit(1);
    }
}
