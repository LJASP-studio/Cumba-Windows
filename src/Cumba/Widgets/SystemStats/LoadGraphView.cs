using Cumba.Core.SystemStats;
using Cumba.NotchPanel;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Point = Windows.Foundation.Point;

namespace Cumba.Widgets;

/// <summary>
/// The Mac's load graph: a line in the accent color over a faint fill of it, newest on the
/// right. Drawn again only when a reading comes in (once a second while the panel is open)
/// or its size changes.
/// </summary>
internal sealed class LoadGraphView : Grid
{
    private readonly Polygon area = new() { Opacity = 0.25 };
    private readonly Polyline line = new() { StrokeThickness = 1.5, StrokeLineJoin = PenLineJoin.Round };
    private IReadOnlyList<double> values = [];
    private int capacity = SystemLoad.HistoryLength;

    public LoadGraphView()
    {
        Children.Add(area);
        Children.Add(line);
        SizeChanged += (_, _) => Draw();
        AutomationProperties.SetAccessibilityView(this, AccessibilityView.Raw);
    }

    public void Apply(PanelLook look)
    {
        area.Fill = look.Accent;
        line.Stroke = look.Accent;
    }

    public void Set(IReadOnlyList<double> newValues, int newCapacity)
    {
        values = newValues;
        capacity = newCapacity;
        Draw();
    }

    private void Draw()
    {
        var width = ActualWidth;
        var height = ActualHeight;
        if (width <= 0 || height <= 0)
        {
            return;
        }
        var points = LoadGraph.Line(values, capacity, width, height);
        line.Points = Collection(points);
        area.Points = Collection(LoadGraph.Area(points, height));
    }

    private static PointCollection Collection(IReadOnlyList<(double X, double Y)> points)
    {
        var collection = new PointCollection();
        foreach (var (x, y) in points)
        {
            collection.Add(new Point(x, y));
        }
        return collection;
    }
}
