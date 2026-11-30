using System.Text;
using System.Text.Json;

namespace Cumba.Core.Agents;

/// <summary>
/// Reads the end of an agent's local file, never more than asked. Only for files the caller
/// checked; nothing is written, and the content is never logged. Call it off the UI thread.
/// </summary>
public static class FileTail
{
    public static string? Read(string path, int bytes)
    {
        try
        {
            // The agent keeps writing while we read.
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 4096, FileOptions.SequentialScan);
            var start = Math.Max(0, stream.Length - bytes);
            stream.Seek(start, SeekOrigin.Begin);
            var buffer = new byte[(int)Math.Min(bytes, stream.Length - start)];
            var read = 0;
            while (read < buffer.Length)
            {
                var count = stream.Read(buffer, read, buffer.Length - read);
                if (count == 0)
                {
                    break;
                }
                read += count;
            }
            return Encoding.UTF8.GetString(buffer, 0, read);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }

    /// <summary>The lines of a text, last first.</summary>
    public static IEnumerable<string> LinesFromEnd(string text)
    {
        var end = text.Length;
        while (end > 0)
        {
            var start = text.LastIndexOf('\n', end - 1);
            var line = text[(start + 1)..end];
            if (line.Length > 0)
            {
                yield return line;
            }
            end = Math.Max(start, 0);
        }
    }

