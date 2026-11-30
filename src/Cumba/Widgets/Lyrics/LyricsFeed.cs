using System.Net;
using Cumba.Core.Lyrics;
using Cumba.Core.Media;
using Cumba.Media;
using Cumba.Shell;

namespace Cumba.Widgets;

internal enum LyricsState
{
    /// <summary>Nothing plays.</summary>
    NoTrack,
    /// <summary>A song plays but nothing was looked up yet (the widget isn't on screen).</summary>
    Waiting,
    Loading,
    /// <summary>LRCLIB answered; see <see cref="LyricsFeed.Result"/>.</summary>
    Ready,
    /// <summary>The request failed; it's tried again a little later.</summary>
    Failed,
}

/// <summary>
/// Lyrics for what's playing, from LRCLIB, on the UI thread: one request per song, made only
/// while a Lyrics widget is on screen, and answers kept in memory for the session (the last
/// 50 songs). What it asks is the song's title, artist, album and length. Titles are never
/// logged. --fake-lyrics plays a made-up song with made-up lines, without a request.
/// </summary>
internal sealed class LyricsFeed
{
    private const int CacheSize = 50;
    private const int MaxBytes = 512 * 1024;
    private static readonly TimeSpan RetryAfterFailure = TimeSpan.FromMinutes(2);

    private readonly MediaService media;
    private readonly HashSet<object> viewers = [];
    private readonly Dictionary<string, LyricsResult> cache = [];
    private readonly Queue<string> cached = new();
    private readonly Dictionary<string, DateTimeOffset> failures = [];
    private readonly NowPlaying? fakeTrack;
    private string? shownKey;
    private string? loadingKey;

    public LyricsFeed(MediaService media)
    {
        this.media = media;
        if (LaunchOptions.Current.FakeLyrics)
        {
            fakeTrack = new NowPlaying(MediaSource.OtherApp, "Sample Song", "Sample Artist", null, TimeSpan.FromSeconds(90),
                TimeSpan.Zero, DateTimeOffset.Now, IsPlaying: true, AppName: "Cumba");
        }
        media.Changed += OnMediaChanged;
    }

    /// <summary>The song, its state or the playback position changed; on the UI thread.</summary>
    public event Action? Changed;

    /// <summary>The song the lyrics are for (the shown player's).</summary>
    public NowPlaying? Track => fakeTrack ?? media.Current?.NowPlaying;

    public LyricsState State { get; private set; } = LyricsState.NoTrack;

    /// <summary>LRCLIB's answer for <see cref="Track"/> when <see cref="State"/> is Ready.</summary>
    public LyricsResult? Result { get; private set; }

    public void SetOnScreen(object viewer, bool onScreen)
    {
        if ((onScreen ? viewers.Add(viewer) : viewers.Remove(viewer)) && onScreen && viewers.Count == 1)
        {
            Update(force: true);
        }
    }

    private void OnMediaChanged() => Update(force: false);

    private static string? Key(NowPlaying? track) =>
        track is null ? null : $"{track.Source}\u001F{track.Title}\u001F{track.Artist}\u001F{track.Album}";

    /// <summary>Shows what's known for the playing song and, on screen, asks for it once.</summary>
    private void Update(bool force)
    {
        var track = Track;
        var key = Key(track);
        if (!force && key == shownKey && State is not LyricsState.Waiting)
        {
            // Same song: only the position or the play state moved.
            Changed?.Invoke();
            return;
        }
        shownKey = key;
        Result = null;
        if (track is null || key is null)
        {
            State = LyricsState.NoTrack;
        }
        else if (cache.TryGetValue(key, out var known))
        {
            Result = known;
            State = LyricsState.Ready;
        }
        else if (LyricsQuery.From(track.Title, track.Artist, track.Album, track.Duration) is not { } query)
        {
            // Without an artist there's nothing to look up.
            Result = LyricsResult.NotFound;
            State = LyricsState.Ready;
        }
        else if (viewers.Count == 0)
        {
            State = LyricsState.Waiting;
        }
        else if (failures.TryGetValue(key, out var failed) && DateTimeOffset.Now - failed < RetryAfterFailure)
        {
            State = LyricsState.Failed;
        }
        else
        {
            State = LyricsState.Loading;
            Fetch(key, query);
        }
        Changed?.Invoke();
    }

    private async void Fetch(string key, LyricsQuery query)
    {
        if (loadingKey == key)
        {
            return;
        }
        loadingKey = key;
        try
        {
            var result = fakeTrack is not null
                ? Lrclib.Parse(Sample)
                : await Task.Run(async () => Lrclib.Parse(await FeedHttp.GetStringAsync(Lrclib.GetUri(query), MaxBytes)));
            Store(key, result);
        }
        catch (FeedHttpException e) when (e.Status == HttpStatusCode.NotFound)
        {
            Store(key, LyricsResult.NotFound);
        }
        catch (Exception e)
        {
            failures[key] = DateTimeOffset.Now;
            Log.Write($"lyrics request failed: {FeedHttp.Describe(e)}");
        }
        if (loadingKey == key)
        {
            loadingKey = null;
        }
        if (Key(Track) == key)
        {
            Update(force: true);
        }
    }

    private void Store(string key, LyricsResult result)
    {
        failures.Remove(key);
        if (cache.TryAdd(key, result))
        {
            cached.Enqueue(key);
            while (cached.Count > CacheSize)
            {
                cache.Remove(cached.Dequeue());
            }
        }
    }

    /// <summary>The made-up song's lines, as LRCLIB would send them.</summary>
    private const string Sample = """
        {"instrumental":false,"plainLyrics":null,"syncedLyrics":"[00:02.00] The first line comes in\n[00:06.00] A second one follows\n[00:10.00]\n[00:13.00] Back after a short pause\n[00:17.00] And a longer line that has to wrap when the widget is narrow\n[00:22.00] The end, until it starts again"}
        """;
}
