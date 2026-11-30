namespace Cumba.Core.Media;

/// <summary>
/// Decides which player the media widget shows, as the Mac does:
/// a playing player wins, with several the one that started playing last; with nothing
/// playing the last paused one stays for 10 minutes; a player the user picked by hand wins
/// while it has something to show. Windows can report several players of one kind (two
/// browsers), so players are told apart by Windows' session key, not by their kind.
/// </summary>
public sealed class MediaSelection
{
    private sealed record Entry(NowPlaying NowPlaying, DateTimeOffset? StartedPlayingAt, DateTimeOffset? PausedAt);

    public static readonly TimeSpan PausedTimeout = TimeSpan.FromMinutes(10);

    private readonly Dictionary<string, Entry> entries = [];

    /// <summary>The player picked by hand from the widget's source menu.</summary>
    public string? Pinned { get; set; }

    /// <summary>Records a change; null when the player stopped or went away.</summary>
    public void Update(string key, NowPlaying? nowPlaying, DateTimeOffset now)
    {
        if (nowPlaying is null)
        {
            entries.Remove(key);
            return;
        }
        entries.TryGetValue(key, out var old);
        Entry entry;
        if (nowPlaying.IsPlaying)
        {
            var wasPlaying = old?.NowPlaying.IsPlaying ?? false;
            entry = new Entry(nowPlaying, wasPlaying ? old!.StartedPlayingAt : now, null);
        }
        else
        {
            var wasPaused = old is not null && !old.NowPlaying.IsPlaying;
            entry = new Entry(nowPlaying, old?.StartedPlayingAt, wasPaused ? old!.PausedAt ?? now : now);
        }
        entries[key] = entry;
    }

    /// <summary>Forgets every player of a kind, when its switch in Settings goes off.</summary>
    public void RemoveAll(Func<NowPlaying, bool> match)
    {
        foreach (var key in entries.Where(e => match(e.Value.NowPlaying)).Select(e => e.Key).ToList())
        {
            entries.Remove(key);
        }
    }

    public (string Key, NowPlaying NowPlaying)? Current(DateTimeOffset now)
    {
        if (Pinned is { } pinned && entries.TryGetValue(pinned, out var p) && IsVisible(p, now))
        {
            return (pinned, p.NowPlaying);
        }
        var playing = entries.Where(e => e.Value.NowPlaying.IsPlaying)
            .OrderByDescending(e => e.Value.StartedPlayingAt ?? DateTimeOffset.MinValue)
            .FirstOrDefault();
        if (playing.Value is not null)
        {
            return (playing.Key, playing.Value.NowPlaying);
        }
        var paused = entries.Where(e => IsVisible(e.Value, now))
            .OrderByDescending(e => e.Value.PausedAt ?? DateTimeOffset.MinValue)
            .FirstOrDefault();
        return paused.Value is null ? null : (paused.Key, paused.Value.NowPlaying);
    }

    /// <summary>Players with something to show, for switching by hand; in a steady order.</summary>
    public IReadOnlyList<(string Key, NowPlaying NowPlaying)> Available(DateTimeOffset now) =>
        entries.Where(e => IsVisible(e.Value, now))
            .OrderBy(e => e.Value.NowPlaying.Source)
            .ThenBy(e => e.Key, StringComparer.Ordinal)
            .Select(e => (e.Key, e.Value.NowPlaying))
            .ToList();

    /// <summary>When the next paused player times out, so the caller can look again once then.</summary>
    public DateTimeOffset? NextExpiry(DateTimeOffset now) =>
        entries.Values
            .Where(e => !e.NowPlaying.IsPlaying && e.PausedAt is not null)
            .Select(e => e.PausedAt!.Value + PausedTimeout)
            .Where(t => t > now)
            .Select(t => (DateTimeOffset?)t)
            .Min();

    private static bool IsVisible(Entry entry, DateTimeOffset now) =>
        entry.NowPlaying.IsPlaying || (entry.PausedAt is { } paused && now - paused < PausedTimeout);
}
