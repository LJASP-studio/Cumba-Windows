using System.Globalization;
using System.Text.Json;

namespace Cumba.Core.Lyrics;

/// <summary>What LRCLIB has for a song.</summary>
public enum LyricsKind
{
    /// <summary>Lines with times, to follow the song.</summary>
    Synced,
    /// <summary>Only the words, without times.</summary>
    Plain,
    Instrumental,
    /// <summary>LRCLIB doesn't know the song (or has no words for it).</summary>
    None,
}

/// <summary>A song's lyrics as LRCLIB returned them.</summary>
public sealed record LyricsResult(LyricsKind Kind, IReadOnlyList<LyricLine> Lines, string? Plain)
{
    public static readonly LyricsResult NotFound = new(LyricsKind.None, [], null);
}

/// <summary>What is looked up: the song's title, artist, album and length.</summary>
public sealed record LyricsQuery(string Title, string Artist, string? Album, int? Seconds)
{
    /// <summary>
    /// The query for what's playing, or null without a title and an artist. YouTube Music's
    /// "Artist - Topic" channels lose the suffix; a video titled "Artist - Song" without an
    /// artist is split.
    /// </summary>
    public static LyricsQuery? From(string? title, string? artist, string? album, TimeSpan? duration)
    {
        var song = title?.Trim() ?? "";
        var singer = artist?.Trim() ?? "";
        if (singer.EndsWith(" - Topic", StringComparison.Ordinal))
        {
            singer = singer[..^" - Topic".Length].Trim();
        }
        var dash = song.IndexOf(" - ", StringComparison.Ordinal);
        if (singer.Length == 0 && dash > 0)
        {
            singer = song[..dash].Trim();
            song = song[(dash + 3)..].Trim();
        }
        if (song.Length == 0 || singer.Length == 0)
        {
            return null;
        }
        var seconds = duration is { } d && d.TotalSeconds >= 1 && d.TotalSeconds <= 3600 ? (int?)(int)Math.Round(d.TotalSeconds) : null;
        var record = album?.Trim();
        return new LyricsQuery(Cap(song), Cap(singer), string.IsNullOrEmpty(record) ? null : Cap(record), seconds);
    }

    private static string Cap(string text) => text.Length > 200 ? text[..200] : text;
}

/// <summary>
/// LRCLIB (lrclib.net, free, no key): one GET per song with its title, artist, album and
/// length. LRCLIB asks clients to say who they are in the User-Agent.
/// </summary>
public static class Lrclib
{
    public const string Host = "lrclib.net";

    public static Uri GetUri(LyricsQuery query)
    {
        var address = $"https://{Host}/api/get?track_name={Uri.EscapeDataString(query.Title)}&artist_name={Uri.EscapeDataString(query.Artist)}";
        if (query.Album is { } album)
        {
            address += "&album_name=" + Uri.EscapeDataString(album);
        }
        if (query.Seconds is { } seconds)
        {
            address += "&duration=" + seconds.ToString(CultureInfo.InvariantCulture);
        }
        return new Uri(address);
    }

    /// <summary>Reads a /api/get answer; FormatException when it isn't one.</summary>
    public static LyricsResult Parse(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                throw new FormatException("Not a lyrics record.");
            }
            if (root.TryGetProperty("instrumental", out var instrumental) && instrumental.ValueKind == JsonValueKind.True)
            {
                return new LyricsResult(LyricsKind.Instrumental, [], null);
            }
            var synced = LrcParser.Parse(Text(root, "syncedLyrics"));
            if (synced.Count > 0)
            {
                return new LyricsResult(LyricsKind.Synced, synced, null);
            }
            var plain = Text(root, "plainLyrics")?.Trim();
            if (!string.IsNullOrEmpty(plain))
            {
                return new LyricsResult(LyricsKind.Plain, [], plain.Length > 20_000 ? plain[..20_000] : plain);
            }
            return LyricsResult.NotFound;
        }
        catch (JsonException e)
        {
            throw new FormatException("Not JSON.", e);
        }
    }

    private static string? Text(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}
