namespace Cumba.Agents;

/// <summary>
/// Where a hook event came from: the top-level window of the terminal or editor the agent
/// runs in (found by walking up from the hook's process), and that program's name, e.g.
/// "WindowsTerminal". Window is zero when none was found; the Mac's app and TTY.
/// </summary>
internal sealed record AgentOrigin(nint Window, string? AppName)
{
    public static AgentOrigin None { get; } = new(0, null);
}
