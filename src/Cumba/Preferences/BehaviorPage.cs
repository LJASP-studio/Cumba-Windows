using Cumba.Core.Settings;
using Cumba.Shell;
using Microsoft.UI.Xaml.Controls;

namespace Cumba.Preferences;

/// <summary>How the panel opens and closes, and the tab it opens on; full screen is on Displays, as on the Mac.</summary>
internal sealed class BehaviorPage(AppModel model, PageInfo info) : SettingsPage(model, info)
{
    protected override ModelChange Watches => ModelChange.Tabs;

    protected override void Build(StackPanel column)
    {
        var settings = Model.Settings;
        var culture = Model.Strings.Culture;
        var language = Model.Strings.Language;
        string Seconds(double value) => SettingsUi.Seconds(value, language, culture);

        column.Children.Add(SettingsUi.Section(L("Opening")));
        var opens = SettingsUi.Combo([L("On hover"), L("On click")], settings.OpensOnHover ? 0 : 1, index =>
        {
            Edit(() => Model.Update(s => s with { OpensOnHover = index == 0 }, ModelChange.Behavior));
            DispatcherQueue.TryEnqueue(Rebuild);
        });
        var cards = new List<Microsoft.UI.Xaml.UIElement>
        {
            SettingsUi.Card(L("Open the panel"), opens, L("On hover, the panel opens once the pointer rests on the notch for a moment.")),
        };
        if (settings.OpensOnHover)
        {
            cards.Add(SettingsUi.Card(L("Open delay"), SettingsUi.Slider(
                AppSettings.OpenDelayRange.Min, AppSettings.OpenDelayRange.Max, 0.05, settings.OpenDelay, Seconds,
                value => Edit(() => Model.Update(s => s with { OpenDelay = Math.Round(value, 2) }, ModelChange.Behavior)))));
        }
        cards.Add(SettingsUi.Card(L("Close delay"), SettingsUi.Slider(
            AppSettings.CloseDelayRange.Min, AppSettings.CloseDelayRange.Max, 0.05, settings.CloseDelay, Seconds,
            value => Edit(() => Model.Update(s => s with { CloseDelay = Math.Round(value, 2) }, ModelChange.Behavior)))));
        column.Children.Add(SettingsUi.Stack([.. cards]));

        // A tab that was deleted since reads as the tab it was left on.
        var tabs = Model.Layout.Tabs;
        var selected = settings.OpeningTab is { } id && Model.Layout.IndexOf(id) is var index and >= 0 ? index + 1 : 0;
        var opening = SettingsUi.Combo([L("The tab it was left on"), .. tabs.Select(t => t.Title)], selected, choice =>
            Edit(() => Model.Update(s => s with { OpeningTab = choice == 0 ? null : tabs[choice - 1].Id }, ModelChange.None)));
        column.Children.Add(SettingsUi.Section(L("Opening Tab")));
        var agentTab = SettingsUi.Toggle(Model.Settings.GetFlag(AppSettings.OpensAgentTabKey, true), on =>
            Edit(() => Model.Update(s => s.WithValue(AppSettings.OpensAgentTabKey, on), ModelChange.None)));
        column.Children.Add(SettingsUi.Stack(
            SettingsUi.Card(L("Open on"), opening, L("The tab the panel shows each time it opens.")),
            SettingsUi.Card(L("Open on the agents' tab while one works"), agentTab,
                L("While Claude Code or Codex works, the panel opens on the tab with the AI Agents widget instead."))));
    }
}
