using System.IO.Pipes;
using System.Text.Json.Nodes;
using Cumba.Core.Agents;

namespace Cumba.Agents;

/// <summary>
/// <c>Cumba.exe --hook claude|codex</c>, the command Claude Code and Codex run for each hook
/// event. It reads the event from stdin, hands it to the running Cumba and prints the answer
/// (a permission decision, or nothing). It never opens a window or loads WinUI, and it always
/// exits with 0: when Cumba isn't running, the agent carries on as if there were no hook.
/// </summary>
internal static class HookClient
{
    /// <summary>The app's single-instance mutex; when it doesn't exist Cumba isn't running.</summary>
    private const string RunningMutex = @"Local\LJASP.Cumba";

    public static int Run(string agentKey)
    {
        try
        {
            if (AgentKinds.FromKey(agentKey) is not { } agent || !Mutex.TryOpenExisting(RunningMutex, out var running))
            {
                return 0;
            }
            running.Dispose();
            var body = ReadInput();
            if (body is null || body.Length == 0)
            {
                return 0;
            }
            var answer = Send(agent, body);
            if (answer is { Length: > 0 })
            {
                using var output = Console.OpenStandardOutput();
                output.Write(answer);
                output.Flush();
            }
        }
        catch (Exception)
        {
            // Whatever goes wrong, the agent must not see a failed hook.
        }
        return 0;
    }

    /// <summary>
    /// A Claude Code older than 2.1.139 doesn't know a hook's "args" and runs the bare
    /// Cumba.exe with the event on stdin. That isn't the user starting Cumba, so it must not
    /// bring Settings forward: true when stdin is a pipe or file that holds a hook event.
    /// Started from Explorer or a shortcut, Cumba has no stdin and nothing is read.
    /// </summary>
    public static bool IsBareHookCall()
    {
        try
        {
            var handle = GetStdHandle(StdInput);
            if (handle == 0 || handle == -1 || GetFileType(handle) is not (FileTypeDisk or FileTypePipe))
            {
                return false;
            }
            // The agent writes the event at once and closes the pipe; a stdin that stays open
            // and silent isn't a hook.
            var read = Task.Run(ReadInput);
            if (!read.Wait(TimeSpan.FromMilliseconds(500)) || read.Result is not { Length: > 0 } body)
            {
                return false;
            }
            return JsonNode.Parse(body) is JsonObject obj && obj["hook_event_name"] is JsonValue;
        }
        catch (Exception)
        {
            return false;
        }
    }

    private const int StdInput = -10;
    private const uint FileTypeDisk = 1;
    private const uint FileTypePipe = 3;

    [System.Runtime.InteropServices.DllImport("kernel32.dll")]
    private static extern nint GetStdHandle(int kind);

    [System.Runtime.InteropServices.DllImport("kernel32.dll")]
    private static extern uint GetFileType(nint handle);

    /// <summary>The event JSON from stdin; null when it's bigger than any real event.</summary>
    private static byte[]? ReadInput()
    {
        using var input = Console.OpenStandardInput();
        using var buffer = new MemoryStream();
        var chunk = new byte[16384];
        int n;
        while ((n = input.Read(chunk, 0, chunk.Length)) > 0)
        {
            buffer.Write(chunk, 0, n);
            if (buffer.Length > HookPipe.MaxBody)
            {
                return null;
            }
        }
        return buffer.ToArray();
    }

    private static byte[]? Send(AgentKind agent, byte[] body)
    {
        using var pipe = new NamedPipeClientStream(".", HookPipe.Name, PipeDirection.InOut, PipeOptions.CurrentUserOnly | PipeOptions.Asynchronous);
        pipe.Connect(1000);
        var origin = HookOrigin.Find();
        var header = new JsonObject
        {
            ["v"] = 1,
            ["agent"] = agent.Key(),
            ["window"] = (long)origin.Window,
            ["app"] = origin.AppName,
        };
        // The agent kills the hook at its own timeout, so no limit is needed here.
        var cancel = CancellationToken.None;
        HookPipe.WriteFrameAsync(pipe, HookPipe.Utf8.GetBytes(header.ToJsonString()), cancel).GetAwaiter().GetResult();
        HookPipe.WriteFrameAsync(pipe, body, cancel).GetAwaiter().GetResult();
        return HookPipe.ReadFrameAsync(pipe, HookPipe.MaxBody, cancel).GetAwaiter().GetResult();
    }
}
