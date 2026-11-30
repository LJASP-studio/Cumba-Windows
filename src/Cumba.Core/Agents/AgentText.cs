using System.Text;
using Cumba.Core.Localization;

namespace Cumba.Core.Agents;

/// <summary>
/// Turns what agents and their hooks send into text people can read at a glance: a session
/// title from a prompt, a preview of an answer that ends on a whole sentence, readable tool
/// names and the short form of a shell command. Everything shown goes through <see cref="SafeText"/>.
/// The Mac's rules, plus Windows paths ("C:\Users\me\app\Notch.cs" becomes "Notch.cs").
/// </summary>
public static partial class AgentText
{
    /// <summary>Longest input looked at, in UTF-16 units; the notch never shows more than a few thousand.</summary>
    public const int MaxInput = 65_536;

    /// <summary>Programs whose first argument says what they do, e.g. "git push".</summary>
    public static readonly IReadOnlySet<string> CommandsWithSubcommands = new HashSet<string>(StringComparer.Ordinal)
    {
        "git", "gh", "npm", "npx", "pnpm", "yarn", "bun", "swift", "cargo", "go", "docker",
        "kubectl", "brew", "pip", "pip3", "uv", "make", "xcrun", "xcodebuild", "dotnet", "terraform",
        "winget",
    };

    private static readonly HashSet<string> SkippedCommands = new(StringComparer.OrdinalIgnoreCase)
    {
        "cd", "pushd", "popd", "export", "source", "set", ".", "Set-Location", "Push-Location", "Pop-Location",
    };

    private static readonly HashSet<string> CommandPrefixes = new(StringComparer.Ordinal) { "sudo", "env", "time", "nohup", "command", "exec" };

    /// <summary>A preview of an answer: its start, and whether the answer goes on after it.</summary>
    public readonly record struct Preview(string Text, bool IsCut);

    /// <summary>The first real line of a prompt, without markup, as a title of at most 60 characters; null when nothing readable is left.</summary>
    public static string? TitleFromPrompt(string prompt)
    {
        var lines = Shortened(Plain(StripMarkup(Input(prompt)))).Split(LineBreaks, StringSplitOptions.RemoveEmptyEntries);
        var line = lines.Select(Collapsed).FirstOrDefault(IsReadable);
        return line is null ? null : Clipped(new SafeText(line).Text, 60);
    }

    /// <summary>A title the agent or the user gave a session, on one line and safe to show.</summary>
    public static string? CleanTitle(string title)
    {
        var line = Collapsed(Plain(StripMarkup(Input(title))));
        return IsReadable(line) ? Clipped(new SafeText(line).Text, 60) : null;
    }

    /// <summary>
    /// The start of an answer, cut at the end of a sentence near <paramref name="limit"/>
    /// characters. Paragraphs stay apart; inline Markdown stays, so the view can draw it.
    /// </summary>
    public static Preview PreviewOf(string answer, int limit)
    {
        var paragraphs = Paragraphs(Shortened(BlocksFlattened(StripMarkup(Input(answer)))));
        var text = string.Join("\n", paragraphs.Select(Collapsed));
        if (Graphemes.Count(text) <= limit)
        {
            return new Preview(new SafeText(text).Text, false);
        }
        var head = Graphemes.Prefix(text, limit);
        string cut;
        if (LastSentenceEnd(head) is { } end && Graphemes.Count(head[..end]) > limit / 3)
        {
            cut = head[..end];
        }
        else
        {
            cut = Clipped(text, limit);
        }
        return new Preview(new SafeText(Balanced(cut)).Text, true);
    }

    /// <summary>The whole answer, with code fences and heading marks removed and lists kept.</summary>
    public static string Full(string answer)
    {
        var kept = new List<string>();
        foreach (var raw in BlocksFlattened(StripMarkup(Input(answer))).Split('\n'))
        {
            var line = TrimSpaces(raw);
            if (line.Length == 0 && (kept.Count == 0 || kept[^1].Length == 0))
            {
                continue;
            }
            kept.Add(line);
        }
        while (kept.Count > 0 && kept[^1].Length == 0)
        {
            kept.RemoveAt(kept.Count - 1);
        }
        return new SafeText(string.Join("\n", kept)).Text;
    }

    /// <summary>One line for a notice: the first sentence, joined by the next ones while it's very short ("Done."), or the start of it.</summary>
    public static string Sentence(string text, int limit = 160)
    {
        var line = Plain(Collapsed(PreviewOf(text, limit).Text));
        return FirstSentenceEnd(line, minimum: 24) is { } end ? line[..end] : line;
    }

