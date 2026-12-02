using Microsoft.UI.Dispatching;
using Windows.ApplicationModel.DataTransfer;

namespace Cumba.Shell;

/// <summary>
/// Copies a secret as the Mac does: kept out of Windows' clipboard history and cloud sync,
/// and cleared after 60 seconds unless something else was copied meanwhile. Not flushed, so
/// it also goes when Cumba quits.
/// </summary>
internal static class PrivateCopy
{
    private static readonly TimeSpan Lifetime = TimeSpan.FromSeconds(60);
    private static UiTimer? timer;
    private static string? copied;

    /// <summary>False when the clipboard couldn't be set (another app holds it open).</summary>
    public static bool Set(string text, DispatcherQueue queue)
    {
        var package = new DataPackage { RequestedOperation = DataPackageOperation.Copy };
        package.SetText(text);
        try
        {
            if (!Clipboard.SetContentWithOptions(package, new ClipboardContentOptions { IsAllowedInHistory = false, IsRoamable = false }))
            {
                return false;
            }
        }
        catch (Exception e)
        {
            Log.Write($"private copy failed: {e.GetType().Name}");
            return false;
        }
        copied = text;
        timer ??= new UiTimer(queue);
        timer.Start(Lifetime, () => _ = ClearAsync());
        return true;
    }

    private static async Task ClearAsync()
    {
        var mine = copied;
        copied = null;
        try
        {
            var content = Clipboard.GetContent();
            if (mine is not null && content.Contains(StandardDataFormats.Text) && await content.GetTextAsync() == mine)
            {
                Clipboard.Clear();
            }
        }
        catch (Exception e)
        {
            Log.Write($"private copy not cleared: {e.GetType().Name}");
        }
    }
}
