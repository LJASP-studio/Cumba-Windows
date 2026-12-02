using System.Text.Json;
using System.Text.Json.Nodes;
using Cumba.Core.Widgets;

namespace Cumba.Core.Layout;

public sealed record PanelTab(string Id, string Title, string Symbol, IReadOnlyList<string> Widgets);

/// <summary>
/// The panel's tabs and the widgets in them, saved as <c>layout.json</c> in the Mac app's
/// schema (<c>version</c>, <c>tabs</c>, <c>seenKinds</c>). Reading is tolerant: a broken file
/// or tab list is an empty layout, which gets the Home tab.
/// </summary>
public sealed record TabLayout(IReadOnlyList<PanelTab> Tabs, IReadOnlyList<string> SeenKinds)
{
    public const int Version = 1;

    /// <summary>Symbols offered for tabs in Settings, the Mac's names (SF Symbols).</summary>
    public static readonly IReadOnlyList<string> TabSymbols =
    [
        "house", "star", "music.note", "calendar", "timer", "bolt", "terminal", "tray",
        "camera", "cloud.sun", "square.grid.2x2",
    ];

    /// <param name="homeTitle">The Home tab's name in the user's language.</param>
    public static TabLayout Default(string homeTitle) => new([HomeTab(homeTitle)], []);

    public static PanelTab HomeTab(string title) => new("home", title, "house", []);

    /// <summary>
    /// Reads layout.json, drops kinds this version doesn't know, duplicates within a tab and
    /// tabs with an id seen before; an empty result gets the Home tab.
    /// </summary>
    public static TabLayout Parse(string? json, IReadOnlyCollection<string> knownKinds, string homeTitle)
    {
        var tabs = new List<PanelTab>();
        var seen = new List<string>();
        try
        {
            if (json is not null && JsonNode.Parse(json) is JsonObject root)
            {
                if (root["tabs"] is JsonArray array)
                {
                    foreach (var node in array)
                    {
                        if (ReadTab(node, knownKinds) is { } tab && tabs.All(t => t.Id != tab.Id))
                        {
                            tabs.Add(tab);
                        }
                    }
                }
                if (root["seenKinds"] is JsonArray kinds)
                {
                    seen.AddRange(kinds.Select(k => k is JsonValue v && v.TryGetValue<string>(out var s) ? s : null).OfType<string>());
                }
            }
        }
        catch (JsonException)
        {
            tabs.Clear();
            seen.Clear();
        }
        if (tabs.Count == 0)
        {
            tabs.Add(HomeTab(homeTitle));
        }
        return new TabLayout(tabs, seen.Distinct().Order(StringComparer.Ordinal).ToList());
    }

    /// <summary>A tab needs all four fields, as the Mac's Codable struct does.</summary>
    private static PanelTab? ReadTab(JsonNode? node, IReadOnlyCollection<string> knownKinds)
    {
        if (node is not JsonObject obj
            || !TryString(obj["id"], out var id) || id.Length == 0
            || !TryString(obj["title"], out var title)
            || !TryString(obj["symbol"], out var symbol)
            || obj["widgets"] is not JsonArray widgets)
        {
            return null;
        }
        var kinds = new List<string>();
        foreach (var w in widgets)
        {
            if (TryString(w, out var kind) && knownKinds.Contains(kind) && !kinds.Contains(kind))
            {
                kinds.Add(kind);
            }
        }
        return new PanelTab(id, title, symbol, kinds);
    }

    private static bool TryString(JsonNode? node, out string value)
    {
        if (node is JsonValue v && v.TryGetValue<string>(out var s))
        {
            value = s;
            return true;
        }
        value = "";
        return false;
    }

    public string ToJson()
    {
        var root = new JsonObject
        {
            ["seenKinds"] = new JsonArray(SeenKinds.Select(k => (JsonNode?)JsonValue.Create(k)).ToArray()),
            ["tabs"] = new JsonArray(Tabs.Select(t => (JsonNode?)new JsonObject
            {
                ["id"] = t.Id,
                ["symbol"] = t.Symbol,
                ["title"] = t.Title,
                ["widgets"] = new JsonArray(t.Widgets.Select(k => (JsonNode?)JsonValue.Create(k)).ToArray()),
            }).ToArray()),
            ["version"] = Version,
        };
        return root.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
    }

    public PanelTab? Tab(string id) => Tabs.FirstOrDefault(t => t.Id == id);

    public int IndexOf(string id)
    {
        for (var i = 0; i < Tabs.Count; i++)
        {
            if (Tabs[i].Id == id)
            {
                return i;
            }
        }
        return -1;
    }

    /// <summary>Adds an empty tab with the star symbol, as the Mac does.</summary>
    public (TabLayout Layout, string Id) AddTab(string title, Func<string>? newId = null)
    {
        var id = newId?.Invoke() ?? "tab-" + Guid.NewGuid().ToString("N")[..8];
        return (this with { Tabs = [.. Tabs, new PanelTab(id, title, "star", [])] }, id);
    }

    /// <summary>Removes a tab; its widgets move to the first remaining tab. The last tab stays.</summary>
    public TabLayout RemoveTab(string id)
    {
        var index = IndexOf(id);
        if (Tabs.Count <= 1 || index < 0)
        {
            return this;
        }
        var tabs = Tabs.ToList();
        var removed = tabs[index];
        tabs.RemoveAt(index);
        var first = tabs[0];
        tabs[0] = first with { Widgets = [.. first.Widgets, .. removed.Widgets.Where(k => !first.Widgets.Contains(k))] };
        return this with { Tabs = tabs };
    }

