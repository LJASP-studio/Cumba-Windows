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

/// <summary>A volume or brightness change: its symbol on one side, a level bar on the other.</summary>
internal sealed class LevelPeek : PeekContent
{
    private readonly FontIcon icon = new() { FontFamily = new FontFamily(SymbolMap.FontFamily) };
    private readonly Grid bar = new() { Height = 7, Margin = new Thickness(8, 0, 14, 0), VerticalAlignment = VerticalAlignment.Center };
    private readonly Border track = new() { Background = PanelLook.White(0.18), CornerRadius = new CornerRadius(3.5) };
    private readonly Border fill = new() { CornerRadius = new CornerRadius(3.5), HorizontalAlignment = HorizontalAlignment.Left };
    private double level;

    public LevelPeek()
    {
        bar.Children.Add(track);
        bar.Children.Add(fill);
        bar.SizeChanged += (_, _) => UpdateFill();
        Trailing = new Grid { Children = { bar } };
    }

    public override FrameworkElement Leading => icon;
    public override FrameworkElement Trailing { get; }

    /// <param name="label">"Volume" or "Brightness", for Narrator.</param>
    public void Set(LevelGlyph glyph, double newLevel, string label)
    {
        icon.Glyph = IndicatorGlyphs.For(glyph);
        level = Math.Clamp(newLevel, 0, 1);
        AutomationProperties.SetName(icon, label);
        AutomationProperties.SetName(bar, $"{label} {Math.Round(level * 100)}%");
        UpdateFill();
    }

    public override void Apply(PeekStyle style)
    {
        icon.FontSize = Math.Max(14, style.Height * 0.46);
        icon.Foreground = style.Indicator;
        fill.Background = style.Indicator;
    }

    private void UpdateFill() => fill.Width = IndicatorMath.FillWidth(level, bar.ActualWidth);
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
        AutomationProperties.SetName(percentText, label);
        Leading = new Grid { Children = { ring } };
    }

    public override FrameworkElement Leading { get; }
    public override FrameworkElement Trailing => percentText;

    public void Set(int newPercent)
    {
        percent = Math.Clamp(newPercent, 0, 100);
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
        Set(percent);
    }
}

/// <summary>Microphone or camera in use: colored dots on one side, their symbols on the other.</summary>
internal sealed class PrivacyPeek : PeekContent
{
    private readonly StackPanel dots = new() { Orientation = Orientation.Horizontal, Spacing = 3, VerticalAlignment = VerticalAlignment.Center };
    private readonly StackPanel icons = new() { Orientation = Orientation.Horizontal, Spacing = 4, VerticalAlignment = VerticalAlignment.Center };
    private readonly (string Camera, string Microphone) labels;
    private PrivacyState state;
    private double iconSize = 11;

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
        var icon = new FontIcon { FontFamily = new FontFamily(SymbolMap.FontFamily), Glyph = glyph, Foreground = brush, FontSize = iconSize };
        AutomationProperties.SetName(icon, label);
        icons.Children.Add(icon);
    }

    public override void Apply(PeekStyle style)
    {
        iconSize = Math.Max(11, style.Height * 0.36);
        Set(state);
    }
}
