using Cumba.Interop;
using Cumba.Shell;

namespace Cumba.Widgets.ClipHistory;

/// <summary>
/// New screenshots in Windows' Screenshots folder (Pictures\Screenshots, where Win+PrtScn
/// and the Snipping Tool save them), from file system events, never by polling. Only images
/// count; Windows keeps screen recordings elsewhere.
/// </summary>
internal sealed class ScreenshotWatcher : IDisposable
{
    private static readonly string[] ImageExtensions = [".png", ".jpg", ".jpeg"];

    /// <summary>The Snipping Tool writes the file under another name first and renames it a moment later.</summary>
    private static readonly TimeSpan Settle = TimeSpan.FromMilliseconds(600);

    private readonly object gate = new();
    private readonly HashSet<string> seen = new(StringComparer.OrdinalIgnoreCase);
    private FileSystemWatcher? watcher;

    /// <summary>A new screenshot's full path, on a thread-pool thread.</summary>
    public event Action<string>? Found;

    /// <summary>The folder's name as File Explorer shows it, once started.</summary>
    public string? FolderName { get; private set; }

    /// <summary>Starts watching; false when the folder can't be had. Reads the disk, so call it off the UI thread.</summary>
    public bool Start()
    {
        Stop();
        try
        {
            var folder = ClipboardNative.ScreenshotsPath();
            if (folder is null || !Directory.Exists(folder))
            {
                Log.Write($"screenshot folder unavailable");
                return false;
            }
            FolderName = ClipboardNative.DisplayName(folder);
            var next = new FileSystemWatcher(folder)
            {
                NotifyFilter = NotifyFilters.FileName,
                IncludeSubdirectories = false,
            };
            next.Created += (_, e) => Seen(e.FullPath);
            next.Renamed += (_, e) => Seen(e.FullPath);
            next.Error += (_, e) => Log.Write($"screenshot watcher error: {e.GetException().GetType().Name}");
            next.EnableRaisingEvents = true;
            lock (gate)
            {
                watcher = next;
                seen.Clear();
            }
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or PlatformNotSupportedException)
        {
            Log.Write($"screenshot folder can't be watched: {e.GetType().Name}");
            return false;
        }
    }

    public void Stop()
    {
        FileSystemWatcher? old;
        lock (gate)
        {
            old = watcher;
            watcher = null;
            seen.Clear();
        }
        old?.Dispose();
    }

    public void Dispose() => Stop();

    private async void Seen(string path)
    {
        try
        {
            if (!ImageExtensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase))
            {
                return;
            }
            lock (gate)
            {
                if (watcher is null || !seen.Add(path))
                {
                    return;
                }
            }
            await Task.Delay(Settle);
            if (File.Exists(path) && watcher is not null)
            {
                Found?.Invoke(path);
            }
        }
        catch (Exception e)
        {
            // From a thread-pool thread an exception would end the app.
            Log.Write($"screenshot event failed: {e.GetType().Name}");
        }
    }
}
