namespace Cumba.Shell;

/// <summary>
/// Writes and deletes the app's files off the UI thread. A later change to the same file
/// replaces one still waiting, so a slider drag ends in one write.
/// </summary>
internal sealed class FileWriter
{
    private readonly Lock gate = new();
    private readonly SemaphoreSlim disk = new(1, 1);
    private readonly Dictionary<string, Pending> pending = [];

    /// <summary>Text to write, or null to delete the file.</summary>
    private sealed record Pending(int Version, string? Content, CancellationTokenSource Delay);

    private int version;

    public void Write(string path, string content, TimeSpan delay) => Queue(path, content, delay);

    public void Delete(string path) => Queue(path, null, TimeSpan.Zero);

    /// <summary>Does everything still waiting at once; called when the app quits.</summary>
    public void Flush()
    {
        List<(string Path, Pending Item)> all;
        lock (gate)
        {
            all = pending.Select(p => (p.Key, p.Value)).ToList();
        }
        foreach (var (path, item) in all)
        {
            item.Delay.Cancel();
        }
        Task.Run(async () =>
        {
            foreach (var (path, item) in all)
            {
                await CommitAsync(path, item.Version).ConfigureAwait(false);
            }
        }).Wait(TimeSpan.FromSeconds(3));
    }

    private void Queue(string path, string? content, TimeSpan delay)
    {
        Pending item;
        lock (gate)
        {
            if (pending.TryGetValue(path, out var previous))
            {
                previous.Delay.Cancel();
            }
            item = new Pending(++version, content, new CancellationTokenSource());
            pending[path] = item;
        }
        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(delay, item.Delay.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            await CommitAsync(path, item.Version).ConfigureAwait(false);
        });
    }

    private async Task CommitAsync(string path, int itemVersion)
    {
        await disk.WaitAsync().ConfigureAwait(false);
        try
        {
            Pending? item;
            lock (gate)
            {
                // Only the latest change of a file is written.
                if (!pending.TryGetValue(path, out item) || item.Version != itemVersion)
                {
                    return;
                }
                pending.Remove(path);
            }
            if (item.Content is null)
            {
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
                Log.Write($"deleted {Path.GetFileName(path)}");
                return;
            }
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var temporary = path + ".tmp";
            await File.WriteAllTextAsync(temporary, item.Content).ConfigureAwait(false);
            File.Move(temporary, path, overwrite: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Write($"write failed {Path.GetFileName(path)}: {e.Message}");
        }
        finally
        {
            disk.Release();
        }
    }
}
