using System.Numerics;
using Cumba.Core.Agents;
using Cumba.Notch;
using Microsoft.UI.Composition;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.Foundation;

namespace Cumba.Agents;

/// <summary>
/// The mark for an agent session: Claude Code's pixel mascot, as it appears in Claude Code's
/// own terminal, or a terminal for Codex. Drawn here, in the agent's color unless given one.
/// </summary>
internal sealed class AgentGlyph : Grid
{
    /// <summary>Filled columns of each row, left to right, on a 16 by 6 grid: a body with two eyes, arms and four legs.</summary>
    private static readonly (int From, int To)[][] Rows =
    [
        [(2, 13)],
        [(2, 3), (5, 10), (12, 13)],
        [(0, 15)],
        [(2, 13)],
        [(3, 3), (5, 5), (10, 10), (12, 12)],
        [(3, 3), (5, 5), (10, 10), (12, 12)],
    ];
    private const int Columns = 16;
    /// <summary>Pixels are a little taller than wide, like the terminal's block characters.</summary>
    public const double AspectRatio = 16.0 / 9;

    private readonly Microsoft.UI.Xaml.Shapes.Path mascot = new();
    private readonly FontIcon terminal = new() { FontFamily = AgentUi.Icons, Glyph = AgentGlyphs.Terminal };
    private AgentKind agent;
    private double height = -1;

    public AgentGlyph(AgentKind agent, double height, Brush? brush = null)
    {
        Children.Add(mascot);
        Children.Add(terminal);
        VerticalAlignment = VerticalAlignment.Center;
        AutomationProperties.SetAccessibilityView(this, AccessibilityView.Raw);
        Set(agent, height, brush);
    }

    public void Set(AgentKind newAgent, double newHeight, Brush? brush = null)
    {
        agent = newAgent;
        var fill = brush ?? AgentUi.Brush(agent);
        mascot.Fill = fill;
        terminal.Foreground = fill;
        var isClaude = agent == AgentKind.Claude;
        mascot.Visibility = isClaude ? Visibility.Visible : Visibility.Collapsed;
        terminal.Visibility = isClaude ? Visibility.Collapsed : Visibility.Visible;
        if (newHeight != height)
        {
            height = newHeight;
            mascot.Data = Mascot(height * AspectRatio, height);
            terminal.FontSize = Math.Max(8, height * 0.9);
        }
        Width = isClaude ? height * AspectRatio : double.NaN;
        Height = height;
    }

    private static GeometryGroup Mascot(double width, double height)
    {
        // Nonzero, so the hair of overlap between rows doesn't cut holes.
        var group = new GeometryGroup { FillRule = FillRule.Nonzero };
        var cell = width / Columns;
        var row = height / Rows.Length;
        for (var r = 0; r < Rows.Length; r++)
        {
            foreach (var (from, to) in Rows[r])
            {
                // A hair of overlap keeps antialiasing from showing seams between rows.
                group.Children.Add(new RectangleGeometry { Rect = new Rect(from * cell, r * row, (to - from + 1) * cell, row + 0.3) });
            }
        }
        return group;
    }
}

/// <summary>
/// A turning ring beside the closed notch while an agent works: a ring in the agent's color, three
/// quarters drawn, on a faint full one. It turns smoothly on the compositor, as on the Mac,
/// only while shown; still when Windows' animation effects are off.
/// </summary>
internal sealed class AgentSpinner : Grid
{
    private const float LineWidth = 3;
    private readonly ShapeVisual shapes;
    private readonly CompositionEllipseGeometry trackGeometry;
    private readonly CompositionEllipseGeometry arcGeometry;
    private readonly CompositionSpriteShape track;
    private readonly CompositionSpriteShape arc;
    private bool running;
    private bool reducesMotion;

