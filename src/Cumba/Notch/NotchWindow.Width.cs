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
        var screen = ScreenWidth();
        var maxWidth = PanelWidths.MaximumWidth(screen);
        model.TabCapacity = PanelWidths.Capacity(baseWidth, screen);
        tabWidths = model.Layout.Tabs.Select(t => PanelWidths.ForTab(PanelWidths.Units(t), baseWidth, maxWidth)).ToList();
        var index = tabs.Index;
        var open = panel is { ShowsTab: false } || index >= tabWidths.Count ? baseWidth : tabWidths[index];
        open = Math.Max(open, heldWidth ?? 0);
        var largest = tabWidths.Append(baseWidth).Append(open).Max();
        return new NotchGeometry(settings.PanelSize, settings.TabBarStyle, model.Layout.Tabs.Count, open, largest);
    }

    /// <summary>Each tab's page width; the open tab's follows the panel's width now.</summary>
    private List<double> PageWidths() =>
        tabWidths.Select((width, i) => Math.Max(1, (i == tabs.Index ? geometry.OpenWidth : width) - PanelWidths.Padding)).ToList();

    /// <summary>The primary screen's width in DIPs, where the notch sits.</summary>
    private static double ScreenWidth()
    {
        var primary = Native.MonitorFromPoint(default, Native.MONITOR_DEFAULTTOPRIMARY);
        var info = new Native.MONITORINFO { cbSize = Marshal.SizeOf<Native.MONITORINFO>() };
        Native.GetMonitorInfo(primary, ref info);
        Native.GetDpiForMonitor(primary, Native.MDT_EFFECTIVE_DPI, out var dpi, out _);
        return info.rcMonitor.Width / (Math.Max(dpi, 96u) / 96.0);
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
        motion.SetCanvas((float)geometry.CanvasSize.Width, (float)geometry.CanvasSize.Height, (float)open.X);
        panel.Margin = new Thickness(open.X, 0, 0, 0);
        panel.Resize(geometry, PageWidths(), animate);
        // A closing or opening panel keeps its own spring.
        if (resized && shown.IsOpen() && !opening)
        {
            MoveShape(ResizeSpring, jump: !animate);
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
