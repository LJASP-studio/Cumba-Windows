using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Cumba.Core.Agents;

/// <summary>
/// The status line bridge, as on the Mac: Claude Code tells only its status line how full the
/// context is and how much of the plan's limits is used. Installing puts Cumba.exe
/// --status-line in <c>statusLine.command</c>; it passes its input to Cumba and then runs the
/// user's previous command with the same input, so the status line looks as before. The
/// previous command travels as Base64 after --then, which needs no quoting in Git Bash or
/// PowerShell (Claude Code runs status lines in one of them). Removing puts it back.
/// </summary>
public static partial class StatusLine
{
    /// <summary>
    /// The command: the program's path with forward slashes (Git Bash reads backslashes as
    /// escapes) and without spaces (callers pass the 8.3 short path), then the arguments.
    /// </summary>
    public static string Command(string exePath, string? previous)
    {
        var program = exePath.Replace('\\', '/');
        if (program.Contains(' '))
        {
            program = $"\"{program}\"";
        }
        return string.IsNullOrEmpty(previous)
            ? $"{program} --status-line"
            : $"{program} --status-line --then {Convert.ToBase64String(Encoding.UTF8.GetBytes(previous))}";
    }

    /// <summary>
    /// Whether a command is Cumba's, and the user's own command inside it (null when there was
    /// none). A Base64 part that doesn't decode makes it not Cumba's, so it's never dropped.
    /// </summary>
    public static (bool IsOurs, string? Previous) Inside(string? command)
    {
        if (command is null || OurCommand().Match(command) is not { Success: true } match)
        {
            return (false, null);
        }
        if (!match.Groups["then"].Success)
        {
            return (true, null);
        }
        try
        {
            return (true, Encoding.UTF8.GetString(Convert.FromBase64String(match.Groups["then"].Value)));
        }
        catch (FormatException)
        {
            return (false, null);
        }
    }

    public static HookStatus Status(JsonObject settings, string exePath)
    {
        var command = Text(settings["statusLine"]?["command"]);
        var (ours, previous) = Inside(command);
        return !ours ? HookStatus.NotInstalled : command == Command(exePath, previous) ? HookStatus.Installed : HookStatus.Outdated;
    }

    /// <summary>Wraps the current status line command, keeping the line's other keys (padding and the like).</summary>
    public static JsonObject Installing(JsonObject settings, string exePath)
    {
        var result = (JsonObject)settings.DeepClone();
        var line = result["statusLine"] as JsonObject ?? [];
        var current = Text(line["command"]);
        var (ours, inner) = Inside(current);
        var previous = ours ? inner : Text(line["type"]) == "command" ? current : null;
        line["type"] = "command";
        line["command"] = Command(exePath, previous);
        result["statusLine"] = line;
        return result;
    }

    /// <summary>Puts the user's own command back, or removes the status line when there was none.</summary>
    public static JsonObject Removing(JsonObject settings)
    {
        var result = (JsonObject)settings.DeepClone();
        if (result["statusLine"] is not JsonObject line || Inside(Text(line["command"])) is not (true, var previous))
        {
            return result;
        }
        if (previous is null)
        {
            result.Remove("statusLine");
        }
        else
        {
            line["command"] = previous;
        }
        return result;
    }

    /// <summary>What the status line's input says about a session: the context's fill and the limits.</summary>
    public sealed record Input(string SessionId, double? ContextFraction, IReadOnlyList<UsageLimit> Limits);

    /// <summary>Only the session, the context's fill and the limits are read, as on the Mac.</summary>
    public static Input? Parse(string json)
    {
        try
        {
            if (JsonNode.Parse(json) is not JsonObject root || Text(root["session_id"]) is not { Length: > 0 } id)
            {
                return null;
            }
            var context = Percent(root["context_window"]?["used_percentage"]);
            var limits = new List<UsageLimit>();
            foreach (var (key, minutes) in new[] { ("five_hour", 300), ("seven_day", 7 * 24 * 60) })
            {
                var window = root["rate_limits"]?[key];
                if (Percent(window?["used_percentage"]) is { } used)
                {
                    var resets = window?["resets_at"] is JsonValue r && r.TryGetValue<double>(out var seconds)
                        ? DateTimeOffset.FromUnixTimeMilliseconds((long)(seconds * 1000))
                        : (DateTimeOffset?)null;
                    limits.Add(new UsageLimit(used, minutes, resets));
                }
            }
            return new Input(id, context, limits);
        }
        catch (Exception e) when (e is System.Text.Json.JsonException or InvalidOperationException or ArgumentOutOfRangeException)
        {
            return null;
        }
    }

    private static double? Percent(JsonNode? node) =>
        node is JsonValue value && value.TryGetValue<double>(out var percent) && double.IsFinite(percent)
            ? Math.Clamp(percent / 100, 0, 1)
            : null;

    private static string? Text(JsonNode? node) => node is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;

    [GeneratedRegex(@"^\s*""?(?:[^""]*[\\/])?cumba\.exe""?\s+--status-line(?:\s+--then\s+(?<then>[A-Za-z0-9+/=]+))?\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex OurCommand();
}
