using System.IO.Pipes;
using System.Text.Json.Nodes;
using Cumba.Core.Agents;
using Cumba.Shell;
using Microsoft.UI.Dispatching;

namespace Cumba.Agents;

/// <summary>How the hooks' pipe is doing, for Settings > Agents (the Mac's socket status).</summary>
internal enum PipeState
{
    Stopped,
    Listening,
    /// <summary>Another copy of Cumba (the same user in another session) has the pipe.</summary>
    InUse,
    Failed,
}

/// <summary>
/// The app's end of <see cref="HookPipe"/>: accepts hook processes, hands each event to the
/// agents on the UI thread and sends back what they answer. A permission request keeps its
/// hook waiting until the user decides; if the hook goes away first (the agent timed out or
/// was closed), the request is cancelled. Event bodies stay in memory and are never logged.
/// As on the Mac, the pipe is open only while some agent has Cumba's hooks installed.
/// </summary>
internal sealed class AgentHub
{
    /// <summary>Listeners waiting at once, so a hook never finds the pipe busy.</summary>
    private const int Listeners = 2;

    private static readonly TimeSpan ReadLimit = TimeSpan.FromSeconds(5);

    private readonly DispatcherQueue queue;
    private readonly Func<AgentKind, string, AgentOrigin, CancellationToken, Task<string>> receive;
    private readonly Action<string> statusLine;
    private CancellationTokenSource? running;

    /// <param name="statusLine">Gets the input of Claude Code's status line (the bridge), on the UI thread.</param>
    public AgentHub(DispatcherQueue queue, Func<AgentKind, string, AgentOrigin, CancellationToken, Task<string>> receive, Action<string> statusLine)
    {
        this.queue = queue;
        this.receive = receive;
        this.statusLine = statusLine;
        Shared = this;
    }

    /// <summary>The one hub, for Settings > Agents (whose context has no services).</summary>
    public static AgentHub? Shared { get; private set; }

    public PipeState State { get; private set; } = PipeState.Stopped;

    /// <summary><see cref="State"/> changed; on the UI thread.</summary>
    public event Action? StateChanged;

    /// <summary>Opens the pipe when hooks are installed for either agent, closes it when none are.</summary>
    public void SetHooksInstalled(bool installed)
    {
        if (installed)
        {
            Start();
        }
        else
        {
            Stop();
        }
    }

    public void Stop()
    {
        if (running is null)
        {
            return;
        }
        running.Cancel();
        running.Dispose();
        running = null;
        Log.Write($"agent hooks stopped");
        SetState(PipeState.Stopped);
    }

    private void Start()
    {
        if (running is not null)
        {
            return;
        }
        running = new CancellationTokenSource();
        var token = running.Token;
        for (var i = 0; i < Listeners; i++)
        {
            _ = Task.Run(() => ListenAsync(token));
        }
    }

    private void Report(PipeState state, CancellationToken token) => queue.TryEnqueue(() =>
    {
        if (!token.IsCancellationRequested)
        {
            SetState(state);
        }
    });

    private void SetState(PipeState state)
    {
        if (state == State)
        {
            return;
        }
        State = state;
        Log.Write($"agent hooks {state}");
        StateChanged?.Invoke();
    }

    private async Task ListenAsync(CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            NamedPipeServerStream? pipe = null;
            try
            {
                pipe = new NamedPipeServerStream(
                    HookPipe.Name, PipeDirection.InOut, NamedPipeServerStream.MaxAllowedServerInstances,
                    PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                Report(PipeState.Listening, token);
                await pipe.WaitForConnectionAsync(token);
                var connected = pipe;
                pipe = null;
                _ = Task.Run(() => ServeAsync(connected, token));
            }
            catch (OperationCanceledException)
            {
                pipe?.Dispose();
                return;
            }
            catch (Exception e)
            {
                pipe?.Dispose();
                // The name is taken by a pipe this process may not join: another copy has it.
                var state = e is UnauthorizedAccessException ? PipeState.InUse : PipeState.Failed;
                Report(state, token);
                try
                {
                    await Task.Delay(TimeSpan.FromSeconds(state == PipeState.InUse ? 5 : 1), token);
                }
                catch (OperationCanceledException)
                {
                    return;
                }
            }
        }
    }

    private async Task ServeAsync(NamedPipeServerStream pipe, CancellationToken stopping)
    {
        using (pipe)
        {
            try
            {
                using var reading = CancellationTokenSource.CreateLinkedTokenSource(stopping);
                reading.CancelAfter(ReadLimit);
                var header = await HookPipe.ReadFrameAsync(pipe, HookPipe.MaxHeader, reading.Token);
                var body = header is null ? null : await HookPipe.ReadFrameAsync(pipe, HookPipe.MaxBody, reading.Token);
                if (header is null || body is null || Parse(header) is not { } request)
                {
                    return;
                }
                if (request.IsStatusLine)
                {
                    // Nothing to answer: the status line goes on with the user's own command.
                    var input = HookPipe.Utf8.GetString(body);
                    queue.TryEnqueue(() => statusLine(input));
                    await HookPipe.WriteFrameAsync(pipe, [], stopping);
                    return;
                }
                using var gone = CancellationTokenSource.CreateLinkedTokenSource(stopping);
                // The hook sends nothing more; a read that ends means it went away.
                _ = WatchAsync(pipe, gone);
                var answer = await OnUiThread(request.Agent, HookPipe.Utf8.GetString(body), request.Origin, gone.Token);
                await HookPipe.WriteFrameAsync(pipe, HookPipe.Utf8.GetBytes(answer), stopping);
            }
            catch (Exception e) when (e is IOException or OperationCanceledException or ObjectDisposedException)
            {
                // The hook timed out or quit; nothing to answer.
            }
            catch (Exception e)
            {
                Log.Write($"agent hook failed: {e.GetType().Name} {e.Message}");
            }
        }
    }

    private static async Task WatchAsync(Stream pipe, CancellationTokenSource gone)
    {
        try
        {
            var one = new byte[1];
            await pipe.ReadAsync(one, gone.Token);
        }
        catch (Exception)
        {
        }
        try
        {
            gone.Cancel();
        }
        catch (ObjectDisposedException)
        {
        }
    }

    private Task<string> OnUiThread(AgentKind agent, string body, AgentOrigin origin, CancellationToken gone)
    {
        var done = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        var queued = queue.TryEnqueue(async () =>
        {
            try
            {
                done.TrySetResult(await receive(agent, body, origin, gone));
            }
            catch (Exception e)
            {
                Log.Write($"agent event failed: {e.GetType().Name} {e.Message}");
                done.TrySetResult("");
            }
        });
        if (!queued)
        {
            done.TrySetResult("");
        }
        return done.Task;
    }

    private static (AgentKind Agent, AgentOrigin Origin, bool IsStatusLine)? Parse(byte[] header)
    {
        try
        {
            if (JsonNode.Parse(header) is not JsonObject obj || AgentKinds.FromKey((string?)obj["agent"]) is not { } agent)
            {
                return null;
            }
            var window = obj["window"] is JsonValue w && w.TryGetValue<long>(out var handle) ? (nint)handle : 0;
            var app = obj["app"] is JsonValue a && a.TryGetValue<string>(out var name) && name.Length <= 64 ? name : null;
            return (agent, new AgentOrigin(window, app), (string?)obj["kind"] == "status");
        }
        catch (Exception)
        {
            return null;
        }
    }
}
