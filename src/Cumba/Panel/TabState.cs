using Cumba.Core.Layout;
using Cumba.Shell;

namespace Cumba.NotchPanel;

/// <summary>Which tab the open panel shows; shared by the pages and the tab bars.</summary>
internal sealed class TabState(AppModel model)
{
    public int Index { get; private set; }

    /// <summary>
    /// The open tab's id, kept apart from the index: when the tabs change (one moved or was
    /// added), the same tab stays open.
    /// </summary>
    public string? SelectedId { get; private set; }

    public IReadOnlyList<PanelTab> Tabs => model.Layout.Tabs;

    public PanelTab? Current => Index < Tabs.Count ? Tabs[Index] : null;

    /// <summary>Raised when the tab changes; true when the pages should slide.</summary>
    public event Action<bool>? Changed;

    public void Select(string? id, bool animated)
    {
        var index = id is null ? -1 : model.Layout.IndexOf(id);
        SelectIndex(index < 0 ? 0 : index, animated);
    }

    public void SelectIndex(int index, bool animated)
    {
        var clamped = Math.Clamp(index, 0, Math.Max(0, Tabs.Count - 1));
        var changed = clamped != Index;
        Index = clamped;
        SelectedId = Current?.Id;
        if (Current is { } tab && model.Settings.LastTab != tab.Id)
        {
            model.Update(s => s with { LastTab = tab.Id }, ModelChange.None);
        }
        if (changed || !animated)
        {
            Changed?.Invoke(animated);
        }
    }

    /// <summary>After the tabs changed: stay on the same tab if it is still there.</summary>
    public void Sync(string? previousId)
    {
        var index = previousId is null ? -1 : model.Layout.IndexOf(previousId);
        Index = Math.Clamp(index < 0 ? Index : index, 0, Math.Max(0, Tabs.Count - 1));
        SelectedId = Current?.Id;
        Changed?.Invoke(false);
    }
}
