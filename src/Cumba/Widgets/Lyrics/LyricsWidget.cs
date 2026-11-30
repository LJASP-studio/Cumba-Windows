using System.Numerics;
using Cumba.Core.Localization;
using Cumba.Core.Lyrics;
using Cumba.NotchPanel;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using Windows.UI.ViewManagement;

namespace Cumba.Widgets;

/// <summary>
/// Synced lyrics for the song that's playing (LRCLIB): the line being sung between the one
/// before and the ones after; alone in its tab, more lines and the song's name. The next
/// line change is one timer, set again whenever the player reports a new position, so
/// nothing runs per frame; the lines slide up on the compositor. Songs with only plain
/// lyrics show them to scroll through.
/// </summary>
internal sealed class LyricsWidget : PanelWidget
{
    private static readonly UISettings WindowsUi = new();

    private readonly Localizer strings;
    private readonly LyricsFeed feed;
    private readonly DispatcherQueueTimer timer;
    /// <summary>The synced lines' rows, top to bottom, while they're shown.</summary>
    private TextBlock[]? rows;
    private StackPanel? lines;
    private LyricsResult? shownResult;
    private LyricsState shownState = (LyricsState)(-1);
    private int shownIndex = int.MinValue;

    public static WidgetInfo Info { get; } = new(
        "lyrics", "win-lyrics-title", "win-lyrics-summary", "quote.bubble",
        WidgetRegistry.Rgb(0x40, 0xC8, 0xE0), c => new LyricsWidget(c), Preferences.LyricsSettings.Build);

    public LyricsWidget(WidgetContext context)
    {
        strings = context.Strings;
        feed = context.Services.Get<LyricsFeed>();
        timer = DispatcherQueue.CreateTimer();
        timer.IsRepeating = false;
        timer.Tick += (_, _) => Sync(animate: true);
        feed.Changed += OnFeedChanged;
    }

    public override void Close()
    {
        feed.Changed -= OnFeedChanged;
        feed.SetOnScreen(this, false);
        timer.Stop();
    }

    protected override void OnScreenChanged()
    {
        feed.SetOnScreen(this, IsOnScreen);
        Sync(animate: false);
    }

    /// <summary>A new song or answer builds the view again; a new position only moves the lines.</summary>
    private void OnFeedChanged()
    {
        if (feed.State != shownState || feed.Result != shownResult)
        {
            Render();
        }
        else
        {
            Sync(animate: false);
        }
    }

    protected override void Render()
    {
        if (Look is not { } look)
        {
            return;
        }
        Children.Clear();
        rows = null;
        lines = null;
        shownIndex = int.MinValue;
        shownState = feed.State;
        shownResult = feed.Result;
        timer.Stop();
        var track = feed.Track;
        var result = feed.Result;
        if (track is null || feed.State == LyricsState.NoTrack)
        {
            Children.Add(Message(look, strings["Nothing is playing."]));
            return;
        }
        switch (feed.State)
        {
            case LyricsState.Ready when result is { Kind: LyricsKind.Synced }:
                Children.Add(Synced(look, track.Title));
                Sync(animate: false);
                return;
            case LyricsState.Ready when result is { Kind: LyricsKind.Plain, Plain: { } plain }:
                Children.Add(Plain(look, plain));
                return;
            case LyricsState.Ready when result is { Kind: LyricsKind.Instrumental }:
                Children.Add(Message(look, strings["win-lyrics-instrumental"], track.Title));
                return;
            case LyricsState.Ready:
                Children.Add(Message(look, strings["win-lyrics-none"], track.Title));
                return;
            case LyricsState.Failed:
                Children.Add(Message(look, strings["win-lyrics-unavailable"], track.Title));
                return;
            default:
                var loading = Message(look, null, track.Title);
                loading.Children.Add(FeedWidgetParts.Spinner(look));
                Children.Add(loading);
                return;
        }
    }

    /// <summary>The header, the song's name and a short note (or nothing, for a spinner below).</summary>
    private StackPanel Message(PanelLook look, string? note, string? title = null)
    {
        var stack = new StackPanel { Spacing = 6 };
        stack.Children.Add(FeedWidgetParts.Header(look, SymbolMap.Glyph("quote.bubble", filled: true), strings["win-lyrics-title"],
            WidgetRegistry.Rgb(0x40, 0xC8, 0xE0)));
        if (title is { Length: > 0 })
        {
            stack.Children.Add(FeedWidgetParts.Label(look, title, PanelLook.Callout, look.Foreground, FontWeights.SemiBold));
        }
        if (note is not null)
        {
            stack.Children.Add(FeedWidgetParts.Note(look, note));
        }
        return stack;
    }

