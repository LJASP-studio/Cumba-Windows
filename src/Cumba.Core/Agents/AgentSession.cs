namespace Cumba.Core.Agents;

public enum SessionState
{
    Working,
    WaitingPermission,
    WaitingInput,
    Done,
    /// <summary>Stopped with an error; <see cref="AgentSession.Error"/> says which.</summary>
    Failed,
    /// <summary>The turn ended without a Stop: interrupted, or silent too long.</summary>
    Stopped,
    Ended,
}

/// <summary>Where a title came from; a better source replaces a worse one, never the reverse.</summary>
public enum TitleSource
{
    /// <summary>The first line of the first prompt the app saw.</summary>
    Prompt,
    /// <summary>Claude Code's own title, or Codex's thread name.</summary>
    Generated,
    /// <summary>The name the user gave it.</summary>
    Custom,
}

/// <summary>What the text in <see cref="AgentSession.Detail"/> is, so the bubble can say it.</summary>
public enum DetailKind
{
    Reply,
    Question,
}

/// <summary>How much of an agent's usage limit is used, e.g. Codex's five-hour and weekly windows.</summary>
/// <param name="UsedFraction">0...1.</param>
/// <param name="WindowMinutes">The window's length, e.g. 300 for five hours; null when not known.</param>
public sealed record UsageLimit(double UsedFraction, int? WindowMinutes, DateTimeOffset? ResetsAt);

/// <summary>One Claude Code or Codex session as the notch shows it. Kept in memory only.</summary>
public sealed record AgentSession
{
    /// <summary>Longest answer kept; the bubble shows the start and opens the rest on request.</summary>
    public const int MaxDetailLength = 8000;

    public required string Id { get; init; }
    /// <summary>The project's folder name: where the session started, not where it cd'd to.</summary>
    public required string Project { get; init; }
    public SessionState State { get; init; }
    /// <summary>The error of a failed turn.</summary>
    public string? Error { get; init; }
    /// <summary>The last answer or question, as the agent wrote it.</summary>
    public string? Detail { get; init; }
    public DetailKind DetailKind { get; init; } = DetailKind.Reply;
    public DateTimeOffset UpdatedAt { get; init; }
    public string? Title { get; init; }
    public TitleSource? TitleSource { get; init; }
    /// <summary>The folder inside the project the session is in now, e.g. "docs\api".</summary>
    public string? Subfolder { get; init; }
    /// <summary>The project's whole path: the folder the transcript is named after or, for agents without one, the first folder seen.</summary>
    public string? Root { get; init; }
    /// <summary>What it's doing now, e.g. "Editing Notch.cs"; null when not working.</summary>
    public string? Step { get; init; }
    /// <summary>How full the context window was at the last answer, 0...1.</summary>
    public double? ContextFraction { get; init; }
    /// <summary>The status line bridge reported this session: its numbers are exact, so the transcript's estimate doesn't replace them.</summary>
    public bool HasStatusLine { get; init; }
    /// <summary>The account's usage limits as last reported.</summary>
    public IReadOnlyList<UsageLimit> Limits { get; init; } = [];
    public AgentKind Agent { get; init; } = AgentKind.Claude;
    /// <summary>The top-level window of the terminal or editor the session runs in; 0 when unknown.</summary>
    public nint Window { get; init; }
    /// <summary>The process that owned <see cref="Window"/> when the hook reported it.</summary>
    public uint WindowProcess { get; init; }

    public bool IsActive => State is SessionState.Working or SessionState.WaitingPermission;

    /// <summary>True while the session needs an answer from the user.</summary>
    public bool IsWaiting => State is SessionState.WaitingPermission or SessionState.WaitingInput;

    /// <summary>The title, or the project when there's none yet.</summary>
    public string DisplayTitle => Title ?? Project;

    /// <summary>"project › subfolder", or the project alone.</summary>
    public string Place => Subfolder is { } sub ? $"{Project} › {sub}" : Project;

    /// <summary>Sets the project from the hook's working folder and the transcript's folder.</summary>
    public AgentSession Located(string? cwd, string? transcriptPath)
    {
        if (string.IsNullOrEmpty(cwd))
        {
            return this;
        }
        var folder = AgentPaths.Standardized(cwd).TrimEnd('\\', '/');
        if (folder.Length == 0 || folder.EndsWith(':'))
        {
            folder = AgentPaths.Standardized(cwd);
        }
        var root = ProjectRoot.Find(folder, transcriptPath) ?? Root ?? folder;
        var name = AgentPaths.LastComponent(root);
        if (name.Length == 0)
        {
            name = AgentPaths.LastComponent(folder);
        }
        return this with
        {
            Root = root,
            Project = name.Length == 0 ? folder : name,
            Subfolder = AgentPaths.Inside(folder, root),
        };
    }
}

/// <summary>
/// The folder a Claude Code session belongs to. Claude Code names each transcript folder after
/// the folder the session started in, writing every UTF-16 unit other than an ASCII letter or
/// digit as "-" (on Windows also the drive's ":" and every "\"). The current folder, or the
/// parent of it whose name matches, is the project, however far the session moved with cd.
/// </summary>
public static class ProjectRoot
{
    public static string Encoded(string path) =>
        string.Create(path.Length, path, (span, source) =>
        {
            for (var i = 0; i < source.Length; i++)
            {
                span[i] = char.IsAsciiLetterOrDigit(source[i]) ? source[i] : '-';
            }
        });

    public static string? Find(string folder, string? transcriptPath)
    {
        if (transcriptPath is null || AgentPaths.Parent(transcriptPath) is not { } transcriptFolder)
        {
            return null;
        }
        var name = AgentPaths.LastComponent(transcriptFolder);
        var path = folder;
        for (var i = 0; i < 256; i++)
        {
            // Windows paths don't tell case apart, so "c:\users" finds "C--Users".
            if (string.Equals(Encoded(path), name, StringComparison.OrdinalIgnoreCase))
            {
                return path;
            }
            if (AgentPaths.Parent(path) is not { } parent || parent == path)
            {
                return null;
            }
            path = parent;
        }
        return null;
    }
}
