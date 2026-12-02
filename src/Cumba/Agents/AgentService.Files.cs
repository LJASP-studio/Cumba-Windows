using Cumba.Core.Agents;
using Cumba.Shell;

namespace Cumba.Agents;

/// <summary>
/// What the agents' own files add, read off the UI thread and never logged: a Claude Code
/// session's title and context from its transcript (%USERPROFILE%\.claude\projects), a Codex
/// session's name, context and limits (%USERPROFILE%\.codex, or %CODEX_HOME%), and a turn that ended without a
/// hook (interrupted, or silent for half an hour).
/// </summary>
internal sealed partial class AgentService
{
    private static readonly TimeSpan ReadInterval = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan SilenceLimit = TimeSpan.FromMinutes(30);

    /// <summary>Each session's transcript, for a turn that ends without a hook.</summary>
    private readonly Dictionary<string, string> transcripts = [];
    private readonly Dictionary<string, DateTimeOffset> transcriptReads = [];
    private readonly Dictionary<string, DateTimeOffset> codexReads = [];
    private readonly Dictionary<string, TranscriptWatcher> watchers = [];
    private readonly Dictionary<string, UiTimer> silences = [];

    private static string Home { get; } = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    /// <summary>Reads the context use and title from the transcript, at most every 5 seconds per session unless forced.</summary>
    private void RefreshTranscript(string id, string? path, bool force)
    {
        if (path is null || !TranscriptReader.LooksAllowed(path, Home))
        {
            return;
        }
        var now = DateTimeOffset.Now;
        if (!force && transcriptReads.TryGetValue(id, out var last) && now - last < ReadInterval)
        {
            return;
        }
        transcriptReads[id] = now;
        _ = ReadTranscriptAsync(id, path);
    }

    private async Task ReadTranscriptAsync(string id, string path)
    {
        try
        {
            var summary = await Task.Run(() => TranscriptReader.Allowed(path, Home) is { } file ? TranscriptReader.Read(file) : null);
            if (summary is null || store.Find(id) is null)
            {
                return;
            }
            // The status line's numbers are exact; the transcript's estimate doesn't replace them.
            var changed = summary.ContextFraction is { } fraction && store.Find(id)?.HasStatusLine != true && store.SetUsage(id, fraction, []);
            changed |= store.SetTitle(id, summary.GeneratedTitle is { } generated ? AgentText.CleanTitle(generated) : null, TitleSource.Generated);
            changed |= store.SetTitle(id, summary.CustomTitle is { } custom ? AgentText.CleanTitle(custom) : null, TitleSource.Custom);
            if (changed)
            {
                Changed?.Invoke();
            }
        }
        catch (Exception e)
        {
            Log.Write($"transcript read failed: {e.GetType().Name}");
        }
    }

    /// <summary>Codex's name for the session, its context and its limits, at most every 5 seconds per session.</summary>
    private void RefreshCodex(string id, string? path)
    {
        var now = DateTimeOffset.Now;
        if (codexReads.TryGetValue(id, out var last) && now - last < ReadInterval)
        {
            return;
        }
        codexReads[id] = now;
        _ = ReadCodexAsync(id, path);
    }

    private async Task ReadCodexAsync(string id, string? path)
    {
        try
        {
            var (name, usage) = await Task.Run(() =>
            {
                var folder = CodexHome.Current;
                var title = CodexIndex.Title(id, folder);
                var rollout = CodexRollout.Find(id, path, folder, DateTime.Now) is { } file ? CodexRollout.Read(file) : null;
                return (title, rollout);
            });
            var changed = store.SetTitle(id, name is null ? null : AgentText.CleanTitle(name), TitleSource.Generated);
            if (usage is not null)
            {
                changed |= store.SetUsage(id, usage.ContextFraction, usage.Limits);
            }
            if (changed)
            {
                Changed?.Invoke();
            }
        }
        catch (Exception e)
        {
            Log.Write($"codex read failed: {e.GetType().Name}");
        }
    }

    /// <summary>Starts or stops following a session's turn, by its state after an event.</summary>
    private void FollowTurn(string id)
    {
        if (store.Find(id)?.IsActive != true)
        {
            StopFollowing(id);
            return;
        }
        ArmSilence(id);
        if (watchers.ContainsKey(id) || !transcripts.TryGetValue(id, out var path))
        {
            return;
        }
        watchers[id] = new TranscriptWatcher(queue, path, Home, interrupted =>
        {
            if (interrupted)
            {
                MarkStopped(id);
            }
            else if (store.Find(id)?.IsActive == true)
            {
                ArmSilence(id);
            }
        });
    }

    private void StopFollowing(string id)
    {
        if (watchers.Remove(id, out var watcher))
        {
            watcher.Stop();
        }
        if (silences.Remove(id, out var silence))
        {
            silence.Cancel();
        }
    }

    /// <summary>A session that stays silent for half an hour stops spinning.</summary>
    private void ArmSilence(string id)
    {
        if (!silences.TryGetValue(id, out var timer))
        {
            timer = new UiTimer(queue);
            silences[id] = timer;
        }
        timer.Start(SilenceLimit, () => MarkStopped(id));
    }

    /// <summary>The turn ended without telling the app: interrupted, or silent too long.</summary>
    private void MarkStopped(string id)
    {
        StopFollowing(id);
        if (!store.MarkStopped(id))
        {
            return;
        }
        broker.ResolveAll(id);
        UpdateWorkingActivity();
        Changed?.Invoke();
    }

    /// <summary>A removed session leaves nothing behind.</summary>
    private void Forget(string id)
    {
        StopFollowing(id);
        transcripts.Remove(id);
        transcriptReads.Remove(id);
        codexReads.Remove(id);
    }
}
