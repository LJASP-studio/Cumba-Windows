namespace Cumba.Core.Widgets;

/// <summary>A widget kind this version knows: its id in layout.json and its width in units.</summary>
/// <param name="AddedByDefault">Placed in a tab on its own the first time this version sees it.</param>
public sealed record WidgetKind(string Id, int Units, bool AddedByDefault);

/// <summary>The widgets of this version, in the order the gallery shows them; the Mac's ids and widths.</summary>
public static class WidgetCatalog
{
    /// <summary>A tab holds six units, as on the Mac at the panel's own width.</summary>
    public const int UnitsPerTab = 6;

    public static readonly WidgetKind Media = new("media", 2, AddedByDefault: true);

    public static IReadOnlyList<WidgetKind> All { get; } =
    [
        Media,
        new("claude-code", 2, AddedByDefault: false),
        new("calendar", 2, AddedByDefault: true),
        new("timer", 2, AddedByDefault: true),
        new("battery", 1, AddedByDefault: false),
        new("tray", 2, AddedByDefault: false),
        new("mirror", 1, AddedByDefault: false),
        new("weather", 2, AddedByDefault: false),
        new("shortcuts", 2, AddedByDefault: false),
        new("system-stats", 2, AddedByDefault: false),
        new("keep-awake", 1, AddedByDefault: false),
        new("pomodoro", 2, AddedByDefault: false),
        new("notes", 2, AddedByDefault: false),
        new("reminders", 2, AddedByDefault: false),
        new("clipboard", 2, AddedByDefault: false),
        new("teleprompter", 3, AddedByDefault: false),
        new("lyrics", 2, AddedByDefault: false),
    ];

    public static IReadOnlyCollection<string> Ids { get; } = All.Select(k => k.Id).ToList();

    public static int UnitsOf(string id) => All.FirstOrDefault(k => k.Id == id)?.Units ?? 1;

    public static WidgetKind? Find(string id) => All.FirstOrDefault(k => k.Id == id);
}
