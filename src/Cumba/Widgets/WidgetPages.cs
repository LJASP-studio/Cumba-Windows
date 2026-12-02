using Cumba.Core.Layout;
using Cumba.Core.Localization;
using Cumba.Core.Widgets;
using Cumba.NotchPanel;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Cumba.Widgets;

/// <summary>
/// The panel's pages, one per tab: the tab's widgets side by side, each as wide as its units
/// (the Mac's WidgetRow), with a faint line between them or each on a card (Appearance >
/// Widgets); an empty tab offers to add widgets.
/// A widget can be in several tabs (as on the Mac), each with its own view; a view lives as
/// long as its tab holds it, so a new layout moves it rather than building it again.
/// </summary>
internal sealed class WidgetPages(WidgetContext context, Localizer strings)
{
    private const double Spacing = 10;

    private readonly Dictionary<string, PanelWidget> widgets = [];
    /// <summary>The pages built last time; emptied before widgets go into new ones.</summary>
    private readonly List<Panel> built = [];
    /// <summary>The cards the widgets are on with the Cards style; they let go of them too.</summary>
    private readonly List<WidgetCardFrame> frames = [];

    /// <summary>Builds one page per tab, each as wide as the panel is for that tab.</summary>
    public List<FrameworkElement> Build(IReadOnlyList<PanelTab> tabs, PanelLook look, IReadOnlyList<double> pageWidths)
    {
        var keys = tabs.SelectMany(t => t.Widgets.Select(k => Key(t, k))).ToHashSet();
        foreach (var gone in widgets.Keys.Where(k => !keys.Contains(k)).ToList())
        {
            widgets[gone].Close();
            widgets.Remove(gone);
        }
        // FrameworkElement.Parent doesn't always say where a widget is, so the old pages let go of them.
        foreach (var frame in frames)
        {
            frame.Release();
        }
        frames.Clear();
        foreach (var page in built)
        {
            page.Children.Clear();
        }
        built.Clear();
        var pages = tabs.Select((tab, i) => Page(tab, look, pageWidths[i])).ToList();
        built.AddRange(pages.OfType<Panel>());
        return pages;
    }

    /// <summary>Raised when a widget's preferred height may have changed.</summary>
    public event Action? HeightsChanged;

    /// <summary>The tallest height a widget of the tab needs at its share of a page this wide; null when none asks.</summary>
    public double? PreferredContentHeight(PanelTab tab, double pageWidth)
    {
        var kinds = tab.Widgets.Where(k => WidgetCatalog.Find(k) is not null).ToList();
        var units = kinds.Sum(WidgetCatalog.UnitsOf);
        if (units == 0)
        {
            return null;
        }
        var unitWidth = (pageWidth - Spacing * (kinds.Count - 1)) / units;
        double? tallest = null;
        foreach (var kind in kinds)
        {
            if (widgets.TryGetValue(Key(tab, kind), out var widget)
                && widget.PreferredContentHeight(unitWidth * WidgetCatalog.UnitsOf(kind)) is { } height)
            {
                tallest = Math.Max(tallest ?? 0, height);
            }
        }
        return tallest;
    }

    /// <summary>
    /// Which widgets are on screen: those of the shown tab while the panel is open. Clocks,
    /// the camera and capture hiding run only then, as on the Mac.
    /// </summary>
    public void SetOnScreen(bool open, string? tabId)
    {
        var prefix = tabId + "/";
        foreach (var (key, widget) in widgets)
        {
            widget.SetOnScreen(open && tabId is not null && key.StartsWith(prefix, StringComparison.Ordinal));
        }
    }

    private FrameworkElement Page(PanelTab tab, PanelLook look, double pageWidth)
    {
        var kinds = tab.Widgets.Where(k => WidgetCatalog.Find(k) is not null).ToList();
        if (kinds.Count == 0)
        {
            return EmptyPage(look, pageWidth);
        }
        var cards = WidgetStyles.Parse(context.Model.Settings.GetText(WidgetStyles.Key)) == WidgetStyle.Cards;
        var page = new Grid { Width = pageWidth, ColumnSpacing = Spacing };
        for (var i = 0; i < kinds.Count; i++)
        {
            page.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(WidgetCatalog.UnitsOf(kinds[i]), GridUnitType.Star) });
            var widget = Widget(tab, kinds[i]);
            widget.Apply(look, detailed: kinds.Count == 1);
            FrameworkElement cell = widget;
            Grid.SetColumn(widget, 0);
            if (cards)
            {
                var frame = new WidgetCardFrame(widget, context.Model.Look.AnimationsEnabled);
                frames.Add(frame);
                cell = frame;
            }
            Grid.SetColumn(cell, i);
            page.Children.Add(cell);
            if (i > 0 && !cards)
            {
                // A faint line in the gap before every widget but the first.
                var line = new Border
                {
                    Width = 1,
                    Background = PanelLook.White(0.1),
                    Margin = new Thickness(-Spacing / 2 - 0.5, 14, 0, 14),
                    HorizontalAlignment = HorizontalAlignment.Left,
                    IsHitTestVisible = false,
                };
                Grid.SetColumn(line, i);
                page.Children.Add(line);
            }
        }
        return page;
    }

    private static string Key(PanelTab tab, string kind) => tab.Id + "/" + kind;

    private PanelWidget Widget(PanelTab tab, string kind)
    {
        if (!widgets.TryGetValue(Key(tab, kind), out var widget))
        {
            widget = WidgetRegistry.Find(kind)?.Create(context) ?? throw new ArgumentException($"no widget {kind}");
            widget.PreferredHeightChanged += () => HeightsChanged?.Invoke();
            widgets[Key(tab, kind)] = widget;
        }
        return widget;
    }

    /// <summary>Opens the panel's widget gallery for the open tab; without it, Settings opens at the widgets.</summary>
    public Action? OpenGallery { get; set; }

    /// <summary>"This tab is empty." with a button that opens the widget gallery.</summary>
    private FrameworkElement EmptyPage(PanelLook look, double pageWidth)
    {
        var stack = new StackPanel { Spacing = 8, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        stack.Children.Add(new TextBlock
        {
            Text = strings["This tab is empty."],
            FontSize = look.Size(PanelLook.Callout),
            FontFamily = look.Font ?? FontFamily.XamlAutoFontFamily,
            Foreground = look.Secondary,
            HorizontalAlignment = HorizontalAlignment.Center,
            TextAlignment = TextAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
        });
        var label = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Margin = new Thickness(12, 6, 12, 6) };
        label.Children.Add(new FontIcon { FontFamily = new FontFamily(SymbolMap.FontFamily), Glyph = "", FontSize = look.Size(PanelLook.Callout), Foreground = look.Foreground });
        label.Children.Add(new TextBlock
        {
            Text = strings["Add Widget"],
            FontSize = look.Size(PanelLook.Callout),
            FontWeight = Microsoft.UI.Text.FontWeights.Medium,
            FontFamily = look.Font ?? FontFamily.XamlAutoFontFamily,
            Foreground = look.Foreground,
        });
        var button = new PanelButton(label) { Label = strings["Add Widget"], HorizontalAlignment = HorizontalAlignment.Center, IsSelected = true };
        button.Click += () =>
        {
            if (OpenGallery is { } open)
            {
                open();
            }
            else
            {
                context.OpenSettings("widgets");
            }
        };
        stack.Children.Add(button);
        return new Grid { Width = pageWidth, Children = { stack } };
    }
}
