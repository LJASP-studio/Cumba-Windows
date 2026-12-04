using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Foundation;

namespace Cumba.NotchPanel;

/// <summary>
/// Holds the tab pages on top of one another, each at its full width, without XAML's layout
/// clip, which would cut a page at the pager's new width while the shape is still moving
/// there. The pager's composition clip (PanelView.Follow) decides what shows instead.
/// </summary>
internal sealed class PageTrack : Panel
{
    protected override Size MeasureOverride(Size availableSize)
    {
        var height = 0.0;
        foreach (var child in Children)
        {
            child.Measure(new Size(double.PositiveInfinity, availableSize.Height));
            height = Math.Max(height, child.DesiredSize.Height);
        }
        var width = double.IsInfinity(availableSize.Width) ? 0 : availableSize.Width;
        return new Size(width, double.IsInfinity(availableSize.Height) ? height : availableSize.Height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        foreach (var child in Children)
        {
            child.Arrange(new Rect(0, 0, child.DesiredSize.Width, finalSize.Height));
        }
        return finalSize;
    }
}
