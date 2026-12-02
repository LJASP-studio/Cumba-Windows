namespace Cumba.Core.Agents;

/// <summary>A line-by-line difference, for showing what a change to a settings file does.</summary>
public static class TextDiff
{
    public enum Kind
    {
        Same,
        Added,
        Removed,
    }

    public readonly record struct Line(Kind Kind, string Text);

    /// <summary>Longer files than this are shown as all removed, then all added.</summary>
    private const int MaxLines = 3000;

    public static List<Line> Lines(string before, string after)
    {
        var a = Split(before);
        var b = Split(after);
        if (a.Length > MaxLines || b.Length > MaxLines)
        {
            return [.. a.Select(t => new Line(Kind.Removed, t)), .. b.Select(t => new Line(Kind.Added, t))];
        }
        // Longest common subsequence, filled from the end.
        var lcs = new int[a.Length + 1, b.Length + 1];
        for (var i = a.Length - 1; i >= 0; i--)
        {
            for (var j = b.Length - 1; j >= 0; j--)
            {
                lcs[i, j] = a[i] == b[j] ? lcs[i + 1, j + 1] + 1 : Math.Max(lcs[i + 1, j], lcs[i, j + 1]);
            }
        }
        var result = new List<Line>();
        int x = 0, y = 0;
        while (x < a.Length && y < b.Length)
        {
            if (a[x] == b[y])
            {
                result.Add(new Line(Kind.Same, a[x++]));
                y++;
            }
            else if (lcs[x + 1, y] >= lcs[x, y + 1])
            {
                result.Add(new Line(Kind.Removed, a[x++]));
            }
            else
            {
                result.Add(new Line(Kind.Added, b[y++]));
            }
        }
        while (x < a.Length)
        {
            result.Add(new Line(Kind.Removed, a[x++]));
        }
        while (y < b.Length)
        {
            result.Add(new Line(Kind.Added, b[y++]));
        }
        return result;
    }

    /// <summary>
    /// The changed lines with <paramref name="context"/> unchanged lines around each change, as
    /// the Mac shows them; a longer unchanged run between two changes becomes one "…" line.
    /// </summary>
    public static List<Line> Around(IReadOnlyList<Line> lines, int context = 2)
    {
        var changed = Enumerable.Range(0, lines.Count).Where(i => lines[i].Kind != Kind.Same).ToList();
        var result = new List<Line>();
        var lastShown = -1;
        for (var i = 0; i < lines.Count; i++)
        {
            if (!changed.Any(c => Math.Abs(c - i) <= context))
            {
                continue;
            }
            if (lastShown >= 0 && i > lastShown + 1)
            {
                result.Add(new Line(Kind.Same, "…"));
            }
            result.Add(lines[i]);
            lastShown = i;
        }
        return result;
    }

    private static string[] Split(string text) =>
        text.Length == 0 ? [] : text.Replace("\r\n", "\n").TrimEnd('\n').Split('\n');
}
