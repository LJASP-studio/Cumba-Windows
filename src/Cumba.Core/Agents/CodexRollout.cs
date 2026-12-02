using System.Globalization;
using System.Text.Json;

namespace Cumba.Core.Agents;

/// <summary>Codex's own folder: %CODEX_HOME% when it's set, as Codex reads it, otherwise %USERPROFILE%\.codex.</summary>
public static class CodexHome
{
    public static string Folder(string userProfile, string? codexHome)
    {
        if (!string.IsNullOrWhiteSpace(codexHome))
        {
            try
            {
                return Path.GetFullPath(codexHome.Trim());
            }
            catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException)
            {
            }
        }
        return Path.Combine(userProfile, ".codex");
    }

    /// <summary>The folder for this user, from the environment Cumba runs in.</summary>
    public static string Current => Folder(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), Environment.GetEnvironmentVariable("CODEX_HOME"));
}

/// <summary>
/// Codex writes each session to &lt;Codex's folder&gt;\sessions\YYYY\MM\DD\rollout-…-&lt;id&gt;.jsonl.
/// After every answer it adds a token_count event with the context's size and the account's
/// limits. Only the end of the file is read, off the UI thread, and nothing is written.
/// </summary>
public static class CodexRollout
{
    public sealed record Summary(double? ContextFraction, IReadOnlyList<UsageLimit> Limits);

    private const int TailSize = 256 * 1024;

    /// <param name="codexFolder">Codex's own folder (<see cref="CodexHome"/>).</param>
    public static string Root(string codexFolder) => Path.Combine(codexFolder, "sessions");

    /// <summary>
    /// The session's file: the hook's transcript_path when it's under .codex\sessions, otherwise
    /// a file named after the session in the last three days' folders. Touches the disk.
    /// </summary>
    public static string? Find(string id, string? path, string codexFolder, DateTime today)
    {
        var root = Root(codexFolder);
        if (FileTail.Allowed(path, root, ".jsonl") is { } file)
        {
            return file;
        }
        if (id.Length < 8 || !id.All(c => char.IsAsciiHexDigit(c) || c == '-'))
        {
            return null;
        }
        for (var days = 0; days < 3; days++)
        {
            var day = today.Date.AddDays(-days);
            var folder = Path.Combine(root, day.ToString("yyyy", CultureInfo.InvariantCulture),
                day.ToString("MM", CultureInfo.InvariantCulture), day.ToString("dd", CultureInfo.InvariantCulture));
            try
            {
                if (!Directory.Exists(folder))
                {
                    continue;
                }
                var name = Directory.EnumerateFiles(folder, "*.jsonl")
                    .FirstOrDefault(f => f.EndsWith(id + ".jsonl", StringComparison.OrdinalIgnoreCase));
                if (name is not null && FileTail.Allowed(name, root, ".jsonl") is { } found)
                {
                    return found;
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
            }
        }
        return null;
    }

    public static Summary? Read(string allowedPath) => FileTail.Read(allowedPath, TailSize) is { } text ? Parse(text) : null;

    /// <summary>The last token_count event: context as the last turn's tokens over the window, and each limit window Codex reported.</summary>
    public static Summary Parse(string text)
    {
        foreach (var line in FileTail.LinesFromEnd(text))
        {
            if (!line.Contains("token_count", StringComparison.Ordinal)
                || FileTail.Object(line) is not { } obj
                || HookJson.Property(obj, "payload") is not { ValueKind: JsonValueKind.Object } payload
                || HookJson.String(payload, "type") != "token_count")
            {
                continue;
            }
            double? context = null;
            var info = HookJson.Property(payload, "info");
            if (HookJson.Double(info, "model_context_window") is { } window && window > 0
                && HookJson.Property(info, "last_token_usage") is { ValueKind: JsonValueKind.Object } last
                && (HookJson.Double(last, "total_tokens") ?? HookJson.Double(last, "input_tokens")) is { } tokens)
            {
                context = Math.Clamp(tokens / window, 0, 1);
            }
            var limits = new List<UsageLimit>();
            if (HookJson.Property(payload, "rate_limits") is { ValueKind: JsonValueKind.Object } rateLimits)
            {
                var timestamp = HookJson.String(obj, "timestamp") is { } stamp
                    && DateTimeOffset.TryParse(stamp, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var at)
                    ? at
                    : (DateTimeOffset?)null;
                foreach (var key in new[] { "primary", "secondary" })
                {
                    if (HookJson.Property(rateLimits, key) is { ValueKind: JsonValueKind.Object } limit && Limit(limit, timestamp) is { } parsed)
                    {
                        limits.Add(parsed);
                    }
                }
            }
            return new Summary(context, limits);
        }
        return new Summary(null, []);
    }

    private static UsageLimit? Limit(JsonElement limit, DateTimeOffset? timestamp)
    {
        if (HookJson.Double(limit, "used_percent") is not { } percent)
        {
            return null;
        }
        DateTimeOffset? resetsAt = null;
        if (HookJson.Double(limit, "resets_at") is { } at && at is > 0 and < 253_402_300_000)
        {
            resetsAt = DateTimeOffset.FromUnixTimeMilliseconds((long)(at * 1000));
        }
        else if (HookJson.Double(limit, "resets_in_seconds") is { } seconds && seconds is >= 0 and < 1e9 && timestamp is { } stamp)
        {
            resetsAt = stamp.AddSeconds(seconds);
        }
        var minutes = HookJson.Double(limit, "window_minutes") is { } m ? (int)m : (int?)null;
        return new UsageLimit(Math.Clamp(percent / 100, 0, 1), minutes, resetsAt);
    }
}

/// <summary>
/// Codex keeps the name of each thread in session_index.jsonl in its folder, one JSON
/// line per rename: {"id", "thread_name", "updated_at"}, with the session's ID as id. Only the
/// end of the file is read, off the UI thread, and nothing is written to it.
/// </summary>
public static class CodexIndex
{
    private const int TailSize = 128 * 1024;

    public static string FilePath(string codexFolder) => Path.Combine(codexFolder, "session_index.jsonl");

    /// <summary>The latest name Codex gave session <paramref name="id"/>. Touches the disk.</summary>
    public static string? Title(string id, string codexFolder) =>
        FileTail.Allowed(FilePath(codexFolder), codexFolder, ".jsonl") is { } file && FileTail.Read(file, TailSize) is { } text
            ? TitleInIndex(id, text)
            : null;

    public static string? TitleInIndex(string id, string text)
    {
        if (id.Length == 0)
        {
            return null;
        }
        foreach (var line in FileTail.LinesFromEnd(text))
        {
            if (line.Contains(id, StringComparison.Ordinal)
                && FileTail.Object(line) is { } obj
                && HookJson.String(obj, "id") == id
                && HookJson.String(obj, "thread_name") is { Length: > 0 } name)
            {
                return name;
            }
        }
        return null;
    }
}
