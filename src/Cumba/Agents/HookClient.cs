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
