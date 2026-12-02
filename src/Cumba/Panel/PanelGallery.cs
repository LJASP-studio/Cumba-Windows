using Cumba.Core.Layout;
using Cumba.Shell;
using Cumba.Widgets;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Cumba.NotchPanel;

/// <summary>
/// The Mac's widget gallery in the panel: a sideways row of cards, one for every widget not
/// in the open tab yet. A click adds it to the tab when there's room; a card without room
/// says so and is faded.
/// </summary>
internal sealed class PanelGallery : Grid
{
    private const double CardWidth = 150;

    private readonly AppModel model;
    private readonly StackPanel row = new() { Orientation = Orientation.Horizontal, Spacing = 10 };
    private readonly ScrollViewer scroller;
    private readonly TextBlock none = new()
    {
        HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center,
        TextAlignment = TextAlignment.Center,
        TextWrapping = TextWrapping.WrapWholeWords,
    };

    public PanelGallery(AppModel model)
    {
        this.model = model;
        // Sideways only; the mouse wheel scrolls it sideways too.
        scroller = new ScrollViewer
        {
            Content = row,
            HorizontalScrollMode = ScrollMode.Enabled,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden,
            VerticalScrollMode = ScrollMode.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            IsTabStop = false,
        };
        Children.Add(scroller);
        Children.Add(none);
    }

    /// <summary>A widget was added to the open tab.</summary>
    public event Action? Added;

    public void Show(PanelLook look, PanelTab tab)
    {
        row.Children.Clear();
        var kinds = WidgetRegistry.All.Where(i => !tab.Widgets.Contains(i.Kind)).ToList();
        none.Text = model.Strings["Every widget is already in the panel."];
        none.FontSize = look.Size(PanelLook.Callout);
        none.FontFamily = look.Font ?? FontFamily.XamlAutoFontFamily;
        none.Foreground = look.Secondary;
        none.Visibility = kinds.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        scroller.Visibility = kinds.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        foreach (var info in kinds)
        {
            row.Children.Add(Card(look, info, tab.Id));
        }
        scroller.ChangeView(0, null, null, disableAnimation: true);
    }

    private Grid Card(PanelLook look, WidgetInfo info, string tabId)
    {
        var fits = model.Layout.Fits(info.Kind, tabId, model.TabCapacity);
        var title = model.Strings[info.TitleKey];
        var about = fits ? model.Strings[info.SummaryKey] : model.Strings["No room in this tab"];
        var font = look.Font ?? FontFamily.XamlAutoFontFamily;

        var stack = new StackPanel { Spacing = 4 };
        var top = new Grid();
        top.Children.Add(new FontIcon
        {
            FontFamily = new FontFamily(SymbolMap.FontFamily),
            Glyph = SymbolMap.Glyph(info.Symbol),
            FontSize = look.Size(PanelLook.Title3),
            Foreground = look.Foreground,
            HorizontalAlignment = HorizontalAlignment.Left,
        });
        var plus = new FontIcon
        {
            FontFamily = new FontFamily(SymbolMap.FontFamily),
            // AddTo: a plus in a circle, the Mac's plus.circle.
            Glyph = "",
            FontSize = look.Size(PanelLook.Body),
            Foreground = look.Foreground,
            Opacity = 0.4,
            HorizontalAlignment = HorizontalAlignment.Right,
            Visibility = fits ? Visibility.Visible : Visibility.Collapsed,
        };
        top.Children.Add(plus);
        stack.Children.Add(top);
        stack.Children.Add(new TextBlock
        {
            Text = title,
            FontSize = look.Size(PanelLook.Callout),
            FontWeight = FontWeights.SemiBold,
            FontFamily = font,
            Foreground = look.Foreground,
            TextTrimming = TextTrimming.CharacterEllipsis,
            MaxLines = 1,
        });
        stack.Children.Add(new TextBlock
        {
            Text = about,
            FontSize = look.Size(PanelLook.Caption),
            FontFamily = font,
            Foreground = look.Secondary,
            TextWrapping = TextWrapping.WrapWholeWords,
            TextTrimming = TextTrimming.CharacterEllipsis,
            MaxLines = 2,
        });

        var card = new Grid
        {
            Width = CardWidth,
            Padding = new Thickness(10),
            CornerRadius = new CornerRadius(14),
            Background = PanelLook.White(0.07),
            BackgroundTransition = new BrushTransition { Duration = TimeSpan.FromMilliseconds(150) },
            Opacity = fits ? 1 : 0.5,
            Children = { stack },
        };
        AutomationProperties.SetName(card, title);
        AutomationProperties.SetHelpText(card, about);
        if (!fits)
        {
            return card;
        }
        card.PointerEntered += (_, _) =>
        {
            card.Background = PanelLook.White(0.14);
            plus.Opacity = 0.9;
        };
        card.PointerExited += (_, _) =>
        {
            card.Background = PanelLook.White(0.07);
            plus.Opacity = 0.4;
        };
        card.Tapped += (_, e) =>
        {
            e.Handled = true;
            if (model.Layout.TryAddWidget(info.Kind, tabId, out var added, model.TabCapacity))
            {
                model.SetLayout(added);
                Added?.Invoke();
            }
        };
        return card;
    }
}
