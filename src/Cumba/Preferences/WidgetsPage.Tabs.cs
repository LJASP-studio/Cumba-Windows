using Cumba.Core.Layout;
using Cumba.NotchPanel;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Cumba.Preferences;

/// <summary>The Mac's tab editor: pick a tab, add or remove one, name it and give it a symbol.</summary>
internal sealed partial class WidgetsPage
{
    private IEnumerable<UIElement> TabEditor()
    {
        var tabs = Model.Layout.Tabs;
        var tab = SelectedTab;
        var index = Model.Layout.IndexOf(tab.Id);
        var picker = SettingsUi.Combo(tabs.Select(t => t.Title), index, choice =>
        {
            if (tabs[choice].Id != tab.Id)
            {
                selectedTabId = tabs[choice].Id;
                RebuildFocusing("tab-picker");
            }
        });
        AutomationProperties.SetAutomationId(picker, "tab-picker");
        yield return SettingsUi.Card(L("Tab"), picker);

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        buttons.Children.Add(Button("add-tab", L("Add Tab"), true, () =>
        {
            var (layout, id) = Model.Layout.AddTab(L("New Tab"));
            selectedTabId = id;
            Change(layout, "add-tab");
        }));
        buttons.Children.Add(Button("remove-tab", L("Remove Tab"), tabs.Count > 1, () =>
        {
            selectedTabId = null;
            Change(Model.Layout.RemoveTab(tab.Id), "tab-picker");
        }));
        yield return new Border { Style = SettingsUi.Style("CumbaCard"), Child = buttons, MinHeight = 0 };

        var name = new TextBox { Text = tab.Title, Width = 260 };
        AutomationProperties.SetAutomationId(name, "tab-name");
        var renaming = false;
        name.TextChanged += (_, _) =>
        {
            if (renaming)
            {
                return;
            }
            Edit(() => Model.SetLayout(Model.Layout.UpdateTab(tab.Id, title: name.Text)));
            // The picker shows the new name too.
            renaming = true;
            picker.Items[index] = name.Text;
            picker.SelectedIndex = index;
            renaming = false;
        };
        yield return SettingsUi.Card(L("Name"), name);
        yield return SettingsUi.Card(L("Symbol"), SymbolButton(tab));
    }

    private DropDownButton SymbolButton(PanelTab tab)
    {
        static FontIcon Icon(string symbol, double size) =>
            new() { FontFamily = new FontFamily(SymbolMap.FontFamily), Glyph = SymbolMap.Glyph(symbol), FontSize = size };

        var button = new DropDownButton { Content = Icon(tab.Symbol, 16) };
        AutomationProperties.SetAutomationId(button, "tab-symbol");
        var flyout = new Flyout();
        var grid = new VariableSizedWrapGrid { Orientation = Orientation.Horizontal, MaximumRowsOrColumns = 6, ItemWidth = 44, ItemHeight = 44 };
        var choices = new List<(string Symbol, Button Button)>();
        foreach (var symbol in TabLayout.TabSymbols)
        {
            var choice = new Button { Content = Icon(symbol, 18), Width = 40, Height = 40, Padding = new Thickness(0) };
            AutomationProperties.SetName(choice, symbol);
            choice.Click += (_, _) =>
            {
                Edit(() => Model.SetLayout(Model.Layout.UpdateTab(tab.Id, symbol: symbol)));
                button.Content = Icon(symbol, 16);
                foreach (var (other, otherButton) in choices)
                {
                    Mark(otherButton, other == symbol);
                }
                flyout.Hide();
            };
            Mark(choice, symbol == tab.Symbol);
            choices.Add((symbol, choice));
            grid.Children.Add(choice);
        }
        flyout.Content = grid;
        button.Flyout = flyout;
        return button;

        static void Mark(Button button, bool selected) =>
            button.Style = selected ? (Style)Application.Current.Resources["AccentButtonStyle"] : null;
    }
}
