using Cumba.Notch;
using Microsoft.UI.Composition;
using Microsoft.UI.Xaml;

namespace Cumba.NotchPanel;

/// <summary>
/// The tab pages lie on top of one another and only the open one shows. Another tab slides in
/// beside the open one as that one slides out, as if the two were next to each other whatever
/// lies between, so no other tab's widgets show on the way: a strip of all the pages showed
/// the neighbours' widgets at the edge, and every tab in between on a longer jump. A swipe
/// brings in only the page it leads to. Each page's place is a scalar in a property set that
/// its translation follows, so a new slide starts where the page is, even mid-slide; the
/// slide is a timed ease, the shape's own (<see cref="ShapeMotion.SlideTime"/>).
/// </summary>
internal sealed partial class PanelView
{
    private readonly List<CompositionPropertySet> pagePlaces = [];
    /// <summary>The open page, at rest or sliding in.</summary>
    private int restIndex = -1;
    /// <summary>The page a swipe brings in, while the fingers hold it.</summary>
    private int? swipeNeighbor;
    /// <summary>Counts the slides, so an older one ending doesn't hide a page a newer one shows.</summary>
    private int slideGeneration;

    private void SetPages(IReadOnlyList<FrameworkElement> built)
    {
        track.Children.Clear();
        pageElements.Clear();
        pagePlaces.Clear();
        foreach (var page in built)
        {
            track.Children.Add(page);
            pageElements.Add(page);
            pagePlaces.Add(FollowPlace(page));
        }
        restIndex = -1;
        swipeNeighbor = null;
    }

    /// <summary>The page's translation follows a scalar; through the element's own Translation, as its widgets may use transitions.</summary>
    private static CompositionPropertySet FollowPlace(UIElement page)
    {
        var compositor = Microsoft.UI.Xaml.Hosting.ElementCompositionPreview.GetElementVisual(page).Compositor;
        var place = compositor.CreatePropertySet();
        place.InsertScalar("X", 0);
        var follow = compositor.CreateExpressionAnimation("Vector3(s.X, 0, 0)");
        follow.SetReferenceParameter("s", place);
        follow.Target = "Translation";
        page.StartAnimation(follow);
        return place;
    }

    private double PageWidth(int index) => index >= 0 && index < pageWidths.Count ? pageWidths[index] : 0;

    private void ShowPage(bool animated)
    {
        var target = tabs.Index;
        if (target < 0 || target >= pageElements.Count)
        {
            return;
        }
        if (!animated || restIndex < 0)
        {
            Settle(target);
            return;
        }
        var from = restIndex;
        if (swipeNeighbor is { } neighbor)
        {
            swipeNeighbor = null;
            if (target == from)
            {
                // Let go short of the next tab: both pages slide back.
                Slide(from, 0, neighbor, neighbor > from ? PageWidth(from) : -PageWidth(neighbor), leaving: neighbor);
                return;
            }
            if (target == neighbor)
            {
                var forward = neighbor > from;
                restIndex = target;
                Slide(target, 0, from, forward ? -PageWidth(from) : PageWidth(target), leaving: from);
                return;
            }
            Hide(neighbor);
        }
        // A width or height update while the page is open, or during its slide, asks again.
        if (target == from)
        {
            return;
        }
        var next = target > from;
        var shift = next ? PageWidth(from) : PageWidth(target);
        Place(target, next ? shift : -shift);
        restIndex = target;
        Slide(target, 0, from, next ? -shift : shift, leaving: from);
    }

    /// <summary>The open page in place and alone, with no slide.</summary>
    private void Settle(int target)
    {
        slideGeneration++;
        swipeNeighbor = null;
        restIndex = target;
        for (var i = 0; i < pageElements.Count; i++)
        {
            Place(i, 0);
            Show(i, i == target);
        }
        ReachShape(sliding: false);
    }

    /// <summary>
    /// Slides the incoming page to <paramref name="toX"/> and the other to <paramref name="otherX"/>;
    /// the leaving page hides once the slide is over, and every other page at once.
    /// </summary>
    private void Slide(int incoming, float toX, int other, double otherX, int leaving)
    {
        var mine = ++slideGeneration;
        for (var i = 0; i < pageElements.Count; i++)
        {
            Show(i, i == incoming || i == other);
        }
        pageElements[other].IsHitTestVisible = false;
        ReachShape(sliding: true);
        var compositor = pagePlaces[incoming].Compositor;
        var batch = compositor.CreateScopedBatch(CompositionBatchTypes.Animation);
        pagePlaces[incoming].StartAnimation("X", SlideTo(compositor, toX));
        pagePlaces[other].StartAnimation("X", SlideTo(compositor, (float)otherX));
        batch.End();
        batch.Completed += (_, _) =>
        {
            if (mine == slideGeneration && leaving != restIndex)
            {
                Show(leaving, false);
            }
        };
    }

    private static ScalarKeyFrameAnimation SlideTo(Compositor compositor, float x)
    {
        var slide = compositor.CreateScalarKeyFrameAnimation();
        slide.InsertKeyFrame(1, x, compositor.CreateCubicBezierEasingFunction(ShapeMotion.SlideCurve.First, ShapeMotion.SlideCurve.Second));
        slide.Duration = ShapeMotion.SlideTime;
        return slide;
    }

    private void Place(int index, double x)
    {
        var place = pagePlaces[index];
        place.StopAnimation("X");
        place.InsertScalar("X", (float)x);
    }

    private void Show(int index, bool shown)
    {
        pageElements[index].Opacity = shown ? 1 : 0;
        pageElements[index].IsHitTestVisible = shown;
    }

    private void Hide(int index)
    {
        if (index != restIndex)
        {
            Show(index, false);
        }
    }

    /// <summary>
    /// The open page follows the fingers during a sideways swipe and only the page it leads to
    /// comes in beside it; past the ends the page resists. It goes no further than that page:
    /// a touchpad keeps scrolling for a while after the fingers lift.
    /// </summary>
    public void Drag(double travel)
    {
        var index = restIndex;
        if (index < 0)
        {
            return;
        }
        slideGeneration++;
        var toNext = travel < 0;
        var neighbor = toNext ? index + 1 : index - 1;
        if (neighbor < 0 || neighbor >= pageElements.Count)
        {
            if (swipeNeighbor is { } old)
            {
                Hide(old);
                swipeNeighbor = null;
            }
            Place(index, travel * 0.3);
            return;
        }
        if (swipeNeighbor != neighbor)
        {
            if (swipeNeighbor is { } old)
            {
                Hide(old);
            }
            swipeNeighbor = neighbor;
        }
        for (var i = 0; i < pageElements.Count; i++)
        {
            Show(i, i == index || i == neighbor);
        }
        pageElements[neighbor].IsHitTestVisible = false;
        var limit = toNext ? PageWidth(index) : PageWidth(neighbor);
        var offset = Math.Clamp(travel, -limit, limit);
        Place(index, offset);
        Place(neighbor, toNext ? PageWidth(index) + offset : -PageWidth(neighbor) + offset);
    }

    /// <summary>Lets go of a swipe: on to the next or previous tab, or back.</summary>
    public void EndDrag(int? step)
    {
        if (step is { } s && restIndex + s >= 0 && restIndex + s < tabs.Tabs.Count)
        {
            tabs.SelectIndex(restIndex + s, animated: true);
        }
        else if (swipeNeighbor is not null)
        {
            ShowPage(true);
        }
        else if (restIndex >= 0)
        {
            // Past an end: back into place.
            pagePlaces[restIndex].StartAnimation("X", SlideTo(pagePlaces[restIndex].Compositor, 0));
        }
    }
}
