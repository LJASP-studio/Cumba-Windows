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
    /// One keyframe animation per bar on the compositor; stopped while off screen or when
    /// Windows' animation effects are off.
    /// </summary>
    private void Animate()
    {
        var moves = shown && style is { ReducesMotion: false };
        for (var i = 0; i < bars.Count; i++)
        {
            var visual = ElementCompositionPreview.GetElementVisual(bars[i]);
            visual.StopAnimation("Opacity");
            visual.Opacity = 1;
            if (!moves)
            {
                continue;
            }
            var compositor = visual.Compositor;
            var pulse = compositor.CreateScalarKeyFrameAnimation();
            var step = 1f / (bars.Count + 3);
            var at = step * i;
            pulse.InsertKeyFrame(0, 0.35f);
            if (at > 0)
            {
                pulse.InsertKeyFrame(at, 0.35f);
            }
            pulse.InsertKeyFrame(at + step, 1f);
            pulse.InsertKeyFrame(Math.Min(1, at + 3 * step), 0.35f);
            pulse.InsertKeyFrame(1, 0.35f);
            pulse.Duration = TimeSpan.FromSeconds(1.2);
            pulse.IterationBehavior = AnimationIterationBehavior.Forever;
            visual.StartAnimation("Opacity", pulse);
        }
    }
}

/// <summary>Album art with rounded corners, or the source's symbol on a faint square.</summary>
internal sealed class Artwork : Grid
{
    private readonly Border image = new();
    private readonly Border placeholder = new() { Background = PanelLook.White(0.12) };
    private readonly FontIcon symbol = new() { FontFamily = new FontFamily(SymbolMap.FontFamily) };

    public Artwork()
    {
        placeholder.Child = symbol;
        Children.Add(placeholder);
        Children.Add(image);
        AutomationProperties.SetAccessibilityView(this, Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw);
    }

    public static string SourceGlyph(MediaSource source) => source switch
    {
        MediaSource.Spotify => "",
        MediaSource.Browser => "",
        _ => "",
    };

    public void Resize(double size, double cornerRadius)
    {
        Width = Height = size;
        image.CornerRadius = placeholder.CornerRadius = new CornerRadius(cornerRadius);
        symbol.FontSize = Math.Max(8, size * 0.45);
    }

    public void Set(MediaSource source, ImageSource? picture)
    {
        symbol.Glyph = SourceGlyph(source);
        image.Background = picture is null ? null : new ImageBrush { ImageSource = picture, Stretch = Stretch.UniformToFill };
        placeholder.Visibility = picture is null ? Visibility.Visible : Visibility.Collapsed;
    }
}
