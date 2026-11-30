using System.Text.Json;
using Cumba.Core.Localization;
using Cumba.Core.Themes;

namespace Cumba.Core.Agents;

/// <summary>Each agent's name and color: Claude in a warm orange, Codex in a cool blue, so two sessions are told apart.</summary>
public static class AgentLook
{
    public static string Name(this AgentKind agent) => agent == AgentKind.Codex ? "Codex" : "Claude";

    public static HexColor Color(this AgentKind agent) => agent == AgentKind.Codex
        ? new HexColor(0x8C, 0xA8, 0xFF)
        : new HexColor(0xD9, 0x78, 0x57);
}

/// <summary>What an agent is doing right now, in a few words, from the tool it's about to use.</summary>
public static class AgentStep
{
    /// <summary>Tools that run shell commands: Claude Code's Bash and PowerShell (Windows), and the names Codex has used for its own.</summary>
    public static readonly IReadOnlySet<string> ShellTools = new HashSet<string>(StringComparer.Ordinal)
    {
        "Bash", "PowerShell", "shell", "local_shell", "exec_command", "shell_command",
    };

    /// <summary>Claude Code's shell tools, whose input has the command and the agent's description of it.</summary>
    public static bool IsCommandTool(string? tool) => tool is "Bash" or "PowerShell";

    public static string Thinking(Localizer strings) => strings["Thinking…"];

    public static string Describe(string? toolName, JsonElement? input, Localizer strings)
    {
        var path = HookJson.String(input, "file_path") ?? HookJson.String(input, "notebook_path");
        var file = path is null ? "" : AgentPaths.LastComponent(path);
        switch (toolName)
        {
            case var tool when IsCommandTool(tool):
                // The agent's own description when it gave one, otherwise the program it runs.
                var command = (HookJson.String(input, "description") is { } description ? AgentText.CleanTitle(description) : null)
                    ?? AgentText.Command(HookJson.String(input, "command") ?? "");
                return strings.Format("Running %@", AgentText.Clipped(command, 48));
            case "Edit" or "MultiEdit" or "Write" or "NotebookEdit":
                return strings.Format("Editing %@", file);
            case "Read":
                return strings.Format("Reading %@", file);
            case "Glob" or "Grep":
                return strings["Searching the code"];
            case "WebFetch" or "WebSearch":
                return strings["Searching the web"];
            case "Task" or "Agent":
                return strings["Running a subagent"];
            case "TodoWrite":
                return strings["Planning"];
            case { } other:
                return strings.Format("Using %@", AgentText.ToolName(other, strings));
            default:
                return Thinking(strings);
        }
    }
}
