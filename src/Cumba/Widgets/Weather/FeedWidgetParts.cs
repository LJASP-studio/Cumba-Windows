using Cumba.NotchPanel;
using Cumba.Shell;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Color = Windows.UI.Color;

namespace Cumba.Widgets;

/// <summary>Small pieces the Weather, Calendar and Lyrics widgets share.</summary>
internal static class FeedWidgetParts
{
    /// <summary>The Mac's WidgetHeader: the widget's symbol and name in its color, caption semibold.</summary>
    public static StackPanel Header(PanelLook look, string glyph, string title, Color color)
    {
        var brush = new SolidColorBrush(color);
        var header = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 5 };
        header.Children.Add(new FontIcon
        {
            FontFamily = new FontFamily(SymbolMap.FontFamily),
            Glyph = glyph,
            FontSize = look.Size(PanelLook.Caption),
            Foreground = brush,
            VerticalAlignment = VerticalAlignment.Center,
        });
        header.Children.Add(Label(look, title, PanelLook.Caption, brush, FontWeights.SemiBold));
        return header;
    }

    /// <summary>
    /// A small button with a text label: <paramref name="prominent"/> has the faint fill of
    /// the Mac's small bordered buttons, otherwise it's plain secondary text.
    /// </summary>
    public static PanelButton TextButton(PanelLook look, string label, bool prominent, Action click)
    {
        var text = Label(look, label, prominent ? PanelLook.Caption : 9, prominent ? look.Foreground : look.Secondary,
            prominent ? FontWeights.Medium : FontWeights.Normal);
        text.Margin = prominent ? new Thickness(10, 3, 10, 3) : new Thickness(4, 1, 4, 1);
        var button = new PanelButton(text, size: prominent ? 22 : 16)
        {
            Label = label,
            IsSelected = prominent,
            HorizontalAlignment = HorizontalAlignment.Left,
        };
        button.Click += click;
        return button;
    }

    public static TextBlock Label(PanelLook look, string text, double points, Brush brush, Windows.UI.Text.FontWeight weight) => new()
    {
        Text = text,
        FontSize = look.Size(points),
        FontFamily = look.Font ?? FontFamily.XamlAutoFontFamily,
        Foreground = brush,
        FontWeight = weight,
        TextTrimming = TextTrimming.CharacterEllipsis,
        TextWrapping = TextWrapping.NoWrap,
        MaxLines = 1,
        VerticalAlignment = VerticalAlignment.Center,
    };

    /// <summary>A short note that may take two or three lines.</summary>
    public static TextBlock Note(PanelLook look, string text, double points = PanelLook.Caption)
    {
        var note = Label(look, text, points, look.Secondary, FontWeights.Normal);
        note.TextWrapping = TextWrapping.WrapWholeWords;
        note.MaxLines = 3;
        return note;
    }

    /// <summary>The Mac's small spinner while something loads.</summary>
    public static ProgressRing Spinner(PanelLook look) => new()
    {
        IsActive = true,
        Width = 14,
        Height = 14,
        Foreground = look.Secondary,
        HorizontalAlignment = HorizontalAlignment.Left,
    };

    /// <summary>Opens a link or a Settings page with Windows' default handler.</summary>
    public static async void Open(Uri uri)
    {
        try
        {
            await Windows.System.Launcher.LaunchUriAsync(uri);
        }
        catch (Exception e)
        {
            Log.Write($"opening a {uri.Scheme} link failed: {e.GetType().Name}");
        }
    }
}
