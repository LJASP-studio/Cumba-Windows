using System.Numerics;
using Cumba.Core.Themes;
using Microsoft.UI.Composition;
using Windows.UI;
using static Cumba.Notch.ShapeMotion;

namespace Cumba.Notch;

/// <summary>
/// The open panel's edge, over its content: a faint hairline, or a theme's neon line (a
/// crisp stroke over a soft glow) running from the glow color on one side to the accent on
/// the other. Both fade out towards the top, as on the Mac.
/// </summary>
internal sealed class NotchEdge
{
    /// <summary>
    /// The glow as stacked strokes: the Mac blurs a 5 pt line by 9 pt at 75 % opacity; here
    /// eight bands of growing width approximate that falloff, then the crisp 1.5 pt line.
    /// </summary>
    private static readonly (float Width, float Opacity)[] Strokes = GlowStrokes();

    private readonly ShapeMotion motion;
    private readonly Compositor compositor;
    private readonly ShapeVisual hairline;
    private readonly ContainerVisual neon;
    private readonly CompositionColorGradientStop[] hairlineStops;
    private readonly CompositionColorGradientStop[] leadingStops;
    private readonly CompositionColorGradientStop[] trailingStops;
    private readonly CompositionColorGradientStop[] acrossStops;

    public NotchEdge(ShapeMotion motion)
    {
        this.motion = motion;
        compositor = motion.Compositor;
        Root = compositor.CreateContainerVisual();
        motion.Bind(Root, "Size", "Vector2(p.CW, p.CH)");
        Root.Opacity = 0;

        // Hairline: 1 unit inside the shape, white from 3 % at the top to 12 % at the bottom.
        var hairlineBrush = Vertical("0", "Max(1, p.H)", out hairlineStops);
        hairline = compositor.CreateShapeVisual();
        motion.Bind(hairline, "Size", "Vector2(p.CW, p.CH)");
        var hairlineShape = compositor.CreateSpriteShape(motion.Body(inset: 0.5f));
        hairlineShape.StrokeBrush = hairlineBrush;
        hairlineShape.StrokeThickness = 1;
        hairline.Shapes.Add(hairlineShape);
        Root.Children.InsertAtTop(hairline);

        // Neon: the Mac's mask runs from clear at 5 % to opaque at 35 % of the shape's height
        // padded by 20 on each side.
        var fadeFrom = "0.05 * p.H - 18";
        var fadeTo = "0.35 * p.H - 6";
        var leading = Vertical(fadeFrom, fadeTo, out leadingStops);
        var trailing = Vertical(fadeFrom, fadeTo, out trailingStops);
        var across = compositor.CreateLinearGradientBrush();
        across.MappingMode = CompositionMappingMode.Absolute;
        motion.Bind(across, "StartPoint", $"Vector2({Left}, 0)");
        motion.Bind(across, "EndPoint", $"Vector2(Max({Left} + 1, {Right}), 0)");
        acrossStops = [compositor.CreateColorGradientStop(0, default), compositor.CreateColorGradientStop(1, default)];
        across.ColorStops.Add(acrossStops[0]);
        across.ColorStops.Add(acrossStops[1]);

        var leftSide = compositor.CreateLineGeometry();
        motion.Bind(leftSide, "Start", $"Vector2({Left} + {Top}, {Top})");
        motion.Bind(leftSide, "End", $"Vector2({Left} + {Top}, Max({Top}, p.H - {Bottom}))");
        var rightSide = compositor.CreateLineGeometry();
        motion.Bind(rightSide, "Start", $"Vector2({Right} - {Top}, {Top})");
        motion.Bind(rightSide, "End", $"Vector2({Right} - {Top}, Max({Top}, p.H - {Bottom}))");
        var bottom = motion.Body();
        var leftFlare = compositor.CreateEllipseGeometry();
        motion.Bind(leftFlare, "Center", $"Vector2(0, {Top})");
        motion.Bind(leftFlare, "Radius", $"Vector2({Top}, {Top})");
        var rightFlare = compositor.CreateEllipseGeometry();
        motion.Bind(rightFlare, "Center", $"Vector2({Top}, {Top})");
        motion.Bind(rightFlare, "Radius", $"Vector2({Top}, {Top})");

        neon = compositor.CreateContainerVisual();
        motion.Bind(neon, "Size", "Vector2(p.CW, p.CH)");
        var sides = Group(null);
        var bottoms = Group("Vector2(p.CW, p.CH)");
        var bottomClip = compositor.CreateInsetClip();
        motion.Bind(bottomClip, "TopInset", $"Max(0, p.H - {Bottom})");
        bottoms.Clip = bottomClip;
        var leftFlares = Group($"Vector2({Top}, {Top})");
        motion.Bind(leftFlares, "Offset", $"Vector3({Left}, 0, 0)");
        leftFlares.Clip = compositor.CreateInsetClip();
        var rightFlares = Group($"Vector2({Top}, {Top})");
        motion.Bind(rightFlares, "Offset", $"Vector3({Right} - {Top}, 0, 0)");
        rightFlares.Clip = compositor.CreateInsetClip();

        foreach (var (width, opacity) in Strokes)
        {
            sides.Children.InsertAtTop(Stroked(opacity, width, (leftSide, leading), (rightSide, trailing)));
            bottoms.Children.InsertAtTop(Stroked(opacity, width, (bottom, across)));
            leftFlares.Children.InsertAtTop(Stroked(opacity, width, (leftFlare, leading)));
            rightFlares.Children.InsertAtTop(Stroked(opacity, width, (rightFlare, trailing)));
        }
        Root.Children.InsertAtTop(neon);
    }

