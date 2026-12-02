using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Cumba.Core.Agents;

public enum HookStatus
{
    NotInstalled,
    Installed,
    /// <summary>Some of Cumba's hooks are there but not as this copy would write them (moved folder, older version).</summary>
    Outdated,
}

/// <summary>
/// Cumba's entries in Claude Code's settings.json and Codex's hooks.json: adding them,
/// removing them and telling whether they're current. Only entries that run Cumba.exe with
/// --hook are Cumba's; everything else in the file stays as it was.
/// Claude Code gets an exec-form hook (command + args, no shell). Codex gets a command line
/// that works in both cmd and PowerShell: the program's path without spaces, then the arguments.
/// </summary>
public static partial class HookConfig
{
    /// <summary>Events and their timeouts in seconds, as on the Mac.</summary>
    public static IReadOnlyList<(string Name, int Timeout)> Events(AgentKind agent) => agent == AgentKind.Codex
        ? [("UserPromptSubmit", 5), ("PreToolUse", 5), ("PostToolUse", 5), ("PermissionRequest", 300), ("Stop", 5), ("SessionEnd", 2)]
        : [("UserPromptSubmit", 5), ("PreToolUse", 5), ("PostToolUse", 5), ("PermissionRequest", 300), ("Notification", 5), ("Stop", 5), ("StopFailure", 5), ("SessionEnd", 2)];

    private static readonly JsonSerializerOptions Pretty = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>
    /// The file's JSON object; empty for no file; null when it isn't a plain JSON object (don't
    /// touch it then). Comments and trailing commas count as not JSON, as on the Mac: saving
    /// would drop them without a word.
    /// </summary>
    public static JsonObject? Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return [];
        }
        try
        {
            return JsonNode.Parse(text) as JsonObject;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>True when <c>disableAllHooks</c> is on, so Claude Code ignores every hook.</summary>
    public static bool HooksDisabled(JsonObject settings) =>
        settings["disableAllHooks"] is JsonValue value && value.TryGetValue<bool>(out var disabled) && disabled;

    /// <summary>
    /// The backup's file name, <c>&lt;name&gt;.bak-YYYYMMDD-HHMMSS</c>; two saves within a second
    /// get "-2", "-3" … instead of failing.
    /// </summary>
    public static string BackupName(string fileName, DateTime now, Func<string, bool> taken)
    {
        var stamp = $"{fileName}.bak-{now.ToString("yyyyMMdd-HHmmss", System.Globalization.CultureInfo.InvariantCulture)}";
        var name = stamp;
        for (var counter = 2; taken(name); counter++)
        {
            name = $"{stamp}-{counter}";
        }
        return name;
    }

    /// <summary>The file's new text; an emptied file stays a valid, empty JSON object.</summary>
    public static string Render(JsonObject settings) => settings.Count == 0 ? "{}\n" : Sorted(settings)!.ToJsonString(Pretty) + "\n";

    /// <summary>A copy with every object's keys in order, as the Mac writes these files.</summary>
    private static JsonNode? Sorted(JsonNode? node) => node switch
    {
        JsonObject obj => new JsonObject(obj.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => KeyValuePair.Create(p.Key, Sorted(p.Value)))),
        JsonArray list => new JsonArray(list.Select(Sorted).ToArray()),
        _ => node?.DeepClone(),
    };

    /// <summary>The Codex command line: the path as given when it has no spaces (callers pass the 8.3 short path otherwise).</summary>
    public static string CodexCommand(string exePath) =>
        exePath.Contains(' ') ? $"\"{exePath}\" --hook codex" : $"{exePath} --hook codex";

    public static JsonObject Installing(JsonObject settings, AgentKind agent, string exePath)
    {
        var result = Removing(settings, agent);
        var hooks = result["hooks"] as JsonObject ?? [];
        foreach (var (name, timeout) in Events(agent))
        {
            var groups = hooks[name] as JsonArray ?? [];
            groups.Add(new JsonObject { ["hooks"] = new JsonArray(Entry(agent, exePath, timeout)) });
            hooks[name] = groups;
        }
        result["hooks"] = hooks;
        return result;
    }

    public static JsonObject Removing(JsonObject settings, AgentKind agent)
    {
        var result = (JsonObject)settings.DeepClone();
        if (result["hooks"] is not JsonObject hooks)
        {
            return result;
        }
        foreach (var name in hooks.Select(p => p.Key).ToList())
        {
            if (hooks[name] is not JsonArray groups)
            {
                continue;
            }
            for (var i = groups.Count - 1; i >= 0; i--)
            {
                if (groups[i] is not JsonObject group || group["hooks"] is not JsonArray entries)
                {
                    continue;
                }
                for (var j = entries.Count - 1; j >= 0; j--)
                {
                    if (IsOurs(entries[j], agent))
                    {
                        entries.RemoveAt(j);
                    }
                }
                if (entries.Count == 0)
                {
                    groups.RemoveAt(i);
                }
            }
            if (groups.Count == 0)
            {
                hooks.Remove(name);
            }
        }
        if (hooks.Count == 0)
        {
            result.Remove("hooks");
        }
        return result;
    }

    public static HookStatus Status(JsonObject settings, AgentKind agent, string exePath)
    {
        var hooks = settings["hooks"] as JsonObject;
        var found = 0;
        var current = 0;
        foreach (var (name, timeout) in Events(agent))
        {
            var ours = (hooks?[name] as JsonArray ?? [])
                .OfType<JsonObject>()
                .SelectMany(g => g["hooks"] as JsonArray ?? [])
                .Where(e => IsOurs(e, agent))
                .ToList();
            if (ours.Count == 0)
            {
                continue;
            }
            found++;
            if (ours.Count == 1 && JsonNode.DeepEquals(ours[0], Entry(agent, exePath, timeout)))
            {
                current++;
            }
        }
        return found == 0 ? HookStatus.NotInstalled : current == Events(agent).Count ? HookStatus.Installed : HookStatus.Outdated;
    }

    private static JsonObject Entry(AgentKind agent, string exePath, int timeout) => agent == AgentKind.Codex
        ? new JsonObject
        {
            ["type"] = "command",
            ["command"] = CodexCommand(exePath),
            ["commandWindows"] = CodexCommand(exePath),
            ["timeout"] = timeout,
        }
        : new JsonObject
        {
            ["type"] = "command",
            ["command"] = exePath,
            ["args"] = new JsonArray("--hook", "claude"),
            ["timeout"] = timeout,
        };

    /// <summary>An entry that runs some copy of Cumba.exe with --hook for this agent.</summary>
    public static bool IsOurs(JsonNode? entry, AgentKind agent)
    {
        if (entry is not JsonObject e || e["command"] is not JsonValue c || !c.TryGetValue<string>(out var command))
        {
            return false;
        }
        if (agent == AgentKind.Codex)
        {
            return CodexLine().IsMatch(command);
        }
        return e["args"] is JsonArray args && args.Count >= 2
            && (string?)args[0] == "--hook" && (string?)args[1] == "claude"
            && string.Equals(FileName(command), "Cumba.exe", StringComparison.OrdinalIgnoreCase);
    }

    private static string FileName(string path)
    {
        var cut = path.LastIndexOfAny(['\\', '/']);
        return cut < 0 ? path : path[(cut + 1)..];
    }

    [GeneratedRegex(@"(^|[\\/""])cumba\.exe""?\s+--hook\s+codex\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex CodexLine();
}
