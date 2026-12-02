using Cumba.Core.Widgets;

namespace Cumba.Core.Layout;

/// <summary>
/// The Mac's rule for the open panel's width and a tab's room. The panel is as wide as the
/// open tab's widgets, each size unit as wide as in a panel of the chosen width; past six
/// units it grows, up to the screen less a margin on each side, so a tab holds as many units
/// as fit on the screen, never fewer than six.
/// </summary>
public static class PanelWidths
{
    /// <summary>The open panel's side padding (both sides), and the gap between widgets.</summary>
    public const double Padding = 56;
    public const double Spacing = 10;

    /// <summary>Room kept free on each side of the screen when the panel grows past its own width.</summary>
    public const double ScreenMargin = 40;

    public const double MinimumWidth = 360;

    /// <summary>Width of one size unit in a panel this wide.</summary>
    public static double UnitWidth(double panelWidth) =>
        (panelWidth - Padding - Spacing * (WidgetCatalog.UnitsPerTab - 1)) / WidgetCatalog.UnitsPerTab;

    /// <summary>Size units a tab holds on a screen this wide (in DIPs); at least six.</summary>
    public static int Capacity(double panelWidth, double screenWidth)
    {
        var room = screenWidth - ScreenMargin * 2 - Padding + Spacing;
        var fit = (int)Math.Floor(room / (UnitWidth(panelWidth) + Spacing) + 1e-9);
        return Math.Max(WidgetCatalog.UnitsPerTab, fit);
    }

    /// <summary>The widest the panel may grow on a screen this wide.</summary>
    public static double MaximumWidth(double screenWidth) => screenWidth - ScreenMargin * 2;

    /// <summary>
    /// The open panel's width for a tab with widgets this many units wide: as wide as they
    /// are, a lone widget at least four units for its detailed view (an empty tab too), never
    /// narrower than 360 and never past the screen's room (or the chosen width, if larger).
    /// </summary>
    public static double ForTab(IReadOnlyList<int> units, double baseWidth, double maxWidth)
    {
        var used = units.Sum();
        var shown = units.Count > 1 ? used : Math.Max(used, 4);
        var width = Padding + UnitWidth(baseWidth) * shown + Spacing * Math.Max(units.Count - 1, shown - 1);
        return Math.Min(Math.Max(width, MinimumWidth), Math.Max(baseWidth, maxWidth));
    }

    /// <summary>The widths, in units, of a tab's widgets this version knows.</summary>
    public static IReadOnlyList<int> Units(PanelTab tab) =>
        tab.Widgets.Where(k => WidgetCatalog.Find(k) is not null).Select(WidgetCatalog.UnitsOf).ToList();
}
