using Microsoft.UI.Dispatching;

namespace Cumba.Shell;

/// <summary>
/// Runs work from Windows' threads on the UI thread. An exception there would end the app
/// without a word (the dispatcher fails fast), so it's written to the log and the app goes on.
/// </summary>
internal static class UiQueue
{
    public static void Post(this DispatcherQueue queue, string what, Action action) => queue.TryEnqueue(() =>
    {
        try
        {
            action();
        }
        catch (Exception e)
        {
            Log.Write($"{what} failed: {e}");
        }
    });
}
