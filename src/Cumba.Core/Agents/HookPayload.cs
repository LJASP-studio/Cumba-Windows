using System.Text;
using System.Text.Json;

namespace Cumba.Core.Agents;

/// <summary>The hook events Cumba handles; Codex sends the same ones, but no Notification or StopFailure.</summary>
public enum HookEvent
{
    UserPromptSubmit,
    PreToolUse,
    PostToolUse,
    PermissionRequest,
    Notification,
    Stop,
    StopFailure,
    SessionEnd,
}

/// <summary>
/// A Claude Code or Codex hook event, as its hook sends it on standard input. Only the fields
/// the app uses are read, and each one is optional, so new or missing fields never fail; a
/// field of the wrong type counts as missing. Payloads stay in memory and are never logged or
/// written to disk.
/// </summary>
public sealed record HookPayload
{
    /// <summary>Biggest body accepted, in UTF-8 bytes; real payloads are a few kilobytes.</summary>
    public const int MaxBodySize = 1_000_000;

    /// <summary>
    /// Tools that ask the user something instead of asking to do something. The agent shows
    /// the question or the plan itself; Allow or Deny from the notch would answer neither.
    /// </summary>
    public static readonly IReadOnlySet<string> QuestionTools = new HashSet<string>(StringComparer.Ordinal) { "AskUserQuestion", "ExitPlanMode" };

    public required string SessionId { get; init; }
    public required string HookEventName { get; init; }
    public string? Cwd { get; init; }
    public string? ToolName { get; init; }
    /// <summary>The tool's input, always a JSON object when present.</summary>
    public JsonElement? ToolInput { get; init; }
    public string? Message { get; init; }
    public string? NotificationType { get; init; }
    public string? LastAssistantMessage { get; init; }
    /// <summary>The prompt, on UserPromptSubmit.</summary>
    public string? Prompt { get; init; }
    /// <summary>The session transcript (JSON lines under %USERPROFILE%\.claude\projects, or Codex's rollout).</summary>
    public string? TranscriptPath { get; init; }
    /// <summary>The name the user gave the session (/rename, the Claude app's sidebar), when set.</summary>
    public string? SessionTitle { get; init; }
    public string? Error { get; init; }
    public string? Reason { get; init; }

    public HookEvent? Event => HookEventName switch
    {
        "UserPromptSubmit" => HookEvent.UserPromptSubmit,
        "PreToolUse" => HookEvent.PreToolUse,
        "PostToolUse" => HookEvent.PostToolUse,
        "PermissionRequest" => HookEvent.PermissionRequest,
        "Notification" => HookEvent.Notification,
        "Stop" => HookEvent.Stop,
        "StopFailure" => HookEvent.StopFailure,
        "SessionEnd" => HookEvent.SessionEnd,
        _ => null,
    };

    public bool IsQuestion => ToolName is { } tool && QuestionTools.Contains(tool);

    /// <summary>Folder name of the working directory, e.g. "my-project"; null when there's none.</summary>
    public string? ProjectFolder => string.IsNullOrEmpty(Cwd) ? null : AgentPaths.LastComponent(Cwd) is { Length: > 0 } name ? name : Cwd;

    public static HookPayload? Decode(string json)
    {
        if (json.Length > MaxBodySize || Encoding.UTF8.GetByteCount(json) > MaxBodySize)
        {
            return null;
        }
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || Text(root, "session_id") is not { } session
                || Text(root, "hook_event_name") is not { } eventName)
            {
                return null;
            }
            return new HookPayload
            {
                SessionId = session,
                HookEventName = eventName,
                Cwd = Text(root, "cwd"),
                ToolName = Text(root, "tool_name"),
                ToolInput = root.TryGetProperty("tool_input", out var input) && input.ValueKind == JsonValueKind.Object ? input.Clone() : null,
                Message = Text(root, "message"),
                NotificationType = Text(root, "notification_type"),
                LastAssistantMessage = Text(root, "last_assistant_message"),
                Prompt = Text(root, "prompt"),
                TranscriptPath = Text(root, "transcript_path"),
                SessionTitle = Text(root, "session_title"),
                Error = Text(root, "error"),
                Reason = Text(root, "reason"),
            };
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or ArgumentException)
        {
            return null;
        }
    }

    /// <summary>What a question tool asks, for the notch's waiting line; the plan's line comes from <paramref name="planReady"/>.</summary>
    public string? QuestionText(string planReady)
    {
        switch (ToolName)
        {
            case "AskUserQuestion":
                if (HookJson.Property(ToolInput, "questions") is { ValueKind: JsonValueKind.Array } questions
                    && questions.GetArrayLength() > 0
                    && questions[0].ValueKind == JsonValueKind.Object)
                {
                    return HookJson.String(questions[0], "question");
                }
                return null;
            case "ExitPlanMode":
                return planReady;
            default:
                return null;
        }
    }

    /// <summary>A tool's name short enough for beside the notch: an MCP tool without its server.</summary>
    public static string ShortToolName(string name)
    {
        if (!name.StartsWith("mcp__", StringComparison.Ordinal))
        {
            return name;
        }
        var tool = name.Split("__")[^1];
        return tool.Length > 0 ? tool : name;
    }

    /// <summary>One line of at most <paramref name="length"/> characters.</summary>
    public static string Truncate(string text, int length)
    {
        var singleLine = text.Replace("\n", " ", StringComparison.Ordinal);
        return Graphemes.Count(singleLine) <= length ? singleLine : Graphemes.Prefix(singleLine, length - 1) + "…";
    }

    /// <summary>
    /// The path relative to the project when inside it, otherwise the full path. ".." is
    /// resolved first, so a path can't look like it stays inside the project when it doesn't.
    /// </summary>
    public static string ShortPath(string path, string? cwd)
    {
        var standardized = AgentPaths.Standardized(path);
        if (cwd is not null && AgentPaths.Inside(standardized, AgentPaths.Standardized(cwd)) is { } inside)
        {
            return inside;
        }
        return standardized;
    }

    private static string? Text(JsonElement obj, string key)
    {
        if (!obj.TryGetProperty(key, out var value) || value.ValueKind != JsonValueKind.String)
        {
            return null;
        }
        return value.GetString();
    }
}
