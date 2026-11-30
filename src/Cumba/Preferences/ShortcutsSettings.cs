using Cumba.Core.Shortcuts;
using Cumba.Shell;
using Cumba.Widgets;
using Cumba.Widgets.Shortcuts;
using Cumba.Widgets.Tray;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace Cumba.Preferences;

/// <summary>
/// The Shortcuts widget's settings: the Mac's "pick up to six" list, filled on Windows with
/// apps, files, folders and web addresses instead of Shortcuts, each removable.
/// </summary>
internal static class ShortcutsSettings
{
    private const string AddFileId = "shortcuts-add-file";
    private const string AddFolderId = "shortcuts-add-folder";
    private const string WebId = "shortcuts-web";

    public static IEnumerable<UIElement> Build(WidgetSettingsContext c)
    {
        var favorites = Current(c);
        var help = SettingsUi.Secondary(c.Model.Strings.Plural("Pick up to %lld shortcuts to show in the panel.", ShortcutFavorites.MaxFavorites));
        help.Margin = new Thickness(1, 0, 0, 4);
        yield return help;

        for (var i = 0; i < favorites.Count; i++)
        {
            var target = favorites[i];
            var index = i;
            var remove = new Button { Content = c.L("Remove") };
            AutomationProperties.SetAutomationId(remove, $"shortcut-{i}");
            remove.Click += (_, _) =>
            {
                Save(c, ShortcutFavorites.Remove(Current(c), target));
                // Focus moves to the favorite above, or to adding one when none are left.
                c.Rebuild(favorites.Count > 1 ? $"shortcut-{Math.Max(0, index - 1)}" : AddFileId);
            };
            var card = SettingsUi.Card(ShortcutFavorites.DisplayName(target), remove, target);
            // The card names its control after itself; this one says what it removes.
            AutomationProperties.SetName(remove, $"{c.L("Remove")} {ShortcutFavorites.DisplayName(target)}");
            yield return card;
        }

        if (favorites.Count >= ShortcutFavorites.MaxFavorites)
        {
            yield break;
        }
        var file = new Button { Content = c.L("win-shortcuts-add-file") };
        AutomationProperties.SetAutomationId(file, AddFileId);
        file.Click += (_, _) => Pick(c, file, folder: false, AddFileId);
        var folder = new Button { Content = c.L("win-shortcuts-add-folder") };
        AutomationProperties.SetAutomationId(folder, AddFolderId);
        folder.Click += (_, _) => Pick(c, folder, folder: true, AddFolderId);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(0, 4, 0, 0) };
        buttons.Children.Add(file);
        buttons.Children.Add(folder);
        yield return buttons;
        yield return WebAddress(c);
    }

    private static void Pick(WidgetSettingsContext c, UIElement anchor, bool folder, string focus)
    {
        if (ShortcutPicker.Pick(WidgetParts.WindowOf(anchor), folder) is not { } path)
        {
            return;
        }
        Save(c, ShortcutFavorites.Add(Current(c), path));
        c.Rebuild(focus);
    }

    /// <summary>A box for a web address ("example.com" is enough) and its Add button.</summary>
    private static Border WebAddress(WidgetSettingsContext c)
    {
        var field = new TextBox { PlaceholderText = "example.com", MaxLength = 2000 };
        AutomationProperties.SetName(field, c.L("win-shortcuts-web-address"));
        AutomationProperties.SetAutomationId(field, WebId);
        var add = new Button { Content = c.L("Add"), IsEnabled = false };
        field.TextChanged += (_, _) => add.IsEnabled = ShortcutFavorites.WebAddress(field.Text) is not null;
        void Add()
        {
            if (ShortcutFavorites.WebAddress(field.Text) is not { } address)
            {
                return;
            }
            Save(c, ShortcutFavorites.Add(Current(c), address));
            c.Rebuild(WebId);
        }
        add.Click += (_, _) => Add();
        field.KeyDown += (_, e) =>
        {
            if (e.Key == Windows.System.VirtualKey.Enter)
            {
                e.Handled = true;
                Add();
            }
        };
        var row = new Grid { ColumnSpacing = 8 };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.Children.Add(field);
        Grid.SetColumn(add, 1);
        row.Children.Add(add);
        var stack = new StackPanel { Spacing = 8 };
        stack.Children.Add(new TextBlock { Text = c.L("win-shortcuts-web-address") });
        stack.Children.Add(row);
        return SettingsUi.Box(stack);
    }

    private static IReadOnlyList<string> Current(WidgetSettingsContext c) =>
        ShortcutFavorites.Clean(c.Model.Settings.GetList(ShortcutFavorites.Key));

    private static void Save(WidgetSettingsContext c, IReadOnlyList<string> favorites) =>
        c.Edit(() => c.Model.Update(s => s.WithValue(ShortcutFavorites.Key, favorites), ModelChange.Widgets));
}
