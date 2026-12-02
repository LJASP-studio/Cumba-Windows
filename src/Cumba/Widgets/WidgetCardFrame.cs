using Cumba.NotchPanel;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace Cumba.Widgets;

/// <summary>
/// The Mac's WidgetCard with the Cards style: a faint rounded card behind the widget, with an
/// optional color glowing from its top left that fades over 0.6 seconds when it changes.
/// </summary>
internal sealed partial class WidgetCardFrame : Grid
{
    private const double Radius = 14;
    private static readonly TimeSpan Fade = TimeSpan.FromSeconds(0.6);

    private readonly PanelWidget widget;
    private readonly bool animates;
    // Two glow layers, so a new color fades in while the old one fades out.
    private readonly Border[] glows = new Border[2];
    private int front;
    private Color? tint;

    public WidgetCardFrame(PanelWidget widget, bool animates)
    {
        this.widget = widget;
        this.animates = animates;
        CornerRadius = new CornerRadius(Radius);
        Background = PanelLook.White(0.07);
        for (var i = 0; i < glows.Length; i++)
        {
            glows[i] = new Border { CornerRadius = new CornerRadius(Radius), Opacity = 0, IsHitTestVisible = false };
            if (animates)
            {
                glows[i].OpacityTransition = new ScalarTransition { Duration = Fade };
            }
            Children.Add(glows[i]);
        }
        Children.Add(new Border
        {
            CornerRadius = new CornerRadius(Radius),
            BorderBrush = PanelLook.White(0.06),
            BorderThickness = new Thickness(1),
            IsHitTestVisible = false,
        });
        Children.Add(widget);
        widget.CardTintChanged += ShowTint;
        ShowTint();
    }

    /// <summary>Lets go of the widget, which moves to a new page.</summary>
    public void Release()
    {
        widget.CardTintChanged -= ShowTint;
        Children.Remove(widget);
    }

    private void ShowTint()
    {
        var next = widget.CardTint;
        if (next == tint)
        {
            return;
        }
        tint = next;
        glows[front].Opacity = 0;
        if (next is not { } color)
        {
            return;
        }
        front = 1 - front;
        glows[front].Background = new RadialGradientBrush
        {
            MappingMode = BrushMappingMode.Absolute,
            Center = new Windows.Foundation.Point(0, 0),
            GradientOrigin = new Windows.Foundation.Point(0, 0),
            RadiusX = 220,
            RadiusY = 220,
            GradientStops =
            {
                new GradientStop { Color = Color.FromArgb(115, color.R, color.G, color.B), Offset = 0 },
                new GradientStop { Color = Color.FromArgb(0, color.R, color.G, color.B), Offset = 1 },
            },
        };
        glows[front].Opacity = 1;
    }
}
