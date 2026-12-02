using System.Globalization;
using System.Numerics;
using Cumba.Core.Indicators;
using Cumba.Core.Themes;
using Cumba.Notch;
using Cumba.NotchPanel;
using Microsoft.UI.Composition;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;

namespace Cumba.Live;

/// <summary>Segoe Fluent Icons glyphs for the indicators.</summary>
internal static class IndicatorGlyphs
{
    public static string For(LevelGlyph glyph) => glyph switch
    {
        LevelGlyph.SpeakerSlash => "",
        LevelGlyph.SpeakerWave1 => "",
        LevelGlyph.SpeakerWave2 => "",
        LevelGlyph.SpeakerWave3 => "",
        LevelGlyph.SunMin => "",
        _ => "",
    };

    public const string Camera = "";
    public const string Microphone = "";
}

/// <summary>A low battery: a red ring on one side and the percentage on the other, until it's plugged in.</summary>
internal sealed class LowBatteryPeek : PeekContent
{
    private readonly Grid ring = new();
    private readonly TextBlock percentText = new() { FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center };
    private readonly CultureInfo culture;
    private readonly ShapeVisual shapes;
    private readonly CompositionEllipseGeometry trackGeometry;
    private readonly CompositionEllipseGeometry arcGeometry;
    private readonly CompositionSpriteShape arc;
    private int percent;
    private bool shown;
    private bool reducesMotion;

    public LowBatteryPeek(CultureInfo culture, string label)
    {
        this.culture = culture;
        var compositor = ElementCompositionPreview.GetElementVisual(ring).Compositor;
        shapes = compositor.CreateShapeVisual();
        trackGeometry = compositor.CreateEllipseGeometry();
        arcGeometry = compositor.CreateEllipseGeometry();
        var red = ThemeLook.SystemRed.ToColor();
        var track = compositor.CreateSpriteShape(trackGeometry);
        track.StrokeBrush = compositor.CreateColorBrush(ThemeLook.SystemRed.ToColor(0.25));
        track.StrokeThickness = 4;
        arc = compositor.CreateSpriteShape(arcGeometry);
        arc.StrokeBrush = compositor.CreateColorBrush(red);
        arc.StrokeThickness = 4;
        arc.StrokeStartCap = arc.StrokeEndCap = CompositionStrokeCap.Round;
        arc.RotationAngleInDegrees = -90;
        shapes.Shapes.Add(track);
        shapes.Shapes.Add(arc);
        ElementCompositionPreview.SetElementChildVisual(ring, shapes);
        percentText.Foreground = new SolidColorBrush(red);
        ElementCompositionPreview.SetIsTranslationEnabled(percentText, true);
        AutomationProperties.SetName(percentText, label);
        Leading = new Grid { Children = { ring } };
    }

    public override FrameworkElement Leading { get; }
    public override FrameworkElement Trailing => percentText;

    public void Set(int newPercent)
    {
        var previous = percent;
        percent = Math.Clamp(newPercent, 0, 100);
        if (shown && !reducesMotion && previous != percent)
        {
            Roll(down: percent < previous);
        }
        // The ellipse's path runs counterclockwise on screen; trimming its end keeps the arc
        // running clockwise from the top, as on the Mac.
        arcGeometry.TrimStart = 1 - percent / 100f;
        arcGeometry.TrimEnd = 1;
        percentText.Text = (percent / 100.0).ToString("P0", culture);
    }

    public override void Apply(PeekStyle style)
    {
        var size = (float)Math.Max(16, style.Height * 0.6);
        ring.Width = ring.Height = size;
        shapes.Size = new Vector2(size);
        var center = new Vector2(size / 2);
        // The Mac insets the circle by 2 and strokes it 4 wide.
        foreach (var geometry in new[] { trackGeometry, arcGeometry })
        {
            geometry.Center = center;
            geometry.Radius = new Vector2(size / 2 - 2);
        }
        arc.CenterPoint = center;
        percentText.FontSize = Math.Max(12, style.Height * 0.4);
        percentText.FontFamily = style.RoundedFont ?? FontFamily.XamlAutoFontFamily;
        reducesMotion = style.ReducesMotion;
        Set(percent);
    }

    public override void SetShown(bool isShown) => shown = isShown;

    /// <summary>The new number rolls in, as the Mac's numeric text: from above as it falls, from below as it rises.</summary>
    private void Roll(bool down)
    {
        var visual = ElementCompositionPreview.GetElementVisual(percentText);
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
}

/// <summary>Microphone or camera in use: colored dots on one side, their symbols on the other.</summary>
internal sealed class PrivacyPeek : PeekContent
{
    private readonly StackPanel dots = new() { Orientation = Orientation.Horizontal, Spacing = 3, VerticalAlignment = VerticalAlignment.Center };
    private readonly StackPanel icons = new() { Orientation = Orientation.Horizontal, Spacing = 4, VerticalAlignment = VerticalAlignment.Center };
    private readonly (string Camera, string Microphone) labels;
    /// <summary>The Mac's caption size: the symbols stay small however tall the notch is.</summary>
    private const double IconSize = 10;
    private PrivacyState state;

    /// <param name="cameraLabel">"Camera in use", for Narrator.</param>
    /// <param name="microphoneLabel">"Microphone in use", for Narrator.</param>
    public PrivacyPeek(string cameraLabel, string microphoneLabel)
    {
        labels = (cameraLabel, microphoneLabel);
        Leading = new Grid { Children = { dots } };
        Trailing = new Grid { Children = { icons } };
    }

    public override FrameworkElement Leading { get; }
    public override FrameworkElement Trailing { get; }

    public void Set(PrivacyState newState)
    {
        state = newState;
        dots.Children.Clear();
        icons.Children.Clear();
        if (state.Camera)
        {
            Add(ThemeLook.SystemGreen, IndicatorGlyphs.Camera, labels.Camera);
        }
        if (state.Microphone)
        {
            Add(ThemeLook.SystemOrange, IndicatorGlyphs.Microphone, labels.Microphone);
        }
    }

    private void Add(HexColor color, string glyph, string label)
    {
        var brush = new SolidColorBrush(color.ToColor());
        dots.Children.Add(new Ellipse { Width = 7, Height = 7, Fill = brush });
        var icon = new FontIcon { FontFamily = new FontFamily(SymbolMap.FontFamily), Glyph = glyph, Foreground = brush, FontSize = IconSize };
        AutomationProperties.SetName(icon, label);
        icons.Children.Add(icon);
    }

    public override void Apply(PeekStyle style)
    {
    }
}
