using System.Numerics;
using Cumba.Core.Media;
using Cumba.NotchPanel;
using Microsoft.UI.Composition;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Media;

namespace Cumba.Live;

/// <summary>Something playing: its artwork on one side, a moving waveform on the other.</summary>
internal sealed class MediaPeek : PeekContent
{
    /// <summary>Bar heights of the waveform, as parts of its height; like the Mac's waveform symbol.</summary>
    private static readonly double[] Bars = [0.38, 0.7, 1, 0.58, 0.84, 0.46, 0.3];

    private readonly Artwork artwork = new();
    private readonly StackPanel wave = new() { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
    private readonly List<Border> bars = [];
    private PeekStyle? style;
    private bool shown;
    private CompositionPropertySet? driver;

    public MediaPeek(string playingLabel)
    {
        foreach (var _ in Bars)
        {
            var bar = new Border { VerticalAlignment = VerticalAlignment.Center };
            bars.Add(bar);
            wave.Children.Add(bar);
        }
        AutomationProperties.SetName(wave, playingLabel);
        Leading = new Grid { Children = { artwork } };
        Trailing = new Grid { Children = { wave } };
    }

    public override FrameworkElement Leading { get; }
    public override FrameworkElement Trailing { get; }

    public void Set(NowPlaying nowPlaying, ImageSource? image) => artwork.Set(nowPlaying.Source, image);

    public override void Apply(PeekStyle newStyle)
    {
        style = newStyle;
        artwork.Animates = !newStyle.ReducesMotion;
        artwork.Resize(Math.Max(18, newStyle.Height - 10), 6);
        var size = Math.Max(13, newStyle.Height * 0.5);
        var width = Math.Max(2, Math.Round(size * 0.1));
        wave.Spacing = Math.Max(1.5, Math.Round(size * 0.08));
        for (var i = 0; i < bars.Count; i++)
        {
            bars[i].Width = width;
            bars[i].Height = Math.Max(width, Math.Round(size * 0.8 * Bars[i]));
            bars[i].CornerRadius = new CornerRadius(width / 2);
            bars[i].Background = newStyle.Foreground;
        }
        Animate();
    }

    public override void SetShown(bool isShown)
    {
        shown = isShown;
        Animate();
    }

    /// <summary>
    /// The Mac's "variable color" effect: the bars light up one after another, over and over.
    /// One stepped counter on the compositor drives every bar through an expression, so the
    /// picture changes a few times a second instead of on every screen refresh; stopped while
    /// off screen or when Windows' animation effects are off.
    /// </summary>
    private void Animate()
    {
        var moves = shown && style is { ReducesMotion: false };
        var compositor = ElementCompositionPreview.GetElementVisual(wave).Compositor;
        if (driver is null)
        {
            driver = compositor.CreatePropertySet();
            driver.InsertScalar("Step", -10);
        }
        driver.StopAnimation("Step");
        driver.InsertScalar("Step", -10);
        for (var i = 0; i < bars.Count; i++)
        {
            var visual = ElementCompositionPreview.GetElementVisual(bars[i]);
            visual.StopAnimation("Opacity");
            visual.Opacity = 1;
            if (moves)
            {
                // Lit for two steps after its turn comes, dim otherwise.
                var lit = compositor.CreateExpressionAnimation($"(d.Step > {i} && d.Step <= {i + 2}) ? 1 : 0.35");
                lit.SetReferenceParameter("d", driver);
                visual.StartAnimation("Opacity", lit);
            }
        }
        if (!moves)
        {
            return;
        }
        var slots = bars.Count + 3;
        var count = compositor.CreateScalarKeyFrameAnimation();
        var hold = compositor.CreateStepEasingFunction(1);
        for (var slot = 0; slot <= slots; slot++)
        {
            count.InsertKeyFrame((float)slot / slots, slot, hold);
        }
        count.Duration = TimeSpan.FromSeconds(1.5);
        count.IterationBehavior = AnimationIterationBehavior.Forever;
        driver.StartAnimation("Step", count);
    }
}

/// <summary>
/// Album art with rounded corners, or the source's symbol on a faint square. As on the Mac,
/// the art fades in over 0.2 s, and a large one (over 30) casts a soft shadow.
/// </summary>
internal sealed class Artwork : Grid
{
    private readonly Grid shadowHost = new();
    private readonly Border image = new();
    private readonly Border placeholder = new() { Background = PanelLook.White(0.12) };
    private readonly FontIcon symbol = new() { FontFamily = new FontFamily(SymbolMap.FontFamily) };
    private ImageSource? picture;
    private SpriteVisual? shadow;
    private ShapeVisual? shadowShape;
    private CompositionRoundedRectangleGeometry? shadowGeometry;
    private CompositionVisualSurface? shadowSurface;

