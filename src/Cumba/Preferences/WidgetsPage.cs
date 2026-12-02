using Cumba.Core.Layout;
using Cumba.Core.Widgets;
using Cumba.NotchPanel;
using Cumba.Shell;
using Cumba.Widgets;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Color = Windows.UI.Color;

namespace Cumba.Preferences;

/// <summary>
/// The Mac's Widgets page: the tabs (pick, add, remove, name, symbol), the widgets in the
/// picked tab, the gallery of every widget, and each widget's own settings below.
/// </summary>
internal sealed partial class WidgetsPage(AppModel model, PageInfo info) : SettingsPage(model, info)
{
    private string? selectedTabId;

    protected override ModelChange Watches => ModelChange.Tabs;

    private PanelTab SelectedTab => Model.Layout.Tabs.FirstOrDefault(t => t.Id == selectedTabId) ?? Model.Layout.Tabs[0];

    protected override void Build(StackPanel column)
    {
        column.Children.Add(SettingsUi.Section(L("Tabs")));
        column.Children.Add(SettingsUi.Stack([.. TabEditor()]));
        BuildTabWidgets(column);
        BuildGallery(column);
        BuildWidgetSettings(column);
    }

    /// <summary>A widget's name, what it does and its symbol.</summary>
    private (string Title, string Summary, string Symbol, Color Color) Describe(string kind) =>
        WidgetRegistry.Find(kind) is { } info
            ? (L(info.TitleKey), L(info.SummaryKey), info.Symbol, info.Color)
            : (kind, "", "star", WidgetRegistry.Rgb(0x8E, 0x8E, 0x93));

    /// <summary>The settings of every widget that's in a tab, each in its own section, in gallery order.</summary>
    private void BuildWidgetSettings(StackPanel column)
    {
        var placed = Model.Layout.Tabs.SelectMany(t => t.Widgets).ToHashSet();
        var context = new WidgetSettingsContext(Model, L, Edit, RebuildFocusing);
        foreach (var info in WidgetRegistry.All.Where(i => i.Settings is not null && placed.Contains(i.Kind)))
        {
            var cards = info.Settings!(context).ToList();
            if (cards.Count == 0)
            {
                continue;
            }
            column.Children.Add(SettingsUi.Section(L(info.TitleKey)));
            column.Children.Add(SettingsUi.Stack([.. cards]));
        }
    }

    private void BuildTabWidgets(StackPanel column)
    {
        var tab = SelectedTab;
        column.Children.Add(SettingsUi.Section(L("Widgets in This Tab")));
        var kinds = tab.Widgets.Where(k => WidgetCatalog.Find(k) is not null).ToList();
        if (kinds.Count == 0)
        {
            column.Children.Add(SettingsUi.Stack(SettingsUi.Card(L("Add widgets from the gallery below."), null)));
            return;
        }
        var rows = new List<UIElement>();
        for (var i = 0; i < kinds.Count; i++)
        {
            var kind = kinds[i];
            var (title, _, symbol, color) = Describe(kind);
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            buttons.Children.Add(Button("up-" + kind, L("Move Up"), i > 0, () => Change(Model.Layout.MoveWidget(kind, tab.Id, -1), "up-" + kind)));
            buttons.Children.Add(Button("down-" + kind, L("Move Down"), i < kinds.Count - 1, () => Change(Model.Layout.MoveWidget(kind, tab.Id, 1), "down-" + kind)));
            buttons.Children.Add(Button("remove-" + kind, L("Remove"), true, () => Change(Model.Layout.RemoveWidget(kind, tab.Id), "tab-picker")));
            var card = SettingsUi.Card(title, buttons);
            AddIcon(card, symbol, color);
            rows.Add(card);
        }
        column.Children.Add(SettingsUi.Stack([.. rows]));
    }