    /// <summary>
    /// An MCP tool as "server: tool" with spaces, e.g. "Claude Browser: navigate"; other tool
    /// names stay as they are. Servers named by an ID say nothing, so the tool stands alone.
    /// </summary>
    public static string ToolName(string name, Localizer strings)
    {
        if (!name.StartsWith("mcp__", StringComparison.Ordinal))
        {
            return name;
        }
        var parts = name[5..].Split("__");
        if (parts.Length < 2 || parts[^1].Length == 0)
        {
            return name;
        }
        var readableTool = parts[^1].Replace('_', ' ');
        var server = string.Join(" ", parts[..^1]);
        if (server.Length >= 16 && server.All(c => char.IsAsciiHexDigit(c) || c == '-'))
        {
            return readableTool;
        }
        return strings.Format("%@: %@", server.Replace('_', ' '), readableTool);
    }

    /// <summary>
    /// The program a shell command runs, with its subcommand: "cd app &amp;&amp; git push -u origin x"
    /// becomes "git push". Falls back to the start of the command.
    /// </summary>
    public static string Command(string command)
    {
        command = Input(command);
        foreach (var segment in command.Split([';', '&', '|', '\n']))
        {
            var words = segment.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).ToList();
            while (words.Count > 0 && (CommandPrefixes.Contains(words[0]) || IsAssignment(words[0])))
            {
                words.RemoveAt(0);
            }
            if (words.Count == 0 || SkippedCommands.Contains(words[0]))
            {
                continue;
            }
            var program = AgentPaths.LastComponent(words[0]);
            if (program.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && program.Length > 4)
            {
                program = program[..^4];
            }
            var summary = program;
            if (CommandsWithSubcommands.Contains(program) && words.Count > 1 && Rune.TryGetRuneAt(words[1], 0, out var first) && Rune.IsLetter(first))
            {
                summary += " " + words[1];
            }
            return Clipped(new SafeText(summary).Text, 40);
        }
        return Clipped(new SafeText(Collapsed(command)).Text, 40);
    }

    /// <summary>All whitespace runs as one space, trimmed.</summary>
    public static string Collapsed(string text)
    {
        var builder = new StringBuilder(text.Length);
        var pendingSpace = false;
        foreach (var c in text)
        {
            if (char.IsWhiteSpace(c))
            {
                pendingSpace = builder.Length > 0;
                continue;
            }
            if (pendingSpace)
            {
                builder.Append(' ');
                pendingSpace = false;
            }
            builder.Append(c);
        }
        return builder.ToString();
    }

    /// <summary>At most <paramref name="length"/> characters, cut after a word when one ends late enough.</summary>
    public static string Clipped(string text, int length)
    {
        if (Graphemes.Count(text) <= length)
        {
            return text;
        }
        var head = Graphemes.Prefix(text, length - 1);
        var space = -1;
        for (var i = head.Length - 1; i >= 0; i--)
        {
            if (char.IsWhiteSpace(head[i]))
            {
                space = i;
                break;
            }
        }
        if (space >= 0 && Graphemes.Count(head[..space]) > length / 2)
        {
            return TrimPunctuation(head[..space]) + "…";
        }
        return head + "…";
    }

    private static readonly char[] LineBreaks = ['\n', '\r', '\u000B', '\u000C', '\u0085', '\u2028', '\u2029'];

    /// <summary>The text with Windows line ends as "\n", no longer than <see cref="MaxInput"/>.</summary>
    private static string Input(string text) =>
        Graphemes.Capped(text, MaxInput).Replace("\r\n", "\n", StringComparison.Ordinal);

    private static bool IsReadable(string text)
    {
        var count = 0;
        foreach (var rune in text.EnumerateRunes())
        {
            if (Graphemes.IsLetterOrNumber(rune) && ++count >= 3)
            {
                return true;
            }
        }
        return false;
    }

    private static bool IsAssignment(string word)
    {
        var equals = word.IndexOf('=');
        return equals > 0 && word[..equals].All(c => char.IsLetterOrDigit(c) || c == '_');
    }

    private static string TrimPunctuation(string text)
    {
        var start = 0;
        var end = text.Length;
        while (start < end && char.IsPunctuation(text[start]))
        {
            start++;
        }
        while (end > start && char.IsPunctuation(text[end - 1]))
        {
            end--;
        }
        return text[start..end];
    }
}
