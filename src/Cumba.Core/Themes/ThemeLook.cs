namespace Cumba.Core.Themes;

/// <summary>
/// What a theme draws, worked out from its fields: the panel fill, its edge and the scenery's
/// ink. The rules are the Mac app's (NotchRootView, PanelStyle, PanelScenery); only the two
/// glass materials differ, drawn as a flat see-through fill on Windows for now.
/// </summary>
public static class ThemeLook
{
    /// <summary>Opacity of the see-through fill that stands in for glass.</summary>
    public const double GlassFillOpacity = 0.82;

    /// <summary>Top and bottom of the panel fill; the same color twice without a gradient.</summary>
    /// <param name="reduceTransparency">Windows "Transparency effects" are off.</param>
    public static (HexColor Top, HexColor Bottom) Fill(Theme theme, bool reduceTransparency)
    {
        switch (theme.Material)
        {
            case ThemeMaterial.Solid:
                return (theme.Background, theme.Gradient ?? theme.Background);
            case ThemeMaterial.Glass:
            {
                // The Mac's Reduce Transparency fill, see-through unless transparency is off.
                var gray = new HexColor(0x1C, 0x1C, 0x1C);
                var color = reduceTransparency ? gray : gray.WithAlpha(GlassFillOpacity);
                return (color, color);
            }
            default:
            {
                var tinted = theme.Tint.Mix(HexColor.Black, 0.75);
                var color = reduceTransparency ? tinted : tinted.WithAlpha(GlassFillOpacity);
                return (color, color);
            }
        }
    }

    /// <summary>The system colors the Mac uses on the always-dark notch (its dark-mode variants).</summary>
    public static readonly HexColor SystemBlue = new(0x0A, 0x84, 0xFF);
    public static readonly HexColor SystemGreen = new(0x30, 0xD1, 0x58);
    public static readonly HexColor SystemOrange = new(0xFF, 0x9F, 0x0A);
    public static readonly HexColor SystemPink = new(0xFF, 0x37, 0x5F);
    public static readonly HexColor SystemPurple = new(0xBF, 0x5A, 0xF2);
    public static readonly HexColor SystemRed = new(0xFF, 0x45, 0x3A);

    /// <summary>
    /// The volume and brightness levels' colors, from one end to the other: the chosen color,
    /// or the theme's own (its neon edge fading into the accent, or just the accent).
    /// </summary>
    public static IReadOnlyList<HexColor> IndicatorColors(Theme theme) => theme.IndicatorColor switch
    {
        IndicatorColor.Theme => theme.Glow is { } glow ? [glow, theme.Accent] : [theme.Accent],
        IndicatorColor.Blue => [SystemBlue],
        IndicatorColor.Green => [SystemGreen],
        IndicatorColor.Orange => [SystemOrange],
        IndicatorColor.Pink => [SystemPink],
        IndicatorColor.Purple => [SystemPurple],
        _ => [HexColor.White],
    };

    /// <summary>
    /// Colors of the neon edge, from one side to the other; null draws the faint hairline
    /// instead.
    /// </summary>
    public static (HexColor Leading, HexColor Trailing)? NeonEdge(Theme theme) =>
        theme.Glow is { } glow ? (glow, theme.Accent) : null;

    /// <summary>
    /// Top and bottom of the hairline that gives the dark panel an edge against dark
    /// wallpapers; it fades out towards the top so it never draws along the screen edge.
    /// High contrast turns it into a clear outline.
    /// </summary>
    public static (HexColor Top, HexColor Bottom) Hairline(bool highContrast) => highContrast
        ? (HexColor.White.WithAlpha(0.35), HexColor.White.WithAlpha(0.45))
        : (HexColor.White.WithAlpha(0.03), HexColor.White.WithAlpha(0.12));

    /// <summary>
    /// Ink of the scenery: against a lighter bottom it's the top color, like trees against a
    /// sunset; on a flat or glass fill it's a faint shape in the text color. Null when the theme
    /// has none or high contrast is on.
    /// </summary>
    public static (HexColor Color, double Opacity)? SceneryInk(Theme theme, bool highContrast)
    {
        if (theme.Scenery is null || highContrast)
        {
            return null;
        }
        if (theme.Material == ThemeMaterial.Solid && theme.Gradient is { } bottom && bottom.Contrast(theme.Background) > 1.25)
        {
            return (theme.Background, 0.7);
        }
        return (theme.Foreground, 0.08);
    }

    /// <summary>Opening uses the theme's spring; closing is critically damped and a bit faster.</summary>
    public static ThemeSpring SpringFor(Theme theme, bool opening) => opening
        ? theme.Spring
        : new ThemeSpring(theme.Spring.Response * 0.85, 1);

    /// <summary>
    /// Whether text on the accent color reads better in black: white on it has less than 3:1
    /// contrast. The three blue themes keep white on purpose (the system look, 3.7:1).
    /// </summary>
    public static bool AccentNeedsDarkInk(HexColor accent) => HexColor.White.Contrast(accent) < 3;
}
