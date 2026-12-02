using Cumba.Core.Graph;

namespace Cumba.Widgets.Todos;

/// <summary>
/// --fake-microsoft: two To Do lists in memory for screenshots and tests without an account.
/// Ticking and adding change only this copy, which is gone when Cumba quits.
/// </summary>
internal static class TodoSample
{
    private static readonly List<TodoList> Lists =
    [
        new("sample-tasks", "Tasks", IsDefault: true),
        new("sample-groceries", "Groceries", IsDefault: false),
    ];

    private static readonly Dictionary<string, List<TodoItem>> Items = Seed();

    public static (IReadOnlyList<TodoList>, TodoList?, IReadOnlyList<TodoItem>) Read(string? chosen)
    {
        var list = GraphTodo.Pick(Lists, chosen);
        var items = list is null ? [] : GraphTodo.Sorted(Items[list.Id]);
        return (TodoFeed.ByName(Lists), list, items);
    }

    public static void Complete(string id)
    {
        foreach (var items in Items.Values)
        {
            items.RemoveAll(i => i.Id == id);
        }
    }

    public static void Add(string listId, string title)
    {
        if (Items.TryGetValue(listId, out var items))
        {
            items.Add(new TodoItem(Guid.NewGuid().ToString("N"), title, null, DateTimeOffset.Now));
        }
    }

    private static Dictionary<string, List<TodoItem>> Seed()
    {
        var today = DateOnly.FromDateTime(DateTime.Now);
        var start = DateTimeOffset.Now.AddDays(-7);
        return new()
        {
            ["sample-tasks"] =
            [
                new("t1", "Send the invoice", today.AddDays(-1), start),
                new("t2", "Book the dentist", today, start.AddHours(1)),
                new("t3", "Call the bank", today.AddDays(1), start.AddHours(2)),
                new("t4", "Water the plants", null, start.AddHours(3)),
                new("t5", "Renew the library card", today.AddDays(9), start.AddHours(4)),
            ],
            ["sample-groceries"] =
            [
                new("g1", "Milk", null, start),
                new("g2", "Bread", null, start.AddMinutes(5)),
            ],
        };
    }
}
