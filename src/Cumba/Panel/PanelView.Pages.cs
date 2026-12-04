using System.Numerics;
using Microsoft.UI.Composition;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Hosting;

namespace Cumba.NotchPanel;

/// <summary>
/// The strip of pages slides sideways to the open tab. Its place is a scalar in a property
/// set that the strip's translation follows, so a new slide starts where the strip is, even
/// mid-slide. (Stopping an animation on "Translation.X" itself sent the strip back to its
/// last set place first, so every switch swept across the tabs from there.) The slide is a
/// timed ease: the compositor's spring took over two seconds to come to rest here.
/// </summary>
internal sealed partial class PanelView
{
    /// <summary>About as long as the Mac's spring (response 0.35, damping 0.86) takes to come to rest.</summary>
    private static readonly TimeSpan SlideTime = TimeSpan.FromSeconds(0.4);

    private readonly CompositionPropertySet stripPosition;
    /// <summary>Where the strip is heading; null while a swipe holds it.</summary>
    private float? stripTarget;

    private static CompositionPropertySet FollowPosition(UIElement element, Visual visual)
    {
        var position = visual.Compositor.CreatePropertySet();
        position.InsertScalar("X", 0);
        ElementCompositionPreview.SetIsTranslationEnabled(element, true);
        var follow = visual.Compositor.CreateExpressionAnimation("Vector3(s.X, 0, 0)");
        follow.SetReferenceParameter("s", position);
        visual.StartAnimation("Translation", follow);
        return position;
    }

    /// <summary>Where a page starts in the strip: the widths of the pages before it.</summary>
    private double PageOffset(int index)
    {
        var offset = 0.0;
        for (var i = 0; i < index && i < pageWidths.Count; i++)
        {
            offset += pageWidths[i];
        }
        return offset;
    }

    private void ShowPage(bool animated)
    {
        var x = (float)-PageOffset(tabs.Index);
        // As on the Mac, with Windows' animation effects off the open tab changes at once.
        if (!animated || !model.Look.AnimationsEnabled)
        {
            SetStrip(x);
            stripTarget = x;
            ReachShape(sliding: false);
            return;
        }
        // A width or height update during the slide asks again; starting over would drag it out.
        if (stripTarget == x)
        {
            return;
        }
        stripTarget = x;
        ReachShape(sliding: true);
        var compositor = stripVisual.Compositor;
        var slide = compositor.CreateScalarKeyFrameAnimation();
        slide.InsertKeyFrame(1, x, compositor.CreateCubicBezierEasingFunction(new Vector2(0.2f, 0.9f), new Vector2(0.3f, 1)));
        slide.Duration = SlideTime;
        stripPosition.StartAnimation("X", slide);
    }

    private void SetStrip(float x)
    {
        stripPosition.StopAnimation("X");
        stripPosition.InsertScalar("X", x);
    }

    /// <summary>
    /// The pages follow the fingers during a sideways swipe; past the ends they resist, and
    /// they go no further than the next page: a touchpad keeps scrolling for a while after the
    /// fingers lift, which carried the strip across several tabs before it settled on one.
    /// </summary>
    public void Drag(double travel)
    {
        var index = tabs.Index;
        var toNext = travel < 0;
        var offset = travel;
        if ((index == 0 && !toNext) || (index >= tabs.Tabs.Count - 1 && toNext))
        {
            offset = travel * 0.3;
        }
        else
        {
            var neighbor = toNext ? index : index - 1;
            var limit = neighbor >= 0 && neighbor < pageWidths.Count ? pageWidths[neighbor] : 0;
            offset = Math.Clamp(offset, -limit, limit);
        }
        SetStrip((float)(-PageOffset(index) + offset));
        stripTarget = null;
    }

    /// <summary>Lets go of a swipe: on to the next or previous tab, or back.</summary>
    public void EndDrag(int? step)
    {
        if (step is { } s && tabs.Index + s >= 0 && tabs.Index + s < tabs.Tabs.Count)
        {
            tabs.SelectIndex(tabs.Index + s, animated: true);
        }
        else
        {
            ShowPage(true);
        }
    }
}
