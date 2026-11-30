using System.Numerics;
using Cumba.Core.Agents;
using Cumba.Notch;
using Microsoft.UI.Composition;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Hosting;

namespace Cumba.Agents;

/// <summary>How full a session's context window is: a ring in the agent's color around its mark. Still; drawn once.</summary>
internal sealed class ContextRing : Microsoft.UI.Xaml.Controls.Grid
{
    private const float LineWidth = 7;

    public ContextRing(AgentKind agent, double? fraction, double size, string label)
    {
        Width = Height = size;
        var compositor = ElementCompositionPreview.GetElementVisual(this).Compositor;
        var shapes = compositor.CreateShapeVisual();
        var side = (float)size;
        shapes.Size = new Vector2(side);
        var center = new Vector2(side / 2);
        var color = agent.Color();
        CompositionSpriteShape Ring(Windows.UI.Color stroke, float trimStart)
        {
            var geometry = compositor.CreateEllipseGeometry();
            geometry.Center = center;
            // Inset by half the line so the stroke stays inside the frame.
            geometry.Radius = new Vector2(side / 2 - LineWidth / 2);
            // The ellipse's path runs counterclockwise on screen; trimming its start keeps the
            // filled part running clockwise from the top, as on the Mac.
            geometry.TrimStart = trimStart;
            geometry.TrimEnd = 1;
            var shape = compositor.CreateSpriteShape(geometry);
            shape.StrokeBrush = compositor.CreateColorBrush(stroke);
            shape.StrokeThickness = LineWidth;
            shape.StrokeStartCap = shape.StrokeEndCap = CompositionStrokeCap.Round;
            shape.CenterPoint = center;
            shape.RotationAngleInDegrees = -90;
            return shape;
        }
        shapes.Shapes.Add(Ring(color.ToColor(0.2), 0));
        var filled = (float)Math.Clamp(fraction ?? 0, 0, 1);
        if (filled > 0)
        {
            shapes.Shapes.Add(Ring(color.ToColor(), 1 - filled));
        }
        ElementCompositionPreview.SetElementChildVisual(this, shapes);
        Children.Add(new AgentGlyph(agent, 22) { HorizontalAlignment = HorizontalAlignment.Center });
        AutomationProperties.SetName(this, label);
    }
}
