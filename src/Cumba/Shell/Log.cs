using System.Globalization;
using System.Threading.Channels;

namespace Cumba.Shell;

/// <summary>
/// A plain text log in the data folder (Logs\cumba.log), written off the UI thread. It holds
/// what the app did, never personal data, and is never sent anywhere.
/// </summary>
internal static class Log
{
    private const long MaxSize = 1024 * 1024;
    private static readonly Channel<string> Lines = Channel.CreateUnbounded<string>(
        new UnboundedChannelOptions { SingleReader = true });
    private static Task? writer;

    public static void Start()
    {
        writer ??= Task.Run(WriteLinesAsync);
    }

    public static void Write(FormattableString line)
    {
        var stamp = DateTime.Now.ToString("HH:mm:ss.fff", CultureInfo.InvariantCulture);
        Lines.Writer.TryWrite($"{stamp} {FormattableString.Invariant(line)}");
    }

    /// <summary>Writes what is left; called once when the app quits.</summary>
    public static void Finish()
    {
        Lines.Writer.TryComplete();
        writer?.Wait(TimeSpan.FromSeconds(1));
    }

    private static async Task WriteLinesAsync()
    {
        try
        {
            Directory.CreateDirectory(AppPaths.Logs);
            var path = Path.Combine(AppPaths.Logs, "cumba.log");
            if (File.Exists(path) && new FileInfo(path).Length > MaxSize)
            {
                File.Move(path, Path.Combine(AppPaths.Logs, "cumba.old.log"), overwrite: true);
            }
            await using var stream = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite);
            await using var output = new StreamWriter(stream) { AutoFlush = true };
            await output.WriteLineAsync($"--- Cumba {typeof(Log).Assembly.GetName().Version} pid={Environment.ProcessId}");
            await foreach (var line in Lines.Reader.ReadAllAsync())
            {
                await output.WriteLineAsync(line);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Without a log the app still works.
        }
    }
}
