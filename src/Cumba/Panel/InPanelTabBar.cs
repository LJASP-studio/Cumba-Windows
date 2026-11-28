using Cumba.Shell;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Cumba.NotchPanel;

/// <summary>The tabs as round symbol buttons inside the panel: its top band or its bottom.</summary>
internal sealed class InPanelTabBar : StackPanel
{
    private readonly TabState tabs;
    private readonly List<(PanelButton Button, FontIcon Icon, string Symbol)> buttons = [];

    public InPanelTabBar(TabState tabs)
    {
        this.tabs = tabs;
        Orientation = Orientation.Horizontal;
        Spacing = 4;
        tabs.Changed += _ => UpdateSelection();
    }

    public void Refresh(PanelLook look, AppModel model)
    {
        Children.Clear();
        buttons.Clear();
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
        UpdateSelection();
    }

    private void UpdateSelection()
    {
        for (var i = 0; i < buttons.Count; i++)
        {
            var (button, icon, symbol) = buttons[i];
            button.IsSelected = i == tabs.Index;
            icon.Glyph = SymbolMap.Glyph(symbol, i == tabs.Index);
        }
    }
}
