using System.Runtime.InteropServices;
using Cumba.Core.Layout;
using Cumba.Core.Notch;
using Cumba.Interop;
using Microsoft.UI.Xaml;

namespace Cumba.Notch;

/// <summary>
/// The open panel's width, as on the Mac: as wide as the open tab's widgets (PanelWidths),
/// the chosen panel width while the gallery, the editor or a request shows, and never
/// narrower than when one of those opened until the panel closes or another tab opens.
/// The window fits the widest tab, so switching tabs only springs the shape.
/// </summary>
internal sealed partial class NotchWindow
{
    private List<double> tabWidths = [];
    private double? heldWidth;
    private string? heldTab;
    /// <summary>The panel is picking its opening tab; the opening spring moves the shape.</summary>
    private bool opening;

    private NotchGeometry Geometry()
    {
        var settings = model.Settings;
        var baseWidth = settings.PanelSize.Normalized().Width;
        var (screenWidth, screenHeight) = ScreenSize();
        var maxWidth = PanelWidths.MaximumWidth(screenWidth);
        model.TabCapacity = PanelWidths.Capacity(baseWidth, screenWidth);
        tabWidths = model.Layout.Tabs.Select(t => PanelWidths.ForTab(PanelWidths.Units(t), baseWidth, maxWidth)).ToList();
        var index = tabs.Index;
        var open = panel is { ShowsTab: false } || index >= tabWidths.Count ? baseWidth : tabWidths[index];
        open = Math.Max(open, heldWidth ?? 0);
        var largest = tabWidths.Append(baseWidth).Append(open).Max();

        // As on the Mac, a widget that needs more room makes the panel taller, up to 60% of the screen.
        var plain = new NotchGeometry(settings.PanelSize, settings.TabBarStyle, model.Layout.Tabs.Count, open, largest);
        double Height(double? needed) => PanelHeights.ForTab(plain.BaseOpenHeight, plain.ContentChrome, needed, screenHeight);
        var heights = tabWidths.Select((width, i) =>
            Height(panel?.PreferredContentHeight(i, Math.Max(1, (i == index ? open : width) - PanelWidths.Padding)))).ToList();
        var openHeight = panel switch
        {
            { ShowsBanner: true } => Height(panel.BannerHeight(Math.Max(1, open - PanelWidths.Padding))),
            { ShowsTab: false } => plain.BaseOpenHeight,
            _ when index < heights.Count => heights[index],
            _ => plain.BaseOpenHeight,
        };
        var tallest = heights.Append(openHeight).Append(plain.BaseOpenHeight).Max();
        return new NotchGeometry(settings.PanelSize, settings.TabBarStyle, model.Layout.Tabs.Count, open, largest, openHeight, tallest)
        {
            ShowsNotification = noticeShown is not null,
        };
    }

    /// <summary>Each tab's page width; the open tab's follows the panel's width now.</summary>
    private List<double> PageWidths() =>
        tabWidths.Select((width, i) => Math.Max(1, (i == tabs.Index ? geometry.OpenWidth : width) - PanelWidths.Padding)).ToList();

    /// <summary>The notch's display's size in DIPs.</summary>
    private (double Width, double Height) ScreenSize()
    {
        var info = new Native.MONITORINFO { cbSize = Marshal.SizeOf<Native.MONITORINFO>() };
        Native.GetMonitorInfo(screen, ref info);
        Native.GetDpiForMonitor(screen, Native.MDT_EFFECTIVE_DPI, out var dpi, out _);
        var scale = Math.Max(dpi, 96u) / 96.0;
        return (info.rcMonitor.Width / scale, info.rcMonitor.Height / scale);
    }

    /// <summary>
    /// Another tab, mode or request: the panel takes its new width, springing the open shape;
    /// a new widest width sizes the window again.
    /// </summary>
    private void Resize(bool animate)
    {
        HoldWidth();
        var next = Geometry();
        if (next.CanvasSize != geometry.CanvasSize)
        {
            Relayout(animate);
            return;
        }
        var resized = next.OpenSize != geometry.OpenSize;
        geometry = next;
        var open = geometry.ShapeRect(NotchState.Expanded);
        motion.SetCanvas((float)geometry.CanvasSize.Width, (float)geometry.CanvasSize.Height, (float)open.X, (float)open.Height);
        panel.Margin = new Thickness(open.X, 0, 0, 0);
        panel.Resize(geometry, PageWidths(), animate);
        // A closing or opening panel keeps its own spring.
        if (resized && shown.IsOpen() && !opening)
        {
            // The laid-out panel takes its new size at once; its content rides the shape's spring.
            // With animation effects off the shape does too, as on the Mac: a short ease here
            // carried the content sideways with the shape's edge, which read as a slide.
            motion.FollowResize(true);
            MoveShape(ResizeSpring, jump: !animate || !model.Look.AnimationsEnabled);
        }
    }

    /// <summary>The Mac's held width: the tab's width when the gallery, editor or a request opened.</summary>
    private void HoldWidth()
    {
        if (!shown.IsOpen() || tabs.SelectedId != heldTab)
        {
            heldWidth = null;
        }
        if (heldWidth is null && shown.IsOpen() && !panel.ShowsTab)
        {
            heldWidth = geometry.OpenWidth;
            heldTab = tabs.SelectedId;
        }
    }
}
