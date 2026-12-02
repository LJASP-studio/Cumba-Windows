using System.Globalization;
using Cumba.Interop;
using Cumba.Shell;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.Graphics;
using Windows.UI;

namespace Cumba.Preferences;

/// <summary>
/// Cumba's Settings, a normal window that takes focus: Mica, a navigation pane with search on
/// the left as in Windows Settings, and the pages General, Appearance, Behavior, Indicators
/// and Widgets.
/// </summary>
internal sealed class SettingsWindow : Window
{
    private readonly AppModel model;
    private readonly NavigationView navigation = new();
    private readonly AutoSuggestBox search = new();
    private readonly List<SettingsPage> pages;
    private SettingsPage? current;

    public SettingsWindow(AppModel model, Action quit)
    {
        this.model = model;
        _ = SettingsUi.Styles;
        Title = "Cumba";
        SystemBackdrop = new MicaBackdrop();
        ExtendsContentIntoTitleBar = true;
        AppWindow.SetIcon(AppPaths.Asset("app.ico"));
        AppWindow.TitleBar.PreferredHeightOption = TitleBarHeightOption.Tall;

        pages =
        [
            new GeneralPage(model, quit, Info("general")),
            new AppearancePage(model, Info("appearance"), () => WinRT.Interop.WindowNative.GetWindowHandle(this)),
            new BehaviorPage(model, Info("behavior")),
            new IndicatorsPage(model, Info("indicators")),
            new WidgetsPage(model, Info("widgets")),
            new AgentsPage(model, Info("agents")),
        ];
        foreach (var page in pages)
        {
            page.Rebuild();
            navigation.MenuItems.Add(new NavigationViewItem
            {
                Content = page.Info.Title,
                Tag = page.Info.Key,
                Icon = new FontIcon { Glyph = page.Info.Glyph },
            });
        }

        var titleBar = TitleBar();
        search.PlaceholderText = model.Strings["Search Settings"];
        search.QueryIcon = new SymbolIcon(Symbol.Find);
        search.TextChanged += OnSearchTextChanged;
        search.SuggestionChosen += (_, e) => Go(e.SelectedItem as string);
        search.QuerySubmitted += (_, e) => Go(e.ChosenSuggestion as string ?? e.QueryText);
        navigation.AutoSuggestBox = search;
        navigation.IsBackButtonVisible = NavigationViewBackButtonVisible.Collapsed;
        navigation.IsSettingsVisible = false;
        navigation.PaneDisplayMode = NavigationViewPaneDisplayMode.Left;
        navigation.IsPaneToggleButtonVisible = false;
        navigation.OpenPaneLength = 280;
        navigation.SelectionChanged += (_, e) =>
        {
            if (e.SelectedItem is NavigationViewItem { Tag: string key })
            {
                Show(pages.First(p => p.Info.Key == key));
            }
        };

        var root = new Grid();
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.Children.Add(titleBar);
        Grid.SetRow(navigation, 1);
        root.Children.Add(navigation);
        Content = root;
        SetTitleBar(titleBar);

        Size(1040, 760);
        Closed += (_, _) => current?.OnHidden();
    }

    /// <summary>
    /// Opens on a page (general, appearance, behavior, indicators, widgets or agents), or where
    /// it was left. "page/id,id" also scrolls to the first control there with one of these
    /// automation ids and focuses it, as a widget's own settings low on the Widgets page.
    /// </summary>
    public void Show(string? pageKey)
    {
        var parts = (pageKey ?? model.Settings.SettingsPage ?? "general").Split('/', 2);
        var index = Math.Max(0, pages.FindIndex(p => p.Info.Key == parts[0]));
        navigation.SelectedItem = navigation.MenuItems[index];
        Activate();
        Native.SetForegroundWindow(WinRT.Interop.WindowNative.GetWindowHandle(this));
        if (parts.Length > 1)
        {
            pages[index].FocusFirst(parts[1].Split(','));
        }
    }

