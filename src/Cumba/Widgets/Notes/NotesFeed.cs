using Cumba.Account;
using Cumba.Core.Graph;
using Cumba.Shell;
using Microsoft.UI.Dispatching;

namespace Cumba.Widgets.Notes;

/// <summary>A OneNote page as the widget shows it: the page and the start of its text.</summary>
internal sealed record NoteEntry(NotePage Page, string Preview);

/// <summary>
/// OneNote behind the Notes widget, on the UI thread, as the Mac's widget reads Apple Notes:
/// the six pages changed last with the start of their text, read when the widget comes on
/// screen (at most once a minute) and after a new note is saved. New notes become pages in
/// the default section; pages that are there are only opened, never changed (Cumba doesn't
/// even ask for that permission). --fake-microsoft uses a sample in memory.
/// </summary>
internal sealed class NotesFeed
{
    public const string Kind = "notes";

    private static readonly TimeSpan ReadAgainAfter = TimeSpan.FromMinutes(1);
    private static readonly string[] ReadScopes = [GraphApp.Scopes.NotesRead];
    private static readonly string[] CreateScopes = [GraphApp.Scopes.NotesCreate];

    private readonly DispatcherQueue queue;
    private readonly AppModel model;
    private readonly HashSet<object> viewers = [];
    private readonly bool fake = LaunchOptions.Current.FakeMicrosoft;
    private DateTimeOffset? readAt;
    private int generation;

    public NotesFeed(DispatcherQueue queue, AppModel model)
    {
        this.queue = queue;
        this.model = model;
        model.Changed += OnModelChanged;
        Shared = this;
    }

    /// <summary>The one feed, for its Settings page (whose context has no services).</summary>
    public static NotesFeed? Shared { get; private set; }

    /// <summary>Anything shown changed; on the UI thread.</summary>
    public event Action? Changed;

    /// <summary>The account is connected and allows reading pages and making new ones.</summary>
    public bool HasAccess =>
        fake || (MicrosoftAccount.Shared is { State: AccountState.SignedIn } account
            && account.Has(GraphApp.Scopes.NotesRead) && account.Has(GraphApp.Scopes.NotesCreate));

    /// <summary>The pages changed last, newest first.</summary>
    public IReadOnlyList<NoteEntry> Notes { get; private set; } = [];

    /// <summary>The pages were read at least once since the account connected.</summary>
    public bool Loaded { get; private set; }

    public bool IsLoading { get; private set; }

    /// <summary>The last read failed.</summary>
    public bool Failed { get; private set; }

    public void Start()
    {
        if (MicrosoftAccount.Shared is { } account)
        {
            account.Changed += OnAccountChanged;
        }
    }

    public void SetOnScreen(object viewer, bool onScreen)
    {
        if (!(onScreen ? viewers.Add(viewer) : viewers.Remove(viewer)) || !onScreen || viewers.Count != 1)
        {
            return;
        }
        var now = DateTimeOffset.Now;
        if (!(readAt is { } at && !Failed && now - at < ReadAgainAfter && now >= at))
        {
            Reload();
        }
    }

    /// <summary>Reads the pages changed last and their previews again.</summary>
    public async void Reload()
    {
        if (!HasAccess)
        {
            Forget();
            return;
        }
        var run = ++generation;
        IsLoading = true;
        Changed?.Invoke();
        try
        {
            var notes = fake ? NotesSample.Read() : await ReadAsync();
            if (run != generation)
            {
                return;
            }
            Notes = notes;
            Loaded = true;
            Failed = false;
            readAt = DateTimeOffset.Now;
        }
        catch (Exception e)
        {
            if (run == generation)
            {
                Failed = true;
                Log.Write($"notes not read: {Todos.TodoFeed.Describe(e)}");
            }
        }
        if (run == generation)
        {
            IsLoading = false;
            Changed?.Invoke();
        }
    }

    /// <summary>Saves what was typed as a new page; the first line is its title.</summary>
    public async Task<bool> SaveAsync(string text)
    {
        if (text.Trim().Length == 0 || !HasAccess)
        {
            return false;
        }
        try
        {
            if (fake)
            {
                NotesSample.Add(text.Trim());
            }
            else
            {
                await GraphClient.SendHtmlAsync(GraphNotes.NewPagePath, GraphNotes.NewPageHtml(text.Trim(), DateTimeOffset.Now), CreateScopes);
            }
        }
        catch (Exception e)
        {
            Log.Write($"note not saved: {Todos.TodoFeed.Describe(e)}");
            return false;
        }
        Reload();
        return true;
    }

    /// <summary>Opens a page in the OneNote app, or in the browser when there's no app for it.</summary>
    public static async Task<bool> OpenAsync(NotePage page)
    {
        foreach (var link in new[] { page.ClientUrl, page.WebUrl })
        {
            try
            {
                if (link is not null && await Windows.System.Launcher.LaunchUriAsync(link))
                {
                    return true;
                }
            }
            catch (Exception e)
            {
                Log.Write($"opening a note failed: {e.GetType().Name}");
            }
        }
        return false;
    }

    private void Forget()
    {
        generation++;
        Notes = [];
        Loaded = false;
        Failed = false;
        IsLoading = false;
        readAt = null;
        Changed?.Invoke();
    }

    private void OnAccountChanged() => queue.TryEnqueue(() =>
    {
        if (!HasAccess)
        {
            Forget();
        }
        else if (viewers.Count > 0 || !Loaded)
        {
            Reload();
        }
    });

    private void OnModelChanged(ModelChange what)
    {
        // Removed from the panel: nothing is kept.
        if ((what & ModelChange.Tabs) != 0 && Loaded && !model.Layout.Tabs.Any(t => t.Widgets.Contains(Kind)))
        {
            Forget();
        }
    }

    /// <summary>The pages, then all their previews in one $batch; a page without one shows none.</summary>
    private static async Task<IReadOnlyList<NoteEntry>> ReadAsync()
    {
        var pages = GraphNotes.Pages(await GraphClient.GetAsync(GraphNotes.PagesPath, ReadScopes));
        var previews = new Dictionary<string, string>();
        if (pages.Count > 0)
        {
            var body = GraphCalendar.Batch(pages.Select(p => GraphNotes.PreviewPath(p.Id)).ToList(), windowsZone: null);
            var answers = GraphCalendar.BatchAnswers(await GraphClient.SendJsonAsync(HttpMethod.Post, "/$batch", body, ReadScopes));
            foreach (var answer in answers)
            {
                if (answer.Status == 200 && int.TryParse(answer.Id, out var index) && index >= 0 && index < pages.Count
                    && GraphNotes.Preview(answer.Body) is { } preview)
                {
                    previews[pages[index].Id] = preview;
                }
            }
        }
        return pages.Select(p => new NoteEntry(p, previews.GetValueOrDefault(p.Id, ""))).ToList();
    }
}
