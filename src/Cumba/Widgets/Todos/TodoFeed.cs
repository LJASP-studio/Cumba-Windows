using Cumba.Account;
using Cumba.Core.Graph;
using Cumba.Shell;
using Microsoft.UI.Dispatching;

namespace Cumba.Widgets.Todos;

/// <summary>
/// Microsoft To Do behind the To-dos widget, on the UI thread, as the Mac's widget reads
/// Apple Reminders: one list's open tasks, read when the widget comes on screen (at most
/// once a minute) and after each change. Ticking one off marks it completed in To Do; adding
/// one makes a task there; nothing is ever deleted. Nothing goes out while the widget isn't
/// on screen, apart from what Settings asks for. --fake-microsoft uses a sample in memory.
/// </summary>
internal sealed class TodoFeed
{
    public const string Kind = "reminders";
    /// <summary>The list shown, the Mac's key; none is To Do's default list.</summary>
    public const string ListKey = "reminders.list";

    private const int MaxPages = 5;
    private static readonly TimeSpan ReadAgainAfter = TimeSpan.FromMinutes(1);
    private static readonly string[] Scopes = [GraphApp.Scopes.Tasks];

    private readonly DispatcherQueue queue;
    private readonly AppModel model;
    private readonly HashSet<object> viewers = [];
    private readonly HashSet<string> ticked = [];
    private readonly bool fake = LaunchOptions.Current.FakeMicrosoft;
    private DateTimeOffset? readAt;
    private int generation;

    public TodoFeed(DispatcherQueue queue, AppModel model)
    {
        this.queue = queue;
        this.model = model;
        model.Changed += OnModelChanged;
        Shared = this;
    }

    /// <summary>The one feed, for its Settings page (whose context has no services).</summary>
    public static TodoFeed? Shared { get; private set; }

    /// <summary>Anything shown changed; on the UI thread.</summary>
    public event Action? Changed;

    /// <summary>The account is connected and allows reading and changing tasks.</summary>
    public bool HasAccess =>
        fake || (MicrosoftAccount.Shared is { State: AccountState.SignedIn } account && account.Has(GraphApp.Scopes.Tasks));

    /// <summary>The account's lists by name, for Settings.</summary>
    public IReadOnlyList<TodoList> Lists { get; private set; } = [];

    /// <summary>The list shown: the one chosen in Settings, else To Do's default one.</summary>
    public TodoList? List { get; private set; }

    /// <summary>The list's open tasks, dated ones first.</summary>
    public IReadOnlyList<TodoItem> Items { get; private set; } = [];

    /// <summary>The list was read at least once since the account connected.</summary>
    public bool Loaded { get; private set; }

    public bool IsLoading { get; private set; }

    /// <summary>The last read failed.</summary>
    public bool Failed { get; private set; }

    /// <summary>Ticked a moment ago: shown checked briefly before it leaves the list.</summary>
    public bool IsTicked(string id) => ticked.Contains(id);

    /// <summary>The list chosen in Settings; null is the default list.</summary>
    public string? ChosenListId => model.Settings.GetText(ListKey);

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

    /// <summary>Shows another list; null is the default one.</summary>
    public void ChooseList(string? listId)
    {
        model.Update(s => s.WithValue(ListKey, listId), ModelChange.Widgets);
        Reload();
    }

    /// <summary>Reads the lists and the shown list's open tasks again.</summary>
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
            var (lists, list, items) = fake ? TodoSample.Read(ChosenListId) : await ReadAsync(ChosenListId);
            if (run != generation)
            {
                return;
            }
            Lists = lists;
            List = list;
            Items = items;
            Loaded = true;
            Failed = false;
            readAt = DateTimeOffset.Now;
        }
        catch (Exception e)
        {
            if (run == generation)
            {
                Failed = true;
                Log.Write($"to-dos not read: {Describe(e)}");
            }
        }
        if (run == generation)
        {
            IsLoading = false;
            Changed?.Invoke();
        }
    }

    /// <summary>Marks a task completed in To Do; it stays ticked a moment, then leaves the list.</summary>
    public async void Tick(TodoItem item)
    {
        if (List is not { } list || !ticked.Add(item.Id))
        {
            return;
        }
        Changed?.Invoke();
        try
        {
            if (fake)
            {
                TodoSample.Complete(item.Id);
            }
            else
            {
                await GraphClient.SendJsonAsync(HttpMethod.Patch, GraphTodo.TaskPath(list.Id, item.Id), GraphTodo.CompleteBody(), Scopes);
            }
        }
        catch (Exception e)
        {
            Log.Write($"to-do not completed: {Describe(e)}");
            ticked.Remove(item.Id);
            Changed?.Invoke();
            return;
        }
        await Task.Delay(700);
        ticked.Remove(item.Id);
        Items = Items.Where(i => i.Id != item.Id).ToList();
        Changed?.Invoke();
    }

    /// <summary>Adds a task with this title to the shown list, then reads the list again.</summary>
    public async void Add(string text)
    {
        if (text.Trim().Length == 0 || List is not { } list)
        {
            return;
        }
        try
        {
            if (fake)
            {
                TodoSample.Add(list.Id, text.Trim());
            }
            else
            {
                await GraphClient.SendJsonAsync(HttpMethod.Post, GraphTodo.NewTaskPath(list.Id), GraphTodo.NewBody(text), Scopes);
            }
        }
        catch (Exception e)
        {
            Log.Write($"to-do not added: {Describe(e)}");
        }
        Reload();
    }

    /// <summary>Drops everything read and anything on its way in.</summary>
    private void Forget()
    {
        generation++;
        Lists = [];
        List = null;
        Items = [];
        ticked.Clear();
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

    private static async Task<(IReadOnlyList<TodoList>, TodoList?, IReadOnlyList<TodoItem>)> ReadAsync(string? chosen)
    {
        var lists = GraphTodo.Lists(await GraphClient.GetAsync(GraphTodo.ListsPath, Scopes));
        var list = GraphTodo.Pick(lists, chosen);
        var items = new List<TodoItem>();
        var next = list is null ? null : GraphTodo.TasksPath(list.Id);
        for (var page = 0; next is not null && page < MaxPages; page++)
        {
            var (some, nextPage) = GraphTodo.Tasks(await GraphClient.GetAsync(next, Scopes));
            items.AddRange(some);
            next = nextPage?.ToString();
        }
        return (ByName(lists), list, GraphTodo.Sorted(items));
    }

    /// <summary>As the Mac lists them in Settings: by name, as people sort.</summary>
    public static IReadOnlyList<TodoList> ByName(IEnumerable<TodoList> lists) =>
        lists.OrderBy(l => l.Name, StringComparer.Create(System.Globalization.CultureInfo.CurrentCulture, System.Globalization.CompareOptions.IgnoreCase)).ToList();

    /// <summary>What went wrong, without anything from the account in it.</summary>
    internal static string Describe(Exception e) => e is GraphException graph ? $"{graph.Status} {graph.Code}" : e.GetType().Name;
}
