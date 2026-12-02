namespace Cumba.Core.Media;

/// <summary>Where a player comes from, for the source switches in Settings. The Mac's names.</summary>
public enum MediaSource
{
    Spotify,
    /// <summary>Music apps: Windows' Media Player and Apple Music (the Mac's Music).</summary>
    Music,
    /// <summary>YouTube installed as an app from Chrome or Edge.</summary>
    YouTube,
    /// <summary>YouTube Music installed as an app from Chrome or Edge.</summary>
    YouTubeMusic,
    /// <summary>Any browser.</summary>
    Browser,
    /// <summary>Any other app that tells Windows what it plays.</summary>
    OtherApp,
}

/// <summary>What one player is playing, as Windows' media controls report it.</summary>
/// <param name="PositionTimestamp">The progress bar advances locally from this moment instead of asking the player.</param>
/// <param name="AppName">The app that plays it, when Windows knows its name.</param>
public sealed record NowPlaying(
    MediaSource Source,
    string Title,
    string? Artist,
    string? Album,
    TimeSpan? Duration,
    TimeSpan? Position,
    DateTimeOffset PositionTimestamp,
    bool IsPlaying,
    string? AppName = null)
{
    public bool CanGoPrevious { get; init; } = true;
    public bool CanGoNext { get; init; } = true;
    public bool CanPlayPause { get; init; } = true;
    /// <summary>The player lets the progress bar move its position.</summary>
    public bool CanSeek { get; init; }

    /// <summary>Position now, estimated from the last known position while playing.</summary>
    public TimeSpan? CurrentPosition(DateTimeOffset now)
    {
        if (Position is not { } position)
        {
            return null;
        }
        var elapsed = IsPlaying ? now - PositionTimestamp : TimeSpan.Zero;
        var estimate = position + (elapsed > TimeSpan.Zero ? elapsed : TimeSpan.Zero);
        return Duration is { } duration && estimate > duration ? duration : estimate;
    }

    /// <summary>How far along the track is, 0 to 1; null without a known length.</summary>
    public double? Progress(DateTimeOffset now) =>
        Duration is { } d && d > TimeSpan.Zero && CurrentPosition(now) is { } p ? Math.Clamp(p / d, 0, 1) : null;

    /// <summary>Same track, ignoring playback state and position.</summary>
    public bool IsSameTrack(NowPlaying? other) =>
        other is not null && Source == other.Source && Title == other.Title && Artist == other.Artist && Album == other.Album;

    /// <summary>"1:05", or "1:02:03" past an hour, like the Mac's time labels.</summary>
    /// <summary>Minutes and seconds, as the Mac's minuteSecond pattern: an hour and two minutes is "62:03".</summary>
    public static string FormatTime(TimeSpan time)
    {
        var seconds = (long)Math.Max(0, time.TotalSeconds);
        return $"{seconds / 60}:{seconds % 60:00}";
    }
}
