using Cumba.Core.Clipboard;
using Cumba.Core.Tray;
using Cumba.NotchPanel;
using Cumba.Widgets.Tray;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Color = Windows.UI.Color;

namespace Cumba.Widgets.ClipHistory;

/// <summary>The card's previews: text, a link's site and address, a file's picture and name, an image.</summary>
internal sealed partial class ClipCard
{
    private static FrameworkElement Preview(ClipCardModel model, PanelLook look)
    {
        var content = model.Item.Content;
        var font = look.Font ?? FontFamily.XamlAutoFontFamily;
        switch (content.Kind)
        {
            case ClipKind.Text:
                return new TextBlock
                {
                    Text = content.Text,
                    FontSize = 11,
                    FontFamily = font,
                    Foreground = look.Foreground,
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(8),
                    VerticalAlignment = VerticalAlignment.Top,
                };
            case ClipKind.Link:
            {
                var stack = new StackPanel { Spacing = 3, Margin = new Thickness(8), VerticalAlignment = VerticalAlignment.Top };
                stack.Children.Add(new TextBlock
                {
                    Text = content.LinkHost ?? content.Text,
                    FontSize = 12,
                    FontWeight = FontWeights.SemiBold,
                    FontFamily = font,
                    Foreground = look.Foreground,
                    TextWrapping = TextWrapping.Wrap,
                    MaxLines = 2,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                });
                stack.Children.Add(new TextBlock
                {
                    Text = content.Text,
                    FontSize = 10,
                    FontFamily = font,
                    Foreground = new SolidColorBrush(WidgetParts.Blue),
                    TextWrapping = TextWrapping.Wrap,
                    MaxLines = 3,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                });
                return stack;
            }
            case ClipKind.Files:
                return Files(content.Paths, look);
            default:
                return Picture(model, look);
        }
    }

    /// <summary>The first file's picture and name, and how many more.</summary>
    private static StackPanel Files(IReadOnlyList<string> paths, PanelLook look)
    {
        var stack = new StackPanel { Spacing = 4, Margin = new Thickness(8), VerticalAlignment = VerticalAlignment.Top };
        var first = paths[0];
        var picture = new Grid { Width = 34, Height = 34, HorizontalAlignment = HorizontalAlignment.Left };
        var icon = new Image { Stretch = Stretch.Uniform, Source = FileIcons.Cached(first) };
        picture.Children.Add(icon);
        if (icon.Source is null)
        {
            var fallback = WidgetParts.Icon("", 22, look.Secondary);
            picture.Children.Add(fallback);
            _ = Load();

            async Task Load()
            {
                if (await FileIcons.LoadAsync(first) is { } loaded)
                {
                    icon.Source = loaded;
                    picture.Children.Remove(fallback);
                }
            }
        }
        AutomationProperties.SetAccessibilityView(picture, Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw);
        stack.Children.Add(picture);
        stack.Children.Add(new TextBlock
        {
            Text = TrayList.DisplayName(first),
            FontSize = 11,
            FontWeight = FontWeights.Medium,
            FontFamily = look.Font ?? FontFamily.XamlAutoFontFamily,
            Foreground = look.Foreground,
            TextWrapping = TextWrapping.Wrap,
            MaxLines = 2,
            TextTrimming = TextTrimming.CharacterEllipsis,
        });
        if (paths.Count > 1)
        {
            stack.Children.Add(new TextBlock
            {
                Text = "+" + (paths.Count - 1).ToString(System.Globalization.CultureInfo.CurrentCulture),
                FontSize = 10,
                Foreground = look.Secondary,
            });
        }
        return stack;
    }

    /// <summary>The image filling the card, with its size in a corner.</summary>
    private static Grid Picture(ClipCardModel model, PanelLook look)
    {
        var grid = new Grid();
        if (model.Thumbnail is { } thumbnail)
        {
            grid.Children.Add(new Image { Source = thumbnail, Stretch = Stretch.UniformToFill });
        }
        else
        {
            var icon = WidgetParts.Icon(KindGlyph(model.Item.Content.Kind), 20, look.Secondary);
            icon.HorizontalAlignment = HorizontalAlignment.Center;
            icon.VerticalAlignment = VerticalAlignment.Center;
            grid.Children.Add(icon);
        }
        if (model.Item.PixelSize is { } size)
        {
            grid.Children.Add(new Border
            {
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(5, 2, 5, 2),
                Margin = new Thickness(6),
                Background = new SolidColorBrush(Color.FromArgb(140, 0, 0, 0)),
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Bottom,
                Child = new TextBlock
                {
                    Text = $"{size.Width}×{size.Height}",
                    FontSize = 9,
                    FontWeight = FontWeights.Medium,
                    Foreground = new SolidColorBrush(Microsoft.UI.Colors.White),
                },
            });
        }
        return grid;
    }

    /// <summary>The green check of the item just copied.</summary>
    private static Grid CopiedMark()
    {
        var mark = new Grid { Margin = new Thickness(6), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom };
        SetRow(mark, 1);
        mark.Children.Add(WidgetParts.Icon("", 15, new SolidColorBrush(WidgetParts.Green)));
        var check = WidgetParts.Icon("", 8, new SolidColorBrush(Microsoft.UI.Colors.White));
        check.HorizontalAlignment = HorizontalAlignment.Center;
        check.VerticalAlignment = VerticalAlignment.Center;
        mark.Children.Add(check);
        AutomationProperties.SetAccessibilityView(mark, Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw);
        return mark;
    }
}