    private void BuildGallery(StackPanel column)
    {
        var tab = SelectedTab;
        column.Children.Add(SettingsUi.Section(L("Widget Gallery")));
        var grid = new ChoiceGrid { MinItemWidth = 220, ColumnSpacing = 8, RowSpacing = 8 };
        foreach (var kind in WidgetCatalog.All.Select(k => k.Id))
        {
            grid.Children.Add(GalleryCard(kind, tab));
        }
        column.Children.Add(SettingsUi.Box(grid));
    }

    /// <summary>A widget in the gallery: what it does, whether this tab has it, and one button to add or remove it.</summary>
    private Border GalleryCard(string kind, PanelTab tab)
    {
        var (title, summary, symbol, color) = Describe(kind);
        var inTab = tab.Widgets.Contains(kind);
        var stack = new StackPanel { Spacing = 6 };
        var top = new Grid();
        top.Children.Add(new Border
        {
            Width = 30,
            Height = 30,
            CornerRadius = new CornerRadius(8),
            Background = new SolidColorBrush(Color.FromArgb(31, color.R, color.G, color.B)),
            HorizontalAlignment = HorizontalAlignment.Left,
            Child = new FontIcon { FontFamily = new FontFamily(SymbolMap.FontFamily), Glyph = SymbolMap.Glyph(symbol, filled: true), FontSize = 16, Foreground = new SolidColorBrush(color) },
        });
        if (inTab)
        {
            top.Children.Add(new Border
            {
                CornerRadius = new CornerRadius(9),
                Padding = new Thickness(6, 2, 6, 2),
                Background = (Brush)Application.Current.Resources["ControlFillColorSecondaryBrush"],
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Top,
                Child = new TextBlock { Text = tab.Title, FontSize = 12, Style = SettingsUi.Style("CumbaSecondary") },
            });
        }
        stack.Children.Add(top);
        stack.Children.Add(new TextBlock { Text = title, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold });
        var about = SettingsUi.Secondary(summary);
        about.TextWrapping = TextWrapping.Wrap;
        about.MaxLines = 2;
        stack.Children.Add(about);
        if (inTab)
        {
            stack.Children.Add(Button("gallery-" + kind, L("Remove"), true, () => Change(Model.Layout.RemoveWidget(kind, tab.Id), "gallery-" + kind)));
        }
        else if (Model.Layout.TryAddWidget(kind, tab.Id, out var added, Model.TabCapacity))
        {
            stack.Children.Add(Button("gallery-" + kind, L("Add"), true, () => Change(added, "gallery-" + kind)));
        }
        else
        {
            stack.Children.Add(SettingsUi.Secondary(L("No room in this tab")));
        }
        return new Border
        {
            Padding = new Thickness(12),
            CornerRadius = new CornerRadius(8),
            Background = (Brush)Application.Current.Resources["CardBackgroundFillColorSecondaryBrush"],
            Child = stack,
        };
    }

    private void Change(TabLayout layout, string focus)
    {
        Edit(() => Model.SetLayout(layout));
        RebuildFocusing(focus);
    }

    private static Button Button(string id, string text, bool enabled, Action click)
    {
        var button = new Button { Content = text, IsEnabled = enabled };
        AutomationProperties.SetAutomationId(button, id);
        button.Click += (_, _) => click();
        return button;
    }

    /// <summary>The widget's symbol in front of its name on a card.</summary>
    private static void AddIcon(Border card, string symbol, Color color)
    {
        if (card.Child is not Grid grid || grid.Children.FirstOrDefault() is not StackPanel text)
        {
            return;
        }
        grid.Children.Remove(text);
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, VerticalAlignment = VerticalAlignment.Center };
        row.Children.Add(new FontIcon { FontFamily = new FontFamily(SymbolMap.FontFamily), Glyph = SymbolMap.Glyph(symbol, filled: true), FontSize = 16, Foreground = new SolidColorBrush(color) });
        row.Children.Add(text);
        grid.Children.Insert(0, row);
    }
}
