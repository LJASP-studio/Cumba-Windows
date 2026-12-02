using Cumba.Core.Notes;
using Cumba.Shell;

namespace Cumba.Widgets.Notes;

/// <summary>
/// The notes behind the Notes widget, on the UI thread, kept on this PC in notes.json in
/// Cumba's folder (the Mac's widget shows Apple Notes). Notes are made and changed in the
/// panel and deleted from their menu. Nothing goes online.
/// </summary>
internal sealed class NotesFeed
{
    public const string Kind = "notes";
    /// <summary>Notes listed in the detailed widget, as the Mac's six.</summary>
    public const int Shown = 6;

    private static readonly TimeSpan SaveDelay = TimeSpan.FromMilliseconds(300);

    private readonly AppModel model;
    private NoteBook book = NoteBook.Empty;

    public NotesFeed(AppModel model)
    {
        this.model = model;
        Shared = this;
    }

    /// <summary>The one feed, for its Settings page (whose context has no services).</summary>
    public static NotesFeed? Shared { get; private set; }

    public static string FilePath => Path.Combine(AppPaths.Data, "notes.json");

    /// <summary>Anything shown changed; on the UI thread.</summary>
    public event Action? Changed;

    /// <summary>Changed last first.</summary>
    public IReadOnlyList<Note> Notes => book.Recent;

    /// <summary>The file was read (or there was none).</summary>
    public bool Loaded { get; private set; }

    public Note? Find(string id) => book.Notes.FirstOrDefault(n => n.Id == id);

    public async void Start()
    {
        book = await LocalFile.ReadAsync(FilePath, NoteBook.Parse) ?? NoteBook.Empty;
        Loaded = true;
        Changed?.Invoke();
    }

    /// <summary>Saves a new note, or the note with this id; false when there's nothing to save.</summary>
    public bool Save(string? id, string text)
    {
        if (!Loaded)
        {
            return false;
        }
        var next = book.Save(id, text, Guid.NewGuid().ToString("N"), DateTimeOffset.Now);
        if (ReferenceEquals(next, book))
        {
            // The same text as before is already saved; only an empty or extra note isn't.
            return id is not null && Find(id) is not null && text.Trim().Length > 0;
        }
        Set(next);
        return true;
    }

    public void Delete(string id) => Set(book.Delete(id));

    private void Set(NoteBook next)
    {
        book = next;
        model.Files.Write(FilePath, book.ToJson(), SaveDelay);
        Changed?.Invoke();
    }
}
