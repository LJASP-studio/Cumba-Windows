namespace Cumba.Core.Themes;

/// <summary>
/// How large the panel and its text are. The same for every theme, so switching themes
/// keeps it. Same fields and ranges as the Mac app's <c>PanelSize</c>.
/// </summary>
public sealed record PanelSize
{
    public double Width { get; init; } = 640;
    public double Height { get; init; } = 190;
    /// <summary>Width added on each side of the notch while it shows an activity.</summary>
    public double IndicatorWidth { get; init; } = 70;
    /// <summary>Size of text in the panel, as a factor of the base text sizes.</summary>
    public double TextScale { get; init; } = 1.2;
    /// <summary>How far the closed notch reaches past the drawn notch on each side.</summary>
    public double ClosedWidth { get; init; } = 8;
    /// <summary>How far the closed notch reaches below the drawn notch.</summary>
    public double ClosedHeight { get; init; } = 5;

    public static readonly (double Min, double Max) WidthRange = (360, 1000);
    public static readonly (double Min, double Max) HeightRange = (120, 480);
    public static readonly (double Min, double Max) IndicatorWidthRange = (0, 200);
    public static readonly (double Min, double Max) TextScaleRange = (0.9, 1.6);
    public static readonly (double Min, double Max) ClosedWidthRange = (0, 30);
    public static readonly (double Min, double Max) ClosedHeightRange = (0, 20);

    /// <summary>Keeps values in ranges the panel can draw.</summary>
    public PanelSize Normalized() => new()
    {
        Width = Clamp(Width, WidthRange),
        Height = Clamp(Height, HeightRange),
        IndicatorWidth = Clamp(IndicatorWidth, IndicatorWidthRange),
        TextScale = Clamp(TextScale, TextScaleRange),
        ClosedWidth = Clamp(ClosedWidth, ClosedWidthRange),
        ClosedHeight = Clamp(ClosedHeight, ClosedHeightRange),
    };

    internal static double Clamp(double value, (double Min, double Max) range) =>
        double.IsFinite(value) ? Math.Clamp(value, range.Min, range.Max) : range.Min;
}
