using Cumba.Notch;
using Microsoft.UI.Composition;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Media;

namespace Cumba.NotchPanel;

/// <summary>
/// Another tab's width or height: the panel is laid out at its new size at once while the
/// shape springs there. The notch window moves the whole panel with the shape's left edge;
/// here the right-hand buttons keep to its right edge, the bottom tab bar to its middle and
/// bottom, and the pages show as wide and tall as the shape is, so nothing jumps or gets cut.
/// </summary>
internal sealed partial class PanelView
{
    /// <summary>The pager's laid-out size, for its composition clip; null until the panel follows a shape.</summary>
    private CompositionPropertySet? pagerSize;

    public void FollowShape(ShapeMotion motion)
    {
        foreach (var right in new UIElement[] { bandActions, done, pin })
        {
            Follow(motion, right, $"Vector3(-2 * {ShapeMotion.FollowX}, 0, 0)");
        }
        Follow(motion, bottomBar, $"Vector3(-{ShapeMotion.FollowX}, {ShapeMotion.FollowY}, 0)");

        var compositor = motion.Compositor;
        pagerSize = compositor.CreatePropertySet();
        pagerSize.InsertScalar("W", (float)pager.ActualWidth);
        pagerSize.InsertScalar("H", (float)pager.ActualHeight);
        var rect = compositor.CreateRectangleGeometry();
        var size = compositor.CreateExpressionAnimation(
            $"Vector2(Max(0, g.W - 2 * {ShapeMotion.FollowX}), Max(0, g.H + {ShapeMotion.FollowY}))");
        size.SetReferenceParameter("g", pagerSize);
        size.SetReferenceParameter("p", motion.Properties);
        rect.StartAnimation("Size", size);
        pager.Clip = null;
        ElementCompositionPreview.GetElementVisual(pager).Clip = compositor.CreateGeometricClip(rect);
    }

    /// <summary>Only the open page shows: the strip's other pages stay outside the pager.</summary>
    private void ClipPager(Windows.Foundation.Size size)
    {
        if (pagerSize is { } shared)
        {
            shared.InsertScalar("W", (float)size.Width);
            shared.InsertScalar("H", (float)size.Height);
            return;
        }
        pager.Clip = new RectangleGeometry { Rect = new Windows.Foundation.Rect(0, 0, size.Width, size.Height) };
    }

    /// <summary>
    /// Through the element's own Translation, not its hand-out visual: the buttons' scale
    /// transitions rule the hand-out visual's translation out.
    /// </summary>
    private static void Follow(ShapeMotion motion, UIElement element, string translation)
    {
        var animation = motion.Compositor.CreateExpressionAnimation(translation);
        animation.SetReferenceParameter("p", motion.Properties);
        animation.Target = "Translation";
        element.StartAnimation(animation);
    }
}
