using Cumba.Core.Layout;
using Cumba.Core.Notch;
using Cumba.Core.Themes;
using Cumba.NotchPanel;
using Cumba.Shell;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Cumba.Preferences;

/// <summary>
/// Themes and tab styles as cards, the theme file actions, the tabs, the panel's size and the
/// theme editor (the Mac's Appearance page, with its Tabs section from the Widgets page).
/// Every change shows live in the panel, which stays open while this page is visible.
/// </summary>
internal sealed partial class AppearancePage(AppModel model, PageInfo info, Func<IntPtr> owner) : SettingsPage(model, info)
{
    private readonly List<ChoiceCard> themeCards = [];
    private Button? restoreButton;
    private string? selectedTabId;

    protected override ModelChange Watches => ModelChange.Theme | ModelChange.Tabs | ModelChange.PanelSize;

    public override void OnShown() => Model.SetPreview(PanelPreview.Open);

    public override void OnHidden() => Model.SetPreview(PanelPreview.None);

    protected override void Build(StackPanel column)
    {
        BuildThemes(column);
        BuildTabs(column);
        BuildSize(column);
        BuildEditor(column);
    }

    private static string CardId(Theme theme) => "theme-" + theme.Id;

    private ChoiceCard? CurrentCard => themeCards.FirstOrDefault(c => AutomationProperties.GetAutomationId(c) == CardId(Model.Theme));

    private void BuildThemes(StackPanel column)
    {
        var current = Model.Theme;
        var builtIn = Model.Themes.IsBuiltIn(current.Id);
        themeCards.Clear();
        restoreButton = null;
        var grid = new ChoiceGrid { MinItemWidth = 112 };
        foreach (var theme in Model.Themes.Themes)
        {
            var id = theme.Id;
            var card = new ChoiceCard(CardId(theme), Model.ThemeName(theme), id == current.Id, new PreviewHost(width =>
                Previews.Theme(Model.Themes.Themes.FirstOrDefault(t => t.Id == id) ?? Model.Theme, Model.Palms, width)));
            card.Click += (_, _) => SelectTheme(id);
            themeCards.Add(card);
            grid.Children.Add(card);
        }

        var actions = new Grid { ColumnSpacing = 8 };
        foreach (var width in new[] { GridLength.Auto, GridLength.Auto, new GridLength(1, GridUnitType.Star), GridLength.Auto, GridLength.Auto })
        {
            actions.ColumnDefinitions.Add(new ColumnDefinition { Width = width });
        }
        AddButton(actions, 0, "new-theme", L("New Theme…"), NewTheme);
        // Built-in themes can't be deleted, only changed and restored.
        if (!builtIn)
        {
            AddButton(actions, 1, "delete-theme", L("Delete"), () =>
            {
                Edit(() => Model.Apply(Model.Themes.Delete(current.Id)));
                RebuildFocusing(CardId(Model.Theme));
            });
        }
        AddButton(actions, 3, "import-theme", L("Import…"), ImportTheme);
        AddButton(actions, 4, "export-theme", L("Export…"), ExportTheme);

        UIElement last;
        if (builtIn)
        {
            var row = new Grid { ColumnSpacing = 16 };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var note = SettingsUi.Secondary(L("Built-in themes keep their name. Your changes are saved with them."));
            note.FontSize = 13;
            note.VerticalAlignment = VerticalAlignment.Center;
            row.Children.Add(note);
            var restore = AddButton(row, 1, "restore-defaults", L("Restore Defaults"), () =>
            {
                Edit(() => Model.Apply(Model.Themes.RestoreDefaults(current.Id)));
                RebuildFocusing(CardId(current));
            });
            restore.IsEnabled = Model.Themes.IsChanged(current.Id);
            restoreButton = restore;
            last = new Border { Style = SettingsUi.Style("CumbaCard"), Child = row, Tag = L("Restore Defaults") };
        }
        else
        {
            var name = new TextBox { Text = current.Name, Width = 260 };
            AutomationProperties.SetAutomationId(name, "theme-name");
            name.TextChanged += (_, _) =>
            {
                Edit(() => Model.EditTheme(Model.Theme with { Name = name.Text }));
                if (CurrentCard is { } card)
                {
                    card.Title = Model.ThemeName(Model.Theme);
                }
            };
            last = SettingsUi.Card(L("Name"), name);
        }

        column.Children.Add(SettingsUi.Section(L("Theme")));
        column.Children.Add(SettingsUi.Stack(
            SettingsUi.Box(grid),
            new Border { Style = SettingsUi.Style("CumbaCard"), Child = actions, MinHeight = 0 },
            last));
    }

