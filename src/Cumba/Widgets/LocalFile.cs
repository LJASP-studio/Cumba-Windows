using Cumba.Shell;

namespace Cumba.Widgets;

/// <summary>
/// A widget's own file in Cumba's folder, read off the UI thread. A file that can't be read
/// as one is set aside (renamed with ".damaged" and the time) rather than written over, so
/// nothing the user typed is lost.
/// </summary>
internal static class LocalFile
{
    /// <summary>Null when there's no file yet or it was set aside.</summary>
    public static Task<T?> ReadAsync<T>(string path, Func<string, T?> parse) where T : class => Task.Run(() =>
    {
        try
        {
            if (!File.Exists(path))
            {
                return null;
            }
            if (parse(File.ReadAllText(path)) is { } read)
            {
                return read;
            }
            var aside = $"{path}.damaged-{DateTime.Now:yyyyMMdd-HHmmss}";
            File.Move(path, aside);
            Log.Write($"{Path.GetFileName(path)} unreadable, set aside");
            return null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Write($"{Path.GetFileName(path)} not read: {e.GetType().Name}");
            return null;
        }
    });
}
