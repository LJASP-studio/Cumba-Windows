using Cumba.Core.Notch;
using Cumba.Core.Themes;
using Cumba.Notch;
using Cumba.Shell;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.Foundation;
using Windows.UI;

namespace Cumba.Preferences;

/// <summary>
/// The small pictures on the Appearance page's cards, drawn as the Mac draws them: a calm
/// desktop with the open panel in a theme's look, or with its tabs in one of the styles.
/// </summary>
internal static class Previews
{
    public const double Height = 70;

    private static Brush White(double opacity) => new SolidColorBrush(Color.FromArgb((byte)(opacity * 255), 255, 255, 255));

    private static Brush Wallpaper() => new LinearGradientBrush
    {
        StartPoint = new Point(0, 0),
        EndPoint = new Point(1, 1),
        GradientStops =
        {
            new GradientStop { Color = Color.FromArgb(255, 107, 140, 217), Offset = 0 },
            new GradientStop { Color = Color.FromArgb(255, 219, 153, 173), Offset = 1 },
        },
    };

    /// <summary>A desktop with the panel open in the theme's look: fill, edge, accent and text colors.</summary>
    public static UIElement Theme(Theme theme, PalmShapes palms, double width)
    {
        var panelWidth = width * 0.74;
        var panelHeight = Height * 0.62;
        var radius = Math.Min(theme.CornerRadius / 3, 12);
        var desktop = new Grid { CornerRadius = new CornerRadius(10) };
        var wallpaper = new Grid { Background = Wallpaper() };
        desktop.Children.Add(wallpaper);
        var panel = new Grid
        {
            Width = panelWidth,
            Height = panelHeight,
            VerticalAlignment = VerticalAlignment.Top,
            HorizontalAlignment = HorizontalAlignment.Center,
            CornerRadius = new CornerRadius(0, 0, radius, radius),
            Background = Fill(theme),
        };
        if (ThemeLook.SceneryInk(theme, highContrast: false) is { } ink && theme.Scenery == Scenery.Palms && palms.Leading.Length > 0)
        {
            var brush = new SolidColorBrush(ink.Color.ToColor(ink.Opacity));
            panel.Children.Add(Palm(palms, palms.Leading, brush, HorizontalAlignment.Left));
            panel.Children.Add(Palm(palms, palms.Trailing, brush, HorizontalAlignment.Right));
        }
        var content = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 5,
            Margin = new Thickness(panelWidth * 0.1, panelHeight * 0.38, 0, 0),
            VerticalAlignment = VerticalAlignment.Top,
        };
        content.Children.Add(new Border
        {
            Width = panelHeight * 0.36,
            Height = panelHeight * 0.36,
            CornerRadius = new CornerRadius(3),
            Background = new SolidColorBrush(theme.Accent.ToColor()),
        });
        var lines = new StackPanel { Spacing = 3, VerticalAlignment = VerticalAlignment.Center };
        lines.Children.Add(Capsule(panelWidth * 0.36, 3, new SolidColorBrush(theme.Foreground.ToColor())));
        lines.Children.Add(Capsule(panelWidth * 0.24, 3, new SolidColorBrush(theme.Secondary.ToColor())));
        content.Children.Add(lines);
        panel.Children.Add(content);
        if (theme.Glow is { } glow)
        {
            panel.Children.Add(new Border
            {
                CornerRadius = panel.CornerRadius,
                BorderThickness = new Thickness(1.5),
                BorderBrush = new LinearGradientBrush
                {
                    StartPoint = new Point(0, 0.5),
                    EndPoint = new Point(1, 0.5),
                    GradientStops =
                    {
                        new GradientStop { Color = glow.ToColor(), Offset = 0 },
                        new GradientStop { Color = theme.Accent.ToColor(), Offset = 1 },
                    },
                },
            });
        }
        if (theme.Shadow)
        {
            // The Mac's small shadow under the panel (radius 4, 2 down).
            var shadow = new ThemeShadow();
            shadow.Receivers.Add(wallpaper);
            panel.Shadow = shadow;
            panel.Translation = new System.Numerics.Vector3(0, 0, 6);
        }
        desktop.Children.Add(panel);
        return desktop;
    }

    private static Brush Fill(Theme theme) => theme.Material switch
    {
        ThemeMaterial.Solid => new LinearGradientBrush
        {
            StartPoint = new Point(0.5, 0),
            EndPoint = new Point(0.5, 1),
            GradientStops =
            {
                new GradientStop { Color = theme.Background.ToColor(), Offset = 0 },
                new GradientStop { Color = (theme.Gradient ?? theme.Background).ToColor(), Offset = 1 },
            },
        },
        ThemeMaterial.Glass => White(0.22),
        _ => new SolidColorBrush(theme.Tint.ToColor(0.55)),
    };

    private static Viewbox Palm(PalmShapes palms, string data, Brush brush, HorizontalAlignment alignment)
    {
        var canvas = new Canvas { Width = palms.Width, Height = palms.Height };
        canvas.Children.Add(new Microsoft.UI.Xaml.Shapes.Path
        {
            Data = (Geometry)Microsoft.UI.Xaml.Markup.XamlBindingHelper.ConvertValue(typeof(Geometry), data),
            Fill = brush,
        });
        return new Viewbox { Child = canvas, HorizontalAlignment = alignment, VerticalAlignment = VerticalAlignment.Bottom };
    }

    private static Rectangle Capsule(double width, double height, Brush fill) =>
        new() { Width = width, Height = height, RadiusX = height / 2, RadiusY = height / 2, Fill = fill };

    private static Rectangle Square(double size, double opacity) =>
        new() { Width = size, Height = size, RadiusX = 1, RadiusY = 1, Fill = White(opacity) };

    /// <summary>A desktop with the open panel and its tabs in one of the tab bar styles.</summary>
    public static UIElement TabStyle(TabBarStyle style, double width)
    {
        var panelWidth = width * 0.62;
        var panelHeight = Height * 0.48;
        var desktop = new Grid
        {
            CornerRadius = new CornerRadius(10),
            Background = new LinearGradientBrush
            {
                StartPoint = new Point(0.5, 0),
                EndPoint = new Point(0.5, 1),
                GradientStops =
                {
                    new GradientStop { Color = Color.FromArgb(255, 92, 77, 191), Offset = 0 },
                    new GradientStop { Color = Color.FromArgb(255, 69, 56, 153), Offset = 1 },
                },
            },
        };
        var column = new StackPanel { Spacing = 4, HorizontalAlignment = HorizontalAlignment.Center };
        var panel = new Grid
        {
            Width = panelWidth,
            Height = panelHeight,
            CornerRadius = new CornerRadius(0, 0, 8, 8),
            Background = new SolidColorBrush(Microsoft.UI.Colors.Black),
        };
        if (style is TabBarStyle.InPanel or TabBarStyle.Top)
        {
            var symbols = Symbols(4, 4.5);
            symbols.HorizontalAlignment = style == TabBarStyle.Top ? HorizontalAlignment.Left : HorizontalAlignment.Center;
            symbols.VerticalAlignment = style == TabBarStyle.Top ? VerticalAlignment.Top : VerticalAlignment.Bottom;
            symbols.Margin = style == TabBarStyle.Top ? new Thickness(8, 5, 0, 0) : new Thickness(0, 0, 0, 5);
            panel.Children.Add(symbols);
        }
        column.Children.Add(panel);
        if (style.IsFloating())
        {
            column.Children.Add(FloatingBar(style));
        }
        desktop.Children.Add(column);
        return desktop;
    }

    private static StackPanel Symbols(int count, double size)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = size };
        for (var i = 0; i < count; i++)
        {
            row.Children.Add(Square(size, i == 0 ? 1 : 0.6));
        }
        return row;
    }

    private static Border FloatingBar(TabBarStyle style)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        switch (style)
        {
            case TabBarStyle.Compact:
            {
                row.Spacing = 4;
                var open = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
                open.Children.Add(Square(5, 1));
                open.Children.Add(Capsule(10, 3, White(1)));
                row.Children.Add(new Border { Child = open, Padding = new Thickness(4, 2.5, 4, 2.5), CornerRadius = new CornerRadius(5), Background = White(0.22) });
                var rest = Symbols(3, 4.5);
                rest.VerticalAlignment = VerticalAlignment.Center;
                row.Children.Add(rest);
                break;
            }
            case TabBarStyle.Icons:
                row.Spacing = 5;
                for (var i = 0; i < 4; i++)
                {
                    var item = new StackPanel { Spacing = 1.5 };
                    item.Children.Add(Square(5, i == 0 ? 1 : 0.6));
                    item.Children.Add(new Ellipse { Width = 1.5, Height = 1.5, Fill = White(i == 0 ? 1 : 0) });
                    row.Children.Add(item);
                }
                break;
            default:
                row.Spacing = 3;
                row.Children.Add(Capsule(9, 3, White(1)));
                for (var i = 0; i < 3; i++)
                {
                    row.Children.Add(new Ellipse { Width = 3, Height = 3, Fill = White(0.5) });
                }
                break;
        }
        return new Border
        {
            Child = row,
            Padding = new Thickness(6, 3.5, 6, 3.5),
            CornerRadius = new CornerRadius(8),
            Background = new SolidColorBrush(Microsoft.UI.Colors.Black),
            HorizontalAlignment = HorizontalAlignment.Center,
        };
    }
}
