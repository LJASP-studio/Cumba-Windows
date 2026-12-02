using System.Text.Json;
using System.Text.Json.Nodes;

namespace Cumba.Core.Graph;

/// <summary>A Microsoft To Do list; the default one is To Do's "Tasks".</summary>
public sealed record TodoList(string Id, string Name, bool IsDefault);

/// <summary>An open task as the To-dos widget shows it; To Do's due dates have no time.</summary>
public sealed record TodoItem(string Id, string Title, DateOnly? Due, DateTimeOffset Created)
{
    /// <summary>Due before today: the Mac shows its date in red.</summary>
    public bool IsOverdue(DateOnly today) => Due is { } due && due < today;
}

/// <summary>
/// Microsoft To Do through Graph (Tasks.ReadWrite), the Windows side of the Mac's
/// Reminders widget: the lists, a list's open tasks in the Mac's order, ticking one off and
/// adding one. The flagged email list is left out, as it isn't a list of one's own.
/// </summary>
public static class GraphTodo
{
    public const string ListsPath = "/me/todo/lists?$top=100";

    public static IReadOnlyList<TodoList> Lists(JsonElement root) =>
        GraphJson.Page(root).Items
            .Where(l => GraphJson.String(l, "wellknownListName") != "flaggedEmails")
            .Select(l => GraphJson.String(l, "id") is { Length: > 0 } id
                ? new TodoList(id, GraphJson.String(l, "displayName") ?? "", GraphJson.String(l, "wellknownListName") == "defaultList")
                : null)
            .OfType<TodoList>()
            .ToList();

    /// <summary>The list chosen in Settings while it's there, else the default one, else the first.</summary>
    public static TodoList? Pick(IReadOnlyList<TodoList> lists, string? chosenId) =>
        lists.FirstOrDefault(l => l.Id == chosenId) ?? lists.FirstOrDefault(l => l.IsDefault) ?? lists.FirstOrDefault();

    /// <summary>A list's tasks that aren't done; Cumba checks the status itself too.</summary>
    public static string TasksPath(string listId) =>
        $"/me/todo/lists/{Uri.EscapeDataString(listId)}/tasks?$filter=status%20ne%20'completed'&$top=100";

    /// <summary>Where a new task of a list is posted.</summary>
    public static string NewTaskPath(string listId) => $"/me/todo/lists/{Uri.EscapeDataString(listId)}/tasks";

    /// <summary>To Do keeps titles up to 255 characters.</summary>
    public const int TitleLimit = 255;

    public static string TaskPath(string listId, string taskId) =>
        $"/me/todo/lists/{Uri.EscapeDataString(listId)}/tasks/{Uri.EscapeDataString(taskId)}";

    /// <summary>One page of tasks, open ones only, and the next page's address.</summary>
    public static (IReadOnlyList<TodoItem> Items, Uri? Next) Tasks(JsonElement root)
    {
        var (items, next) = GraphJson.Page(root);
        var tasks = new List<TodoItem>();
        foreach (var task in items)
        {
            if (GraphJson.String(task, "status") == "completed" || GraphJson.String(task, "id") is not { Length: > 0 } id)
            {
                continue;
            }
            var due = GraphJson.Wall(GraphJson.Object(task, "dueDateTime")) is { } wall ? DateOnly.FromDateTime(wall) : (DateOnly?)null;
            tasks.Add(new TodoItem(id, Ics.IcsCalendar.Clean(GraphJson.String(task, "title"), 300, keepLines: false) ?? "", due,
                GraphJson.Instant(task, "createdDateTime") ?? DateTimeOffset.MinValue));
        }
        return (tasks, next);
    }

    /// <summary>As the Mac sorts reminders: dated ones first by date, then the rest by when they were made.</summary>
    public static IReadOnlyList<TodoItem> Sorted(IEnumerable<TodoItem> items) =>
        items.OrderBy(i => i.Due is null)
            .ThenBy(i => i.Due ?? DateOnly.MaxValue)
            .ThenBy(i => i.Created)
            .ToList();

    /// <summary>The body that ticks a task off.</summary>
    public static string CompleteBody() => new JsonObject { ["status"] = "completed" }.ToJsonString();

    /// <summary>The body of a new task with this title.</summary>
    public static string NewBody(string title)
    {
        var trimmed = title.Trim();
        return new JsonObject { ["title"] = trimmed.Length > TitleLimit ? trimmed[..TitleLimit] : trimmed }.ToJsonString();
    }
}
