using Cumba.Core.Todos;
using Cumba.Shell;

namespace Cumba.Widgets.Todos;

/// <summary>
/// The to-dos behind the To-dos widget, on the UI thread, kept on this PC in todos.json in
/// Cumba's folder (the Mac's widget shows Apple Reminders). Ticking one off shows it checked
/// a moment, as on the Mac, then it leaves the list. Nothing goes online.
/// </summary>
internal sealed class TodoFeed
{
    public const string Kind = "reminders";

    private static readonly TimeSpan SaveDelay = TimeSpan.FromMilliseconds(300);
    private static readonly TimeSpan TickedFor = TimeSpan.FromMilliseconds(700);

    private readonly AppModel model;
    private readonly HashSet<string> ticked = [];
    private TodoBook book = TodoBook.Empty;

    public TodoFeed(AppModel model)
    {
        this.model = model;
        Shared = this;
    }

    /// <summary>The one feed, for its Settings page (whose context has no services).</summary>
    public static TodoFeed? Shared { get; private set; }

    public static string FilePath => Path.Combine(AppPaths.Data, "todos.json");

    /// <summary>Anything shown changed; on the UI thread.</summary>
    public event Action? Changed;

    /// <summary>The open to-dos, oldest first.</summary>
    public IReadOnlyList<TodoItem> Items => book.Open;

    /// <summary>The file was read (or there was none).</summary>
    public bool Loaded { get; private set; }

    /// <summary>Ticked a moment ago: shown checked briefly before it leaves the list.</summary>
    public bool IsTicked(string id) => ticked.Contains(id);

    public async void Start()
    {
        var read = await LocalFile.ReadAsync(FilePath, TodoBook.Parse);
        var now = DateTimeOffset.Now;
        book = read?.Pruned(now) ?? TodoBook.Empty;
        if (read is not null && read.Items.Count != book.Items.Count)
        {
            Write();
        }
        Loaded = true;
        Changed?.Invoke();
    }

    public async void Tick(TodoItem item)
    {
        if (!ticked.Add(item.Id))
        {
            return;
        }
        Changed?.Invoke();
        await Task.Delay(TickedFor);
        ticked.Remove(item.Id);
        Save(book.Complete(item.Id, DateTimeOffset.Now));
    }

    public void Add(string text) => Save(book.Add(text, Guid.NewGuid().ToString("N"), DateTimeOffset.Now));

    public void Delete(string id) => Save(book.Delete(id));

    private void Save(TodoBook next)
    {
        if (!Loaded || ReferenceEquals(next, book))
        {
            return;
        }
        book = next;
        Write();
        Changed?.Invoke();
    }

    private void Write() => model.Files.Write(FilePath, book.ToJson(), SaveDelay);
}
