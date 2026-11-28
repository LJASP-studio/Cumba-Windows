using System.Numerics;
using Cumba.Core.Themes;
using Microsoft.UI.Composition;
using Windows.UI;
using static Cumba.Notch.ShapeMotion;

namespace Cumba.Notch;

/// <summary>
/// The notch's fill and shadow: the body and the two flares where it meets the top edge,
/// drawn opaque in one layer whose opacity makes a see-through theme see-through, so the
/// pieces never show where they overlap.
/// </summary>
internal sealed class NotchFill
{
    private const double ShadowOpacity = 0.45;
    private static readonly TimeSpan ColorChange = TimeSpan.FromMilliseconds(250);

    private readonly ShapeMotion motion;
    private readonly Compositor compositor;
    private readonly LayerVisual layer;
    private readonly ShapeVisual shadow;
    private readonly CompositionColorGradientStop topStop;
    private readonly CompositionColorGradientStop bottomStop;
    private bool hasShadow;

    public NotchFill(ShapeMotion motion)
    {
        this.motion = motion;
        compositor = motion.Compositor;
        Root = compositor.CreateContainerVisual();
        motion.Bind(Root, "Size", "Vector2(p.CW, p.CH)");

        // The Mac's shadow: black at 45 %, radius 18, 8 down; under the open panel only.
        shadow = compositor.CreateShapeVisual();
        motion.Bind(shadow, "Size", "Vector2(p.CW, p.CH)");
        shadow.Opacity = 0;
        foreach (var (expand, opacity) in SoftShadow.Bands(sigma: 9, opacity: ShadowOpacity, step: 3))
        {
            var band = motion.Body(inset: -expand, dy: 8);
            var shape = compositor.CreateSpriteShape(band);
            shape.FillBrush = SoftShadow.Brush(compositor, opacity);
            shadow.Shapes.Add(shape);
        }
        Root.Children.InsertAtTop(shadow);

        layer = compositor.CreateLayerVisual();
        motion.Bind(layer, "Size", "Vector2(p.CW, p.CH)");
        Root.Children.InsertAtTop(layer);

        var brush = compositor.CreateLinearGradientBrush();
        brush.MappingMode = CompositionMappingMode.Absolute;
        brush.StartPoint = Vector2.Zero;
        motion.Bind(brush, "EndPoint", "Vector2(0, Max(1, p.H))");
        topStop = compositor.CreateColorGradientStop(0, Color.FromArgb(255, 0, 0, 0));
        bottomStop = compositor.CreateColorGradientStop(1, Color.FromArgb(255, 0, 0, 0));
        brush.ColorStops.Add(topStop);
        brush.ColorStops.Add(bottomStop);

        var body = compositor.CreateShapeVisual();
        motion.Bind(body, "Size", "Vector2(p.CW, p.CH)");
        var bodyShape = compositor.CreateSpriteShape(motion.Body());
        bodyShape.FillBrush = brush;
        body.Shapes.Add(bodyShape);
        layer.Children.InsertAtTop(body);
        layer.Children.InsertAtTop(Flare(brush, left: true));
        layer.Children.InsertAtTop(Flare(brush, left: false));
    }

    public ContainerVisual Root { get; }

    /// <summary>
    /// One outward flare at the top: a ring around the corner's center, clipped to the
    /// corner's square, so only the part outside the quarter circle is filled. The square
    /// reaches one unit into the body to leave no seam.
    /// </summary>
    private ShapeVisual Flare(CompositionBrush brush, bool left)
    {
        var visual = compositor.CreateShapeVisual();
        var ring = compositor.CreateEllipseGeometry();
        var shape = compositor.CreateSpriteShape(ring);
        shape.StrokeBrush = brush;
        motion.Bind(shape, "StrokeThickness", Top);
        motion.Bind(ring, "Radius", $"Vector2(1.5 * {Top}, 1.5 * {Top})");
        motion.Bind(visual, "Size", $"Vector2({Top} + 1, {Top} + 1)");
        if (left)
        {
            motion.Bind(visual, "Offset", $"Vector3({Left}, 0, 0)");
            motion.Bind(ring, "Center", $"Vector2(0, {Top})");
        }
        else
        {
            motion.Bind(visual, "Offset", $"Vector3({Right} - {Top} - 1, 0, 0)");
            motion.Bind(ring, "Center", $"Vector2({Top} + 1, {Top})");
        }
        visual.Clip = compositor.CreateInsetClip();
        visual.Shapes.Add(shape);
        return visual;
    }

    public void SetColors(HexColor top, HexColor bottom, bool animate)
    {
        // A see-through fill draws its colors opaque and the layer at their opacity.
        var opacity = top.Alpha == bottom.Alpha ? top.Alpha / 255f : 1f;
        var topColor = opacity < 1 ? top.ToColor(1) : top.ToColor();
        var bottomColor = opacity < 1 ? bottom.ToColor(1) : bottom.ToColor();
        if (animate)
        {
            topStop.StartAnimation("Color", ColorTo(topColor));
            bottomStop.StartAnimation("Color", ColorTo(bottomColor));
            layer.StartAnimation("Opacity", motion.Ease(opacity, ColorChange.TotalSeconds));
        }
        else
        {
            topStop.Color = topColor;
            bottomStop.Color = bottomColor;
            layer.StopAnimation("Opacity");
            layer.Opacity = opacity;
        }
    }

    /// <summary>The shadow shows under the open panel only, and only if the theme has one.</summary>
    public void SetShadow(bool visible, bool animate)
    {
        float target = visible ? 1 : 0;
        if (hasShadow == visible && !animate)
        {
            shadow.Opacity = target;
            return;
        }
        hasShadow = visible;
        if (animate)
        {
            shadow.StartAnimation("Opacity", motion.Ease(target, visible ? 0.3 : 0.15));
        }
        else
        {
            shadow.StopAnimation("Opacity");
            shadow.Opacity = target;
        }
    }

    private ColorKeyFrameAnimation ColorTo(Color color)
    {
        var animation = compositor.CreateColorKeyFrameAnimation();
        animation.InsertKeyFrame(1, color);
        animation.Duration = ColorChange;
        return animation;
    }
}
