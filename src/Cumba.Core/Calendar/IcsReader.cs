using System.Text;

namespace Cumba.Core.Ics;

/// <summary>One content line: its name (upper case), parameters and raw value.</summary>
public sealed record IcsProperty(string Name, IReadOnlyDictionary<string, string> Parameters, string Value)
{
    public string? Parameter(string name) => Parameters.TryGetValue(name, out var value) ? value : null;
}

/// <summary>A BEGIN/END block (VCALENDAR, VEVENT, VTIMEZONE, ...) with its lines and the blocks inside it.</summary>
public sealed class IcsComponent(string name)
{
    public string Name { get; } = name;
    public List<IcsProperty> Properties { get; } = [];
    public List<IcsComponent> Children { get; } = [];

    public IcsProperty? First(string name) => Properties.FirstOrDefault(p => p.Name == name);

    public IEnumerable<IcsProperty> All(string name) => Properties.Where(p => p.Name == name);
}

/// <summary>
/// Reads iCalendar text (RFC 5545) into components: unfolds long lines, splits each line
/// into name, parameters and value, and nests BEGIN/END blocks. Lines it can't read are
/// skipped; a file cut short keeps what it had.
/// </summary>
public static class IcsReader
{
    /// <summary>Components deeper than this are skipped, so a hostile file can't nest forever.</summary>
    private const int MaxDepth = 8;

    /// <summary>The top-level components (normally one VCALENDAR).</summary>
    public static List<IcsComponent> Read(string text, int maxComponents = 100_000)
    {
        var roots = new List<IcsComponent>();
        var stack = new Stack<IcsComponent>();
        var skippedDepth = 0;
        var count = 0;
        foreach (var line in Unfold(text))
        {
            if (ParseLine(line) is not { } property)
            {
                continue;
            }
            if (property.Name == "BEGIN")
            {
                if (skippedDepth > 0 || stack.Count >= MaxDepth || count >= maxComponents)
                {
                    skippedDepth++;
                    continue;
                }
                count++;
                var component = new IcsComponent(property.Value.Trim().ToUpperInvariant());
                if (stack.TryPeek(out var parent))
                {
                    parent.Children.Add(component);
                }
                else
                {
                    roots.Add(component);
                }
                stack.Push(component);
            }
            else if (property.Name == "END")
            {
                if (skippedDepth > 0)
                {
                    skippedDepth--;
                }
                else if (stack.Count > 0)
                {
                    stack.Pop();
                }
            }
            else if (skippedDepth == 0 && stack.TryPeek(out var current))
            {
                current.Properties.Add(property);
            }
        }
        return roots;
    }

    /// <summary>Lines with folding undone: a line break followed by a space or tab continues the line.</summary>
    public static IEnumerable<string> Unfold(string text)
    {
        var line = new StringBuilder();
        var start = 0;
        while (start <= text.Length)
        {
            var end = text.IndexOfAny(['\r', '\n'], start);
            if (end < 0)
            {
                end = text.Length;
            }
            var length = end - start;
            if (length > 0 && (text[start] == ' ' || text[start] == '\t') && line.Length > 0)
            {
                line.Append(text, start + 1, length - 1);
            }
            else
            {
                if (line.Length > 0)
                {
                    yield return line.ToString();
                    line.Clear();
                }
                line.Append(text, start, length);
            }
            if (end >= text.Length)
            {
                break;
            }
            // \r\n is one break; a lone \r or \n is one too.
            start = end + (text[end] == '\r' && end + 1 < text.Length && text[end + 1] == '\n' ? 2 : 1);
        }
        if (line.Length > 0)
        {
            yield return line.ToString();
        }
    }

    /// <summary>name *(";" param) ":" value; parameter values may be quoted and hold ":" or ";".</summary>
    public static IcsProperty? ParseLine(string line)
    {
        var i = 0;
        while (i < line.Length && line[i] != ';' && line[i] != ':')
        {
            i++;
        }
        if (i == 0 || i >= line.Length)
        {
            return null;
        }
        var name = line[..i].Trim().ToUpperInvariant();
        var parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        while (i < line.Length && line[i] == ';')
        {
            i++;
            var nameStart = i;
            while (i < line.Length && line[i] != '=' && line[i] != ';' && line[i] != ':')
            {
                i++;
            }
            var parameterName = line[nameStart..i].Trim();
            var value = new StringBuilder();
            if (i < line.Length && line[i] == '=')
            {
                i++;
                while (i < line.Length && line[i] != ';' && line[i] != ':')
                {
                    if (line[i] == '"')
                    {
                        var close = line.IndexOf('"', i + 1);
                        if (close < 0)
                        {
                            close = line.Length;
                        }
                        value.Append(line, i + 1, close - i - 1);
                        i = Math.Min(close + 1, line.Length);
                    }
                    else
                    {
                        value.Append(line[i]);
                        i++;
                    }
                }
            }
            if (parameterName.Length > 0)
            {
                parameters[parameterName] = value.ToString();
            }
        }
        if (i >= line.Length || line[i] != ':')
        {
            return null;
        }
        return new IcsProperty(name, parameters, line[(i + 1)..]);
    }

    /// <summary>A TEXT value: \n is a line break, \\ \; \, are the characters themselves.</summary>
    public static string Unescape(string value)
    {
        if (!value.Contains('\\'))
        {
            return value;
        }
        var text = new StringBuilder(value.Length);
        for (var i = 0; i < value.Length; i++)
        {
            var c = value[i];
            if (c == '\\' && i + 1 < value.Length)
            {
                var next = value[++i];
                text.Append(next is 'n' or 'N' ? '\n' : next);
            }
            else
            {
                text.Append(c);
            }
        }
        return text.ToString();
    }
}
