namespace Cumba.Core.Agents;

/// <summary>
/// The agent sessions hooks reported, most recently updated first, with the Mac's rules for
/// their state, place and title. Kept in memory only; used on one thread (the UI's).
/// </summary>
public sealed class AgentSessionStore
{
    private readonly List<AgentSession> sessions = [];

    public IReadOnlyList<AgentSession> Sessions => sessions;

    public AgentSession? Find(string id) => sessions.Find(s => s.Id == id);

    /// <summary>
    /// Sets a session's state after an event, creating it on its first one, and moves it to the
    /// front. A step is kept only while working; a detail replaces the last one when given.
    /// </summary>
    /// <param name="project">The project's name when the session is new and its folder isn't known.</param>
    public (AgentSession Session, bool IsNew) Update(
        string id, HookPayload payload, SessionState state, string project, DateTimeOffset now,
        string? detail = null, DetailKind kind = DetailKind.Reply, string? step = null, string? error = null)
    {
        var existing = Find(id);
        var session = (existing ?? new AgentSession { Id = id, Project = project, State = state, UpdatedAt = now })
            .Located(payload.Cwd, payload.TranscriptPath);
        session = session with
        {
            State = state,
            Error = state == SessionState.Failed ? error : null,
            Step = state == SessionState.Working ? step ?? session.Step : null,
            UpdatedAt = now,
        };
        if (detail is not null)
        {
            session = session with { Detail = Graphemes.Prefix(detail, AgentSession.MaxDetailLength), DetailKind = kind };
        }
        sessions.RemoveAll(s => s.Id == id);
        sessions.Insert(0, session);
        return (session, existing is null);
    }

    /// <summary>
    /// Keeps the best title so far: one the user gave beats the agent's, which beats the
    /// prompt's first line. A later prompt doesn't rename the session. False when unchanged.
    /// </summary>
    public bool SetTitle(string id, string? title, TitleSource source)
    {
        var index = sessions.FindIndex(s => s.Id == id);
        if (title is null || index < 0)
        {
            return false;
        }
        var session = sessions[index];
        if (session.TitleSource is { } current && (current > source || (current == TitleSource.Prompt && source == TitleSource.Prompt)))
        {
            return false;
        }
        if (session.Title == title && session.TitleSource == source)
        {
            return false;
        }
        sessions[index] = session with { Title = title, TitleSource = source };
        return true;
    }

    /// <summary>The context's fill and the limits, when a source reported them. False when unchanged.</summary>
    public bool SetUsage(string id, double? context, IReadOnlyList<UsageLimit> limits, bool fromStatusLine = false)
    {
        var index = sessions.FindIndex(s => s.Id == id);
        if (index < 0)
        {
            return false;
        }
        var session = sessions[index];
        var next = session with
        {
            ContextFraction = context ?? session.ContextFraction,
            Limits = limits.Count > 0 ? limits : session.Limits,
            HasStatusLine = session.HasStatusLine || fromStatusLine,
        };
        if (next.ContextFraction == session.ContextFraction && next.Limits.SequenceEqual(session.Limits) && next.HasStatusLine == session.HasStatusLine)
        {
            return false;
        }
        sessions[index] = next;
        return true;
    }

    /// <summary>Which agent the session is, and the window it runs in when the hook found one.</summary>
    public void Tag(string id, AgentKind agent, nint window, uint windowProcess)
    {
        var index = sessions.FindIndex(s => s.Id == id);
        if (index < 0)
        {
            return;
        }
        var session = sessions[index];
        sessions[index] = window == 0
            ? session with { Agent = agent }
            : session with { Agent = agent, Window = window, WindowProcess = windowProcess };
    }

    /// <summary>The turn ended without telling the app. True when an active session stopped.</summary>
    public bool MarkStopped(string id)
    {
        var index = sessions.FindIndex(s => s.Id == id);
        if (index < 0 || !sessions[index].IsActive)
        {
            return false;
        }
        sessions[index] = sessions[index] with { State = SessionState.Stopped, Step = null };
        return true;
    }

    /// <summary>Takes out a session that is still ended; true when it was.</summary>
    public bool RemoveIfEnded(string id) => sessions.RemoveAll(s => s.Id == id && s.State == SessionState.Ended) > 0;
}
