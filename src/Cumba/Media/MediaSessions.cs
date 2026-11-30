using Cumba.Core.Media;
using Cumba.Shell;
using Windows.ApplicationModel;
using Windows.Media.Control;

namespace Cumba.Media;

/// <summary>One player as Windows reports it, read off the UI thread.</summary>
/// <param name="Key">The player's app id, numbered when an app has several.</param>
/// <param name="Thumbnail">The artwork Windows has for the track, read only when it's needed.</param>
internal sealed record SessionSnapshot(string Key, NowPlaying? NowPlaying, Windows.Storage.Streams.IRandomAccessStreamReference? Thumbnail);

/// <summary>
/// Windows' media sessions (the ones its media flyout shows): every player that tells Windows
/// what it plays. Listens to Windows' events, never polls, and reports each change as a
/// snapshot. Events come on Windows' threads; <see cref="Changed"/> does too.
/// </summary>
internal sealed class MediaSessions
{
    private readonly Dictionary<string, string?> appNames = [];
    /// <summary>Reads per player, so a slow read can't overwrite a newer one.</summary>
    private readonly Dictionary<string, int> reads = [];
    private readonly List<Entry> sessions = [];
    private readonly object gate = new();
    private GlobalSystemMediaTransportControlsSessionManager? manager;

    private sealed record Entry(GlobalSystemMediaTransportControlsSession Session, string Key, Action Unsubscribe);

    /// <summary>A player changed or went away (its snapshot then has no NowPlaying).</summary>
    public event Action<SessionSnapshot>? Changed;

    public async Task StartAsync()
    {
        manager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
        manager.SessionsChanged += (_, _) => _ = SyncAsync();
        await SyncAsync();
    }

    /// <summary>Reads every player again, after a source switch in Settings went on.</summary>
    public Task ReadAllAsync() => SyncAsync();

    public GlobalSystemMediaTransportControlsSession? Find(string key)
    {
        lock (gate)
        {
            return sessions.FirstOrDefault(s => s.Key == key)?.Session;
        }
    }

    /// <summary>
    /// Takes Windows' list again: every player is keyed by its app id (a second one of the
    /// same app gets "#2"), listened to, and read; players that went away are reported gone.
    /// </summary>
    private async Task SyncAsync()
    {
        if (manager is null)
        {
            return;
        }
        var current = manager.GetSessions().ToList();
        List<Entry> next = [];
        List<string> removed;
        lock (gate)
        {
            foreach (var old in sessions)
            {
                old.Unsubscribe();
            }
            foreach (var session in current)
            {
                var appId = session.SourceAppUserModelId ?? "";
                var key = appId;
                for (var n = 2; next.Any(s => s.Key == key); n++)
                {
                    key = $"{appId}#{n}";
                }
                next.Add(new Entry(session, key, Subscribe(session, key)));
            }
            removed = sessions.Select(s => s.Key).Except(next.Select(s => s.Key)).ToList();
            sessions.Clear();
            sessions.AddRange(next);
        }
        foreach (var key in removed)
        {
            Changed?.Invoke(new SessionSnapshot(key, null, null));
        }
        foreach (var entry in next)
        {
            await ReadAsync(entry.Session, entry.Key);
        }
    }

    /// <summary>Listens to one player under its key; returns how to stop.</summary>
    private Action Subscribe(GlobalSystemMediaTransportControlsSession session, string key)
    {
        void Read(GlobalSystemMediaTransportControlsSession sender, object args) => _ = ReadAsync(sender, key);
        Windows.Foundation.TypedEventHandler<GlobalSystemMediaTransportControlsSession, MediaPropertiesChangedEventArgs> media = Read;
        Windows.Foundation.TypedEventHandler<GlobalSystemMediaTransportControlsSession, PlaybackInfoChangedEventArgs> playback = Read;
        Windows.Foundation.TypedEventHandler<GlobalSystemMediaTransportControlsSession, TimelinePropertiesChangedEventArgs> timeline = Read;
        session.MediaPropertiesChanged += media;
        session.PlaybackInfoChanged += playback;
        session.TimelinePropertiesChanged += timeline;
        return () =>
        {
            session.MediaPropertiesChanged -= media;
            session.PlaybackInfoChanged -= playback;
            session.TimelinePropertiesChanged -= timeline;
        };
    }

    private async Task ReadAsync(GlobalSystemMediaTransportControlsSession session, string key)
    {
        int read;
        lock (gate)
        {
            read = reads[key] = reads.GetValueOrDefault(key) + 1;
        }
        bool IsLatest()
        {
            lock (gate)
            {
                return reads.GetValueOrDefault(key) == read;
            }
        }
        try
        {
            var properties = await session.TryGetMediaPropertiesAsync();
            if (!IsLatest())
            {
                return;
            }
            var playback = session.GetPlaybackInfo();
            var status = playback.PlaybackStatus;
            // Between two tracks the player says "changing"; the last state stands until it settles.
            if (status == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Changing)
            {
                return;
            }
            if (properties is null || string.IsNullOrWhiteSpace(properties.Title)
                || status is GlobalSystemMediaTransportControlsSessionPlaybackStatus.Closed
                    or GlobalSystemMediaTransportControlsSessionPlaybackStatus.Stopped)
            {
                Changed?.Invoke(new SessionSnapshot(key, null, null));
                return;
            }
            var appId = session.SourceAppUserModelId ?? "";
            var appName = AppName(appId);
            var timeline = session.GetTimelineProperties();
            var length = timeline.EndTime - timeline.StartTime;
            var controls = playback.Controls;
            var nowPlaying = new NowPlaying(
                MediaSourceClassifier.Classify(appId, appName),
                properties.Title.Trim(),
                Text(properties.Artist) ?? Text(properties.AlbumArtist),
                Text(properties.AlbumTitle),
                length > TimeSpan.Zero ? length : null,
                length > TimeSpan.Zero ? timeline.Position - timeline.StartTime : null,
                timeline.LastUpdatedTime.Year > 2000 ? timeline.LastUpdatedTime : DateTimeOffset.Now,
                status == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing,
                appName)
            {
                CanGoPrevious = controls.IsPreviousEnabled,
                CanGoNext = controls.IsNextEnabled,
                CanPlayPause = controls.IsPlayPauseToggleEnabled || controls.IsPlayEnabled || controls.IsPauseEnabled,
                CanSeek = controls.IsPlaybackPositionEnabled,
            };
            Changed?.Invoke(new SessionSnapshot(key, nowPlaying, properties.Thumbnail));
        }
        catch (Exception e)
        {
            // A player that quits mid-read throws; the session list change follows.
            Log.Write($"media read failed: {e.GetType().Name}");
        }
    }

    private static string? Text(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    /// <summary>The app's name from Windows, once per app; null when Windows doesn't know it.</summary>
    private string? AppName(string appId)
    {
        lock (gate)
        {
            if (appNames.TryGetValue(appId, out var known))
            {
                return known;
            }
        }
        string? name = null;
        try
        {
            name = Text(AppInfo.GetFromAppUserModelId(appId)?.DisplayInfo?.DisplayName);
        }
        catch (Exception)
        {
            // Apps without a registered id (a plain .exe) have no name here.
        }
        lock (gate)
        {
            appNames[appId] = name;
        }
        return name;
    }
}
