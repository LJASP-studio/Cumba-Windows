using System.Text.Json;
using System.Text.Json.Nodes;
using Cumba.Core.Agents;
using Cumba.Core.Todos;

namespace Cumba.Core.Notes;

/// <summary>A note: its text, whose first line is its title, as in Apple Notes.</summary>
public sealed record Note(string Id, string Text, DateTimeOffset Created, DateTimeOffset Modified)
{
    private const int LineLimit = 200;

    public string Title => Lines().FirstOrDefault() ?? "";

    /// <summary>The start of the text after the title, as Apple Notes shows it under the title.</summary>
    public string Preview => Lines().Skip(1).FirstOrDefault() ?? "";

    private IEnumerable<string> Lines() =>
        Text.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).Select(l => Graphemes.Prefix(l, LineLimit));
}

/// <summary>
/// The Notes widget's notes, kept on this PC in Cumba's folder (notes.json): the Mac's widget
/// shows Apple Notes, Windows has Cumba's own notes. A note is made or changed in the panel,
/// and deleted only from its menu.
/// </summary>
public sealed record NoteBook(IReadOnlyList<Note> Notes)
{
    public const int MaxLength = 20_000;
    public const int MaxNotes = 1000;

    public static NoteBook Empty { get; } = new([]);

    /// <summary>Changed last first.</summary>
    public IReadOnlyList<Note> Recent => Notes.OrderByDescending(n => n.Modified).ToList();

    /// <summary>
    /// Saves a new note, or the text of the one with <paramref name="id"/>. Unchanged when the
    /// text is empty (deleting is its own step) or a new note wouldn't fit.
    /// </summary>
    public NoteBook Save(string? id, string text, string newId, DateTimeOffset now)
    {
        var clean = Clean(text);
        if (clean.Trim().Length == 0)
        {
            return this;
        }
        if (id is not null && Notes.FirstOrDefault(n => n.Id == id) is { } note)
        {
            // Saving the same text again leaves the note, and its place in the list, as it was.
            return note.Text == clean ? this : new(Notes.Select(n => n.Id == id ? n with { Text = clean, Modified = now } : n).ToList());
        }
        return Notes.Count >= MaxNotes ? this : new([.. Notes, new Note(newId, clean, now, now)]);
    }

    public NoteBook Delete(string id) => new(Notes.Where(n => n.Id != id).ToList());

    private static string Clean(string text)
    {
        var lines = text.Replace("\r\n", "\n").Replace('\r', '\n');
        if (lines.Length <= MaxLength)
        {
            return lines;
        }
        // Never cut between the two halves of a character outside the basic plane.
        var cut = char.IsHighSurrogate(lines[MaxLength - 1]) ? MaxLength - 1 : MaxLength;
        return lines[..cut];
    }

    /// <summary>Null when the text isn't a notes file; a note with a missing or bad field is left out.</summary>
    public static NoteBook? Parse(string json)
    {
        try
        {
            if (JsonNode.Parse(json) is not JsonObject root || root["notes"] is not JsonArray list)
            {
                return null;
            }
            var notes = new List<Note>();
            foreach (var node in list)
            {
                if (node is JsonObject o && TodoBook.Text(o, "id") is { Length: > 0 } id && TodoBook.Text(o, "text") is { } text
                    && TodoBook.Date(o, "created") is { } created && TodoBook.Date(o, "modified") is { } modified
                    && Clean(text).Trim().Length > 0 && !notes.Any(n => n.Id == id))
                {
                    notes.Add(new Note(id, Clean(text), created, modified));
                }
            }
            return new NoteBook(notes);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public string ToJson()
    {
        var list = new JsonArray();
        foreach (var note in Notes)
        {
            list.Add(new JsonObject
            {
                ["id"] = note.Id,
                ["text"] = note.Text,
                ["created"] = TodoBook.Stamp(note.Created),
                ["modified"] = TodoBook.Stamp(note.Modified),
            });
        }
        return new JsonObject { ["version"] = 1, ["notes"] = list }.ToJsonString(new JsonSerializerOptions
        {
            WriteIndented = true,
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        });
    }
}
