using Cumba.Core.Themes;
using Cumba.Notch;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace Cumba.Live;

/// <summary>What the content beside the notch needs to know about the notch and the theme.</summary>
/// <param name="Height">Height of the closed notch, so the content can size itself to it.</param>
/// <param name="Indicator">The theme's indicator colors as a brush, left to right.</param>
/// <param name="Symbol">The same colors from the top left to the bottom right, as the Mac's symbols.</param>
/// <param name="IndicatorColors">The indicator colors themselves, for composition brushes.</param>
/// <param name="Foreground">The theme's text color.</param>
/// <param name="ReducesMotion">Windows' "Animation effects" is off: nothing moves on its own.</param>
internal sealed record PeekStyle(double Height, Brush Indicator, Brush Symbol, IReadOnlyList<Color> IndicatorColors, Brush Foreground, FontFamily? RoundedFont, bool ReducesMotion)
{
    public static PeekStyle For(Theme theme, double height, bool reducesMotion)
    {
        var colors = ThemeLook.IndicatorColors(theme).Select(c => c.ToColor()).ToList();
        Brush Paint(bool diagonal) => colors.Count == 1 ? new SolidColorBrush(colors[0]) : Gradient(colors, diagonal);
        return new PeekStyle(height, Paint(false), Paint(true), colors, new SolidColorBrush(theme.Foreground.ToColor()),
            NotchPanel.PanelLook.FontFor(ThemeFontDesign.Rounded), reducesMotion);
    }

    private static LinearGradientBrush Gradient(IReadOnlyList<Color> colors, bool diagonal)
    {
        var brush = new LinearGradientBrush { StartPoint = new(0, 0), EndPoint = diagonal ? new(1, 1) : new(1, 0) };
        for (var i = 0; i < colors.Count; i++)
        {
            brush.GradientStops.Add(new GradientStop { Color = colors[i], Offset = colors.Count == 1 ? 0 : (double)i / (colors.Count - 1) });
        }
        return brush;
    }
}

/// <summary>
/// One live activity's views: one for each side of the notch. The owner keeps it and updates
/// it in place; the notch lays it out for its height and theme.
/// </summary>
internal abstract class PeekContent
{
    public abstract FrameworkElement Leading { get; }
    public abstract FrameworkElement Trailing { get; }

    /// <summary>Sizes the views to the notch and paints them in the theme; called when either changes.</summary>
    public abstract void Apply(PeekStyle style);

    /// <summary>The views went on or off screen; animations run only while shown.</summary>
    public virtual void SetShown(bool shown)
    {
    }
}