    public TabLayout UpdateTab(string id, string? title = null, string? symbol = null)
    {
        var index = IndexOf(id);
        if (index < 0)
        {
            return this;
        }
        var tabs = Tabs.ToList();
        tabs[index] = tabs[index] with { Title = title ?? tabs[index].Title, Symbol = symbol ?? tabs[index].Symbol };
        return this with { Tabs = tabs };
    }

    /// <summary>
    /// Places kinds this layout hasn't seen before: those added by default go to the first tab
    /// with room, or to a new "More" tab; the rest only become known and wait in the gallery.
    /// Kinds the user removed stay removed, as on the Mac.
    /// </summary>
    public TabLayout AdoptNewKinds(IReadOnlyList<WidgetKind> kinds, string moreTitle)
    {
        var layout = this;
        foreach (var kind in kinds.Where(k => !SeenKinds.Contains(k.Id) && k.AddedByDefault))
        {
            layout = layout.Place(kind.Id, moreTitle);
        }
        return layout with { SeenKinds = [.. layout.SeenKinds.Union(kinds.Select(k => k.Id)).Distinct().Order(StringComparer.Ordinal)] };
    }

    /// <summary>Puts a kind in the first tab with room, or in a new "More" tab; nothing when it's already in one.</summary>
    public TabLayout Place(string kind, string moreTitle, int capacity = WidgetCatalog.UnitsPerTab)
    {
        if (Contains(kind))
        {
            return this;
        }
        var units = WidgetCatalog.UnitsOf(kind);
        var tabs = Tabs.ToList();
        var index = tabs.FindIndex(t => UsedUnits(t) + units <= capacity);
        if (index >= 0)
        {
            tabs[index] = tabs[index] with { Widgets = [.. tabs[index].Widgets, kind] };
        }
        else
        {
            var number = tabs.Count;
            tabs.Add(new PanelTab($"more-{number}", moreTitle, number > 1 ? "square.grid.3x3" : "square.grid.2x2", [kind]));
        }
        return this with { Tabs = tabs };
    }

    /// <summary>Takes a widget out of every tab.</summary>
    public TabLayout RemoveWidget(string kind) =>
        this with { Tabs = [.. Tabs.Select(t => t.Widgets.Contains(kind) ? t with { Widgets = [.. t.Widgets.Where(k => k != kind)] } : t)] };

    /// <summary>Takes a widget out of one tab; it stays in the others, as on the Mac.</summary>
    public TabLayout RemoveWidget(string kind, string tabId) => Change(tabId, t => t with { Widgets = [.. t.Widgets.Where(k => k != kind)] });

    /// <summary>A kind fits in a tab when it's already there or the tab has room for its units.</summary>
    public bool Fits(string kind, string tabId, int capacity = WidgetCatalog.UnitsPerTab) =>
        Tab(tabId) is { } tab && (tab.Widgets.Contains(kind) || UsedUnits(tab) + WidgetCatalog.UnitsOf(kind) <= capacity);

    /// <summary>Adds a kind at the end of a tab when it fits there; false when the tab is full.</summary>
    /// <param name="capacity">Units a tab holds on this screen (<see cref="PanelWidths.Capacity"/>).</param>
    public bool TryAddWidget(string kind, string tabId, out TabLayout result, int capacity = WidgetCatalog.UnitsPerTab)
    {
        result = this;
        if (!Fits(kind, tabId, capacity))
        {
            return false;
        }
        result = Change(tabId, t => t.Widgets.Contains(kind) ? t : t with { Widgets = [.. t.Widgets, kind] });
        return true;
    }

    /// <summary>Moves a widget one place up (-1) or down (+1) within its tab.</summary>
    public TabLayout MoveWidget(string kind, string tabId, int offset) => Change(tabId, t =>
    {
        var widgets = t.Widgets.ToList();
        var from = widgets.IndexOf(kind);
        var to = from + offset;
        if (from < 0 || to < 0 || to >= widgets.Count)
        {
            return t;
        }
        widgets.RemoveAt(from);
        widgets.Insert(to, kind);
        return t with { Widgets = widgets };
    });

    private TabLayout Change(string tabId, Func<PanelTab, PanelTab> change)
    {
        var index = IndexOf(tabId);
        if (index < 0)
        {
            return this;
        }
        var tabs = Tabs.ToList();
        tabs[index] = change(tabs[index]);
        return this with { Tabs = tabs };
    }

    public bool Contains(string kind) => Tabs.Any(t => t.Widgets.Contains(kind));

    public static int UsedUnits(PanelTab tab) => tab.Widgets.Sum(WidgetCatalog.UnitsOf);

    /// <summary>Moves a tab to a new index among the tabs.</summary>
    public TabLayout MoveTab(string id, int newIndex)
    {
        var index = IndexOf(id);
        if (index < 0)
        {
            return this;
        }
        var tabs = Tabs.ToList();
        var tab = tabs[index];
        tabs.RemoveAt(index);
        tabs.Insert(Math.Clamp(newIndex, 0, tabs.Count), tab);
        return this with { Tabs = tabs };
    }
}