    public AgentSpinner(string label)
    {
        var compositor = ElementCompositionPreview.GetElementVisual(this).Compositor;
        shapes = compositor.CreateShapeVisual();
        trackGeometry = compositor.CreateEllipseGeometry();
        arcGeometry = compositor.CreateEllipseGeometry();
        arcGeometry.TrimEnd = 0.72f;
        track = compositor.CreateSpriteShape(trackGeometry);
        track.StrokeThickness = LineWidth;
        arc = compositor.CreateSpriteShape(arcGeometry);
        arc.StrokeThickness = LineWidth;
        arc.StrokeStartCap = arc.StrokeEndCap = CompositionStrokeCap.Round;
        shapes.Shapes.Add(track);
        shapes.Shapes.Add(arc);
        ElementCompositionPreview.SetElementChildVisual(this, shapes);
        VerticalAlignment = VerticalAlignment.Center;
        AutomationProperties.SetName(this, label);
    }

    public void Apply(double size, AgentKind agent, bool reduceMotion)
    {
        Width = Height = size;
        var compositor = shapes.Compositor;
        var color = agent.Color();
        track.StrokeBrush = compositor.CreateColorBrush(color.ToColor(0.22));
        arc.StrokeBrush = compositor.CreateColorBrush(color.ToColor());
        var side = (float)size;
        shapes.Size = new Vector2(side);
        var center = new Vector2(side / 2);
        // Inset by half the line so the stroke stays inside the frame.
        foreach (var geometry in new[] { trackGeometry, arcGeometry })
        {
            geometry.Center = center;
            geometry.Radius = new Vector2(side / 2 - LineWidth / 2);
        }
        arc.CenterPoint = center;
        reducesMotion = reduceMotion;
        Animate();
    }

    public void SetRunning(bool run)
    {
        running = run;
        Animate();
    }

    private void Animate()
    {
        arc.StopAnimation("RotationAngleInDegrees");
        arc.RotationAngleInDegrees = -90;
        if (!running || reducesMotion)
        {
            return;
        }
        var compositor = shapes.Compositor;
        var turn = compositor.CreateScalarKeyFrameAnimation();
        turn.InsertKeyFrame(0, -90);
        // As fast as the Mac's ring: a turn in 1.1 s.
        turn.InsertKeyFrame(1, 270, compositor.CreateLinearEasingFunction());
        turn.Duration = TimeSpan.FromSeconds(1.1);
        turn.IterationBehavior = AnimationIterationBehavior.Forever;
        arc.StartAnimation("RotationAngleInDegrees", turn);
    }
}

/// <summary>
/// What an agent wants, as a badge: a dark mark on a solid circle in the notice's color (a
/// question, a wait, a permission, done or an error).
/// </summary>
internal sealed class NoticeBadge : Grid
{
    private readonly Ellipse circle = new();
    private readonly TextBlock mark = new() { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, TextAlignment = TextAlignment.Center };

    public NoticeBadge()
    {
        Children.Add(circle);
        Children.Add(mark);
        VerticalAlignment = VerticalAlignment.Center;
        mark.Foreground = AgentUi.Brush(new Core.Themes.HexColor(0, 0, 0), 0.8);
    }

    public void Set(AgentNotice notice, double size, string label)
    {
        Width = Height = size;
        circle.Fill = AgentUi.Brush(notice.Color());
        var (glyph, isSymbol) = notice switch
        {
            AgentNotice.Question or AgentNotice.Plan => ("?", false),
            AgentNotice.Waiting => (AgentGlyphs.More, true),
            AgentNotice.Permission => (AgentGlyphs.Permission, true),
            AgentNotice.Done => (AgentGlyphs.CheckMark, true),
            _ => ("!", false),
        };
        mark.Text = glyph;
        mark.FontFamily = isSymbol ? AgentUi.FontFor(glyph) : FontFamily.XamlAutoFontFamily;
        mark.IsColorFontEnabled = false;
        mark.FontWeight = isSymbol ? FontWeights.Normal : FontWeights.Black;
        // The hand's thin outline needs more room than the solid Fluent glyphs to read.
        var hand = glyph == AgentGlyphs.Permission;
        mark.FontSize = Math.Max(7, size * (hand ? 0.74 : isSymbol ? 0.55 : 0.68));
        mark.TextLineBounds = hand ? TextLineBounds.Tight : TextLineBounds.Full;
        // Fluent glyphs sit on the em box; a text mark on its baseline needs a nudge up.
        mark.Margin = isSymbol ? new Thickness(0) : new Thickness(0, -size * 0.06, 0, 0);
        AutomationProperties.SetName(this, label);
    }
}
