using Cumba.Core.Indicators;
using Cumba.Core.Live;
using Cumba.Core.Media;
using Cumba.Core.Themes;
using Cumba.Live;
using Cumba.Shell;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml.Media;

namespace Cumba.Media;

/// <summary>A command from the media widget.</summary>
internal enum MediaCommand
{
    PlayPause,
    Next,
    Previous,
}

/// <summary>
/// What the media widget and the closed notch show, on the UI thread: Windows' players, the
/// Mac's rules for which one wins, its artwork, and the live activity while it plays.
/// Sources switched off in Settings are left out.
/// </summary>
internal sealed class MediaService
{
    private readonly DispatcherQueue queue;
    private readonly AppModel model;
    private readonly LiveActivities live;
    private readonly MediaSessions sessions = new();
    private readonly MediaSelection selection = new();
    private readonly ArtworkLoader artwork;
    private readonly Dictionary<string, SessionSnapshot> snapshots = [];
    private readonly UiTimer expiry;
    private readonly MediaPeek peek;
    private IReadOnlyList<string> disabled;

    public MediaService(DispatcherQueue queue, AppModel model, LiveActivities live)
    {
        this.queue = queue;
        this.model = model;
        this.live = live;
        expiry = new UiTimer(queue);
        artwork = new ArtworkLoader(queue);
        artwork.Loaded += () => Publish();
        peek = new MediaPeek(model.Strings["Playing"]);
        disabled = model.Settings.DisabledMediaSources;
        sessions.Changed += snapshot => queue.Post("media update", () => OnSnapshot(snapshot));
        model.Changed += OnModelChanged;
    }

    /// <summary>Something about the shown player changed: track, state, artwork or the list of players.</summary>
    public event Action? Changed;

    public (string Key, NowPlaying NowPlaying)? Current { get; private set; }

    /// <summary>Players with something to show, for the widget's player menu.</summary>
    public IReadOnlyList<(string Key, NowPlaying NowPlaying)> Available => selection.Available(DateTimeOffset.Now);

    /// <summary>The shown track's artwork once decoded; null until then or without one.</summary>
    public ImageSource? Image => Current is { } c ? artwork.Image(c.Key, c.NowPlaying) : null;

    /// <summary>The artwork's glow color for the card, or null.</summary>
    public HexColor? Glow => Current is { } c ? artwork.Glow(c.Key, c.NowPlaying) : null;

    /// <summary>Windows' media controls couldn't be read; Settings > Media says so.</summary>
    public static bool IsUnavailable { get; private set; }

    public async void Start()
    {
        try
        {
            await sessions.StartAsync();
            IsUnavailable = false;
            Log.Write($"media sessions started");
        }
        catch (Exception e)
        {
            IsUnavailable = true;
            Log.Write($"media sessions unavailable: {e.Message}");
        }
    }

    /// <summary>Shows this player until it has nothing more to show.</summary>
    public void Pin(string key)
    {
        selection.Pinned = key;
        Publish();
    }

    public async void Send(MediaCommand command)
    {
        if (Current is not { } current || sessions.Find(current.Key) is not { } session)
        {
            return;
        }
        try
        {
            _ = command switch
            {
                MediaCommand.PlayPause => await session.TryTogglePlayPauseAsync(),
                MediaCommand.Next => await session.TrySkipNextAsync(),
                _ => await session.TrySkipPreviousAsync(),
            };
        }
        catch (Exception e)
        {
            Log.Write($"media command {command} failed: {e.GetType().Name}");
        }
    }

    public async void Seek(TimeSpan position)
    {
        if (Current is not { } current || sessions.Find(current.Key) is not { } session)
        {
            return;
        }
        try
        {
            var start = session.GetTimelineProperties().StartTime;
            await session.TryChangePlaybackPositionAsync((start + position).Ticks);
        }
        catch (Exception e)
        {
            Log.Write($"media seek failed: {e.GetType().Name}");
        }
    }

    private void OnSnapshot(SessionSnapshot snapshot)
    {
        if (snapshot.NowPlaying is null)
        {
            snapshots.Remove(snapshot.Key);
        }
        else
        {
            snapshots[snapshot.Key] = snapshot;
        }
        var shown = snapshot.NowPlaying is { } n && !IsDisabled(n.Source) ? n : null;
        selection.Update(snapshot.Key, shown, DateTimeOffset.Now);
        if (shown is not null)
        {
            artwork.Request(snapshot.Key, shown, snapshot.Thumbnail);
        }
        Publish();
    }

    private bool IsDisabled(MediaSource source) => disabled.Contains(SourceKey(source));

    /// <summary>A kind's name in Settings and the player menu; "Music apps" where the Mac says "Music".</summary>
    public static string SourceName(MediaSource source, Core.Localization.Localizer strings) => source switch
    {
        MediaSource.Spotify => "Spotify",
        MediaSource.Music => strings["win-media-source-music"],
        MediaSource.YouTube => "YouTube",
        MediaSource.YouTubeMusic => "YouTube Music",
        MediaSource.Browser => strings["Browsers"],
        _ => strings["Other Apps"],
    };

    /// <summary>The Mac's raw names in settings.json.</summary>
    public static string SourceKey(MediaSource source) => source switch
    {
        MediaSource.Spotify => "spotify",
        MediaSource.Music => "appleMusic",
        MediaSource.YouTube => "youtube",
        MediaSource.YouTubeMusic => "youtubeMusic",
        MediaSource.Browser => "browser",
        _ => "otherApp",
    };

    private void OnModelChanged(ModelChange what)
    {
        if ((what & ModelChange.Tabs) != 0)
        {
            // The activity beside the notch comes and goes with the Media widget.
            Publish();
        }
        var next = model.Settings.DisabledMediaSources;
        if (next.SequenceEqual(disabled))
        {
            return;
        }
        disabled = next;
        selection.RemoveAll(n => IsDisabled(n.Source));
        // Players of a source switched back on come back from their last snapshot.
        foreach (var snapshot in snapshots.Values.Where(s => s.NowPlaying is { } n && !IsDisabled(n.Source)))
        {
            selection.Update(snapshot.Key, snapshot.NowPlaying, DateTimeOffset.Now);
        }
        Publish();
    }

    /// <summary>Picks the player to show, tells the widget, and keeps the live activity in step.</summary>
    private void Publish()
    {
        var now = DateTimeOffset.Now;
        Current = selection.Current(now);
        if (selection.NextExpiry(now) is { } next)
        {
            expiry.Start(next - now, Publish);
        }
        else
        {
            expiry.Cancel();
        }
        // As on the Mac, only while the Media widget is in a tab, like the battery's charging bolt.
        if (Current is { NowPlaying.IsPlaying: true } playing && model.Layout.Contains(Widgets.MediaWidget.Kind))
        {
            peek.Set(playing.NowPlaying, Image);
            live.Show(IndicatorMath.MediaId, LivePriority.Media, peek);
        }
        else
        {
            live.Dismiss(IndicatorMath.MediaId);
        }
        Changed?.Invoke();
    }
}