    /// <summary>Three rows (five alone in the tab), the middle one the line being sung.</summary>
    private Grid Synced(PanelLook look, string title)
    {
        var count = IsDetailed ? 5 : 3;
        rows = new TextBlock[count];
        lines = new StackPanel { Spacing = 4, VerticalAlignment = VerticalAlignment.Center };
        for (var i = 0; i < count; i++)
        {
            var current = i == count / 2;
            var row = FeedWidgetParts.Label(look, "", current ? (IsDetailed ? PanelLook.Body : PanelLook.Callout) : PanelLook.Caption,
                current ? look.Foreground : look.Secondary, current ? FontWeights.SemiBold : FontWeights.Normal);
            if (current)
            {
                row.TextWrapping = TextWrapping.WrapWholeWords;
                row.MaxLines = 2;
            }
            else
            {
                row.Opacity = Math.Abs(i - count / 2) > 1 ? 0.45 : 0.75;
            }
            rows[i] = row;
            lines.Children.Add(row);
        }
        AutomationProperties.SetLiveSetting(rows[count / 2], Microsoft.UI.Xaml.Automation.Peers.AutomationLiveSetting.Polite);
        ElementCompositionPreview.SetIsTranslationEnabled(lines, true);
        var grid = new Grid { RowSpacing = 4 };
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        if (IsDetailed)
        {
            grid.Children.Add(FeedWidgetParts.Label(look, title, PanelLook.Caption, look.Secondary, FontWeights.Medium));
        }
        Grid.SetRow(lines, 1);
        grid.Children.Add(lines);
        return grid;
    }

    private static ScrollViewer Plain(PanelLook look, string text)
    {
        var block = FeedWidgetParts.Note(look, text, PanelLook.Callout);
        block.MaxLines = 0;
        block.Foreground = look.Foreground;
        return new ScrollViewer { Content = block, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden };
    }

    /// <summary>Shows the line at the player's position and sets the timer for the next one.</summary>
    private void Sync(bool animate)
    {
        timer.Stop();
        if (rows is null || lines is null || feed.Result is not { Kind: LyricsKind.Synced } result || feed.Track is not { } track)
        {
            return;
        }
        var position = track.CurrentPosition(DateTimeOffset.Now) ?? TimeSpan.Zero;
        var index = LyricsTiming.IndexAt(result.Lines, position);
        if (index != shownIndex)
        {
            var advanced = index == shownIndex + 1;
            shownIndex = index;
            var middle = rows.Length / 2;
            for (var i = 0; i < rows.Length; i++)
            {
                var at = index + i - middle;
                rows[i].Text = at < 0 ? (i == middle ? "♪" : "") : at < result.Lines.Count ? Shown(result.Lines[at].Text) : "";
            }
            if (animate && advanced && IsOnScreen && WindowsUi.AnimationsEnabled)
            {
                Slide(lines);
            }
        }
        if (IsOnScreen && track.IsPlaying && LyricsTiming.NextChange(result.Lines, position) is { } next)
        {
            // A moment late rather than early, so the new line is surely due.
            timer.Interval = next - position + TimeSpan.FromMilliseconds(30);
            timer.Start();
        }
    }

    /// <summary>An empty line is a pause in the singing.</summary>
    private static string Shown(string text) => text.Length == 0 ? "♪" : text;

    /// <summary>The lines come up from one row lower, on the compositor.</summary>
    private static void Slide(StackPanel panel)
    {
        var visual = ElementCompositionPreview.GetElementVisual(panel);
        var compositor = visual.Compositor;
        var shift = (float)(panel.ActualHeight / Math.Max(1, panel.Children.Count));
        var move = compositor.CreateScalarKeyFrameAnimation();
        move.InsertKeyFrame(0, shift);
        move.InsertKeyFrame(1, 0, compositor.CreateCubicBezierEasingFunction(new Vector2(0.2f, 0.8f), new Vector2(0.2f, 1f)));
        move.Duration = TimeSpan.FromMilliseconds(260);
        visual.StartAnimation("Translation.Y", move);
    }
}
