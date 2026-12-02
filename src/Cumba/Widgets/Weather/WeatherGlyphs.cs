using System.Globalization;
using Cumba.Core.Themes;
using Cumba.Core.Weather;
using Cumba.Notch;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Markup;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.Foundation;
using Windows.UI;

namespace Cumba.Widgets;

/// <summary>
/// Cumba's own multicolor weather symbols on a 24-unit grid, colored as the Mac's multicolor
/// symbols are: a yellow sun, white clouds, moon and snow, blue rain. Where a cloud covers the
/// sun or the moon, a thin band in the sky's color keeps the two apart.
/// </summary>
internal static class WeatherGlyphs
{
    private static readonly Color Sun = Color.FromArgb(255, 0xFF, 0xD6, 0x0A);
    private static readonly Color Rain = Color.FromArgb(255, 0x5A, 0xC8, 0xFA);
    private static readonly Color Light = Microsoft.UI.Colors.White;

    /// <summary>One shape: filled, or stroked with round ends when Stroke is above 0.</summary>
    private readonly record struct Part(string Data, Color Color, double Stroke = 0);

    /// <summary>What's behind the cloud, the cloud, and what's in front of or below it.</summary>
    private sealed record Symbol(Part[] Behind, string? Cloud, Rect Gap, Part[] Over);

    /// <param name="size">The symbol's width and height.</param>
    /// <param name="sky">The card's color behind the symbol, for the band between a cloud and the sun or moon.</param>
    public static FrameworkElement Icon(WeatherCondition condition, double size, Color sky)
    {
        var symbol = For(condition);
        var canvas = new Canvas { Width = 24, Height = 24 };
        foreach (var part in symbol.Behind)
        {
            canvas.Children.Add(Draw(part));
        }
        if (symbol.Cloud is { } cloud)
        {
            if (symbol.Behind.Length > 0)
            {
                var gap = Draw(new Part(cloud, sky, 2.4));
                gap.Clip = new RectangleGeometry { Rect = symbol.Gap };
                canvas.Children.Add(gap);
            }
            canvas.Children.Add(Draw(new Part(cloud, Light)));
        }
        foreach (var part in symbol.Over)
        {
            canvas.Children.Add(Draw(part));
        }
        var box = new Viewbox { Width = size, Height = size, Child = canvas, Stretch = Stretch.Uniform };
        AutomationProperties.SetAccessibilityView(box, AccessibilityView.Raw);
        return box;
    }

    private static Microsoft.UI.Xaml.Shapes.Path Draw(Part part)
    {
        var path = new Microsoft.UI.Xaml.Shapes.Path
        {
            Data = (Geometry)XamlBindingHelper.ConvertValue(typeof(Geometry), part.Data),
        };
        var brush = new SolidColorBrush(part.Color);
        if (part.Stroke > 0)
        {
            path.Stroke = brush;
            path.StrokeThickness = part.Stroke;
            path.StrokeStartLineCap = path.StrokeEndLineCap = PenLineCap.Round;
            path.StrokeLineJoin = PenLineJoin.Round;
        }
        else
        {
            path.Fill = brush;
        }
        return path;
    }

    private static Symbol For(WeatherCondition condition)
    {
        Part[] none = [];
        var raised = Cloud(12, 9, 0.9);
        return condition.Kind switch
        {
            WeatherKind.Clear when condition.IsDay => new([], null, default,
                [new(Circle(12, 12, 4.6), Sun), new(Rays(12, 12, 7, 9.6), Sun, 2)]),
            WeatherKind.Clear => new([], null, default,
                [new(Crescent(11, 13, 7, -45), Light), new(Star(18.3, 4.8, 2) + Star(21, 10, 1.3), Light)]),
            WeatherKind.PartlyCloudy when condition.IsDay => new(
                [new(Circle(15.5, 8.5, 3.6), Sun), new(Rays(15.5, 8.5, 5.3, 7.2), Sun, 1.7)],
                Cloud(10.5, 14.8, 0.85), Around(15.5, 8.5, 8), none),
            WeatherKind.PartlyCloudy => new(
                [new(Crescent(15.5, 8.5, 5, 135), Light)],
                Cloud(10.5, 14.8, 0.85), Around(15.5, 8.5, 6), none),
            WeatherKind.Cloudy => new([], Cloud(12, 12.5, 1.05), default, none),
            WeatherKind.Fog => new([], raised, default,
                [new(Line(4.5, 17.5, 19.5, 17.5) + Line(7, 21, 17, 21), Light, 1.8)]),
            WeatherKind.Drizzle => new([], raised, default,
                [new(Circle(8, 17.6, 1) + Circle(12, 17.6, 1) + Circle(16, 17.6, 1) + Circle(10, 20.8, 1) + Circle(14, 20.8, 1), Rain)]),
            WeatherKind.Rain => new([], raised, default,
                [new(Line(8.6, 17, 7.4, 20.6) + Line(12.6, 17, 11.4, 20.6) + Line(16.6, 17, 15.4, 20.6), Rain, 1.8)]),
            WeatherKind.HeavyRain => new([], raised, default,
                [new(Line(7.2, 16.8, 5.6, 21.6) + Line(10.7, 16.8, 9.1, 21.6) + Line(14.2, 16.8, 12.6, 21.6) + Line(17.7, 16.8, 16.1, 21.6), Rain, 1.7)]),
            WeatherKind.Snow => new([], raised, default,
                [new(Flake(8, 18.4, 1.6) + Flake(12, 21, 1.6) + Flake(16, 18.4, 1.6), Light, 1.1)]),
            WeatherKind.Showers => new(
                [new(Circle(16.5, 6.5, 3), Sun), new(Rays(16.5, 6.5, 4.4, 5.9), Sun, 1.5)],
                Cloud(11, 10.5, 0.8), Around(16.5, 6.5, 6.7),
                [new(Line(8.6, 17.8, 7.6, 20.8) + Line(12.4, 17.8, 11.4, 20.8) + Line(16.2, 17.8, 15.2, 20.8), Rain, 1.7)]),
            WeatherKind.Thunderstorm => new([], raised, default,
                [
                    new("M13.4,16 L9.6,20.6 H12.3 L10.9,23.6 L15.6,18.4 H12.9 L14.7,16 Z", Sun),
                    new(Line(7.4, 16.8, 6.5, 19.8) + Line(18.4, 16.8, 17.5, 19.8), Rain, 1.7),
                ]),
            _ => new([], null, default,
                [
                    new("F1 M10.2,16 V4.8 A1.8,1.8 0 0 1 13.8,4.8 V16 Z " + Circle(12, 17.6, 3.6), Light),
                    new("F1 M11.2,17 V9 H12.8 V17 Z " + Circle(12, 17.6, 2.2), ThemeLook.SystemRed.ToColor()),
                ]),
        };
    }

