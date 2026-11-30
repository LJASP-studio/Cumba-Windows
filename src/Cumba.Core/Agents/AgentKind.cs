namespace Cumba.Core.Agents;

/// <summary>The coding agents whose hooks Cumba listens to.</summary>
public enum AgentKind
{
    Claude,
    Codex,
}

public static class AgentKinds
{
    /// <summary>The name used on the hook's command line and in settings keys: "claude", "codex".</summary>
    public static string Key(this AgentKind agent) => agent == AgentKind.Codex ? "codex" : "claude";

    public static AgentKind? FromKey(string? key) => key switch
    {
        "claude" => AgentKind.Claude,
        "codex" => AgentKind.Codex,
        _ => null,
    };
}
