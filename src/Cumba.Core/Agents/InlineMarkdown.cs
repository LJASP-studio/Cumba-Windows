using System.Text;

namespace Cumba.Core.Agents;

/// <summary>How a piece of an answer is drawn.</summary>
[Flags]
public enum InlineStyle
{
    None = 0,
    Bold = 1,
    Italic = 2,
    Code = 4,
    Strike = 8,
}

/// <summary>One piece of inline Markdown: its text and style. A "\n" in the text is a line break.</summary>
public readonly record struct InlineRun(string Text, InlineStyle Style);

/// <summary>
/// Inline Markdown in an agent's answer (code, bold, italics, strikethrough) as styled runs,
/// like the Mac's inline-only parsing that keeps whitespace. Links keep only their text and
/// images their description, so nothing an agent writes can lead anywhere. Anything that
/// doesn't close is shown as written.
/// </summary>
public static class InlineMarkdown
{
    public static IReadOnlyList<InlineRun> Parse(string markdown)
    {
        var runs = new List<InlineRun>();
        Parse(markdown, InlineStyle.None, runs);
        return Merge(runs);
    }

    private static void Parse(string text, InlineStyle style, List<InlineRun> runs)
    {
        var plain = new StringBuilder();
        void Flush()
        {
            if (plain.Length > 0)
            {
                runs.Add(new InlineRun(plain.ToString(), style));
                plain.Clear();
            }
        }

        var i = 0;
        while (i < text.Length)
        {
            var c = text[i];
            // A backslash keeps the next mark as text.
            if (c == '\\' && i + 1 < text.Length && IsMark(text[i + 1]))
            {
                plain.Append(text[i + 1]);
                i += 2;
                continue;
            }
            if (c == '`')
            {
                var ticks = Run(text, i, '`');
                var close = text.IndexOf(new string('`', ticks), i + ticks, StringComparison.Ordinal);
                if (close > i + ticks)
                {
                    Flush();
                    runs.Add(new InlineRun(text[(i + ticks)..close], style | InlineStyle.Code));
                    i = close + ticks;
                    continue;
                }
                plain.Append(text, i, ticks);
                i += ticks;
                continue;
            }
            if (c == '!' && i + 1 < text.Length && text[i + 1] == '[' && LinkAt(text, i + 1) is { } image)
            {
                Flush();
                Parse(image.Label, style, runs);
                i = image.End;
                continue;
            }
            if (c == '[' && LinkAt(text, i) is { } link)
            {
                Flush();
                Parse(link.Label, style, runs);
                i = link.End;
                continue;
            }
            if ((c is '*' or '_' or '~') && Emphasis(text, i) is { } emphasis)
            {
                Flush();
                Parse(text[emphasis.Start..emphasis.Close], style | emphasis.Style, runs);
                i = emphasis.End;
                continue;
            }
            plain.Append(c);
            i++;
        }
        Flush();
    }

    private static bool IsMark(char c) => c is '*' or '_' or '`' or '~' or '[' or ']' or '!' or '\\';

    private static int Run(string text, int start, char mark)
    {
        var end = start;
        while (end < text.Length && text[end] == mark)
        {
            end++;
        }
        return end - start;
    }

    /// <summary>"[label](target)" starting at <paramref name="open"/>: the label and where it ends.</summary>
    private static (string Label, int End)? LinkAt(string text, int open)
    {
        var close = text.IndexOf(']', open + 1);
        if (close < 0 || close + 1 >= text.Length || text[close + 1] != '(')
        {
            return null;
        }
        var end = text.IndexOf(')', close + 2);
        if (end < 0 || text.AsSpan(close + 2, end - close - 2).ContainsAny('\n', ' '))
        {
            return null;
        }
        return (text[(open + 1)..close], end + 1);
    }

    /// <summary>"**bold**", "__bold__", "*italic*", "_italic_", "***both***" or "~~gone~~" starting at <paramref name="start"/>.</summary>
    private static (int Start, int Close, int End, InlineStyle Style)? Emphasis(string text, int start)
    {
        var mark = text[start];
        var count = Math.Min(Run(text, start, mark), 3);
        if (mark == '~' && count < 2)
        {
            return null;
        }
        if (mark == '~')
        {
            count = 2;
        }
        var inner = start + count;
        // An opening mark is followed by text, not by a space.
        if (inner >= text.Length || char.IsWhiteSpace(text[inner]))
        {
            return null;
        }
        // "snake_case_names" keep their underscores.
        if (mark == '_' && start > 0 && char.IsLetterOrDigit(text[start - 1]))
        {
            return null;
        }
        var delimiter = new string(mark, count);
        var search = inner + 1;
        while (search <= text.Length - count)
        {
            var close = text.IndexOf(delimiter, search, StringComparison.Ordinal);
            if (close < 0 || text.AsSpan(inner, close - inner).Contains("\n\n", StringComparison.Ordinal))
            {
                return null;
            }
            var after = close + count;
            var closesHere = !char.IsWhiteSpace(text[close - 1])
                && (after >= text.Length || text[after] != mark)
                && (mark != '_' || after >= text.Length || !char.IsLetterOrDigit(text[after]));
            if (closesHere)
            {
                var style = mark == '~' ? InlineStyle.Strike : count switch
                {
                    1 => InlineStyle.Italic,
                    2 => InlineStyle.Bold,
                    _ => InlineStyle.Bold | InlineStyle.Italic,
                };
                return (inner, close, after, style);
            }
            search = close + 1;
        }
        return null;
    }

    private static List<InlineRun> Merge(List<InlineRun> runs)
    {
        var merged = new List<InlineRun>();
        foreach (var run in runs.Where(r => r.Text.Length > 0))
        {
            if (merged.Count > 0 && merged[^1].Style == run.Style)
            {
                merged[^1] = merged[^1] with { Text = merged[^1].Text + run.Text };
            }
            else
            {
                merged.Add(run);
            }
        }
        return merged;
    }

    /// <summary>The text without the marks, as the runs show it.</summary>
    public static string PlainText(string markdown) => string.Concat(Parse(markdown).Select(r => r.Text));
}
