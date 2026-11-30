using Cumba.Core.Agents;
using Cumba.Shell;
using Microsoft.UI.Dispatching;

namespace Cumba.Agents;

/// <summary>
/// Tells when a Claude Code transcript grows, and whether it then ends in an interrupt (a turn
/// you stopped sends no Stop hook). Windows reports the writes; the file's end is read off the
/// UI thread at most once a second, and only while the watcher is kept. Nothing is logged.
/// </summary>
internal sealed class TranscriptWatcher
{
    private static readonly TimeSpan ReadInterval = TimeSpan.FromSeconds(1);

    private readonly DispatcherQueue queue;
    private readonly Action<bool> onWrite;
    private readonly Lock gate = new();
    private FileSystemWatcher? watcher;
    private string? file;
    private bool stopped;
    private bool readPending;
    private DateTime lastRead = DateTime.MinValue;

    /// <param name="onWrite">Called on the UI thread after a write: true when the turn was interrupted.</param>
    public TranscriptWatcher(DispatcherQueue queue, string path, string home, Action<bool> onWrite)
    {
        this.queue = queue;
        this.onWrite = onWrite;
        // Checking the path and opening the folder touch the disk, so they happen off the UI thread.
        _ = Task.Run(() => Start(path, home));
    }

    public void Stop()
    {
        FileSystemWatcher? old;
        lock (gate)
        {
            stopped = true;
            old = watcher;
            watcher = null;
        }
        old?.Dispose();
    }

    private void Start(string path, string home)
    {
        try
        {
            if (TranscriptReader.Allowed(path, home) is not { } allowed || Path.GetDirectoryName(allowed) is not { } folder)
            {
                return;
            }
            var created = new FileSystemWatcher(folder, Path.GetFileName(allowed))
            {
                NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size,
                IncludeSubdirectories = false,
            };
            created.Changed += (_, _) => ScheduleRead();
            lock (gate)
            {
                if (stopped)
                {
                    created.Dispose();
                    return;
                }
                file = allowed;
                watcher = created;
                created.EnableRaisingEvents = true;
            }
        }
        catch (Exception e) when (e is IOException or ArgumentException or UnauthorizedAccessException or PlatformNotSupportedException)
        {
            Log.Write($"transcript watcher unavailable: {e.GetType().Name}");
        }
    }

    private void ScheduleRead()
    {
        TimeSpan wait;
        lock (gate)
        {
            if (stopped || readPending)
            {
                return;
            }
            readPending = true;
            wait = ReadInterval - (DateTime.UtcNow - lastRead);
        }
        _ = Task.Delay(wait > TimeSpan.Zero ? wait : TimeSpan.Zero).ContinueWith(_ => Read(), TaskScheduler.Default);
    }

    private void Read()
    {
        string? path;
        lock (gate)
        {
            if (stopped)
            {
                return;
            }
            readPending = false;
            lastRead = DateTime.UtcNow;
            path = file;
        }
        if (path is null)
        {
            return;
        }
        var interrupted = TranscriptReader.EndsInInterrupt(path);
        queue.Post("transcript change", () =>
        {
            bool isStopped;
            lock (gate)
            {
                isStopped = stopped;
            }
            if (!isStopped)
            {
                onWrite(interrupted);
            }
        });
    }
}
