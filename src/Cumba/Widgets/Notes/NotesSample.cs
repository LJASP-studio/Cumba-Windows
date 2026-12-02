using Cumba.Core.Graph;

namespace Cumba.Widgets.Notes;

/// <summary>
/// --fake-microsoft: a few OneNote pages in memory for screenshots and tests without an
/// account. New notes go only to this copy, which is gone when Cumba quits.
/// </summary>
internal static class NotesSample
{
    private static readonly List<NoteEntry> Pages = Seed();

    public static IReadOnlyList<NoteEntry> Read() =>
        Pages.OrderByDescending(p => p.Page.Modified).Take(GraphNotes.Shown).ToList();

    public static void Add(string text)
    {
        var lines = GraphNotes.Lines(text);
        var preview = string.Join(' ', lines.Skip(1).Select(l => l.Trim()).Where(l => l.Length > 0));
        Pages.Add(new NoteEntry(new NotePage(Guid.NewGuid().ToString("N"), lines[0].Trim(), DateTimeOffset.Now, null, null), preview));
    }

    private static List<NoteEntry> Seed()
    {
        var now = DateTimeOffset.Now;
        return
        [
            Entry("Trip to the coast", now.AddMinutes(-40), "Pack the charger, book the ferry for Saturday morning."),
            Entry("Ideas for the weekend", now.AddHours(-3), "Long walk by the water, the new bakery, call grandma."),
            Entry("Reading list", now.AddDays(-2), "Three short novels and the book about maps."),
            Entry("Meeting notes", now.AddDays(-4), "Ship the beta on Friday. Ask about the icons."),
        ];
    }

    private static NoteEntry Entry(string title, DateTimeOffset modified, string preview) =>
        new(new NotePage(Guid.NewGuid().ToString("N"), title, modified, null, null), preview);
}
