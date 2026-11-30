using System.Globalization;
using System.Text.RegularExpressions;

namespace Cumba.Core.Lyrics;

/// <summary>One line of synced lyrics and when it starts.</summary>
public sealed record LyricLine(TimeSpan Time, string Text);

/// <summary>
/// Reads LRC: "[01:02.34]line" with one or more time tags per line ("[00:10.00][01:20.00]"),
/// "[mm:ss]" or "[mm:ss:xx]" too, an [offset:+/-ms] tag, metadata tags ([ar:], [ti:]) left
/// out, and word timings ("&lt;00:12.30&gt;") removed. Lines come out sorted by time.
/// </summary>
public static partial class LrcParser
{
    public const int MaxLines = 2000;
    private const int MaxLineLength = 300;

    public static IReadOnlyList<LyricLine> Parse(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return [];
        }
        var offset = TimeSpan.Zero;
        var lines = new List<LyricLine>();
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.TrimEnd('\r');
            var rest = line.AsSpan().TrimStart();
            var times = new List<TimeSpan>();
            while (rest.Length > 0 && rest[0] == '[')
            {
                var close = rest.IndexOf(']');
                if (close < 0)
                {
                    break;
                }
                var tag = rest[1..close];
                if (Time(tag) is { } time)
                {
                    times.Add(time);
                }
                else if (tag.StartsWith("offset:", StringComparison.OrdinalIgnoreCase)
                    && int.TryParse(tag[7..].Trim(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var ms))
                {
                    offset = TimeSpan.FromMilliseconds(Math.Clamp(ms, -600_000, 600_000));
                }
                rest = rest[(close + 1)..];
            }
            if (times.Count == 0)
            {
                continue;
            }
            var words = WordTimes().Replace(rest.ToString(), "").Trim();
            var shown = string.Concat(words.Where(c => !char.IsControl(c)));
            if (shown.Length > MaxLineLength)
            {
                shown = shown[..(MaxLineLength - 1)] + "…";
            }
            foreach (var time in times)
            {
                lines.Add(new LyricLine(time, shown));
            }
            if (lines.Count >= MaxLines)
            {
                break;
            }
        }
        // A positive offset shows the lines sooner.
        return lines
            .Select(l => l with { Time = l.Time - offset < TimeSpan.Zero ? TimeSpan.Zero : l.Time - offset })
            .OrderBy(l => l.Time)
            .ToList();
    }

    /// <summary>"01:02.34", "01:02.345", "01:02" or "01:02:34" (hundredths); null for a metadata tag.</summary>
    private static TimeSpan? Time(ReadOnlySpan<char> tag)
    {
        var colon = tag.IndexOf(':');
        if (colon <= 0 || !int.TryParse(tag[..colon], NumberStyles.None, CultureInfo.InvariantCulture, out var minutes))
        {
            return null;
        }
        var seconds = tag[(colon + 1)..];
        var fraction = ReadOnlySpan<char>.Empty;
        var split = seconds.IndexOfAny('.', ':');
        if (split >= 0)
        {
            fraction = seconds[(split + 1)..];
            seconds = seconds[..split];
        }
        if (seconds.Length is 0 or > 2
            || !int.TryParse(seconds, NumberStyles.None, CultureInfo.InvariantCulture, out var whole)
            || whole > 59
            || fraction.Length > 3
            || (fraction.Length > 0 && !int.TryParse(fraction, NumberStyles.None, CultureInfo.InvariantCulture, out _)))
        {
            return null;
        }
        var milliseconds = 0;
        if (fraction.Length > 0)
        {
            milliseconds = int.Parse(fraction, NumberStyles.None, CultureInfo.InvariantCulture) * (fraction.Length switch { 1 => 100, 2 => 10, _ => 1 });
        }
        return new TimeSpan(0, 0, Math.Min(minutes, 600), whole, milliseconds);
    }

    [GeneratedRegex(@"<\d{1,3}:\d{2}(?:[.:]\d{1,3})?>", RegexOptions.CultureInvariant)]
    private static partial Regex WordTimes();
}

/// <summary>Which line is sung at a position, and when that changes next.</summary>
public static class LyricsTiming
{
    /// <summary>The last line that started at or before the position; -1 before the first.</summary>
    public static int IndexAt(IReadOnlyList<LyricLine> lines, TimeSpan position)
    {
        var low = 0;
        var high = lines.Count - 1;
        var found = -1;
        while (low <= high)
        {
            var middle = low + (high - low) / 2;
            if (lines[middle].Time <= position)
            {
                found = middle;
                low = middle + 1;
            }
            else
            {
                high = middle - 1;
            }
        }
        return found;
    }

    /// <summary>When the next line starts after the position; null after the last one.</summary>
    public static TimeSpan? NextChange(IReadOnlyList<LyricLine> lines, TimeSpan position)
    {
        var next = IndexAt(lines, position) + 1;
        // Lines with the same time change together.
        while (next < lines.Count && lines[next].Time <= position)
        {
            next++;
        }
        return next < lines.Count ? lines[next].Time : null;
    }
}
