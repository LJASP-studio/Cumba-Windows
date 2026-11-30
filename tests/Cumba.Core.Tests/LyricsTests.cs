using Cumba.Core.Lyrics;

namespace Cumba.Core.Tests;

public static class LyricsTests
{
    private static TimeSpan S(double seconds) => TimeSpan.FromMilliseconds(Math.Round(seconds * 1000));

    [Test]
    public static void ReadsLrcWithSeveralTagsOffsetAndWordTimes()
    {
        var lines = LrcParser.Parse(string.Join("\n",
            "[ar:Someone]",
            "[offset:+500]",
            "[00:01.00]First",
            "[00:05.50][00:20.00]Chorus",
            "[00:10]Middle <00:10.50>word",
            "[00:12:30]Colon form\r",
            "no tag line",
            "[00:15.123]Millis",
            "[00:16.00]"));
        Expect.SequenceEqual(["First", "Chorus", "Middle word", "Colon form", "Millis", "", "Chorus"], lines.Select(l => l.Text));
        Expect.SequenceEqual([S(0.5), S(5), S(9.5), S(11.8), S(14.623), S(15.5), S(19.5)], lines.Select(l => l.Time));
    }

    [Test]
    public static void NothingToReadIsNoLines()
    {
        Expect.Equal(0, LrcParser.Parse(null).Count);
        Expect.Equal(0, LrcParser.Parse("[ti:Only tags]\nplain words").Count);
        Expect.Equal(0, LrcParser.Parse("[aa:bb.cc]x").Count);
    }

    [Test]
    public static void FindsTheLineAtAPositionAndTheNextChange()
    {
        IReadOnlyList<LyricLine> lines = [new(S(1), "a"), new(S(5), "b"), new(S(5), "b2"), new(S(10), "c")];
        Expect.Equal(-1, LyricsTiming.IndexAt(lines, S(0.5)));
        Expect.Equal(0, LyricsTiming.IndexAt(lines, S(1)));
        Expect.Equal(2, LyricsTiming.IndexAt(lines, S(7)));
        Expect.Equal<TimeSpan?>(S(1), LyricsTiming.NextChange(lines, S(0)));
        Expect.Equal<TimeSpan?>(S(5), LyricsTiming.NextChange(lines, S(2)));
        Expect.Equal<TimeSpan?>(S(10), LyricsTiming.NextChange(lines, S(5)));
        Expect.Equal<TimeSpan?>(null, LyricsTiming.NextChange(lines, S(10)));
        Expect.Equal(-1, LyricsTiming.IndexAt([], S(3)));
    }

    [Test]
    public static void TheQueryTidiesWhatPlayersReport()
    {
        Expect.Equal(new LyricsQuery("Song", "Artist", "Album", 200), LyricsQuery.From(" Song ", "Artist - Topic", "Album", S(200.4)));
        Expect.Equal(new LyricsQuery("Song", "Band", null, null), LyricsQuery.From("Band - Song", null, " ", S(4000)));
        Expect.Equal<LyricsQuery?>(null, LyricsQuery.From("Song", null, null, null));
        Expect.Equal<LyricsQuery?>(null, LyricsQuery.From(null, "Artist", null, null));
    }

    [Test]
    public static void TheRequestCarriesOnlyTheSong()
    {
        var uri = Lrclib.GetUri(new LyricsQuery("Rock & Roll", "Café Tacvba", "Re", 245));
        Expect.Equal(Lrclib.Host, uri.Host);
        Expect.Equal(Uri.UriSchemeHttps, uri.Scheme);
        Expect.Equal("/api/get", uri.AbsolutePath);
        Expect.True(uri.Query.Contains("track_name=Rock%20%26%20Roll", StringComparison.Ordinal));
        Expect.True(uri.Query.Contains("artist_name=Caf%C3%A9%20Tacvba", StringComparison.Ordinal));
        Expect.True(uri.Query.Contains("album_name=Re", StringComparison.Ordinal));
        Expect.True(uri.Query.Contains("duration=245", StringComparison.Ordinal));
        Expect.False(Lrclib.GetUri(new LyricsQuery("A", "B", null, null)).Query.Contains("duration", StringComparison.Ordinal));
    }

    [Test]
    public static void ReadsLrclibAnswers()
    {
        var synced = Lrclib.Parse("""{"id":1,"instrumental":false,"plainLyrics":"One\nTwo","syncedLyrics":"[00:01.00] One\n[00:02.00] Two"}""");
        Expect.Equal(LyricsKind.Synced, synced.Kind);
        Expect.SequenceEqual(["One", "Two"], synced.Lines.Select(l => l.Text));
        var plain = Lrclib.Parse("""{"instrumental":false,"plainLyrics":" One\nTwo ","syncedLyrics":null}""");
        Expect.Equal(LyricsKind.Plain, plain.Kind);
        Expect.Equal("One\nTwo", plain.Plain);
        Expect.Equal(LyricsKind.Instrumental, Lrclib.Parse("""{"instrumental":true,"plainLyrics":null,"syncedLyrics":null}""").Kind);
        Expect.Equal(LyricsKind.None, Lrclib.Parse("""{"instrumental":false,"plainLyrics":null,"syncedLyrics":null}""").Kind);
        Expect.Throws<FormatException>(() => Lrclib.Parse("<html>"));
    }
}