    public Artwork()
    {
        placeholder.Child = symbol;
        Children.Add(shadowHost);
        Children.Add(placeholder);
        Children.Add(image);
        AutomationProperties.SetAccessibilityView(this, Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw);
    }

    /// <summary>The Mac's source symbols, in Segoe Fluent Icons.</summary>
    public static string SourceGlyph(MediaSource source) => source switch
    {
        MediaSource.Spotify => "\uE93E",
        MediaSource.Music => "\uEC4F",
        MediaSource.YouTube => "\uE714",
        MediaSource.YouTubeMusic => "\uE8D6",
        MediaSource.Browser => "\uE774",
        _ => "\uE768",
    };

    /// <summary>False while Windows' animation effects are off: the art appears at once.</summary>
    public bool Animates { get; set; } = true;

    public void Resize(double size, double cornerRadius)
    {
        Width = Height = size;
        image.CornerRadius = placeholder.CornerRadius = new CornerRadius(cornerRadius);
        symbol.FontSize = Math.Max(8, size * 0.45);
        UpdateShadow(size, cornerRadius);
    }

    public void Set(MediaSource source, ImageSource? newPicture)
    {
        symbol.Glyph = SourceGlyph(source);
        var arrived = newPicture is not null && newPicture != picture;
        picture = newPicture;
        image.Background = newPicture is null ? null : new ImageBrush { ImageSource = newPicture, Stretch = Stretch.UniformToFill };
        placeholder.Visibility = newPicture is null ? Visibility.Visible : Visibility.Collapsed;
        if (arrived && Animates)
        {
            SymbolMotion.FadeIn(image);
        }
    }

    /// <summary>The Mac's shadow (black, 35 %, radius 6, 3 down) in the art's own rounded shape.</summary>
    private void UpdateShadow(double size, double cornerRadius)
    {
        if (size <= 30)
        {
            if (shadow is not null)
            {
                shadow.IsVisible = false;
            }
            return;
        }
        if (shadow is null)
        {
            var compositor = ElementCompositionPreview.GetElementVisual(shadowHost).Compositor;
            shadowGeometry = compositor.CreateRoundedRectangleGeometry();
            var shape = compositor.CreateSpriteShape(shadowGeometry);
            shape.FillBrush = compositor.CreateColorBrush(Microsoft.UI.Colors.Black);
            shadowShape = compositor.CreateShapeVisual();
            shadowShape.Shapes.Add(shape);
            shadowSurface = compositor.CreateVisualSurface();
            shadowSurface.SourceVisual = shadowShape;
            var drop = compositor.CreateDropShadow();
            drop.Color = Microsoft.UI.Colors.Black;
            drop.Opacity = 0.35f;
            drop.BlurRadius = 9;
            drop.Offset = new Vector3(0, 3, 0);
            drop.Mask = compositor.CreateSurfaceBrush(shadowSurface);
            shadow = compositor.CreateSpriteVisual();
            shadow.Brush = compositor.CreateColorBrush(Microsoft.UI.Colors.Transparent);
            shadow.Shadow = drop;
            ElementCompositionPreview.SetElementChildVisual(shadowHost, shadow);
        }
        var area = new Vector2((float)size);
        shadowGeometry!.Size = area;
        shadowGeometry.CornerRadius = new Vector2((float)cornerRadius);
        shadowShape!.Size = area;
        shadowSurface!.SourceSize = area;
        shadow.Size = area;
        shadow.IsVisible = true;
    }
}
