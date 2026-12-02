using Cumba.Core.Layout;
using Cumba.Shell;
using Cumba.Widgets;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using VirtualKey = Windows.System.VirtualKey;
using Windows.UI;

namespace Cumba.NotchPanel;

/// <summary>
/// The Mac's tab editor, right in the panel: on the left the open tab's name and symbol, its
/// place among the tabs, a new tab and deleting this one; on the right its widgets, to move
/// or take out. Every change is saved at once, as in Settings.
/// </summary>
internal sealed partial class PanelTabEditor : Grid
{
    private const string ChevronLeft = "";
    private const string ChevronRight = "";
    private static readonly Color Red = Color.FromArgb(255, 0xFF, 0x45, 0x3A);

    private readonly AppModel model;
    private readonly TabState tabs;
    private readonly TextBox name = new()
    {
        MinHeight = 0,
        Padding = new Thickness(8, 5, 8, 5),
        BorderThickness = new Thickness(0),
        CornerRadius = new CornerRadius(8),
        IsSpellCheckEnabled = false,
    };
    private readonly Grid symbols = new() { RowSpacing = 4, ColumnSpacing = 4, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly Grid actions = new() { ColumnSpacing = 4 };
    private readonly StackPanel details = new() { Spacing = 8 };
    private readonly ScrollViewer detailsScroller;
    private readonly TextBlock heading = new() { TextTrimming = TextTrimming.CharacterEllipsis, MaxLines = 1 };
    private readonly StackPanel lines = new() { Spacing = 4 };
    private readonly ScrollViewer linesScroller;
    private readonly TextBlock none = new() { TextWrapping = TextWrapping.WrapWholeWords };
    private readonly Border divider = new() { Width = 1, Background = PanelLook.White(0.12) };
    private readonly DispatcherQueueTimer renameTimer;
    private string? tabId;
    private bool settingName;

    public PanelTabEditor(AppModel model, TabState tabs)
    {
        this.model = model;
        this.tabs = tabs;
        ColumnSpacing = 16;
        ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        details.Children.Add(name);
        details.Children.Add(symbols);
        details.Children.Add(actions);
        detailsScroller = Scroller(details);
        Children.Add(detailsScroller);
        SetColumn(divider, 1);
        Children.Add(divider);

        var right = new Grid { RowSpacing = 6 };
        right.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        right.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        right.Children.Add(heading);
        linesScroller = Scroller(lines);
        SetRow(linesScroller, 1);
        right.Children.Add(linesScroller);
        SetRow(none, 1);
        right.Children.Add(none);
        SetColumn(right, 2);
        Children.Add(right);

        renameTimer = DispatcherQueue.GetForCurrentThread().CreateTimer();
        renameTimer.Interval = TimeSpan.FromMilliseconds(300);
        renameTimer.IsRepeating = false;
        renameTimer.Tick += (_, _) => CommitName();
        SetUpName();
    }

    /// <summary>The name field was clicked: the panel needs the keyboard.</summary>
    public event Action? KeyboardWanted;

    /// <summary>Enter or Esc in the name field: the keyboard can go back.</summary>
    public event Action? KeyboardDone;

    /// <summary>Saves a name still being typed, before the editor closes or changes tab.</summary>
    public void CommitName()
    {
        renameTimer.Stop();
        if (tabId is not null && model.Layout.Tab(tabId) is { } tab && tab.Title != name.Text)
        {
            model.SetLayout(model.Layout.UpdateTab(tabId, title: name.Text));
        }
    }

    public void Show(PanelLook newLook, PanelTab tab)
    {
        var font = newLook.Font ?? FontFamily.XamlAutoFontFamily;
        detailsScroller.Width = Math.Round(236 * newLook.TextScale);
        StyleName(newLook);
        // A name being typed stays as typed; another tab brings its own.
        if (tab.Id != tabId || (name.FocusState == FocusState.Unfocused && name.Text != tab.Title))
        {
            renameTimer.Stop();
            settingName = true;
            name.Text = tab.Title;
            settingName = false;
        }
        tabId = tab.Id;
        BuildSymbols(newLook, tab);
        BuildActions(newLook, tab);

        heading.Text = model.Strings["Widgets in This Tab"];
        heading.FontSize = newLook.Size(PanelLook.Caption);
        heading.FontFamily = font;
        heading.Foreground = newLook.Secondary;
        none.Text = model.Strings["None yet. Use + to add one."];
        none.FontSize = newLook.Size(PanelLook.Callout);
        none.FontFamily = font;
        none.Foreground = newLook.Secondary;
        var kinds = tab.Widgets.Where(k => WidgetRegistry.Find(k) is not null).ToList();
        none.Visibility = kinds.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        linesScroller.Visibility = kinds.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        lines.Children.Clear();
        for (var i = 0; i < kinds.Count; i++)
        {
            lines.Children.Add(Line(newLook, tab.Id, kinds[i], first: i == 0, last: i == kinds.Count - 1));
        }
    }

    private static ScrollViewer Scroller(UIElement content) => new()
    {
        Content = content,
        VerticalScrollMode = ScrollMode.Auto,
        VerticalScrollBarVisibility = ScrollBarVisibility.Hidden,
        HorizontalScrollMode = ScrollMode.Disabled,
        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
        IsTabStop = false,
    };

    private void SetUpName()
    {
        AutomationProperties.SetAutomationId(name, "panel-tab-name");
        name.TextChanged += (_, _) =>
        {
            if (!settingName)
            {
                renameTimer.Stop();
                renameTimer.Start();
            }
        };
        name.LostFocus += (_, _) => CommitName();
        name.KeyDown += (_, e) =>
        {
            if (e.Key is VirtualKey.Enter or VirtualKey.Escape)
            {
                e.Handled = true;
                CommitName();
                KeyboardDone?.Invoke();
                // Out of the field too, so it looks done (a disabled field loses focus).
                name.IsEnabled = false;
                name.IsEnabled = true;
            }
        };
        // The notch never takes focus by itself; typing a name needs it.
        name.AddHandler(PointerPressedEvent, new PointerEventHandler((_, _) =>
        {
            KeyboardWanted?.Invoke();
            DispatcherQueue.TryEnqueue(() => name.Focus(FocusState.Pointer));
        }), handledEventsToo: true);
    }

    /// <summary>A plain field on the panel, like the Mac's: a faint fill, no border.</summary>
    private void StyleName(PanelLook newLook)
    {
        var fill = PanelLook.White(0.08);
        foreach (var state in new[] { "", "PointerOver", "Focused", "Disabled" })
        {
            name.Resources["TextControlBackground" + state] = fill;
            name.Resources["TextControlBorderBrush" + state] = PanelLook.Clear;
            name.Resources["TextControlForeground" + state] = newLook.Foreground;
            name.Resources["TextControlPlaceholderForeground" + state] = newLook.Secondary;
        }
        name.Resources["TextControlBorderThemeThicknessFocused"] = new Thickness(0);
        name.Background = fill;
        name.Foreground = newLook.Foreground;
        name.FontSize = newLook.Size(PanelLook.Callout);
        name.FontFamily = newLook.Font ?? FontFamily.XamlAutoFontFamily;
        name.PlaceholderText = model.Strings["Tab name"];
        AutomationProperties.SetName(name, model.Strings["Tab name"]);
    }

    /// <summary>The Mac's tab symbols, seven to a row; the tab's own is selected.</summary>
    private void BuildSymbols(PanelLook newLook, PanelTab tab)
    {
        symbols.Children.Clear();
        symbols.ColumnDefinitions.Clear();
        symbols.RowDefinitions.Clear();
        const int columns = 7;
        for (var c = 0; c < columns; c++)
        {
            symbols.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        }
        var all = TabLayout.TabSymbols;
        for (var r = 0; r < (all.Count + columns - 1) / columns; r++)
        {
            symbols.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        }
        for (var i = 0; i < all.Count; i++)
        {
            var symbol = all[i];
            var button = new PanelButton(Glyph(newLook, SymbolMap.Glyph(symbol), PanelLook.Body, newLook.Foreground), size: 28)
            {
                IsSelected = symbol == tab.Symbol,
                Label = symbol,
                Width = 28,
                Height = 28,
            };
            button.Click += () => Change(l => l.UpdateTab(tab.Id, symbol: symbol));
            SetRow(button, i / columns);
            SetColumn(button, i % columns);
            symbols.Children.Add(button);
        }
    }

    /// <summary>Move Left, Move Right, then New Tab and Delete Tab (red; not for the last tab).</summary>
    private void BuildActions(PanelLook newLook, PanelTab tab)
    {
        actions.Children.Clear();
        actions.ColumnDefinitions.Clear();
        foreach (var width in new[] { GridLength.Auto, GridLength.Auto, new GridLength(1, GridUnitType.Star), GridLength.Auto, GridLength.Auto })
        {
            actions.ColumnDefinitions.Add(new ColumnDefinition { Width = width });
        }
        var index = model.Layout.IndexOf(tab.Id);
        var count = model.Layout.Tabs.Count;
        Add(Chevron(newLook, ChevronLeft, "Move Left", 24, index > 0, () => Change(l => l.MoveTab(tab.Id, index - 1))), 0);
        Add(Chevron(newLook, ChevronRight, "Move Right", 24, index < count - 1, () => Change(l => l.MoveTab(tab.Id, index + 1))), 1);
        Add(TextButton(newLook, model.Strings["New Tab"], newLook.Foreground, true, AddTab), 3);
        Add(TextButton(newLook, model.Strings["Delete Tab"], count > 1 ? new SolidColorBrush(Red) : newLook.Secondary, count > 1, DeleteTab), 4);

        void Add(FrameworkElement element, int column)
        {
            SetColumn(element, column);
            actions.Children.Add(element);
        }
    }

    /// <summary>Adds a tab at the end and opens it, still editing.</summary>
    private void AddTab()
    {
        CommitName();
        var (layout, id) = model.Layout.AddTab(model.Strings["New Tab"]);
        model.SetLayout(layout);
        tabs.Select(id, animated: true);
    }

    /// <summary>Deletes the open tab and opens the first one; its widgets go to the first tab.</summary>
    private void DeleteTab()
    {
        if (tabId is null || model.Layout.Tabs.Count < 2)
        {
            return;
        }
        renameTimer.Stop();
        model.SetLayout(model.Layout.RemoveTab(tabId));
        tabs.SelectIndex(0, animated: true);
    }

    private PanelButton Chevron(PanelLook newLook, string glyph, string label, double size, bool active, Action click)
    {
        var button = new PanelButton(Glyph(newLook, glyph, PanelLook.Caption, newLook.Foreground), size) { Label = model.Strings[label], IsActive = active };
        button.Click += click;
        return button;
    }

    private static PanelButton TextButton(PanelLook newLook, string text, Brush color, bool active, Action click)
    {
        var label = new TextBlock
        {
            Text = text,
            FontSize = newLook.Size(PanelLook.Caption),
            FontWeight = FontWeights.Medium,
            FontFamily = newLook.Font ?? FontFamily.XamlAutoFontFamily,
            Foreground = color,
            Margin = new Thickness(6, 3, 6, 3),
            MaxLines = 1,
        };
        // A name only, no tooltip: the button already says it.
        var button = new PanelButton(label, size: 22);
        AutomationProperties.SetName(button, text);
        if (active)
        {
            button.Click += click;
        }
        else
        {
            // Faded like a disabled Mac button, but by its color alone, as the Mac draws Delete Tab.
            button.IsHitTestVisible = false;
        }
        return button;
    }

    private static FontIcon Glyph(PanelLook newLook, string glyph, double points, Brush brush) => new()
    {
        FontFamily = new FontFamily(SymbolMap.FontFamily),
        Glyph = glyph,
        FontSize = newLook.Size(points),
        Foreground = brush,
    };

    /// <summary>Saves a name being typed first, so the change doesn't undo it.</summary>
    private void Change(Func<TabLayout, TabLayout> change)
    {
        CommitName();
        model.SetLayout(change(model.Layout));
    }
}
