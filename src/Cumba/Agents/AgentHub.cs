using System.IO.Pipes;
using System.Text.Json.Nodes;
using Cumba.Core.Agents;
using Cumba.Shell;
using Microsoft.UI.Dispatching;

namespace Cumba.Agents;

/// <summary>
/// The app's end of <see cref="HookPipe"/>: accepts hook processes, hands each event to the
/// agents on the UI thread and sends back what they answer. A permission request keeps its
/// hook waiting until the user decides; if the hook goes away first (the agent timed out or
/// was closed), the request is cancelled. Event bodies stay in memory and are never logged.
/// </summary>
internal sealed class AgentHub(DispatcherQueue queue, Func<AgentKind, string, AgentOrigin, CancellationToken, Task<string>> receive)
{
    /// <summary>Listeners waiting at once, so a hook never finds the pipe busy.</summary>
    private const int Listeners = 2;

    private static readonly TimeSpan ReadLimit = TimeSpan.FromSeconds(5);

    private readonly CancellationTokenSource stopping = new();

    public void Start()
    {
        for (var i = 0; i < Listeners; i++)
        {
            _ = Task.Run(ListenAsync);
        }
        Log.Write($"agent hooks listening");
    }

    public void Stop() => stopping.Cancel();

    private async Task ListenAsync()
    {
        while (!stopping.IsCancellationRequested)
        {
            NamedPipeServerStream? pipe = null;
            try
            {
                pipe = new NamedPipeServerStream(
                    HookPipe.Name, PipeDirection.InOut, NamedPipeServerStream.MaxAllowedServerInstances,
                    PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await pipe.WaitForConnectionAsync(stopping.Token);
                var connected = pipe;
                pipe = null;
                _ = Task.Run(() => ServeAsync(connected));
            }
            catch (OperationCanceledException)
            {
                pipe?.Dispose();
                return;
            }
            catch (Exception e)
            {
                pipe?.Dispose();
                Log.Write($"agent hook listener failed: {e.GetType().Name} {e.Message}");
                await Task.Delay(TimeSpan.FromSeconds(1));
            }
        }
    }

    private async Task ServeAsync(NamedPipeServerStream pipe)
    {
        using (pipe)
        {
            try
            {
                using var reading = CancellationTokenSource.CreateLinkedTokenSource(stopping.Token);
                reading.CancelAfter(ReadLimit);
                var header = await HookPipe.ReadFrameAsync(pipe, HookPipe.MaxHeader, reading.Token);
                var body = header is null ? null : await HookPipe.ReadFrameAsync(pipe, HookPipe.MaxBody, reading.Token);
                if (header is null || body is null || Parse(header) is not { } request)
                {
                    return;
                }
                using var gone = CancellationTokenSource.CreateLinkedTokenSource(stopping.Token);
                // The hook sends nothing more; a read that ends means it went away.
                _ = WatchAsync(pipe, gone);
                var answer = await OnUiThread(request.Agent, HookPipe.Utf8.GetString(body), request.Origin, gone.Token);
                await HookPipe.WriteFrameAsync(pipe, HookPipe.Utf8.GetBytes(answer), stopping.Token);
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

    private static (AgentKind Agent, AgentOrigin Origin)? Parse(byte[] header)
    {
        try
        {
            if (JsonNode.Parse(header) is not JsonObject obj || AgentKinds.FromKey((string?)obj["agent"]) is not { } agent)
            {
                return null;
            }
            var window = obj["window"] is JsonValue w && w.TryGetValue<long>(out var handle) ? (nint)handle : 0;
            var app = obj["app"] is JsonValue a && a.TryGetValue<string>(out var name) && name.Length <= 64 ? name : null;
            return (agent, new AgentOrigin(window, app));
        }
        catch (Exception)
        {
            return null;
        }
    }
}
