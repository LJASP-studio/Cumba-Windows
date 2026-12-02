using System.IO.Pipes;
using System.Text.Json.Nodes;
using Cumba.Agents;
using Cumba.Core.Scripts;

namespace Cumba.Scripts;

/// <summary>
/// <c>Cumba.exe --activity ...</c>: no window, no WinUI. Sends one activity to the running
/// Cumba over the private pipe and exits with its answer (<see cref="ScriptAnswer"/>): 0 when
/// it's shown or Cumba isn't running, 2 for a bad request, 3 for a wrong token, 4 when
/// scripts are off.
/// </summary>
internal static class ActivityClient
{
    private const string RunningMutex = @"Local\LJASP.Cumba";

    public static int Run(string[] args)
    {
        try
        {
            if (ScriptCommand.Parse(args) is not { } command)
            {
                return (int)ScriptAnswer.Invalid;
            }
            var body = command.Body is { } built ? HookPipe.Utf8.GetBytes(built.ToJsonString()) : ReadInput();
            if (body is null)
            {
                return (int)ScriptAnswer.Invalid;
            }
            if (!Mutex.TryOpenExisting(RunningMutex, out var running))
            {
                return (int)ScriptAnswer.Done;
            }
            running.Dispose();
            var token = command.Token ?? Environment.GetEnvironmentVariable(ScriptToken.EnvironmentVariable);
            return Send(token, body);
        }
        catch (Exception)
        {
            return (int)ScriptAnswer.Done;
        }
    }

    private static int Send(string? token, byte[] body)
    {
        using var pipe = new NamedPipeClientStream(".", HookPipe.Name, PipeDirection.InOut, PipeOptions.CurrentUserOnly | PipeOptions.Asynchronous);
        try
        {
            pipe.Connect(1000);
        }
        catch (TimeoutException)
        {
            // Cumba runs, but its pipe is closed: no hooks and scripts off.
            return (int)ScriptAnswer.Off;
        }
        var header = new JsonObject { ["v"] = 1, ["kind"] = "activity", ["token"] = token };
        using var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        HookPipe.WriteFrameAsync(pipe, HookPipe.Utf8.GetBytes(header.ToJsonString()), cancel.Token).GetAwaiter().GetResult();
        HookPipe.WriteFrameAsync(pipe, body, cancel.Token).GetAwaiter().GetResult();
        var reply = HookPipe.ReadFrameAsync(pipe, 16, cancel.Token).GetAwaiter().GetResult();
        return reply is not null && int.TryParse(HookPipe.Utf8.GetString(reply), out var code) && Enum.IsDefined(typeof(ScriptAnswer), code)
            ? code
            : (int)ScriptAnswer.Done;
    }

    /// <summary>The Mac's JSON body from a pipe or file; null without one (never waits on a console).</summary>
    private static byte[]? ReadInput()
    {
        if (!Console.IsInputRedirected)
        {
            return null;
        }
        var reading = Task.Run(() =>
        {
            using var input = Console.OpenStandardInput();
            using var buffer = new MemoryStream();
            var chunk = new byte[4096];
            int read;
            // One byte past the limit is enough to know it's too long.
            while (buffer.Length <= ScriptActivity.MaxBody && (read = input.Read(chunk)) > 0)
            {
                buffer.Write(chunk, 0, read);
            }
            return buffer.ToArray();
        });
        return reading.Wait(TimeSpan.FromSeconds(5)) ? reading.Result : null;
    }
}
