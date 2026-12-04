using System.Numerics;
using Cumba.Core.Themes;
using Microsoft.UI.Composition;

namespace Cumba.Notch;

/// <summary>
/// The notch shape's four animated numbers (width, height, top and bottom radius) in one
/// property set. Every visual of the shape follows them through expression animations, so a
/// state change is one spring on the compositor and nothing is drawn on the UI thread.
/// </summary>
internal sealed class ShapeMotion
{
    /// <summary>Left and right edge of the shape in the canvas.</summary>
    public const string Left = "((p.CW - p.W) / 2)";
    public const string Right = "((p.CW + p.W) / 2)";

    /// <summary>Radii the shape can draw at its current size (as NotchGeometry.ClampRadii).</summary>
    public const string Top = "Max(0, Min(p.Top, Min(p.W / 4, p.H / 2)))";
    public static readonly string Bottom = $"Max(0, Min(p.Bottom, Min(p.W / 2 - {Top}, p.H - {Top})))";

    /// <summary>
    /// How far the shape's left edge and bottom are from the laid-out panel's while the open
    /// panel springs to another size (R = 1); zero otherwise, and once the spring settles.
    /// </summary>
    public const string FollowX = "(p.R * ((p.CW - p.W) / 2 - p.PX))";
    public const string FollowY = "(p.R * (p.H - p.PH))";

    private readonly Compositor compositor;
    private int generation;

    public ShapeMotion(Compositor compositor)
    {
        this.compositor = compositor;
        Properties = compositor.CreatePropertySet();
        foreach (var name in new[] { "CW", "CH", "W", "H", "Top", "Bottom", "PX", "PH", "R" })
        {
            Properties.InsertScalar(name, 0);
        }
    }

    public CompositionPropertySet Properties { get; }

    public Compositor Compositor => compositor;

    /// <summary>Whether a move is still running.</summary>
    public bool IsMoving { get; private set; }

    public void SetCanvas(float width, float height, float panelX, float panelHeight)
    {
        Properties.InsertScalar("CW", width);
        Properties.InsertScalar("CH", height);
        Properties.InsertScalar("PX", panelX);
        Properties.InsertScalar("PH", panelHeight);
    }

    /// <summary>Whether the panel's content follows the shape's edges (FollowX, FollowY) as it springs.</summary>
    public void FollowResize(bool follow) => Properties.InsertScalar("R", follow ? 1 : 0);

    public void Jump(float width, float height, float top, float bottom)
    {
        foreach (var name in new[] { "W", "H", "Top", "Bottom" })
        {
            Properties.StopAnimation(name);
        }
        Properties.InsertScalar("W", width);
        Properties.InsertScalar("H", height);
        Properties.InsertScalar("Top", top);
        Properties.InsertScalar("Bottom", bottom);
        generation++;
        IsMoving = false;
    }

    /// <summary>How long the tab pages slide, and the shape with them.</summary>
    public static readonly TimeSpan SlideTime = TimeSpan.FromSeconds(0.4);

    /// <summary>The slide's curve: quick at first, then a long settle, as the Mac's spring looks.</summary>
    public static readonly (Vector2 First, Vector2 Second) SlideCurve = (new(0.2f, 0.9f), new(0.3f, 1));

    /// <summary>
    /// Springs the shape to a new size; null spring means a short ease (animation effects
    /// off). Calls back once it settles, unless another move replaced it.
    /// </summary>
    public void MoveTo(float width, float height, float top, float bottom, ThemeSpring? spring, Action settled) =>
        Move(width, height, top, bottom, settled, (name, value) => Animate(name, value, spring));

    /// <summary>To another tab's size along the pages' slide, so the shape's edges keep pace with them.</summary>
    public void SlideTo(float width, float height, float top, float bottom, Action settled) =>
        Move(width, height, top, bottom, settled, (name, value) => Properties.StartAnimation(name, Slide(value)));

    public ScalarKeyFrameAnimation Slide(float value)
    {
        var animation = compositor.CreateScalarKeyFrameAnimation();
        animation.InsertKeyFrame(1, value, compositor.CreateCubicBezierEasingFunction(SlideCurve.First, SlideCurve.Second));
        animation.Duration = SlideTime;
        return animation;
    }

    private void Move(float width, float height, float top, float bottom, Action settled, Action<string, float> start)
    {
        var mine = ++generation;
        // Only the four moves go into the batch, so it completes when they settle.
        var batch = compositor.CreateScopedBatch(CompositionBatchTypes.Animation);
        start("W", width);
        start("H", height);
        start("Top", top);
        start("Bottom", bottom);
        IsMoving = true;
        batch.Completed += (_, _) =>
        {
            if (mine != generation)
            {
                return;
            }
            IsMoving = false;
            settled();
        };
        batch.End();
    }

    private void Animate(string name, float value, ThemeSpring? spring)
    {
        if (spring is { } s)
        {
            var animation = compositor.CreateSpringScalarAnimation();
            animation.FinalValue = value;
            animation.Period = TimeSpan.FromSeconds(s.Response);
            animation.DampingRatio = (float)s.Damping;
            Properties.StartAnimation(name, animation);
        }
        else
        {
            Properties.StartAnimation(name, Ease(value, 0.18));
        }
    }

    public ScalarKeyFrameAnimation Ease(float value, double seconds, double delay = 0)
    {
        var animation = compositor.CreateScalarKeyFrameAnimation();
        animation.InsertKeyFrame(1, value, compositor.CreateCubicBezierEasingFunction(new Vector2(0, 0), new Vector2(0.58f, 1)));
        animation.Duration = TimeSpan.FromSeconds(seconds);
        animation.DelayTime = TimeSpan.FromSeconds(delay);
        animation.DelayBehavior = AnimationDelayBehavior.SetInitialValueBeforeDelay;
        return animation;
    }

    /// <summary>Binds a property of a composition object to an expression over the shape.</summary>
    public void Bind(CompositionObject target, string property, string expression)
    {
        var animation = compositor.CreateExpressionAnimation(expression);
        animation.SetReferenceParameter("p", Properties);
        target.StartAnimation(property, animation);
    }

    /// <summary>
    /// The shape's body: a rounded rectangle between the two top flares, its top corners
    /// above the screen edge so only the bottom ones show. <paramref name="originX"/> is the
    /// expression of the host's left edge in the canvas.
    /// </summary>
    public CompositionRoundedRectangleGeometry Body(string originX = "0", float inset = 0, float dy = 0)
    {
        var geometry = compositor.CreateRoundedRectangleGeometry();
        var i = inset.ToString(System.Globalization.CultureInfo.InvariantCulture);
        var y = dy.ToString(System.Globalization.CultureInfo.InvariantCulture);
        Bind(geometry, "Offset", $"Vector2({Left} + {Top} - ({originX}) + {i}, {y} - ({Bottom}))");
        Bind(geometry, "Size", $"Vector2(Max(0, p.W - 2 * {Top} - 2 * {i}), Max(0, p.H + {Bottom} - {i}))");
        Bind(geometry, "CornerRadius", $"Vector2(Max(0, {Bottom} - {i}), Max(0, {Bottom} - {i}))");
        return geometry;
    }
}
