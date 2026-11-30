using System.Globalization;
using System.Text.Json;

namespace Cumba.Core.Agents;

/// <summary>Tool inputs, which differ per tool, as text people can read and as JSON to send back.</summary>
public static class HookJson
{
    /// <summary>
    /// An object as "name: value" lines, easier to read than JSON: strings as they are, other
    /// values as JSON. Keys that aren't plain names, and strings with line breaks, keep their
    /// quotes, so no value can pass for another field.
    /// </summary>
    public static string FieldLines(JsonElement value)
    {
        if (value.ValueKind != JsonValueKind.Object)
        {
            return Rendered(value);
        }
        var fields = Fields(value);
        if (fields.Count == 0 || !fields.All(f => IsPlainKey(f.Key)))
        {
            return Rendered(value);
        }
        return string.Join("\n", fields.Select(f =>
            f.Value.ValueKind == JsonValueKind.String && f.Value.GetString() is { } text && !HasLineBreak(text)
                ? $"{f.Key}: {text}"
                : $"{f.Key}: {Rendered(f.Value)}"));
    }

    /// <summary>Indented JSON with sorted keys, for showing unknown tool inputs.</summary>
    public static string Rendered(JsonElement value, string indent = "")
    {
        var inner = indent + "  ";
        switch (value.ValueKind)
        {
            case JsonValueKind.String:
                var text = value.GetString() ?? "";
                return "\"" + text.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal) + "\"";
            case JsonValueKind.Number:
                return Number(value);
            case JsonValueKind.True:
                return "true";
            case JsonValueKind.False:
                return "false";
            case JsonValueKind.Array:
                var items = value.EnumerateArray().ToList();
                if (items.Count == 0)
                {
                    return "[]";
                }
                return "[\n" + string.Join(",\n", items.Select(i => inner + Rendered(i, inner))) + "\n" + indent + "]";
            case JsonValueKind.Object:
                var fields = Fields(value);
                if (fields.Count == 0)
                {
                    return "{}";
                }
                return "{\n" + string.Join(",\n", fields.Select(f => $"{inner}\"{f.Key}\": {Rendered(f.Value, inner)}")) + "\n" + indent + "}";
            default:
                return "null";
        }
    }

    /// <summary>An object's fields by key; a repeated key keeps its last value, as JSON decoders do.</summary>
    public static List<KeyValuePair<string, JsonElement>> Fields(JsonElement value)
    {
        var fields = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (var property in value.EnumerateObject())
        {
            fields[property.Name] = property.Value;
        }
        return fields.OrderBy(f => f.Key, StringComparer.Ordinal).ToList();
    }

    /// <summary>Writes a value with every object's keys sorted, as the Mac's answers are.</summary>
    public static void WriteSorted(Utf8JsonWriter writer, JsonElement value)
    {
        switch (value.ValueKind)
        {
            case JsonValueKind.Object:
                writer.WriteStartObject();
                foreach (var (key, field) in Fields(value))
                {
                    writer.WritePropertyName(key);
                    WriteSorted(writer, field);
                }
                writer.WriteEndObject();
                break;
            case JsonValueKind.Array:
                writer.WriteStartArray();
                foreach (var item in value.EnumerateArray())
                {
                    WriteSorted(writer, item);
                }
                writer.WriteEndArray();
                break;
            default:
                value.WriteTo(writer);
                break;
        }
    }

    public static string? String(JsonElement? obj, string key) =>
        obj is { ValueKind: JsonValueKind.Object } o && o.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    public static JsonElement? Property(JsonElement? obj, string key) =>
        obj is { ValueKind: JsonValueKind.Object } o && o.TryGetProperty(key, out var v) ? v : null;

    public static double? Double(JsonElement? obj, string key) =>
        Property(obj, key) is { ValueKind: JsonValueKind.Number } v && v.TryGetDouble(out var d) ? d : null;

    private static string Number(JsonElement value)
    {
        if (!value.TryGetDouble(out var number))
        {
            return value.GetRawText();
        }
        return Math.Round(number) == number && Math.Abs(number) < 1e15
            ? ((long)number).ToString(CultureInfo.InvariantCulture)
            : number.ToString("R", CultureInfo.InvariantCulture);
    }

    private static bool IsPlainKey(string key) =>
        key.Length > 0 && key.All(c => c < 128 && (char.IsAsciiLetterOrDigit(c) || c is '_' or '.' or '-'));

    private static bool HasLineBreak(string text) =>
        text.Any(c => c is '\n' or '\r' or '\u000B' or '\u000C' or '\u0085' or '\u2028' or '\u2029');
}
