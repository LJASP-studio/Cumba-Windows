using Cumba.Widgets;
using Cumba.Widgets.Todos;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;

namespace Cumba.Preferences;

/// <summary>
/// Settings > To-dos: the Microsoft account, where the sign-in can't hide behind the panel,
/// the list to show, and what Cumba does with your tasks.
/// </summary>
internal static class TodosSettings
{
    public static IEnumerable<UIElement> Build(WidgetSettingsContext c)
    {
        if (TodoFeed.Shared is not { } feed)
        {
            yield break;
        }
        yield return AccountCards.Build(c.Model, [Account.GraphApp.Scopes.Tasks], feed.Reload, c.Rebuild);
        if (feed.HasAccess)
        {
            if (!feed.Loaded && !feed.IsLoading)
            {
                // The lists come once; the page is built again with them.
                void Loaded()
                {
                    if (feed.IsLoading)
                    {
                        return;
                    }
                    feed.Changed -= Loaded;
                    c.Rebuild("todos-list");
                }
                feed.Changed += Loaded;
                feed.Reload();
            }
            var lists = feed.Lists;
            var chosen = feed.ChosenListId;
            var labels = lists.Select(l => l.Name).Prepend(c.L("Default list"));
            var selected = lists.ToList().FindIndex(l => l.Id == chosen) + 1;
            var combo = SettingsUi.Combo(labels, selected, index =>
                c.Edit(() => feed.ChooseList(index == 0 ? null : lists[index - 1].Id)));
            AutomationProperties.SetAutomationId(combo, "todos-list");
            yield return SettingsUi.Card(c.L("List"), combo);
            if (feed.Failed && !feed.IsLoading)
            {
                yield return SettingsUi.Secondary(c.L("win-ms-no-answer"));
            }
        }
        var help = SettingsUi.Secondary(c.L("win-todos-help"));
        help.Margin = new Thickness(1, 4, 0, 0);
        yield return help;
        yield return AccountCards.Privacy(c.Model);
    }
}
