using Cumba.Core.Media;
using Cumba.NotchPanel;
using Microsoft.UI.Composition;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Input;

namespace Cumba.Widgets;

/// <summary>
/// The thin progress bar under a track, with its two times; a click moves the position when
/// the player allows it, with the hand pointer. A player that can't seek gets a faded bar
/// instead of a click that does nothing. The fill steps forward once a second on the
/// compositor from the last known position, and the times change with it, only while the
/// panel is open.
/// </summary>
internal sealed partial class MediaProgress : StackPanel
{
    private readonly SeekBar bar = new() { Height = 4, Background = PanelLook.Clear };
    private readonly Microsoft.UI.Xaml.Controls.Border track = new() { CornerRadius = new CornerRadius(2), Background = PanelLook.White(0.2) };
    private readonly Microsoft.UI.Xaml.Controls.Border fill = new() { CornerRadius = new CornerRadius(2) };
    private readonly TextBlock elapsed = new();
    private readonly TextBlock total = new() { HorizontalAlignment = HorizontalAlignment.Right };
    private readonly InsetClip clip;
    private readonly Microsoft.UI.Dispatching.DispatcherQueueTimer tick;
    private NowPlaying? nowPlaying;
    private bool onScreen;

    public MediaProgress(string label)
    {
        Spacing = 2;
        bar.Children.Add(track);
        bar.Children.Add(fill);
        var times = new Grid();
        times.Children.Add(elapsed);
        times.Children.Add(total);
        Children.Add(bar);
        Children.Add(times);
        var visual = ElementCompositionPreview.GetElementVisual(fill);
        clip = visual.Compositor.CreateInsetClip();
        visual.Clip = clip;
        bar.SizeChanged += (_, _) => Restart();
        bar.PointerPressed += OnPressed;
        tick = DispatcherQueue.CreateTimer();
        tick.Interval = TimeSpan.FromSeconds(1);
        tick.Tick += (_, _) => ShowTimes();
        AutomationProperties.SetName(this, label);
    }

    /// <summary>Asked to move to a position, from a click on the bar.</summary>
    public event Action<TimeSpan>? Seek;

    public void Apply(PanelLook look)
    {
        fill.Background = look.Accent;
        foreach (var text in new[] { elapsed, total })
        {
            text.FontSize = look.Size(9);
            text.Foreground = look.Secondary;
            // Segoe UI's figures are all one width, so the times don't jitter as they count.
            text.FontFamily = look.Font ?? Microsoft.UI.Xaml.Media.FontFamily.XamlAutoFontFamily;
        }
    }

    public void Set(NowPlaying? next)
    {
        nowPlaying = next;
        Visibility = next?.Duration is { } d && d > TimeSpan.Zero ? Visibility.Visible : Visibility.Collapsed;
        var seeks = next is { CanSeek: true };
        bar.Opacity = seeks ? 1 : 0.45;
        bar.Seeks = seeks;
        Restart();
    }

    public void SetOnScreen(bool shown)
    {
        onScreen = shown;
        Restart();
    }

    /// <summary>The fill from where the track is now towards the end, at the speed it plays.</summary>
    private void Restart()
    {
        ShowTimes();
        var width = (float)bar.ActualWidth;
        clip.StopAnimation("RightInset");
        if (nowPlaying is not { Duration: { } duration } n || width <= 0)
        {
            clip.RightInset = width;
            tick.Stop();
            return;
        }
        var now = DateTimeOffset.Now;
        var progress = n.Progress(now) ?? 0;
        clip.RightInset = (float)(width * (1 - progress));
        if (!onScreen || !n.IsPlaying)
        {
            tick.Stop();
            return;
        }
        var remaining = duration - (n.CurrentPosition(now) ?? TimeSpan.Zero);
        if (remaining > TimeSpan.FromMilliseconds(50))
        {
            var compositor = clip.Compositor;
            var move = compositor.CreateScalarKeyFrameAnimation();
            move.InsertKeyFrame(0, clip.RightInset);
            // One step a second, as the Mac redraws it: a few frames instead of one per refresh.
            var steps = (int)Math.Clamp(Math.Ceiling(remaining.TotalSeconds), 1, int.MaxValue);
            move.InsertKeyFrame(1, 0, compositor.CreateStepEasingFunction(steps));
            move.Duration = remaining;
            clip.StartAnimation("RightInset", move);
        }
        tick.Start();
    }

    private void ShowTimes()
    {
        if (nowPlaying is not { Duration: { } duration } n)
        {
            return;
        }
        var position = n.CurrentPosition(DateTimeOffset.Now) ?? TimeSpan.Zero;
        elapsed.Text = NowPlaying.FormatTime(position);
        total.Text = NowPlaying.FormatTime(duration);
        AutomationProperties.SetItemStatus(this, elapsed.Text);
    }

    private void OnPressed(object sender, PointerRoutedEventArgs e)
    {
        if (nowPlaying is not { CanSeek: true, Duration: { } duration } || bar.ActualWidth <= 0)
        {
            return;
        }
        e.Handled = true;
        var x = e.GetCurrentPoint(bar).Position.X;
        Seek?.Invoke(duration * Math.Clamp(x / bar.ActualWidth, 0, 1));
    }

    /// <summary>The bar, with the hand pointer only where a click seeks.</summary>
    private sealed partial class SeekBar : Grid
    {
        public bool Seeks
        {
            set => ProtectedCursor = value ? Microsoft.UI.Input.InputSystemCursor.Create(Microsoft.UI.Input.InputSystemCursorShape.Hand) : null;
        }
    }
}
