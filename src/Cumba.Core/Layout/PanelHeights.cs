namespace Cumba.Core.Layout;

/// <summary>
/// The Mac's rule for the open panel's height: the panel size's height, or taller when a
/// widget in the open tab needs it (a waiting request, a long session list, a to-do list),
/// up to 60% of the screen; past that the widget scrolls.
/// </summary>
public static class PanelHeights
{
    /// <summary>The share of the screen's height the panel may grow to.</summary>
    public const double ScreenShare = 0.6;

    /// <param name="baseHeight">The open panel's height for the panel size.</param>
    /// <param name="chrome">The panel's height around its widgets (NotchGeometry.ContentChrome).</param>
    /// <param name="needed">The tallest widget's own height, padding included; null when none asks.</param>
    public static double ForTab(double baseHeight, double chrome, double? needed, double screenHeight)
    {
        if (needed is not { } height || height <= 0 || double.IsNaN(height) || double.IsInfinity(height))
        {
            return baseHeight;
        }
        var cap = Math.Max(baseHeight, screenHeight * ScreenShare);
        return Math.Min(Math.Max(baseHeight, Math.Ceiling(chrome + height)), cap);
    }
}
