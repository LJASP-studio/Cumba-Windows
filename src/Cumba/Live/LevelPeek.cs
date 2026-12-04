using System.Globalization;
using System.Numerics;
using Cumba.Core.Indicators;
using Cumba.Notch;
using Cumba.NotchPanel;
using Microsoft.UI.Composition;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Media;

namespace Cumba.Live;

/// <summary>
/// A volume or brightness change: its symbol on one side, a level bar on the other. As on
/// the Mac, the bar slides to a new level in 0.12 s and a new symbol replaces the old one
/// with a short scale and fade; with Windows' animation effects off both change at once.
/// </summary>
internal sealed class LevelPeek : PeekContent
{
    private const float BarHeight = 7;
    private static readonly TimeSpan Slide = TimeSpan.FromSeconds(0.12);

    private readonly CultureInfo culture;
    private readonly FontIcon icon = new() { FontFamily = new FontFamily(SymbolMap.FontFamily) };
    private readonly Grid bar = new() { Height = BarHeight, Margin = new Thickness(8, 0, 14, 0), VerticalAlignment = VerticalAlignment.Center };
    private readonly Grid fillHost = new() { IsHitTestVisible = false };
    private readonly Compositor compositor;
    private readonly ShapeVisual fillVisual;
    private readonly CompositionRoundedRectangleGeometry fillGeometry;
    private readonly CompositionSpriteShape fillShape;
    private double level;
    private LevelGlyph? glyph;
    private bool shown;
    private bool reducesMotion;

    public LevelPeek(CultureInfo culture)
    {
        this.culture = culture;
        bar.Children.Add(new Border { Background = PanelLook.White(0.18), CornerRadius = new CornerRadius(BarHeight / 2) });
        bar.Children.Add(fillHost);
        compositor = ElementCompositionPreview.GetElementVisual(fillHost).Compositor;
        fillGeometry = compositor.CreateRoundedRectangleGeometry();
        fillGeometry.CornerRadius = new Vector2(BarHeight / 2);
        fillShape = compositor.CreateSpriteShape(fillGeometry);
        fillVisual = compositor.CreateShapeVisual();
        fillVisual.Shapes.Add(fillShape);
        ElementCompositionPreview.SetElementChildVisual(fillHost, fillVisual);
        bar.SizeChanged += (_, _) =>
        {
            fillVisual.Size = new Vector2((float)bar.ActualWidth, BarHeight);
            UpdateFill(animate: false);
        };
        Trailing = new Grid { Children = { bar } };
    }

    public override FrameworkElement Leading => icon;
    public override FrameworkElement Trailing { get; }

    /// <param name="label">"Volume" or "Brightness", for Narrator, with the level in the language's own percent.</param>
    public void Set(LevelGlyph newGlyph, double newLevel, string label)
    {
        var replaced = glyph is { } old && old != newGlyph;
        glyph = newGlyph;
        icon.Glyph = IndicatorGlyphs.For(newGlyph);
        level = Math.Clamp(newLevel, 0, 1);
        AutomationProperties.SetName(icon, label);
        AutomationProperties.SetName(bar, $"{label} {level.ToString("P0", culture)}");
        UpdateFill(animate: Moves);
        if (replaced && Moves)
        {
            SymbolMotion.Replaced(icon);
        }
    }

    public override void Apply(PeekStyle style)
    {
        reducesMotion = style.ReducesMotion;
        icon.FontSize = Math.Max(14, style.Height * 0.46);
        icon.Foreground = style.Symbol;
        fillShape.FillBrush = Paint(style.IndicatorColors);
    }

    public override void SetShown(bool isShown) => shown = isShown;

    private bool Moves => shown && !reducesMotion;

    /// <summary>The Mac's fill runs its colors across the filled part only, so the gradient follows the fill's width.</summary>
    private CompositionBrush Paint(IReadOnlyList<Windows.UI.Color> colors)
    {
        if (colors.Count == 1)
        {
            return compositor.CreateColorBrush(colors[0]);
        }
        var gradient = compositor.CreateLinearGradientBrush();
        gradient.MappingMode = CompositionMappingMode.Absolute;
        gradient.StartPoint = new Vector2(0, BarHeight / 2);
        for (var i = 0; i < colors.Count; i++)
        {
            gradient.ColorStops.Add(compositor.CreateColorGradientStop(i / (float)(colors.Count - 1), colors[i]));
        }
        // Invariant: under a comma-decimal language (tr, es, fr) 3.5 would print as "3,5" and break the expression.
        var end = compositor.CreateExpressionAnimation(
            string.Create(CultureInfo.InvariantCulture, $"Vector2(Max(fill.Size.X, 1), {BarHeight / 2})"));
        end.SetReferenceParameter("fill", fillGeometry);
        gradient.StartAnimation("EndPoint", end);
        return gradient;
    }

    private void UpdateFill(bool animate)
    {
        var size = new Vector2((float)IndicatorMath.FillWidth(level, bar.ActualWidth), BarHeight);
        fillGeometry.StopAnimation("Size");
        if (!animate)
        {
            fillGeometry.Size = size;
            return;
        }
        var slide = compositor.CreateVector2KeyFrameAnimation();
        slide.InsertKeyFrame(1, size, compositor.CreateCubicBezierEasingFunction(new Vector2(0, 0), new Vector2(0.58f, 1)));
        slide.Duration = Slide;
        fillGeometry.StartAnimation("Size", slide);
    }
}