    private static Button AddButton(Grid grid, int column, string id, string title, Action click)
    {
        var button = new Button { Content = title, VerticalAlignment = VerticalAlignment.Center };
        AutomationProperties.SetAutomationId(button, id);
        button.Click += (_, _) => click();
        Grid.SetColumn(button, column);
        grid.Children.Add(button);
        return button;
    }

    private void SelectTheme(string id)
    {
        if (id == Model.Themes.SelectedId)
        {
            return;
        }
        Edit(() => Model.SelectTheme(id));
        // The editor and the name row show the new theme.
        RebuildFocusing("theme-" + id);
    }

    private ContentDialog Dialog(string title) => new()
    {
        XamlRoot = XamlRoot,
        Style = (Style)Application.Current.Resources["DefaultContentDialogStyle"],
        Title = title,
    };

    /// <summary>Makes a user theme from the current one under the name typed in.</summary>
    private async void NewTheme()
    {
        var current = Model.Theme;
        var copyName = Model.Strings.Format("%@ Copy", Model.ThemeName(current));
        var name = new TextBox { Text = copyName, PlaceholderText = L("Name") };
        AutomationProperties.SetName(name, L("Name"));
        AutomationProperties.SetAutomationId(name, "new-theme-name");
        name.Loaded += (_, _) =>
        {
            name.Focus(FocusState.Programmatic);
            name.SelectAll();
        };
        var content = new StackPanel { Spacing = 12 };
        content.Children.Add(new TextBlock
        {
            Text = Model.Strings.Format("It starts from %@.", Model.ThemeName(current)),
            TextWrapping = TextWrapping.Wrap,
        });
        content.Children.Add(name);
        var dialog = Dialog(L("New Theme"));
        dialog.Content = content;
        dialog.PrimaryButtonText = L("Create");
        dialog.CloseButtonText = L("Cancel");
        dialog.DefaultButton = ContentDialogButton.Primary;
        if (await dialog.ShowAsync() != ContentDialogResult.Primary)
        {
            return;
        }
        var typed = name.Text.Trim();
        Edit(() => Model.Apply(Model.Themes.Duplicate(current, typed.Length > 0 ? typed : copyName).Change));
        RebuildFocusing(CardId(Model.Theme));
    }

    private async void ImportTheme()
    {
        if (FilePicker.Open(owner(), L("Theme")) is not { } path)
        {
            return;
        }
        Theme theme;
        try
        {
            theme = await Task.Run(() => ThemeFiles.Read(path).Normalized());
        }
        catch (Exception e)
        {
            Log.Write($"Theme import failed: {e.Message}");
            await ShowFileError();
            return;
        }
        Edit(() => Model.Apply(Model.Themes.Import(theme, Path.GetFileName(path)).Change));
        RebuildFocusing(CardId(Model.Theme));
    }

