using Cumba.Core.Notch;
using Cumba.Core.Themes;
using Cumba.Live;
using Cumba.Shell;
using Microsoft.UI.Composition;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;

namespace Cumba.Notch;

/// <summary>
/// The live activity beside the closed notch: one view on each side of the notch's middle,
/// clipped to the shape so it grows out with it, shown only in the peek state. A
/// notification (an agent is done, asks or waits) opens under it, as on the Mac, and folds
/// after a few seconds; resting on it doesn't open the panel, so its button can be clicked.
/// </summary>
internal sealed partial class NotchWindow
{
    private readonly Grid peekRow = new()
    {
        HorizontalAlignment = HorizontalAlignment.Left,
        VerticalAlignment = VerticalAlignment.Top,
        IsHitTestVisible = false,
    };
    /// <summary>The notification's card under the peek row, across the canvas like the row.</summary>
    private readonly Grid noticeLayer = new()
    {
        HorizontalAlignment = HorizontalAlignment.Left,
        VerticalAlignment = VerticalAlignment.Top,
    };
    private Visual? noticeVisual;
    private LiveNotification? noticeShown;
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
        noticeVisual = ElementCompositionPreview.GetElementVisual(noticeLayer);
        noticeVisual.Clip = compositor.CreateGeometricClip(motion.Body("0"));
        noticeVisual.Opacity = 0;
        noticeLayer.Visibility = Visibility.Collapsed;
        live.Changed += OnLiveChanged;
    }

    /// <summary>The notch's height or side width changed.</summary>
    private void LayoutPeek()
    {
        peekRow.Width = geometry.CanvasSize.Width;
        peekRow.Height = geometry.ClosedSize.Height;
        noticeLayer.Width = geometry.CanvasSize.Width;
        noticeLayer.Padding = new Thickness(0, geometry.ClosedSize.Height, 0, 0);
        leadingSlot.Width = trailingSlot.Width = geometry.PeekSideWidth;
        ApplyPeekStyle();
    }

    private void ApplyPeekStyle() =>
        peekShown?.Apply(PeekStyle.For(model.Theme, geometry.ClosedSize.Height, !model.Look.AnimationsEnabled));

    private void OnLiveChanged()
    {
        driver.Send(live.Current is null ? NotchEvent.LiveActivityEnded : NotchEvent.LiveActivityStarted);
        RefreshPeek();
        RefreshNotice();
        UpdatePeek(animate: true);
    }

    /// <summary>A notification came, changed or folded: the peek grows or shrinks around it.</summary>
    private void RefreshNotice()
    {
        var notification = model.Preview == PanelPreview.Peek ? null : live.CurrentNotification;
        driver.IsShowingNotification = notification is not null;
        if (notification != noticeShown)
        {
            noticeShown = notification;
            noticeLayer.Children.Clear();
            if (notification is not null)
            {
                var card = NotificationCard.Build(notification, () => driver.Send(NotchEvent.Clicked));
                card.Width = Core.Notch.NotchGeometry.NotificationWidth;
                card.HorizontalAlignment = HorizontalAlignment.Center;
                noticeLayer.Children.Add(card);
                Log.Write($"notification shown");
            }
        }
        var showsNotice = notification is not null;
        if (geometry.ShowsNotification != showsNotice)
        {
            geometry = geometry with { ShowsNotification = showsNotice };
            if (shown == NotchState.Peek)
            {
                MoveShape(ThemeLook.SpringFor(model.Theme, opening: false), jump: !model.Look.AnimationsEnabled);
            }
            else
            {
                UpdateRegion();
            }
        }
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
                sample = new LevelPeek(model.Strings.Culture);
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
        UpdateNotice(animate);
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

    /// <summary>The card fades in under the grown peek, and out as the notch moves on.</summary>
    private void UpdateNotice(bool animate)
    {
        if (noticeVisual is null)
        {
            return;
        }
        var visible = shown == NotchState.Peek && noticeShown is not null;
        noticeLayer.IsHitTestVisible = visible;
        if (visible)
        {
            noticeLayer.Visibility = Visibility.Visible;
        }
        noticeVisual.StopAnimation("Opacity");
        if (!animate || !model.Look.AnimationsEnabled)
        {
            noticeVisual.Opacity = visible ? 1 : 0;
            noticeLayer.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
            return;
        }
        noticeVisual.StartAnimation("Opacity", visible ? motion.Ease(1, 0.25, delay: 0.12) : EaseIn(0, 0.1));
    }
}
