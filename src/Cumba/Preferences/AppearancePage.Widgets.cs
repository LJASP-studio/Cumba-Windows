using Cumba.Core.Widgets;
using Cumba.Shell;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.Foundation;
using Windows.UI;

namespace Cumba.Preferences;

/// <summary>The Mac's Appearance > Widgets: lines between widgets, or each on a card.</summary>
internal sealed partial class AppearancePage
{
    private void BuildWidgetStyle(StackPanel column)
    {
        var current = WidgetStyles.Parse(Model.Settings.GetText(WidgetStyles.Key));
        var cards = new List<(WidgetStyle Style, ChoiceCard Card)>();
        var grid = new ChoiceGrid { MinItemWidth = 140 };
        foreach (var style in Enum.GetValues<WidgetStyle>())
        {
            var card = new ChoiceCard("widget-style-" + WidgetStyles.RawValue(style), L(style == WidgetStyle.Cards ? "Cards" : "Lines"),
                style == current, new PreviewHost(width => Preview(style, width)));
            card.Click += (_, _) =>
            {
                Edit(() => Model.Update(s => s.WithValue(WidgetStyles.Key, WidgetStyles.RawValue(style)), ModelChange.Look));
                foreach (var (other, otherCard) in cards)
                {
                    otherCard.IsSelected = other == style;
                }
            };
            cards.Add((style, card));
            grid.Children.Add(card);
        }
        var footer = SettingsUi.Secondary(L("How widgets side by side are set apart."));
        footer.Margin = new Thickness(1, 4, 0, 4);
        column.Children.Add(SettingsUi.Section(L("Widgets")));
        column.Children.Add(SettingsUi.Stack(SettingsUi.Box(grid), footer));
    }

    /// <summary>The open panel with three widgets, set apart by faint lines or on cards of their own.</summary>
    private static Grid Preview(WidgetStyle style, double width)
    {
        static Brush White(double opacity) => new SolidColorBrush(Color.FromArgb((byte)(opacity * 255), 255, 255, 255));
        var desktop = new Grid
        {
            Height = Previews.Height,
            CornerRadius = new CornerRadius(10),
            Background = new LinearGradientBrush
            {
                StartPoint = new Point(0, 0),
                EndPoint = new Point(1, 1),
                GradientStops =
                {
                    new GradientStop { Color = Color.FromArgb(255, 107, 140, 217), Offset = 0 },
                    new GradientStop { Color = Color.FromArgb(255, 219, 153, 173), Offset = 1 },
                },
            },
        };
        var panel = new Grid
        {
            Width = width * 0.82,
            Height = Previews.Height * 0.7,
            VerticalAlignment = VerticalAlignment.Top,
            CornerRadius = new CornerRadius(0, 0, 10, 10),
            Background = new SolidColorBrush(Microsoft.UI.Colors.Black),
            Padding = new Thickness(8, 12, 8, 6),
            ColumnSpacing = 6,
        };
        for (var i = 0; i < 3; i++)
        {
            panel.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var lines = new StackPanel { Spacing = 3, Margin = new Thickness(5) };
            lines.Children.Add(new Rectangle { Width = 16, Height = 3, RadiusX = 1.5, RadiusY = 1.5, Fill = White(0.85), HorizontalAlignment = HorizontalAlignment.Left });
            lines.Children.Add(new Rectangle { Width = 22, Height = 3, RadiusX = 1.5, RadiusY = 1.5, Fill = White(0.4), HorizontalAlignment = HorizontalAlignment.Left });
            var cell = new Border
            {
                Child = lines,
                CornerRadius = new CornerRadius(5),
                Background = style == WidgetStyle.Cards ? White(0.13) : null,
            };
            Grid.SetColumn(cell, i);
            panel.Children.Add(cell);
            if (style == WidgetStyle.Lines && i > 0)
            {
                var line = new Rectangle
                {
                    Width = 1,
                    Fill = White(0.25),
                    Margin = new Thickness(-3.5, 6, 0, 6),
                    HorizontalAlignment = HorizontalAlignment.Left,
                };
                Grid.SetColumn(line, i);
                panel.Children.Add(line);
            }
        }
        desktop.Children.Add(panel);
        return desktop;
    }
}
