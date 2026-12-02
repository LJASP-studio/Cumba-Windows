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
/// Scripts' activities (<c>Cumba.exe --activity</c>) come the same way. As on the Mac, the
/// pipe is open only while some agent has Cumba's hooks installed or scripts are on.
/// </summary>
internal sealed class AgentHub
{
    /// <summary>Listeners waiting at once, so a hook never finds the pipe busy.</summary>
    private const int Listeners = 2;

    private static readonly TimeSpan ReadLimit = TimeSpan.FromSeconds(5);

    private readonly DispatcherQueue queue;
    private readonly Func<AgentKind, string, AgentOrigin, CancellationToken, Task<string>> receive;
    private readonly Action<string> statusLine;
    private readonly Func<string?, byte[], int> activity;
    private CancellationTokenSource? running;
    private bool hooksInstalled;
    private bool scriptsEnabled;

    /// <param name="statusLine">Gets the input of Claude Code's status line (the bridge), on the UI thread.</param>
    /// <param name="activity">Gets a script's token and activity on the UI thread and answers with its exit code.</param>
    public AgentHub(
        DispatcherQueue queue, Func<AgentKind, string, AgentOrigin, CancellationToken, Task<string>> receive,
        Action<string> statusLine, Func<string?, byte[], int> activity)
    {
        this.queue = queue;
        this.receive = receive;
        this.statusLine = statusLine;
        this.activity = activity;
        Shared = this;
    }

    /// <summary>The one hub, for Settings > Agents (whose context has no services).</summary>
    public static AgentHub? Shared { get; private set; }

    public PipeState State { get; private set; } = PipeState.Stopped;

    /// <summary><see cref="State"/> changed; on the UI thread.</summary>
    public event Action? StateChanged;

    /// <summary>Hooks are installed for either agent, or for none.</summary>
    public void SetHooksInstalled(bool installed)
    {
        hooksInstalled = installed;
        Update();
    }

    /// <summary>Settings > Connections > Scripts was turned on or off.</summary>
    public void SetScriptsEnabled(bool enabled)
    {
        scriptsEnabled = enabled;
        Update();
    }

    private void Update()
    {
        if (hooksInstalled || scriptsEnabled)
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
        Log.Write($"pipe stopped");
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
        Log.Write($"pipe {state}");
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
                if (request.Kind == RequestKind.Activity)
                {
                    var code = await OnUiThread(() => activity(request.Token, body));
                    await HookPipe.WriteFrameAsync(pipe, HookPipe.Utf8.GetBytes(code.ToString(System.Globalization.CultureInfo.InvariantCulture)), stopping);
                    return;
                }
                if (request.Kind == RequestKind.StatusLine)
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
                var answer = await OnUiThread(request.Agent!.Value, HookPipe.Utf8.GetString(body), request.Origin, gone.Token);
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

    private enum RequestKind
    {
        Hook,
        StatusLine,
        Activity,
    }

    /// <param name="Agent">Null only for a script's activity.</param>
    private sealed record Request(RequestKind Kind, AgentKind? Agent, AgentOrigin Origin, string? Token);

    private static Request? Parse(byte[] header)
    {
        try
        {
            if (JsonNode.Parse(header) is not JsonObject obj)
            {
                return null;
            }
            var kind = obj["kind"] is JsonValue k && k.TryGetValue<string>(out var text) ? text : null;
            if (kind == "activity")
            {
                var token = obj["token"] is JsonValue t && t.TryGetValue<string>(out var value) ? value : null;
                return new Request(RequestKind.Activity, null, new AgentOrigin(0, null), token);
            }
            if (AgentKinds.FromKey((string?)obj["agent"]) is not { } agent)
            {
                return null;
            }
            var window = obj["window"] is JsonValue w && w.TryGetValue<long>(out var handle) ? (nint)handle : 0;
            var app = obj["app"] is JsonValue a && a.TryGetValue<string>(out var name) && name.Length <= 64 ? name : null;
            return new Request(kind == "status" ? RequestKind.StatusLine : RequestKind.Hook, agent, new AgentOrigin(window, app), null);
        }
        catch (Exception)
        {
            return null;
        }
    }

    private Task<T> OnUiThread<T>(Func<T> work)
    {
        var done = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        if (!queue.TryEnqueue(() =>
        {
            try
            {
                done.TrySetResult(work());
            }
            catch (Exception e)
            {
                done.TrySetException(e);
            }
        }))
        {
            done.TrySetCanceled();
        }
        return done.Task;
    }
}
