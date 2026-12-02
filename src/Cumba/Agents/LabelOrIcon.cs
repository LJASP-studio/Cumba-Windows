using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Windows.Foundation;

namespace Cumba.Agents;

/// <summary>
/// An icon and its label side by side, or only the icon when both don't fit, like the Mac's
/// ViewThatFits in the narrow AI Agents widget ("Progress" next to "+1"). The label is never
/// cut off; the icon keeps its name for screen readers.
/// </summary>
internal sealed class LabelOrIcon : Panel
{
    private readonly FrameworkElement icon;
    private readonly TextBlock label;
    private readonly double spacing;
    private bool fits = true;

    public LabelOrIcon(FrameworkElement icon, TextBlock label, double spacing)
    {
        this.icon = icon;
        this.label = label;
        this.spacing = spacing;
        label.TextWrapping = TextWrapping.NoWrap;
        Children.Add(icon);
        Children.Add(label);
        AutomationProperties.SetName(this, label.Text);
    }

    protected override Size MeasureOverride(Size available)
    {
        var endless = new Size(double.PositiveInfinity, available.Height);
        icon.Measure(endless);
        label.Measure(endless);
        var full = icon.DesiredSize.Width + spacing + label.DesiredSize.Width;
        fits = full <= available.Width;
        var height = Math.Max(icon.DesiredSize.Height, fits ? label.DesiredSize.Height : 0);
        return new Size(fits ? full : icon.DesiredSize.Width, height);
    }

    protected override Size ArrangeOverride(Size final)
    {
        var iconSize = icon.DesiredSize;
        icon.Arrange(new Rect(0, (final.Height - iconSize.Height) / 2, iconSize.Width, iconSize.Height));
        var labelSize = label.DesiredSize;
        label.Opacity = fits ? 1 : 0;
        label.Arrange(fits
            ? new Rect(iconSize.Width + spacing, (final.Height - labelSize.Height) / 2, labelSize.Width, labelSize.Height)
            : new Rect(0, 0, 0, 0));
        return final;
    }
}