    public ContainerVisual Root { get; }

    public void SetTheme(Theme theme, bool highContrast)
    {
        var hair = ThemeLook.Hairline(highContrast);
        hairlineStops[0].Color = hair.Top.ToColor();
        hairlineStops[1].Color = hair.Bottom.ToColor();
        if (ThemeLook.NeonEdge(theme) is { } edge)
        {
            leadingStops[0].Color = edge.Leading.ToColor(0);
            leadingStops[1].Color = edge.Leading.ToColor(1);
            trailingStops[0].Color = edge.Trailing.ToColor(0);
            trailingStops[1].Color = edge.Trailing.ToColor(1);
            acrossStops[0].Color = edge.Leading.ToColor(1);
            acrossStops[1].Color = edge.Trailing.ToColor(1);
            neon.IsVisible = true;
            hairline.IsVisible = false;
        }
        else
        {
            neon.IsVisible = false;
            hairline.IsVisible = true;
        }
    }

    /// <summary>The edge belongs to the open panel; it fades in and out with it.</summary>
    public void SetVisible(bool visible, bool animate)
    {
        float target = visible ? 1 : 0;
        if (animate)
        {
            Root.StartAnimation("Opacity", motion.Ease(target, visible ? 0.25 : 0.1));
        }
        else
        {
            Root.StopAnimation("Opacity");
            Root.Opacity = target;
        }
    }

    private ContainerVisual Group(string? size)
    {
        var group = compositor.CreateContainerVisual();
        motion.Bind(group, "Size", size ?? "Vector2(p.CW, p.CH)");
        neon.Children.InsertAtTop(group);
        return group;
    }

    private ShapeVisual Stroked(float opacity, float width, params (CompositionGeometry Geometry, CompositionBrush Brush)[] parts)
    {
        var visual = compositor.CreateShapeVisual();
        visual.Opacity = opacity;
        motion.Bind(visual, "Size", "Vector2(p.CW, p.CH)");
        foreach (var (geometry, brush) in parts)
        {
            var shape = compositor.CreateSpriteShape(geometry);
            shape.StrokeBrush = brush;
            shape.StrokeThickness = width;
            visual.Shapes.Add(shape);
        }
        return visual;
    }

    private CompositionLinearGradientBrush Vertical(string from, string to, out CompositionColorGradientStop[] stops)
    {
        var brush = compositor.CreateLinearGradientBrush();
        brush.MappingMode = CompositionMappingMode.Absolute;
        motion.Bind(brush, "StartPoint", $"Vector2(0, {from})");
        motion.Bind(brush, "EndPoint", $"Vector2(0, Max(({from}) + 1, {to}))");
        stops = [compositor.CreateColorGradientStop(0, default), compositor.CreateColorGradientStop(1, default)];
        brush.ColorStops.Add(stops[0]);
        brush.ColorStops.Add(stops[1]);
        return brush;
    }

    private static (float, float)[] GlowStrokes()
    {
        // A 5 pt line blurred with a 9 pt Gaussian: about 9.1 pt wide, peaking at 0.22.
        const double sigma = 9.1;
        var peak = 0.75 * 5 / (sigma * Math.Sqrt(2 * Math.PI));
        const int bands = 8;
        const double step = 2.5;
        var opacities = new double[bands];
        var outside = 1.0;
        for (var k = bands - 1; k >= 0; k--)
        {
            // Band k lies between half widths k * step and (k + 1) * step; every stroke at
            // least as wide covers it, so its opacity solves the target from the outside in.
            var middle = (k + 0.5) * step;
            var target = peak * Math.Exp(-middle * middle / (2 * sigma * sigma));
            opacities[k] = 1 - (1 - target) / outside;
            outside *= 1 - opacities[k];
        }
        var strokes = new List<(float, float)>();
        for (var k = bands - 1; k >= 0; k--)
        {
            strokes.Add(((float)(2 * (k + 1) * step), (float)Math.Max(0, opacities[k])));
        }
        strokes.Add((1.5f, 1f));
        return [.. strokes];
    }
}
