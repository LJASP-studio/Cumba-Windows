using System.Globalization;
using System.Text.RegularExpressions;

namespace Cumba.Core.Agents;

public static partial class AgentText
{
    /// <summary>Markup that an agent or the app around it adds to a prompt; dropped with its content.</summary>
    public static readonly IReadOnlyList<string> MachineBlocks =
    [
        "system-reminder", "task-notification", "local-command-stdout", "local-command-stderr",
        "local-command-caveat", "command-message", "user-prompt-submit-hook", "bash-stdout",
        "bash-stderr", "tool-use-result", "ide_opened_file", "ide_selection",
    ];

    /// <summary>A pattern that runs too long leaves the text as it was instead of stalling the UI.</summary>
    private static readonly TimeSpan RegexLimit = TimeSpan.FromMilliseconds(500);

    private static Regex Pattern(string pattern) => new(pattern, RegexOptions.CultureInvariant, RegexLimit);

    private static readonly Regex[] MachineBlockPatterns = MachineBlocks
        .Select(name => Pattern($@"<{Regex.Escape(name)}\b[^>]*>[\s\S]*?</{Regex.Escape(name)}>"))
        .ToArray();
    private static readonly Regex SlashCommand = Pattern(@"<command-name>([^<]*)</command-name>\s*<command-args>([^<]*)</command-args>");
    private static readonly Regex WrapperTag = Pattern(@"</?[A-Za-z][A-Za-z0-9]*[_-][A-Za-z0-9_-]*(\s[^<>]*)?/?>");
    private static readonly Regex Link = Pattern(@"!?\[([^\]]*)\]\([^)]*\)");
    private static readonly Regex LineMark = Pattern(@"(?m)^[ \t]*(#{1,6}|>|[-*+]|\d+[.)])[ \t]+");
    private static readonly Regex Address = Pattern(@"https?://([^/\s)`]+)[^\s)`]*");
    private static readonly Regex UnixPath = Pattern(@"(?<![\w.:/-])(?:~|/)(?:[^\s/:`]+/)+([^\s/:`]+)");
    /// <summary>"C:\Users\me\app\Notch.cs", "C:/Users/me/x", "~\app\x" and "\\server\share\x".</summary>
    private static readonly Regex WindowsPath = Pattern(@"(?<![\w.:\\/-])(?:[A-Za-z]:[\\/]|~\\|\\\\)(?:[^\s\\/:`]+[\\/])+([^\s\\/:`]+)");
    private static readonly Regex CodeFence = Pattern(@"(?m)^[ \t]*```.*\n?");
    private static readonly Regex Heading = Pattern(@"(?m)^[ \t]*#{1,6}[ \t]+");
    private static readonly Regex Quote = Pattern(@"(?m)^[ \t]*>[ \t]?");
    private static readonly Regex ListMark = Pattern(@"(?m)^[ \t]*[-*+][ \t]+");

    /// <summary>
    /// Removes machine blocks with their content and every other tag whose name has "_" or "-"
    /// (pasted text, slash commands), keeping what's inside.
    /// </summary>
    public static string StripMarkup(string text)
    {
        foreach (var block in MachineBlockPatterns)
        {
            text = Replacing(block, text, "");
        }
        // A slash command and its arguments on one line: "/model opus".
        text = Replacing(SlashCommand, text, "$1 $2");
        return Replacing(WrapperTag, text, " ");
    }

    /// <summary>Markdown marks removed: emphasis, code ticks, heading, list and quote marks, and link targets (the link text stays).</summary>
    public static string Plain(string text)
    {
        text = Replacing(Link, text, "$1");
        text = Replacing(LineMark, text, "");
        foreach (var mark in new[] { "**", "__", "~~", "`" })
        {
            text = text.Replace(mark, "", StringComparison.Ordinal);
        }
        return text;
    }

    /// <summary>Addresses down to their host, file paths down to their last part.</summary>
    public static string Shortened(string text)
    {
        text = Replacing(Address, text, "$1");
        text = Replacing(UnixPath, text, "$1");
        return Replacing(WindowsPath, text, "$1");
    }

    private static string BlocksFlattened(string text)
    {
        text = Replacing(CodeFence, text, "");
        text = Replacing(Heading, text, "");
        text = Replacing(Quote, text, "");
        return Replacing(ListMark, text, "• ");
    }

    private static IEnumerable<string> Paragraphs(string text) =>
        text.Split("\n\n").Select(p => p.Trim()).Where(p => p.Length > 0);

    /// <summary>Spaces and tabs off both ends, as the Mac trims a line.</summary>
    private static string TrimSpaces(string text)
    {
        static bool IsSpace(char c) => c == '\t' || char.GetUnicodeCategory(c) == UnicodeCategory.SpaceSeparator;
        var start = 0;
        var end = text.Length;
        while (start < end && IsSpace(text[start]))
        {
            start++;
        }
        while (end > start && IsSpace(text[end - 1]))
        {
            end--;
        }
        return text[start..end];
    }

    /// <summary>The index just after the first sentence end at least <paramref name="minimum"/> characters in.</summary>
    private static int? FirstSentenceEnd(string text, int minimum)
    {
        var index = 0;
        var offset = 0;
        while (index < text.Length)
        {
            var length = StringInfo.GetNextTextElementLength(text.AsSpan(index));
            var next = index + length;
            offset++;
            if (offset >= minimum && length == 1 && IsSentenceMark(text[index])
                && (next == text.Length || char.IsWhiteSpace(text[next])))
            {
                return next;
            }
            index = next;
        }
        return null;
    }

    /// <summary>The index just after the last sentence end (". ", "! ", "? " or before a line break).</summary>
    private static int? LastSentenceEnd(string text)
    {
        for (var index = text.Length; index > 0; index--)
        {
            if (IsSentenceMark(text[index - 1]) && (index == text.Length || char.IsWhiteSpace(text[index])))
            {
                return index;
            }
        }
        return null;
    }

    private static bool IsSentenceMark(char c) => c is '.' or '!' or '?' or '…' or '。';

    /// <summary>Drops a code tick or bold mark left open by a cut.</summary>
    private static string Balanced(string text)
    {
        if (text.Count(c => c == '`') % 2 == 1)
        {
            text = text.Remove(text.LastIndexOf('`'), 1);
        }
        if (text.Split("**").Length % 2 == 0)
        {
            text = text.Remove(text.LastIndexOf("**", StringComparison.Ordinal), 2);
        }
        return text;
    }

    private static string Replacing(Regex regex, string text, string replacement)
    {
        try
        {
            return regex.Replace(text, replacement);
        }
        catch (RegexMatchTimeoutException)
        {
            return text;
        }
    }
}
