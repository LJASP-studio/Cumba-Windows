using Cumba.Core.Agents;
using Cumba.Core.Themes;
using Cumba.Notch;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;

namespace Cumba.Agents;

/// <summary>
/// The icon of an agent's notification, as the Mac's: a rounded tile in the agent's color
/// with its mark in white, and the notice's badge on the lower right corner.
/// </summary>
internal static class AgentNoticeIcon
{
    public static Grid Build(AgentKind agent, AgentNotice notice, string label)
    {
        var color = agent.Color();
        var white = new HexColor(0xFF, 0xFF, 0xFF);
        var tile = new Border
        {
            CornerRadius = new CornerRadius(10),
            Background = new LinearGradientBrush
            {
                StartPoint = new Windows.Foundation.Point(0, 0),
                EndPoint = new Windows.Foundation.Point(0, 1),
                GradientStops =
                {
                    new GradientStop { Color = color.Mix(white, 0.1).ToColor(), Offset = 0 },
                    new GradientStop { Color = color.Mix(HexColor.Black, 0.2).ToColor(), Offset = 1 },
                },
            },
        };
        var glyph = new AgentGlyph(agent, 14, AgentUi.Brush(white))
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        var badge = new NoticeBadge();
        badge.Set(notice, 18, label);
        // The Mac's 2-point black ring sets the badge apart from the tile.
        var ring = new Ellipse { Width = 22, Height = 22, Fill = AgentUi.Brush(HexColor.Black) };
        var corner = new Grid
        {
            Width = 22,
            Height = 22,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(0, 0, -7, -7),
        };
        corner.Children.Add(ring);
        badge.HorizontalAlignment = HorizontalAlignment.Center;
        badge.VerticalAlignment = VerticalAlignment.Center;
        corner.Children.Add(badge);
        var icon = new Grid { Width = 40, Height = 40 };
        icon.Children.Add(tile);
        icon.Children.Add(glyph);
        icon.Children.Add(corner);
        AutomationProperties.SetAccessibilityView(icon, Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw);
        return icon;
    }
}
