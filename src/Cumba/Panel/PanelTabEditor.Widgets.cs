using Cumba.Widgets;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;

namespace Cumba.NotchPanel;

/// <summary>The editor's right side: the open tab's widgets, each to move or take out.</summary>
internal sealed partial class PanelTabEditor
{
    /// <summary>One widget of the tab: its symbol and name, Move Left, Move Right and Remove.</summary>
    private Grid Line(PanelLook newLook, string id, string kind, bool first, bool last)
    {
        var info = WidgetRegistry.Find(kind)!;
        var title = model.Strings[info.TitleKey];
        var row = new Grid
        {
            ColumnSpacing = 6,
            Padding = new Thickness(8, 3, 8, 3),
            CornerRadius = new CornerRadius(8),
            Background = PanelLook.White(0.06),
        };
        foreach (var width in new[] { new GridLength(18), new GridLength(1, GridUnitType.Star), GridLength.Auto, GridLength.Auto, GridLength.Auto })
        {
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = width });
        }
        var symbol = Glyph(newLook, SymbolMap.Glyph(info.Symbol), PanelLook.Callout, newLook.Foreground);
        AutomationProperties.SetAccessibilityView(symbol, Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw);
        row.Children.Add(symbol);
        var text = new TextBlock
        {
            Text = title,
            FontSize = newLook.Size(PanelLook.Callout),
            FontFamily = newLook.Font ?? FontFamily.XamlAutoFontFamily,
            Foreground = newLook.Foreground,
            TextTrimming = TextTrimming.CharacterEllipsis,
            MaxLines = 1,
            VerticalAlignment = VerticalAlignment.Center,
        };
        SetColumn(text, 1);
        row.Children.Add(text);
        var left = Chevron(newLook, ChevronLeft, "Move Left", 22, !first, () => Change(l => l.MoveWidget(kind, id, -1)));
        SetColumn(left, 2);
        row.Children.Add(left);
        var right = Chevron(newLook, ChevronRight, "Move Right", 22, !last, () => Change(l => l.MoveWidget(kind, id, 1)));
        SetColumn(right, 3);
        row.Children.Add(right);
        var remove = new PanelButton(RemoveMark(newLook), size: 22) { Label = model.Strings.Format("Remove %@", title) };
        remove.Click += () => Change(l => l.RemoveWidget(kind, id));
        SetColumn(remove, 4);
        row.Children.Add(remove);
        return row;
    }

    /// <summary>The Mac's minus.circle.fill: a white minus on a red disc.</summary>
    private static Grid RemoveMark(PanelLook newLook)
    {
        var size = newLook.Size(PanelLook.Callout);
        return new Grid
        {
            Width = size,
            Height = size,
            Children =
            {
                new Ellipse { Fill = new SolidColorBrush(Red) },
                new FontIcon
                {
                    FontFamily = new FontFamily(SymbolMap.FontFamily),
                    Glyph = "",
                    FontSize = Math.Round(size * 0.6),
                    Foreground = new SolidColorBrush(Microsoft.UI.Colors.White),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                },
            },
        };
    }
}
