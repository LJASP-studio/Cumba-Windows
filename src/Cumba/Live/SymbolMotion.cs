using System.Numerics;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Hosting;

namespace Cumba.Live;

/// <summary>Short compositor moves shared by the notch's and the panel's symbols.</summary>
internal static class SymbolMotion
{
    private static readonly TimeSpan Replace = TimeSpan.FromSeconds(0.22);

    /// <summary>Sets a symbol's glyph; a change gets the Mac's replace transition when animate is on.</summary>
    public static void SetGlyph(Microsoft.UI.Xaml.Controls.FontIcon icon, string glyph, bool animate)
    {
        if (icon.Glyph == glyph)
        {
            return;
        }
        var had = !string.IsNullOrEmpty(icon.Glyph);
        icon.Glyph = glyph;
        if (had && animate && icon.IsLoaded)
        {
            Replaced(icon);
        }
    }

    /// <summary>A new symbol grows in from smaller and fades in, like the Mac's symbol replace.</summary>
    public static void Replaced(FrameworkElement icon)
    {
        var visual = ElementCompositionPreview.GetElementVisual(icon);
        var compositor = visual.Compositor;
        visual.CenterPoint = new Vector3((float)icon.ActualWidth / 2, (float)icon.ActualHeight / 2, 0);
        var ease = compositor.CreateCubicBezierEasingFunction(new Vector2(0.2f, 0.9f), new Vector2(0.3f, 1.1f));
        var scale = compositor.CreateVector3KeyFrameAnimation();
        scale.InsertKeyFrame(0, new Vector3(0.6f, 0.6f, 1));
        scale.InsertKeyFrame(1, Vector3.One, ease);
        scale.Duration = Replace;
        var fade = compositor.CreateScalarKeyFrameAnimation();
        fade.InsertKeyFrame(0, 0.2f);
        fade.InsertKeyFrame(1, 1);
        fade.Duration = Replace;
        visual.StartAnimation("Scale", scale);
        visual.StartAnimation("Opacity", fade);
    }

    /// <summary>
    /// New text rolls in, as the Mac's numeric text transition: from above as a number falls,
    /// from below as it rises. The element needs translation turned on.
    /// </summary>
    public static void Roll(UIElement element, bool down)
    {
        var visual = ElementCompositionPreview.GetElementVisual(element);
        var compositor = visual.Compositor;
        var ease = compositor.CreateCubicBezierEasingFunction(new Vector2(0.2f, 0), new Vector2(0, 1));
        var slide = compositor.CreateVector3KeyFrameAnimation();
        slide.InsertKeyFrame(0, new Vector3(0, down ? -6 : 6, 0));
        slide.InsertKeyFrame(1, Vector3.Zero, ease);
        slide.Duration = TimeSpan.FromSeconds(0.3);
        var fade = compositor.CreateScalarKeyFrameAnimation();
        fade.InsertKeyFrame(0, 0);
        fade.InsertKeyFrame(1, 1, ease);
        fade.Duration = TimeSpan.FromSeconds(0.3);
        visual.StartAnimation("Translation", slide);
        visual.StartAnimation("Opacity", fade);
    }

    /// <summary>Fades in over 0.2 s, easing out, as the Mac's artwork.</summary>
    public static void FadeIn(UIElement element)
    {
        var visual = ElementCompositionPreview.GetElementVisual(element);
        var compositor = visual.Compositor;
        var fade = compositor.CreateScalarKeyFrameAnimation();
        fade.InsertKeyFrame(0, 0);
        fade.InsertKeyFrame(1, 1, compositor.CreateCubicBezierEasingFunction(new Vector2(0, 0), new Vector2(0.58f, 1)));
        fade.Duration = TimeSpan.FromSeconds(0.2);
        visual.StartAnimation("Opacity", fade);
    }
}
