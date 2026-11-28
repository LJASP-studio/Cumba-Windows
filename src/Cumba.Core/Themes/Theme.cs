namespace Cumba.Core.Themes;

public enum ThemeMaterial
{
    /// <summary>Liquid Glass on the Mac; a flat semi-transparent fill on Windows for now.</summary>
    Glass,
    /// <summary>A flat fill, optionally fading into <see cref="Theme.Gradient"/>.</summary>
    Solid,
    /// <summary>Glass tinted with <see cref="Theme.Tint"/>; flat semi-transparent on Windows for now.</summary>
    Tinted,
}

public enum ThemeFontDesign
{
    Default,
    Rounded,
    Monospaced,
    Serif,
}

/// <summary>Color of the volume and brightness levels beside the notch.</summary>
public enum IndicatorColor
{
    /// <summary>The theme's own: its accent, or its neon edge colors.</summary>
    Theme,
    White,
    Blue,
    Green,
    Orange,
    Pink,
    Purple,
}

/// <summary>Faint silhouettes along the bottom of the open panel.</summary>
public enum Scenery
{
    Palms,
}

public readonly record struct ThemeSpring(double Response, double Damping);

/// <summary>
/// Look of the notch panel, with the Mac app's fields and defaults (SPEC § 10). Its size is
/// <see cref="PanelSize"/>, the same for every theme.
/// </summary>
public sealed record Theme
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public ThemeMaterial Material { get; init; } = ThemeMaterial.Solid;
    public HexColor Tint { get; init; } = new(0x1E, 0x3A, 0x8A);
    public HexColor Background { get; init; } = new(0x00, 0x00, 0x00);
    /// <summary>With a solid material, the background fades into this color towards the bottom.</summary>
    public HexColor? Gradient { get; init; }
    public HexColor Foreground { get; init; } = new(0xFF, 0xFF, 0xFF);
    public HexColor Secondary { get; init; } = new(0x9C, 0xA3, 0xAF);
    public HexColor Accent { get; init; } = new(0x3B, 0x82, 0xF6);
    public double CornerRadius { get; init; } = 24;
    /// <summary>Saved as <c>animation</c>, like the Mac app.</summary>
    public ThemeSpring Spring { get; init; } = new(0.36, 1);
    public ThemeFontDesign FontDesign { get; init; } = ThemeFontDesign.Default;
    public bool Shadow { get; init; } = true;
    /// <summary>A neon line around the open panel that fades from this color into the accent.</summary>
    public HexColor? Glow { get; init; }
    public IndicatorColor IndicatorColor { get; init; } = IndicatorColor.White;
    public Scenery? Scenery { get; init; }

    public static readonly (double Min, double Max) CornerRadiusRange = (0, 60);
    public static readonly (double Min, double Max) ResponseRange = (0.1, 1.2);
    /// <summary>Below 0.7 the panel wobbles past the notch, which reads as cheap rather than lively.</summary>
    public static readonly (double Min, double Max) DampingRange = (0.7, 1.0);

    /// <summary>Keeps values in ranges the panel can draw.</summary>
    public Theme Normalized() => this with
    {
        CornerRadius = PanelSize.Clamp(CornerRadius, CornerRadiusRange),
        Spring = new ThemeSpring(PanelSize.Clamp(Spring.Response, ResponseRange), PanelSize.Clamp(Spring.Damping, DampingRange)),
    };

    /// <summary>The fill is see-through on Windows (the two glass materials).</summary>
    public bool IsTranslucent => Material is ThemeMaterial.Glass or ThemeMaterial.Tinted;
}
