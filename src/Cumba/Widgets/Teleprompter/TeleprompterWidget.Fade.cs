using System.Numerics;
using Cumba.Core.Localization;
using Cumba.Core.Teleprompter;
using Cumba.NotchPanel;
using Cumba.Shell;
using Cumba.Widgets.Tray;
using Microsoft.UI.Composition;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Media;

namespace Cumba.Widgets.Teleprompter;

/// <summary>The Teleprompter's edge fade and its keeping out of screen capture.</summary>
internal sealed partial class TeleprompterWidget
{
    /// <summary>
    /// The Mac's mask: clear at the top, solid from 12 % to 85 %, clear at the bottom. The text
    /// view is drawn through it (a visual surface), and the original kept out of sight.
    /// </summary>
    private (CompositionVisualSurface, SpriteVisual) Fade()
    {
        var hidden = new Grid();
        hidden.Children.Add(host);
        var fade = new Grid { IsHitTestVisible = false };
        frame.Children.Add(hidden);
        frame.Children.Add(fade);
        var compositor = textVisual.Compositor;
        // The original out of sight; the surface still draws it.
        ElementCompositionPreview.GetElementVisual(hidden).Opacity = 0f;
        var surface = compositor.CreateVisualSurface();
        surface.SourceVisual = ElementCompositionPreview.GetElementVisual(host);
        var gradient = compositor.CreateLinearGradientBrush();
        gradient.StartPoint = Vector2.Zero;
        gradient.EndPoint = new Vector2(0, 1);
        gradient.ColorStops.Add(compositor.CreateColorGradientStop(0, Microsoft.UI.Colors.Transparent));
        gradient.ColorStops.Add(compositor.CreateColorGradientStop(0.12f, Microsoft.UI.Colors.Black));
        gradient.ColorStops.Add(compositor.CreateColorGradientStop(0.85f, Microsoft.UI.Colors.Black));
        gradient.ColorStops.Add(compositor.CreateColorGradientStop(1, Microsoft.UI.Colors.Transparent));
        var mask = compositor.CreateMaskBrush();
        mask.Source = compositor.CreateSurfaceBrush(surface);
        mask.Mask = gradient;
        var sprite = compositor.CreateSpriteVisual();
        sprite.Brush = mask;
        ElementCompositionPreview.SetElementChildVisual(fade, sprite);
        return (surface, sprite);
    }

    /// <summary>Out of screen capture while on screen with the setting on; back in otherwise.</summary>
    private void UpdateShield()
    {
        if (IsOnScreen && HidesFromCapture)
        {
            var window = WidgetParts.WindowOf(this);
            if (window != shielded)
            {
                Unshield();
                CaptureShield.Hold(window);
                shielded = window;
            }
        }
        else
        {
            Unshield();
        }
    }

    private void Unshield()
    {
        if (shielded != IntPtr.Zero)
        {
            CaptureShield.Release(shielded);
            shielded = IntPtr.Zero;
        }
    }
}
