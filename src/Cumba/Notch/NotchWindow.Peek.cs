using Cumba.Core.Notch;
using Cumba.Live;
using Cumba.Shell;
using Microsoft.UI.Composition;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;

namespace Cumba.Notch;

/// <summary>
/// The live activity beside the closed notch: one view on each side of the notch's middle,
/// clipped to the shape so it grows out with it, shown only in the peek state.
/// </summary>
internal sealed partial class NotchWindow
{
    private readonly Grid peekRow = new()
    {
        HorizontalAlignment = HorizontalAlignment.Left,
        VerticalAlignment = VerticalAlignment.Top,
        IsHitTestVisible = false,
    };
    private readonly Border leadingSlot = new();
    private readonly Border trailingSlot = new();
    private Visual? peekVisual;
    private PeekContent? peekShown;
    private LevelPeek? sample;
    private bool peekVisible;

    private void SetUpPeek(Compositor compositor)
    {
        foreach (var width in new[] { new GridLength(1, GridUnitType.Star), GridLength.Auto, new GridLength(NotchGeometry.BaseNotch.Width), GridLength.Auto, new GridLength(1, GridUnitType.Star) })
        {
            peekRow.ColumnDefinitions.Add(new ColumnDefinition { Width = width });
        }
        Grid.SetColumn(leadingSlot, 1);
        Grid.SetColumn(trailingSlot, 3);
        peekRow.Children.Add(leadingSlot);
        peekRow.Children.Add(trailingSlot);
        peekVisual = ElementCompositionPreview.GetElementVisual(peekRow);
        peekVisual.Clip = compositor.CreateGeometricClip(motion.Body("0"));
        peekVisual.Opacity = 0;
        live.Changed += OnLiveChanged;
    }

    /// <summary>The notch's height or side width changed.</summary>
    private void LayoutPeek()
    {
        peekRow.Width = geometry.CanvasSize.Width;
        peekRow.Height = geometry.ClosedSize.Height;
        leadingSlot.Width = trailingSlot.Width = geometry.PeekSideWidth;
        ApplyPeekStyle();
    }

    private void ApplyPeekStyle() =>
        peekShown?.Apply(PeekStyle.For(model.Theme, geometry.ClosedSize.Height, !model.Look.AnimationsEnabled));

    private void OnLiveChanged()
    {
        driver.Send(live.Current is null ? NotchEvent.LiveActivityEnded : NotchEvent.LiveActivityStarted);
        RefreshPeek();
        UpdatePeek(animate: true);
    }

    /// <summary>What shows beside the notch: a sample level while Settings previews it, else the live activity.</summary>
    private PeekContent? PeekToShow
    {
        get
        {
            if (model.Preview != PanelPreview.Peek)
            {
                return live.Current;
            }
            if (sample is null)
            {
                sample = new LevelPeek();
                sample.Set(Core.Indicators.LevelGlyph.SpeakerWave2, 0.6, model.Strings["Volume"]);
            }
            return sample;
        }
    }

    private void RefreshPeek()
    {
        var content = PeekToShow;
        // When the last activity ends its views stay to fade out as the notch closes.
        if (content is not null && content != peekShown)
        {
            peekShown?.SetShown(false);
            leadingSlot.Child = content.Leading;
            trailingSlot.Child = content.Trailing;
            peekShown = content;
            peekVisible = false;
            ApplyPeekStyle();
        }
    }

    /// <summary>The views fade in once the shape has grown out, and out at once when it changes state.</summary>
    private void UpdatePeek(bool animate)
    {
        if (peekVisual is null)
        {
            return;
        }
        var visible = shown == NotchState.Peek && PeekToShow is not null;
        if (visible == peekVisible && animate)
        {
            return;
        }
        peekVisible = visible;
        peekShown?.SetShown(visible);
        peekVisual.StopAnimation("Opacity");
        if (!animate || !model.Look.AnimationsEnabled)
        {
            peekVisual.Opacity = visible ? 1 : 0;
            return;
        }
        peekVisual.StartAnimation("Opacity", visible ? motion.Ease(1, 0.2, delay: 0.08) : EaseIn(0, 0.1));
        Log.Write($"peek {(visible ? "shown" : "hidden")}");
    }
}