    private PageInfo Info(string key)
    {
        var strings = model.Strings;
        return key switch
        {
            "appearance" => new PageInfo(key, "", Color.FromArgb(255, 0x58, 0x56, 0xD6), strings["Appearance"],
                strings["Pick a theme and the tabs' style, size the panel and make your own look."]),
            "indicators" => new PageInfo(key, "\uE995", Color.FromArgb(255, 0xFF, 0x2D, 0x55), strings["Indicators"],
                strings["Volume, brightness, battery and the microphone or camera, beside the notch."]),
            "widgets" => new PageInfo(key, "\uF0E2", Color.FromArgb(255, 0x30, 0xB0, 0xC7), strings["Widgets"],
                strings["Your tabs and the widgets in them, and every widget there is."]),
            "agents" => new PageInfo(key, "\uE99A", Color.FromArgb(255, 0xAF, 0x52, 0xDE), strings["Agents"],
                strings["Follow Claude Code and Codex in the notch and answer their requests."]),
            "behavior" => new PageInfo(key, "", Color.FromArgb(255, 0xFF, 0x95, 0x00), strings["Behavior"],
                strings["How the panel opens and closes."]),
            _ => new PageInfo(key, "", Color.FromArgb(255, 0x8E, 0x8E, 0x93), strings["General"],
                strings["win-general-summary"]),
        };
    }

    private Grid TitleBar()
    {
        var bar = new Grid { Height = 48, Padding = new Thickness(16, 0, 0, 0) };
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, VerticalAlignment = VerticalAlignment.Center };
        row.Children.Add(new Image
        {
            Source = new Microsoft.UI.Xaml.Media.Imaging.BitmapImage(new Uri(AppPaths.Asset("app.ico"))),
            Width = 16,
            Height = 16,
        });
        row.Children.Add(new TextBlock { Text = "Cumba", FontSize = 12, VerticalAlignment = VerticalAlignment.Center });
        row.Children.Add(new TextBlock
        {
            Text = model.Strings["win-settings-title"],
            FontSize = 12,
            Style = SettingsUi.Style("CumbaSecondary"),
            VerticalAlignment = VerticalAlignment.Center,
        });
        bar.Children.Add(row);
        return bar;
    }

    private void Show(SettingsPage page)
    {
        if (current == page)
        {
            return;
        }
        current?.OnHidden();
        current = page;
        navigation.Content = page;
        page.OnShown();
        model.Update(s => s with { SettingsPage = page.Info.Key }, ModelChange.None);
    }

    private void OnSearchTextChanged(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs e)
    {
        if (e.Reason != AutoSuggestionBoxTextChangeReason.UserInput)
        {
            return;
        }
        var text = sender.Text.Trim();
        var compare = model.Strings.Culture.CompareInfo;
        sender.ItemsSource = text.Length == 0
            ? null
            : pages.SelectMany(p => p.Entries.Select(entry => entry.Title).Prepend(p.Info.Title))
                .Where(title => compare.IndexOf(title, text, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0)
                .Distinct()
                .Take(12)
                .ToList();
    }

    /// <summary>Goes to the page with this setting and shows it.</summary>
    private void Go(string? title)
    {
        if (string.IsNullOrWhiteSpace(title))
        {
            return;
        }
        foreach (var page in pages)
        {
            var entry = page.Entries.FirstOrDefault(e => e.Title == title);
            if (page.Info.Title == title || entry.Target is not null)
            {
                navigation.SelectedItem = navigation.MenuItems[pages.IndexOf(page)];
                if (entry.Target is { } target)
                {
                    DispatcherQueue.TryEnqueue(() => page.Reveal(target));
                }
                return;
            }
        }
    }

    private void Size(double width, double height)
    {
        var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
        var scale = Native.GetDpiForWindow(hwnd) / 96.0;
        var display = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary).WorkArea;
        var w = (int)Math.Min(width * scale, display.Width * 0.92);
        var h = (int)Math.Min(height * scale, display.Height * 0.92);
        AppWindow.MoveAndResize(new RectInt32(display.X + (display.Width - w) / 2, display.Y + (display.Height - h) / 2, w, h));
        if (AppWindow.Presenter is OverlappedPresenter presenter)
        {
            presenter.PreferredMinimumWidth = (int)(720 * scale);
            presenter.PreferredMinimumHeight = (int)(520 * scale);
        }
    }
}