    private async void ExportTheme()
    {
        var theme = Model.Theme;
        var fileName = string.Concat(Model.ThemeName(theme).Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '-' : c));
        if (FilePicker.Save(owner(), L("Theme"), fileName + ".json") is not { } path)
        {
            return;
        }
        try
        {
            await Task.Run(() => ThemeFiles.Write(theme, path));
        }
        catch (Exception e)
        {
            Log.Write($"Theme export failed: {e.Message}");
            await ShowFileError();
        }
    }

    private async Task ShowFileError()
    {
        var dialog = Dialog(L("The theme file couldn't be used."));
        dialog.CloseButtonText = L("OK");
        dialog.DefaultButton = ContentDialogButton.Close;
        await dialog.ShowAsync();
    }

    private string StyleTitle(TabBarStyle style) => L(style switch
    {
        TabBarStyle.Compact => "Compact",
        TabBarStyle.Icons => "Symbols",
        TabBarStyle.InPanel => "In the Panel",
        TabBarStyle.Top => "At the Top",
        _ => "Dots",
    });

    private void BuildTabs(StackPanel column)
    {
        var styleCards = new List<(TabBarStyle Style, ChoiceCard Card)>();
        var styles = new ChoiceGrid { MinItemWidth = 92 };
        foreach (var style in Enum.GetValues<TabBarStyle>())
        {
            var card = new ChoiceCard("tabs-" + style, StyleTitle(style), Model.Settings.TabBarStyle == style,
                new PreviewHost(width => Previews.TabStyle(style, width)));
            card.Click += (_, _) =>
            {
                Edit(() => Model.Update(s => s with { TabBarStyle = style }, ModelChange.Tabs));
                foreach (var (other, otherCard) in styleCards)
                {
                    otherCard.IsSelected = other == style;
                }
            };
            styleCards.Add((style, card));
            styles.Children.Add(card);
        }
        var footer = SettingsUi.Secondary(L("Where the open panel's tabs are and how they look."));
        footer.Margin = new Thickness(1, 4, 0, 4);

        column.Children.Add(SettingsUi.Section(L("Tabs")));
        column.Children.Add(SettingsUi.Stack([SettingsUi.Box(styles), footer, .. TabEditor()]));
    }

    /// <summary>The Mac's tab editor: pick a tab, add or remove one, name it and give it a symbol.</summary>
    private IEnumerable<UIElement> TabEditor()
    {
        var tabs = Model.Layout.Tabs;
        var tab = tabs.FirstOrDefault(t => t.Id == selectedTabId) ?? tabs[0];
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

        var buttons = new Grid { ColumnSpacing = 8 };
        buttons.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        buttons.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        AddButton(buttons, 0, "add-tab", L("Add Tab"), () =>
        {
            var (layout, id) = Model.Layout.AddTab(L("New Tab"));
            selectedTabId = id;
            Edit(() => Model.SetLayout(layout));
            RebuildFocusing("add-tab");
        });
        var remove = AddButton(buttons, 1, "remove-tab", L("Remove Tab"), () =>
        {
            selectedTabId = null;
            Edit(() => Model.SetLayout(Model.Layout.RemoveTab(tab.Id)));
            RebuildFocusing("tab-picker");
        });
        remove.IsEnabled = tabs.Count > 1;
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

    private void BuildSize(StackPanel column)
    {
        var size = Model.Settings.PanelSize;
        var culture = Model.Strings.Culture;
        string Whole(double value) => SettingsUi.Number(value, 0, culture);
        string Two(double value) => SettingsUi.Number(value, 2, culture);
        void Set(Func<PanelSize, PanelSize> change) =>
            Edit(() => Model.Update(s => s with { PanelSize = change(s.PanelSize) }, ModelChange.PanelSize));
        // While the closed notch is sized, the notch shows it closed.
        void Closed(bool held) => Model.SetPreview(held ? PanelPreview.Closed : PanelPreview.Open);

        column.Children.Add(SettingsUi.Section(L("Panel Size")));
        var footer = SettingsUi.Secondary(L("win-panel-size-help"));
        footer.Margin = new Thickness(1, 4, 0, 0);
        column.Children.Add(SettingsUi.Stack(
            SettingsUi.Card(L("Width"), SettingsUi.Slider(PanelSize.WidthRange.Min, PanelSize.WidthRange.Max, 1, size.Width, Whole,
                value => Set(p => p with { Width = Math.Round(value) }))),
            SettingsUi.Card(L("Height"), SettingsUi.Slider(PanelSize.HeightRange.Min, PanelSize.HeightRange.Max, 1, size.Height, Whole,
                value => Set(p => p with { Height = Math.Round(value) }))),
            SettingsUi.Card(L("Text size"), SettingsUi.Slider(PanelSize.TextScaleRange.Min, PanelSize.TextScaleRange.Max, 0.01, size.TextScale, Two,
                value => Set(p => p with { TextScale = Math.Round(value, 2) }))),
            SettingsUi.Card(L("Closed notch width"), SettingsUi.Slider(PanelSize.ClosedWidthRange.Min, PanelSize.ClosedWidthRange.Max, 1, size.ClosedWidth, Whole,
                value => Set(p => p with { ClosedWidth = Math.Round(value) }), Closed)),
            SettingsUi.Card(L("Closed notch height"), SettingsUi.Slider(PanelSize.ClosedHeightRange.Min, PanelSize.ClosedHeightRange.Max, 1, size.ClosedHeight, Whole,
                value => Set(p => p with { ClosedHeight = Math.Round(value) }), Closed)),
            footer));
    }
}
