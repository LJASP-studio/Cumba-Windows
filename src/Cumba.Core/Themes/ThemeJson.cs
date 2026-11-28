using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Cumba.Core.Themes;

public sealed class ThemeFormatException(string message) : Exception(message);

/// <summary>
/// Reads and writes themes in the Mac app's format, so a theme moves between the two apps and
/// the site unchanged. Reading is tolerant: unknown keys are ignored and missing or invalid
/// values fall back to defaults. Writing matches Apple's JSONEncoder with pretty printing and
/// sorted keys, byte for byte.
/// </summary>
public static class ThemeJson
{
    private static readonly JsonDocumentOptions Options = new()
    {
        AllowTrailingCommas = true,
        CommentHandling = JsonCommentHandling.Skip,
    };

    public static Theme Parse(string json)
    {
        using var document = Load(json);
        if (document.RootElement.ValueKind != JsonValueKind.Object)
        {
            throw new ThemeFormatException("A theme file holds one JSON object.");
        }
        return Read(document.RootElement);
    }

    /// <summary>A JSON array of themes; entries that aren't objects are skipped.</summary>
    public static IReadOnlyList<Theme> ParseList(string json)
    {
        using var document = Load(json);
        if (document.RootElement.ValueKind != JsonValueKind.Array)
        {
            throw new ThemeFormatException("Expected a JSON array of themes.");
        }
        return document.RootElement.EnumerateArray()
            .Where(e => e.ValueKind == JsonValueKind.Object)
            .Select(Read)
            .ToList();
    }

    private static JsonDocument Load(string json)
    {
        try
        {
            return JsonDocument.Parse(json, Options);
        }
        catch (JsonException e)
        {
            throw new ThemeFormatException(e.Message);
        }
    }

    public static Theme Read(JsonElement obj)
    {
        var d = new Theme { Id = "", Name = "" };
        var theme = new Theme
        {
            Id = String(obj, "id") ?? d.Id,
            Name = String(obj, "name") ?? d.Name,
            Material = Enum(obj, "material", d.Material),
            Tint = Color(obj, "tint") ?? d.Tint,
            Background = Color(obj, "background") ?? d.Background,
            Gradient = Color(obj, "gradient") ?? d.Gradient,
            Foreground = Color(obj, "foreground") ?? d.Foreground,
            Secondary = Color(obj, "secondary") ?? d.Secondary,
            Accent = Color(obj, "accent") ?? d.Accent,
            CornerRadius = Number(obj, "cornerRadius") ?? d.CornerRadius,
            Spring = SpringValue(obj) ?? d.Spring,
            FontDesign = Enum(obj, "fontDesign", d.FontDesign),
            Shadow = Bool(obj, "shadow") ?? d.Shadow,
            Glow = Color(obj, "glow") ?? d.Glow,
            IndicatorColor = Enum(obj, "indicatorColor", d.IndicatorColor),
            Scenery = obj.TryGetProperty("scenery", out var s) && s.ValueKind == JsonValueKind.String
                && TryEnum<Scenery>(s.GetString(), out var scenery) ? scenery : d.Scenery,
        };
        return theme.Normalized();
    }

    private static string? String(JsonElement obj, string key) =>
        obj.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static double? Number(JsonElement obj, string key) =>
        obj.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetDouble(out var n) ? n : null;

    private static bool? Bool(JsonElement obj, string key) =>
        obj.TryGetProperty(key, out var v) && v.ValueKind is JsonValueKind.True or JsonValueKind.False ? v.GetBoolean() : null;

    private static HexColor? Color(JsonElement obj, string key) => HexColor.Parse(String(obj, key));

    private static T Enum<T>(JsonElement obj, string key, T fallback) where T : struct, Enum =>
        TryEnum<T>(String(obj, key), out var value) ? value : fallback;

    /// <summary>Raw values are the Mac's: lower camel case, e.g. <c>monospaced</c>, <c>default</c>.</summary>
    internal static bool TryEnum<T>(string? raw, out T value) where T : struct, Enum
    {
        foreach (var candidate in System.Enum.GetValues<T>())
        {
            if (RawValue(candidate) == raw)
            {
                value = candidate;
                return true;
            }
        }
        value = default;
        return false;
    }

    internal static string RawValue<T>(T value) where T : struct, Enum
    {
        var name = value.ToString();
        return char.ToLowerInvariant(name[0]) + name[1..];
    }

