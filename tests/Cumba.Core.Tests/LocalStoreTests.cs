using Cumba.Core.Notes;
using Cumba.Core.Todos;

namespace Cumba.Core.Tests;

public static class LocalStoreTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 2, 9, 0, 0, TimeSpan.FromHours(3));

    [Test]
    public static void ToDosAreAddedTickedOffAndKeptAMonth()
    {
        var book = TodoBook.Empty
            .Add("Send the invoice", "a", Start)
            .Add("  Book\nthe dentist  ", "b", Start.AddMinutes(1))
            .Add("   ", "c", Start.AddMinutes(2));
        Expect.SequenceEqual(["Send the invoice", "Book the dentist"], book.Open.Select(i => i.Title));
        var ticked = book.Complete("a", Start.AddDays(1));
        Expect.SequenceEqual(["b"], ticked.Open.Select(i => i.Id));
        Expect.Equal(2, ticked.Items.Count);
        Expect.Equal(2, ticked.Pruned(Start.AddDays(30)).Items.Count);
        Expect.Equal(1, ticked.Pruned(Start.AddDays(32)).Items.Count);
        Expect.Equal(0, ticked.Delete("b").Open.Count);
        Expect.Equal(TodoBook.TitleLimit, TodoBook.Empty.Add(new string('x', 400), "d", Start).Open[0].Title.Length);
    }

    [Test]
    public static void ToDosRoundTripAndBadFilesAreNoticed()
    {
        var book = TodoBook.Empty.Add("Milk", "a", Start).Add("Bread", "b", Start.AddMinutes(1)).Complete("b", Start.AddHours(1));
        var read = TodoBook.Parse(book.ToJson());
        Expect.SequenceEqual(book.Items, read!.Items);
        Expect.Equal<TodoBook?>(null, TodoBook.Parse("not json"));
        Expect.Equal<TodoBook?>(null, TodoBook.Parse("""{ "notes": [] }"""));
        // A to-do with a missing or bad field is left out; the rest stay.
        var mixed = TodoBook.Parse("""{ "todos": [ { "id": "a", "title": "Milk", "created": "2026-12-02T09:00:00+03:00" }, { "id": "b", "title": 5 }, { "title": "No id" } ] }""");
        Expect.SequenceEqual(["Milk"], mixed!.Open.Select(i => i.Title));
        // Turkish and other letters stay as they are in the file.
        Expect.True(TodoBook.Empty.Add("Süt al", "ç", Start).ToJson().Contains("Süt al"));
    }

    [Test]
    public static void ANotesFirstLineIsItsTitle()
    {
        var note = new Note("a", "\n  Shopping \n\nMilk\nBread", Start, Start);
        Expect.Equal("Shopping", note.Title);
        Expect.Equal("Milk", note.Preview);
        Expect.Equal("", new Note("b", "Only a title", Start, Start).Preview);
    }

    [Test]
    public static void NotesAreSavedChangedAndDeleted()
    {
        var book = NoteBook.Empty.Save(null, "First\r\nline two", "a", Start).Save(null, "Second", "b", Start.AddMinutes(1));
        Expect.SequenceEqual(["b", "a"], book.Recent.Select(n => n.Id));
        Expect.Equal("First\nline two", book.Notes[0].Text);
        // Changing a note moves it to the top and keeps when it was made.
        var changed = book.Save("a", "First, changed", "unused", Start.AddMinutes(5));
        Expect.SequenceEqual(["a", "b"], changed.Recent.Select(n => n.Id));
        Expect.Equal(Start, changed.Recent[0].Created);
        Expect.Equal(2, changed.Notes.Count);
        // Empty text deletes nothing and adds nothing.
        Expect.Equal(2, changed.Save("a", "   ", "c", Start).Notes.Count);
        Expect.Equal("First, changed", changed.Save("a", " \n ", "c", Start).Recent[0].Title);
        Expect.SequenceEqual(["b"], changed.Delete("a").Notes.Select(n => n.Id));
        Expect.Equal(NoteBook.MaxLength, NoteBook.Empty.Save(null, new string('x', 30_000), "d", Start).Notes[0].Text.Length);
        // A long note isn't cut through the middle of an emoji.
        var emoji = NoteBook.Empty.Save(null, new string('x', NoteBook.MaxLength - 1) + "😀", "e", Start).Notes[0].Text;
        Expect.Equal(NoteBook.MaxLength - 1, emoji.Length);
        // Saving the same text again changes nothing, so the list keeps its order.
        Expect.True(ReferenceEquals(changed, changed.Save("a", "First, changed", "unused", Start.AddHours(1))));
        Expect.SequenceEqual(["a", "b"], changed.Save("b", "Second", "unused", Start.AddHours(1)).Recent.Select(n => n.Id));
    }

    [Test]
    public static void NotesRoundTripAndBadFilesAreNoticed()
    {
        var book = NoteBook.Empty.Save(null, "Plan\n- one\n- two", "a", Start).Save(null, "Ideas", "b", Start.AddDays(1));
        var read = NoteBook.Parse(book.ToJson());
        Expect.SequenceEqual(book.Notes, read!.Notes);
        Expect.Equal<NoteBook?>(null, NoteBook.Parse("[1]"));
        Expect.Equal(0, NoteBook.Parse("""{ "notes": [ { "id": "a", "text": "   ", "created": "2026-12-02T09:00:00Z", "modified": "2026-12-02T09:00:00Z" } ] }""")!.Notes.Count);
    }
}
