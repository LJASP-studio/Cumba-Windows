using Cumba.Core.Scripts;
using Cumba.Scripts;
using Cumba.Shell;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace Cumba.Preferences;

/// <summary>
/// The Mac's Connections page. On Windows it holds only Scripts: the YouTube extension isn't
/// needed, since Windows' media controls already show YouTube from any browser.
/// </summary>
internal sealed class ConnectionsPage(AppModel model, PageInfo info) : SettingsPage(model, info)
{
    protected override ModelChange Watches => ModelChange.Widgets;

    protected override void Build(StackPanel column)
    {
        var on = Model.Settings.GetFlag(ScriptService.EnabledKey, false);
        var toggle = SettingsUi.Toggle(on, value =>
        {
            Edit(() => Model.Update(s => s.WithValue(ScriptService.EnabledKey, value), ModelChange.Widgets));
            // The copy buttons come and go with the switch.
            RebuildFocusing("scripts-enabled");
        });
        AutomationProperties.SetAutomationId(toggle, "scripts-enabled");
        column.Children.Add(SettingsUi.Section(L("Scripts")));
        List<UIElement> cards = [SettingsUi.Card(L("Let scripts show activities in the notch"), toggle, L("win-scripts-about"))];
        if (on)
        {
            cards.Add(CopyButtons());
        }
        column.Children.Add(SettingsUi.Stack([.. cards]));
    }

    private Border CopyButtons()
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        row.Children.Add(CopyButton(L("Copy Token"), "copy-token", token => token));
        row.Children.Add(CopyButton(L("Copy Example Command"), "copy-example",
            token => ScriptCommand.Example(Environment.ProcessPath ?? "Cumba.exe", token)));
        return SettingsUi.Box(row);
    }

    private Button CopyButton(string text, string id, Func<string, string> content)
    {
        var button = new Button { Content = text };
        AutomationProperties.SetAutomationId(button, id);
        button.Click += async (_, _) =>
        {
            try
            {
                if (ScriptService.Shared is { } scripts && await scripts.TokenAsync() is { } token)
                {
                    PrivateCopy.Set(content(token), DispatcherQueue);
                }
            }
            catch (Exception e)
            {
                Log.Write($"script copy failed: {e.GetType().Name}");
            }
        };
        return button;
    }
}
