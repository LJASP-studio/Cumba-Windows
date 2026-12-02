using System.Numerics;
using Cumba.Core.Notch;
using Cumba.Core.Welcome;
using Microsoft.UI.Composition;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using Windows.UI;

namespace Cumba.Notch;

/// <summary>
/// "hello" written under the notch, as the Mac's greeting: the compositor trims the stroke
/// open, so the pen stays smooth while Cumba is busy starting. A soft glow of the same
/// colors lies under the ink. Without animations the word fades in instead.
/// </summary>
internal sealed partial class HelloStroke : Grid
{
    /// <summary>The Mac's greeting colors, from left to right.</summary>
    private static readonly Color[] Ink =
    [
        Rgb(0.36, 0.78, 1), Rgb(0.56, 0.5, 1), Rgb(0.95, 0.42, 0.75), Rgb(1, 0.58, 0.35), Rgb(1, 0.82, 0.35),
    ];

    /// <summary>The ink, then wider and fainter strokes under it for the Mac's blurred glow (radius 6, 70 %).</summary>
    private static readonly (float Width, float Alpha)[] Strokes = [(29, 0.05f), (21, 0.07f), (13, 0.1f), (5, 1)];

    private readonly Compositor compositor;
    private readonly ShapeVisual shapes;
    private readonly List<CompositionPathGeometry> geometries = [];

    public HelloStroke(string label)
    {
        var size = NotchGeometry.HelloSize;
        Width = size.Width;
        Height = size.Height;
        IsHitTestVisible = false;
        HorizontalAlignment = HorizontalAlignment.Left;
        VerticalAlignment = VerticalAlignment.Top;
        AutomationProperties.SetName(this, label);
        compositor = ElementCompositionPreview.GetElementVisual(this).Compositor;
        shapes = compositor.CreateShapeVisual();
        shapes.Size = new Vector2((float)size.Width, (float)size.Height);
        shapes.Opacity = 0;
        try
        {
            var path = Interop.GeometrySource.Path(HelloShape.Fitted((float)size.Width, (float)size.Height));
            foreach (var (width, alpha) in Strokes)
            {
                var geometry = compositor.CreatePathGeometry(path);
                geometry.TrimEnd = 0;
                var shape = compositor.CreateSpriteShape(geometry);
                shape.StrokeBrush = Gradient((float)size.Width, (float)size.Height / 2, alpha);
                shape.StrokeThickness = width;
                shape.StrokeStartCap = shape.StrokeEndCap = CompositionStrokeCap.Round;
                shape.StrokeLineJoin = CompositionStrokeLineJoin.Round;
                shapes.Shapes.Add(shape);
                geometries.Add(geometry);
            }
        }
        catch (Exception e)
        {
            // Without the word the notch still opens and closes; nothing else depends on it.
            Shell.Log.Write($"hello not drawn: {e.GetType().Name} {e.Message}");
        }
        ElementCompositionPreview.SetElementChildVisual(this, shapes);
    }

    /// <summary>Writes the word from the start, after the Mac's short wait.</summary>
    public void Play(bool reduceMotion)
    {
        shapes.StopAnimation("Opacity");
        if (reduceMotion)
        {
            foreach (var geometry in geometries)
            {
                geometry.StopAnimation("TrimEnd");
                geometry.TrimEnd = 1;
            }
            var fade = compositor.CreateScalarKeyFrameAnimation();
            fade.InsertKeyFrame(0, 0);
            fade.InsertKeyFrame(1, 1, compositor.CreateLinearEasingFunction());
            fade.Duration = TimeSpan.FromSeconds(0.5);
            fade.DelayTime = HelloShape.Delay;
            fade.DelayBehavior = AnimationDelayBehavior.SetInitialValueBeforeDelay;
            shapes.StartAnimation("Opacity", fade);
            return;
        }
        shapes.Opacity = 1;
        var writing = compositor.CreateScalarKeyFrameAnimation();
        var linear = compositor.CreateLinearEasingFunction();
        foreach (var key in HelloShape.Keys())
        {
            writing.InsertKeyFrame(key.Time, key.Length, linear);
        }
        writing.Duration = HelloShape.WritingTime;
        writing.DelayTime = HelloShape.Delay;
        writing.DelayBehavior = AnimationDelayBehavior.SetInitialValueBeforeDelay;
        foreach (var geometry in geometries)
        {
            geometry.TrimEnd = 0;
            geometry.StartAnimation("TrimEnd", writing);
        }
    }

    /// <summary>Fades the word out as the notch closes again (0.3 s, as on the Mac).</summary>
    public void Hide()
    {
        var fade = compositor.CreateScalarKeyFrameAnimation();
        fade.InsertKeyFrame(1, 0, compositor.CreateCubicBezierEasingFunction(new Vector2(0, 0), new Vector2(0.58f, 1)));
        fade.Duration = TimeSpan.FromSeconds(0.3);
        shapes.StartAnimation("Opacity", fade);
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

    /// <summary>The ink runs across the whole box, as the Mac's gradient layer fills its view.</summary>
    private CompositionLinearGradientBrush Gradient(float width, float middle, float alpha)
    {
        var brush = compositor.CreateLinearGradientBrush();
        brush.MappingMode = CompositionMappingMode.Absolute;
        brush.StartPoint = new Vector2(0, middle);
        brush.EndPoint = new Vector2(width, middle);
        for (var i = 0; i < Ink.Length; i++)
        {
            var color = Ink[i];
            color.A = (byte)Math.Round(alpha * 255);
            brush.ColorStops.Add(compositor.CreateColorGradientStop(i / (float)(Ink.Length - 1), color));
        }
        return brush;
    }

    private static Color Rgb(double r, double g, double b) =>
        Color.FromArgb(255, (byte)Math.Round(r * 255), (byte)Math.Round(g * 255), (byte)Math.Round(b * 255));

    /// <summary>An image to Narrator, named "Hello", as the Mac's.</summary>
    private sealed partial class Peer(FrameworkElement owner) : FrameworkElementAutomationPeer(owner)
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Image;

        protected override string GetClassNameCore() => nameof(HelloStroke);

        protected override bool IsControlElementCore() => true;
    }
}