    /// <summary>A JSON line as an object, or null when it isn't one (the first line of a tail is often cut).</summary>
    public static JsonElement? Object(string line)
    {
        try
        {
            using var document = JsonDocument.Parse(line);
            return document.RootElement.ValueKind == JsonValueKind.Object ? document.RootElement.Clone() : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// The path, standardized, when it's a file inside <paramref name="root"/> with this
    /// extension and no link on the way there, so a path from a hook can't lead the app to read
    /// files elsewhere. Touches the disk: call it off the UI thread.
    /// </summary>
    public static string? Allowed(string? path, string root, string extension)
    {
        if (path is null || !path.EndsWith(extension, StringComparison.OrdinalIgnoreCase) || !Path.IsPathFullyQualified(path))
        {
            return null;
        }
        var file = AgentPaths.Standardized(path);
        var folder = AgentPaths.Standardized(root).TrimEnd('\\', '/');
        if (AgentPaths.Inside(file, folder) is null)
        {
            return null;
        }
        try
        {
            // A junction or a symbolic link inside the folder could point anywhere.
            for (var current = file; current.Length > folder.Length; current = AgentPaths.Parent(current) ?? folder)
            {
                var attributes = File.GetAttributes(current);
                if (attributes.HasFlag(FileAttributes.ReparsePoint))
                {
                    return null;
                }
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return null;
        }
        return file;
    }
}

/// <summary>
/// Reads what the notch needs from a Claude Code transcript: how full the context window was at
/// the last answer, the session's title, and whether the last turn was interrupted. Reads only
/// the end of the file and only files under %USERPROFILE%\.claude\projects. Claude Code repeats
/// its title lines through the file, so the end has them.
/// </summary>
public static class TranscriptReader
{
    public sealed record Summary
    {
        /// <summary>Tokens in the context at the last answer.</summary>
        public int? ContextTokens { get; init; }
        public int ContextLimit { get; init; } = 200_000;
        /// <summary>The name the user gave the session: the Claude app's sidebar name or /rename.</summary>
        public string? CustomTitle { get; init; }
        /// <summary>The title Claude Code wrote for the session from its first prompt.</summary>
        public string? GeneratedTitle { get; init; }

        public string? Title => CustomTitle ?? GeneratedTitle;

        public double? ContextFraction => ContextTokens is { } tokens ? Math.Min(1, (double)tokens / ContextLimit) : null;
    }

    private const int TailSize = 256 * 1024;

    public static string Root(string home) => Path.Combine(home, ".claude", "projects");

    /// <summary>The file, if the path is a transcript inside %USERPROFILE%\.claude\projects. Touches the disk.</summary>
    public static string? Allowed(string? path, string home) => FileTail.Allowed(path, Root(home), ".jsonl");

    /// <summary>Whether a path could be a transcript, without touching the disk; <see cref="Allowed"/> checks it for real.</summary>
    public static bool LooksAllowed(string? path, string home) =>
        path is not null && path.EndsWith(".jsonl", StringComparison.OrdinalIgnoreCase) && Path.IsPathFullyQualified(path)
        && AgentPaths.Inside(AgentPaths.Standardized(path), AgentPaths.Standardized(Root(home))) is not null;

    public static Summary? Read(string allowedPath) => FileTail.Read(allowedPath, TailSize) is { } text ? Parse(text) : null;

    /// <summary>True when the transcript ends with Claude Code's line for a turn you interrupted, which comes without a Stop hook.</summary>
    public static bool EndsInInterrupt(string allowedPath) => FileTail.Read(allowedPath, 64 * 1024) is { } text && EndsInInterruptText(text);

    /// <summary>The last message, yours or the agent's, is the interrupt line.</summary>
    public static bool EndsInInterruptText(string text)
    {
        foreach (var line in FileTail.LinesFromEnd(text))
        {
            if (FileTail.Object(line) is not { } obj)
            {
                continue;
            }
            var type = HookJson.String(obj, "type");
            if (type is not ("user" or "assistant") || HookJson.Property(obj, "isMeta") is { ValueKind: JsonValueKind.True })
            {
                continue;
            }
            if (type != "user" || HookJson.Property(obj, "message") is not { ValueKind: JsonValueKind.Object } message)
            {
                return false;
            }
            var content = HookJson.Property(message, "content");
            string[] texts = content switch
            {
                { ValueKind: JsonValueKind.String } s => new[] { s.GetString() ?? "" },
                { ValueKind: JsonValueKind.Array } a => a.EnumerateArray().Select(part => HookJson.String(part, "text")).OfType<string>().ToArray(),
                _ => Array.Empty<string>(),
            };
            return texts.Any(t => t.StartsWith("[Request interrupted by user", StringComparison.Ordinal));
        }
        return false;
    }

    public static Summary Parse(string text)
    {
        var summary = new Summary();
        foreach (var line in FileTail.LinesFromEnd(text))
        {
            if (FileTail.Object(line) is not { } obj)
            {
                continue;
            }
            var type = HookJson.String(obj, "type");
            switch (type)
            {
                case "custom-title":
                    summary = summary with { CustomTitle = summary.CustomTitle ?? HookJson.String(obj, "customTitle") };
                    break;
                case "ai-title":
                    summary = summary with { GeneratedTitle = summary.GeneratedTitle ?? HookJson.String(obj, "aiTitle") };
                    break;
                case "summary":
                    // Older versions of Claude Code.
                    summary = summary with { GeneratedTitle = summary.GeneratedTitle ?? HookJson.String(obj, "summary") };
                    break;
            }
            if (summary.ContextTokens is null && type == "assistant"
                && HookJson.Property(HookJson.Property(obj, "message"), "usage") is { ValueKind: JsonValueKind.Object } usage)
            {
                var tokens = 0;
                foreach (var key in new[] { "input_tokens", "cache_creation_input_tokens", "cache_read_input_tokens" })
                {
                    if (HookJson.Property(usage, key) is { ValueKind: JsonValueKind.Number } n && n.TryGetInt32(out var count))
                    {
                        tokens += count;
                    }
                }
                if (tokens > 0)
                {
                    summary = summary with { ContextTokens = tokens };
                }
            }
            if (summary.ContextTokens is not null && summary.CustomTitle is not null)
            {
                break;
            }
        }
        // Sessions with the 1M context window go past the usual 200K.
        if (summary.ContextTokens > 200_000)
        {
            summary = summary with { ContextLimit = 1_000_000 };
        }
        return summary;
    }
}
