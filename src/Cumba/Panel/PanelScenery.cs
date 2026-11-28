using Cumba.Core.Notch;
using Cumba.Core.Themes;
using Cumba.Notch;
using Cumba.Shell;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Markup;
using Microsoft.UI.Xaml.Media;

namespace Cumba.NotchPanel;

/// <summary>
/// A theme's faint palm silhouettes in the bottom corners of the open panel, in the Mac's
/// ink: the top color against a lighter bottom, else a faint shape in the text color.
/// </summary>
internal static class PanelScenery
{
    public static void Fill(Grid layer, AppModel model, NotchGeometry geometry)
    {
        layer.Children.Clear();
        var theme = model.Theme;
        if (theme.Scenery != Scenery.Palms || ThemeLook.SceneryInk(theme, model.Look.HighContrast) is not { } ink
            || model.Palms.Leading.Length == 0)
        {
            return;
        }
        // The ink's opacity goes into the brush: the layer's own opacity is animated on open.
        var brush = new SolidColorBrush(ink.Color.ToColor(ink.Opacity));
        layer.Width = geometry.OpenSize.Width;
        layer.Height = geometry.OpenSize.Height;
        layer.Children.Add(Silhouette(model.Palms, model.Palms.Leading, brush, HorizontalAlignment.Left));
        layer.Children.Add(Silhouette(model.Palms, model.Palms.Trailing, brush, HorizontalAlignment.Right));
    }

    private static Viewbox Silhouette(PalmShapes palms, string data, Brush brush, HorizontalAlignment alignment)
    {
        var path = new Microsoft.UI.Xaml.Shapes.Path
        {
            Data = (Geometry)XamlBindingHelper.ConvertValue(typeof(Geometry), data),
            Fill = brush,
        };
        var canvas = new Canvas { Width = palms.Width, Height = palms.Height };
        canvas.Children.Add(path);
        return new Viewbox
        {
            Stretch = Stretch.Uniform,
            HorizontalAlignment = alignment,
            VerticalAlignment = VerticalAlignment.Bottom,
            Child = canvas,
        };
    }
}
