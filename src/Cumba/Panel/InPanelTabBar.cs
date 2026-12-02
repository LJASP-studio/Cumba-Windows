using Cumba.Shell;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Cumba.NotchPanel;

/// <summary>
/// The tabs as round symbol buttons inside the panel, its top band or its bottom, then a
/// thin line and the tab actions, as the Mac's WidgetTabBar.
/// </summary>
internal sealed class InPanelTabBar : StackPanel
{
    private readonly TabState tabs;
    private readonly TabActions actions;
    private readonly Border separator = new()
    {
        Width = 1,
        Height = 16,
        Margin = new Thickness(4, 0, 4, 0),
        Background = PanelLook.White(0.15),
        VerticalAlignment = VerticalAlignment.Center,
    };
    private readonly List<(PanelButton Button, FontIcon Icon, string Symbol)> buttons = [];

    public InPanelTabBar(TabState tabs, TabActions actions)
    {
        this.tabs = tabs;
        this.actions = actions;
        Orientation = Orientation.Horizontal;
        Spacing = 4;
        tabs.Changed += _ => UpdateSelection();
    }

    public void Refresh(PanelLook look, AppModel model)
    {
        Children.Clear();
        buttons.Clear();
        actions.Refresh(look, model.Strings);
        for (var i = 0; i < tabs.Tabs.Count; i++)
        {
            var tab = tabs.Tabs[i];
            var icon = new FontIcon
            {
                FontFamily = new FontFamily(SymbolMap.FontFamily),
                FontSize = look.Size(PanelLook.Body),
                Foreground = look.Foreground,
            };
            var button = new PanelButton(icon) { Label = tab.Title };
            var index = i;
            button.Click += () => tabs.SelectIndex(index, animated: true);
            buttons.Add((button, icon, tab.Symbol));
            Children.Add(button);
        }
        Children.Add(separator);
        Children.Add(actions);
        UpdateSelection();
    }

    private void UpdateSelection()
    {
        for (var i = 0; i < buttons.Count; i++)
        {
            var (button, icon, symbol) = buttons[i];
            button.Role = PanelRole.Tab;
            button.IsSelected = i == tabs.Index;
            icon.Glyph = SymbolMap.Glyph(symbol, i == tabs.Index);
        }
    }
}
