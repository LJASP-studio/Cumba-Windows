using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Cumba.Core.Agents;

namespace Cumba.Core.Todos;

/// <summary>A to-do; <see cref="Completed"/> is set when it's ticked off.</summary>
public sealed record TodoItem(string Id, string Title, DateTimeOffset Created, DateTimeOffset? Completed = null);

/// <summary>
/// The To-dos widget's to-dos, kept on this PC in Cumba's folder (todos.json): the Mac's
/// widget shows Apple Reminders, Windows has Cumba's own list. Ticked-off to-dos leave the
/// list but stay in the file for 30 days; only Delete takes one out at once.
/// </summary>
public sealed record TodoBook(IReadOnlyList<TodoItem> Items)
{
    public const int TitleLimit = 255;
    public const int MaxOpen = 500;
    public static readonly TimeSpan KeepDone = TimeSpan.FromDays(30);

    public static TodoBook Empty { get; } = new([]);

    /// <summary>The to-dos not ticked off yet, oldest first, as they were added.</summary>
    public IReadOnlyList<TodoItem> Open => Items.Where(i => i.Completed is null).OrderBy(i => i.Created).ToList();

    /// <summary>One line of at most 255 characters; unchanged when the title is empty or the list is full.</summary>
    public TodoBook Add(string title, string id, DateTimeOffset now)
    {
        var clean = Clean(title);
        return clean.Length == 0 || Open.Count >= MaxOpen ? this : new([.. Items, new TodoItem(id, clean, now)]);
    }

    public TodoBook Complete(string id, DateTimeOffset now) =>
        new(Items.Select(i => i.Id == id && i.Completed is null ? i with { Completed = now } : i).ToList());

    public TodoBook Delete(string id) => new(Items.Where(i => i.Id != id).ToList());

    /// <summary>Without the to-dos ticked off more than 30 days ago.</summary>
    public TodoBook Pruned(DateTimeOffset now) =>
        new(Items.Where(i => i.Completed is not { } done || now - done < KeepDone).ToList());

    public static string Clean(string title)
    {
        var line = string.Join(' ', title.Split(['\r', '\n', '\t'], StringSplitOptions.RemoveEmptyEntries).Select(p => p.Trim()).Where(p => p.Length > 0));
        return Graphemes.Prefix(line, TitleLimit);
    }

    /// <summary>Null when the text isn't a to-do file; a to-do with a missing or bad field is left out.</summary>
    public static TodoBook? Parse(string json)
    {
        try
        {
            if (JsonNode.Parse(json) is not JsonObject root || root["todos"] is not JsonArray list)
            {
                return null;
            }
            var items = new List<TodoItem>();
            foreach (var node in list)
            {
                if (node is JsonObject o && Text(o, "id") is { Length: > 0 } id && Text(o, "title") is { } title
                    && Date(o, "created") is { } created && !items.Any(i => i.Id == id))
                {
                    var clean = Clean(title);
                    if (clean.Length > 0)
                    {
                        items.Add(new TodoItem(id, clean, created, Date(o, "completed")));
                    }
                }
            }
            return new TodoBook(items);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public string ToJson()
    {
        var list = new JsonArray();
        foreach (var item in Items)
        {
            var o = new JsonObject { ["id"] = item.Id, ["title"] = item.Title, ["created"] = Stamp(item.Created) };
            if (item.Completed is { } done)
            {
                o["completed"] = Stamp(done);
            }
            list.Add(o);
        }
        return new JsonObject { ["version"] = 1, ["todos"] = list }.ToJsonString(TodoJson.Indented);
    }

    internal static string? Text(JsonObject o, string key) => o[key] is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;

    internal static DateTimeOffset? Date(JsonObject o, string key) =>
        Text(o, key) is { } s && DateTimeOffset.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var d) ? d : null;

    internal static string Stamp(DateTimeOffset date) => date.ToString("o", CultureInfo.InvariantCulture);
}

internal static class TodoJson
{
    public static readonly JsonSerializerOptions Indented = new() { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
}