    /// <summary><c>animation</c> needs both values, as the Mac's Codable struct does.</summary>
    private static ThemeSpring? SpringValue(JsonElement obj)
    {
        if (!obj.TryGetProperty("animation", out var a) || a.ValueKind != JsonValueKind.Object)
        {
            return null;
        }
        var response = Number(a, "response");
        var damping = Number(a, "damping");
        return response is { } r && damping is { } dmp ? new ThemeSpring(r, dmp) : null;
    }

    public static string Write(Theme theme)
    {
        var builder = new StringBuilder();
        WriteObject(builder, theme, 0);
        return builder.ToString();
    }

    public static string WriteList(IEnumerable<Theme> themes)
    {
        var builder = new StringBuilder("[\n");
        var first = true;
        foreach (var theme in themes)
        {
            if (!first)
            {
                builder.Append(",\n");
            }
            first = false;
            builder.Append("  ");
            WriteObject(builder, theme, 1);
        }
        builder.Append("\n]");
        return builder.ToString();
    }

    private static void WriteObject(StringBuilder b, Theme t, int level)
    {
        // Sorted by key, as Apple's .sortedKeys does (ordinal on the UTF-8 bytes).
        var fields = new SortedDictionary<string, string>(StringComparer.Ordinal)
        {
            ["accent"] = Quote(t.Accent.Hex),
            ["animation"] = SpringObject(t.Spring, level + 1),
            ["background"] = Quote(t.Background.Hex),
            ["cornerRadius"] = Num(t.CornerRadius),
            ["fontDesign"] = Quote(RawValue(t.FontDesign)),
            ["foreground"] = Quote(t.Foreground.Hex),
            ["id"] = Quote(t.Id),
            ["indicatorColor"] = Quote(RawValue(t.IndicatorColor)),
            ["material"] = Quote(RawValue(t.Material)),
            ["name"] = Quote(t.Name),
            ["secondary"] = Quote(t.Secondary.Hex),
            ["shadow"] = t.Shadow ? "true" : "false",
            ["tint"] = Quote(t.Tint.Hex),
        };
        if (t.Gradient is { } gradient)
        {
            fields["gradient"] = Quote(gradient.Hex);
        }
        if (t.Glow is { } glow)
        {
            fields["glow"] = Quote(glow.Hex);
        }
        if (t.Scenery is { } scenery)
        {
            fields["scenery"] = Quote(RawValue(scenery));
        }
        AppendFields(b, fields, level);
    }

    private static string SpringObject(ThemeSpring spring, int level)
    {
        var b = new StringBuilder();
        AppendFields(b, new SortedDictionary<string, string>(StringComparer.Ordinal)
        {
            ["damping"] = Num(spring.Damping),
            ["response"] = Num(spring.Response),
        }, level);
        return b.ToString();
    }

    private static void AppendFields(StringBuilder b, SortedDictionary<string, string> fields, int level)
    {
        var indent = new string(' ', (level + 1) * 2);
        b.Append("{\n");
        var i = 0;
        foreach (var (key, value) in fields)
        {
            b.Append(indent).Append(Quote(key)).Append(" : ").Append(value);
            b.Append(++i < fields.Count ? ",\n" : "\n");
        }
        b.Append(new string(' ', level * 2)).Append('}');
    }

    /// <summary>Shortest text that reads back as the same double, like Apple's encoder.</summary>
    private static string Num(double value) => value.ToString("R", CultureInfo.InvariantCulture);

    /// <summary>JSON string as Apple's encoder writes it: slashes escaped, other text as is.</summary>
    internal static string Quote(string text)
    {
        var b = new StringBuilder(text.Length + 2).Append('"');
        foreach (var c in text)
        {
            switch (c)
            {
                case '"': b.Append("\\\""); break;
                case '\\': b.Append("\\\\"); break;
                case '/': b.Append("\\/"); break;
                case '\n': b.Append("\\n"); break;
                case '\r': b.Append("\\r"); break;
                case '\t': b.Append("\\t"); break;
                case '\b': b.Append("\\b"); break;
                case '\f': b.Append("\\f"); break;
                default:
                    if (c < 0x20)
                    {
                        b.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                    }
                    else
                    {
                        b.Append(c);
                    }
                    break;
            }
        }
        return b.Append('"').ToString();
    }
}