    private static string F(double value) => value.ToString("0.###", CultureInfo.InvariantCulture);

    /// <summary>A closed circle, drawn clockwise like the other shapes so overlaps fill.</summary>
    private static string Circle(double cx, double cy, double r) =>
        $"M{F(cx - r)},{F(cy)} A{F(r)},{F(r)} 0 1 1 {F(cx + r)},{F(cy)} A{F(r)},{F(r)} 0 1 1 {F(cx - r)},{F(cy)} Z ";

    private static string Line(double x1, double y1, double x2, double y2) => $"M{F(x1)},{F(y1)} L{F(x2)},{F(y2)} ";

    private static Rect Around(double cx, double cy, double r) => new(cx - r, cy - r, 2 * r, 2 * r);

    /// <summary>A cloud of three bumps on a flat base, centered on (cx, cy), scaled by s.</summary>
    private static string Cloud(double cx, double cy, double s)
    {
        double X(double x) => cx + (x - 12) * s;
        double Y(double y) => cy + (y - 11.5) * s;
        return "F1 " + Circle(X(7.5), Y(14), 4 * s) + Circle(X(12.5), Y(10.5), 5.5 * s) + Circle(X(17), Y(14.5), 3.5 * s)
            + $"M{F(X(7.5))},{F(Y(14))} H{F(X(17))} V{F(Y(18))} H{F(X(7.5))} Z";
    }

    /// <summary>Eight rays around a sun, from r1 to r2.</summary>
    private static string Rays(double cx, double cy, double r1, double r2)
    {
        var rays = "";
        for (var i = 0; i < 8; i++)
        {
            var angle = i * Math.PI / 4;
            var (dx, dy) = (Math.Cos(angle), Math.Sin(angle));
            rays += Line(cx + dx * r1, cy + dy * r1, cx + dx * r2, cy + dy * r2);
        }
        return rays;
    }

    /// <summary>
    /// A crescent: the circle at (cx, cy) less a slightly smaller one set off toward the angle
    /// (degrees, screen coordinates). The lit side faces away from that angle.
    /// </summary>
    private static string Crescent(double cx, double cy, double r, double degrees)
    {
        var angle = degrees * Math.PI / 180;
        var (ux, uy) = (Math.Cos(angle), Math.Sin(angle));
        var d = r * 0.909;
        var rb = r * 0.857;
        var along = (d * d + r * r - rb * rb) / (2 * d);
        var h = Math.Sqrt(r * r - along * along);
        var (px, py) = (cx + along * ux, cy + along * uy);
        var (x1, y1) = (px - uy * h, py + ux * h);
        var (x2, y2) = (px + uy * h, py - ux * h);
        return $"M{F(x1)},{F(y1)} A{F(r)},{F(r)} 0 1 1 {F(x2)},{F(y2)} A{F(rb)},{F(rb)} 0 0 0 {F(x1)},{F(y1)} Z";
    }

    /// <summary>A four-pointed sparkle.</summary>
    private static string Star(double x, double y, double s) =>
        $"M{F(x)},{F(y - s)} Q{F(x)},{F(y)} {F(x + s)},{F(y)} Q{F(x)},{F(y)} {F(x)},{F(y + s)} Q{F(x)},{F(y)} {F(x - s)},{F(y)} Q{F(x)},{F(y)} {F(x)},{F(y - s)} Z ";

    /// <summary>A six-armed snowflake: three strokes through the center.</summary>
    private static string Flake(double x, double y, double s)
    {
        var flake = "";
        foreach (var degrees in new[] { 90.0, 30.0, 150.0 })
        {
            var angle = degrees * Math.PI / 180;
            var (dx, dy) = (Math.Cos(angle) * s, Math.Sin(angle) * s);
            flake += Line(x - dx, y - dy, x + dx, y + dy);
        }
        return flake;
    }
}
