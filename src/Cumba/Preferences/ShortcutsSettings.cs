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
/// apps, files, folders, web addresses and Power Automate flows instead of Shortcuts, each
/// removable; then the Start menu's apps, each with a switch, as the Mac lists its Shortcuts.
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

        var names = Names(c);
        for (var i = 0; i < favorites.Count; i++)
        {
            var target = favorites[i];
            var index = i;
            var remove = new Button { Content = c.L("Remove") };
            AutomationProperties.SetAutomationId(remove, $"shortcut-{i}");
            var name = ShortcutFavorites.DisplayName(target, names);
            remove.Click += (_, _) =>
            {
                Save(c, ShortcutFavorites.Remove(Current(c), target));
                // Focus moves to the favorite above, or to adding one when none are left.
                c.Rebuild(favorites.Count > 1 ? $"shortcut-{Math.Max(0, index - 1)}" : AddFileId);
            };
            var card = SettingsUi.Card(name, remove, ShortcutFavorites.IsApp(target) ? null : target);
            // The card names its control after itself; this one says what it removes.
            AutomationProperties.SetName(remove, $"{c.L("Remove")} {name}");
            yield return card;
        }

        if (favorites.Count < ShortcutFavorites.MaxFavorites)
        {
            foreach (var adding in Adding(c))
            {
                yield return adding;
            }
        }
        yield return Apps(c, favorites);
    }

    /// <summary>Adding a file, a folder, or a web or flow address.</summary>
    private static IEnumerable<UIElement> Adding(WidgetSettingsContext c)
    {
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
        var help = SettingsUi.Secondary(c.L("win-shortcuts-flow-help"));
        help.TextWrapping = TextWrapping.Wrap;
        var stack = new StackPanel { Spacing = 8 };
        stack.Children.Add(new TextBlock { Text = c.L("win-shortcuts-web-address") });
        stack.Children.Add(row);
        stack.Children.Add(help);
        return SettingsUi.Box(stack);
    }

    /// <summary>
    /// The Start menu's apps, each with a switch; read once the page is up, and switches off
    /// while six are picked.
    /// </summary>
    private static StackPanel Apps(WidgetSettingsContext c, IReadOnlyList<string> favorites)
    {
        var section = new StackPanel { Spacing = 4 };
        section.Children.Add(SettingsUi.Section(c.L("win-shortcuts-apps")));
        var loading = new ProgressRing { IsActive = true, Width = 20, Height = 20, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(1, 4, 0, 4) };
        AutomationProperties.SetName(loading, c.L("win-shortcuts-apps"));
        void Fill(IReadOnlyList<InstalledApps.App> apps)
        {
            section.Children.Remove(loading);
            section.Visibility = apps.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            var full = favorites.Count >= ShortcutFavorites.MaxFavorites;
            for (var i = 0; i < apps.Count; i++)
            {
                var app = apps[i];
                var target = ShortcutFavorites.AppPrefix + app.Id;
                var on = favorites.Contains(target, StringComparer.OrdinalIgnoreCase);
                var id = $"shortcuts-app-{i}";
                var toggle = SettingsUi.Toggle(on, now =>
                {
                    var names = new Dictionary<string, string>(Names(c), StringComparer.OrdinalIgnoreCase) { [target] = app.Name };
                    Save(c, now ? ShortcutFavorites.Add(Current(c), target) : ShortcutFavorites.Remove(Current(c), target), names);
                    c.Rebuild(id);
                });
                toggle.IsEnabled = on || !full;
                AutomationProperties.SetAutomationId(toggle, id);
                section.Children.Add(SettingsUi.Card(app.Name, toggle));
            }
        }
        async void Load()
        {
            Fill(await InstalledApps.ListAsync(c.Model.Strings.Culture));
        }
        if (InstalledApps.Cached is { } cached)
        {
            Fill(cached);
        }
        else
        {
            section.Children.Add(loading);
            Load();
        }
        return section;
    }

    private static IReadOnlyList<string> Current(WidgetSettingsContext c) =>
        ShortcutFavorites.Clean(c.Model.Settings.GetList(ShortcutFavorites.Key));

    private static IReadOnlyDictionary<string, string> Names(WidgetSettingsContext c) =>
        ShortcutFavorites.ReadNames(c.Model.Settings.GetNode(ShortcutFavorites.NamesKey));

    /// <summary>The favorites, with the names of those that are apps.</summary>
    private static void Save(WidgetSettingsContext c, IReadOnlyList<string> favorites, IReadOnlyDictionary<string, string>? names = null)
    {
        var known = names ?? Names(c);
        c.Edit(() => c.Model.Update(s => s
            .WithValue(ShortcutFavorites.Key, favorites)
            .WithValue(ShortcutFavorites.NamesKey, ShortcutFavorites.WriteNames(favorites, known)), ModelChange.Widgets));
    }
}
