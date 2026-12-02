using Cumba.Core.Indicators;
using Cumba.Core.Layout;
using Cumba.Core.Live;
using Cumba.Core.Media;
using Cumba.Core.Themes;
using Cumba.Core.Widgets;

namespace Cumba.Core.Tests;

public static class MediaAndLiveTests
{
    private static readonly DateTimeOffset T0 = new(2026, 11, 30, 12, 0, 0, TimeSpan.Zero);

    private static NowPlaying Track(string title, bool playing, MediaSource source = MediaSource.Spotify) =>
        new(source, title, "Artist", null, TimeSpan.FromMinutes(3), TimeSpan.FromSeconds(10), T0, playing);

    [Test]
    public static void TheHighestPriorityWinsAndTiesGoToTheMostRecent()
    {
        var center = new LiveActivityCenter();
        center.Show("media", LivePriority.Media, T0);
        center.Show("battery", LivePriority.LowBattery, T0.AddSeconds(1));
        Expect.Equal("battery", center.Current(T0.AddSeconds(2))?.Id);
        center.Show("volume", LivePriority.Volume, T0.AddSeconds(3), IndicatorMath.LevelDuration);
        Expect.Equal("volume", center.Current(T0.AddSeconds(4))?.Id);
        Expect.Equal(T0.AddSeconds(4.5), center.NextChange(T0.AddSeconds(4)));
        center.Show("brightness", LivePriority.Volume, T0.AddSeconds(4), IndicatorMath.LevelDuration);
        Expect.Equal("brightness", center.Current(T0.AddSeconds(4.2))?.Id);
        Expect.Equal("battery", center.Current(T0.AddSeconds(6))?.Id);
        Expect.True(center.Dismiss("battery"));
        Expect.Equal("media", center.Current(T0.AddSeconds(6))?.Id);
        Expect.Equal<DateTimeOffset?>(null, center.NextChange(T0.AddSeconds(6)));
    }

    [Test]
    public static void ThePriorityOrderIsTheMacs()
    {
        LivePriority[] order =
        [
            LivePriority.Media, LivePriority.LowBattery, LivePriority.KeepAwake, LivePriority.TimerRunning,
            LivePriority.Battery, LivePriority.Script, LivePriority.Calendar, LivePriority.ClaudeWorking,
            LivePriority.ClaudeStatus, LivePriority.Privacy, LivePriority.TimerFinished, LivePriority.Volume,
            LivePriority.ClaudePermission,
        ];
        Expect.SequenceEqual(order, order.OrderBy(p => (int)p));
    }

    [Test]
    public static void APlayingPlayerWinsAndTheLatestStartedAmongThem()
    {
        var selection = new MediaSelection();
        selection.Update("spotify", Track("A", playing: true), T0);
        selection.Update("edge", Track("B", playing: true, MediaSource.Browser), T0.AddSeconds(5));
        Expect.Equal("edge", selection.Current(T0.AddSeconds(6))?.Key);
        // A new update of a player that was already playing keeps its start time.
        selection.Update("spotify", Track("A2", playing: true), T0.AddSeconds(7));
        Expect.Equal("edge", selection.Current(T0.AddSeconds(8))?.Key);
        selection.Update("edge", Track("B", playing: false, MediaSource.Browser), T0.AddSeconds(9));
        Expect.Equal("spotify", selection.Current(T0.AddSeconds(10))?.Key);
    }

    [Test]
    public static void APausedPlayerStaysForTenMinutes()
    {
        var selection = new MediaSelection();
        selection.Update("spotify", Track("A", playing: true), T0);
        selection.Update("spotify", Track("A", playing: false), T0.AddMinutes(1));
        // A second paused update doesn't restart the ten minutes.
        selection.Update("spotify", Track("A", playing: false), T0.AddMinutes(5));
        Expect.Equal("A", selection.Current(T0.AddMinutes(10.9))?.NowPlaying.Title);
        Expect.Equal(T0.AddMinutes(11), selection.NextExpiry(T0.AddMinutes(10.9)));
        Expect.True(selection.Current(T0.AddMinutes(11)) is null);
        Expect.Equal(0, selection.Available(T0.AddMinutes(11)).Count);
    }

    [Test]
    public static void APickedPlayerWinsWhileItHasSomethingToShow()
    {
        var selection = new MediaSelection();
        selection.Update("spotify", Track("A", playing: false), T0);
        selection.Update("edge", Track("B", playing: true, MediaSource.Browser), T0);
        selection.Pinned = "spotify";
        Expect.Equal("spotify", selection.Current(T0.AddMinutes(1))?.Key);
        Expect.Equal("edge", selection.Current(T0.AddMinutes(11))?.Key);
        Expect.SequenceEqual(["spotify", "edge"], selection.Available(T0.AddMinutes(1)).Select(a => a.Key));
        selection.Update("edge", null, T0.AddMinutes(2));
        selection.RemoveAll(n => n.Source == MediaSource.Spotify);
        Expect.True(selection.Current(T0.AddMinutes(2)) is null);
    }

    [Test]
    public static void PositionAdvancesWhilePlayingAndStopsAtTheEnd()
    {
        var playing = Track("A", playing: true);
        Expect.Equal(TimeSpan.FromSeconds(40), playing.CurrentPosition(T0.AddSeconds(30)));
        Expect.Equal(TimeSpan.FromMinutes(3), playing.CurrentPosition(T0.AddHours(1)));
        var paused = playing with { IsPlaying = false };
        Expect.Equal(TimeSpan.FromSeconds(10), paused.CurrentPosition(T0.AddSeconds(30)));
        Expect.Near(10.0 / 180, paused.Progress(T0) ?? -1);
        Expect.Equal("0:05", NowPlaying.FormatTime(TimeSpan.FromSeconds(5.9)));
        Expect.Equal("12:34", NowPlaying.FormatTime(TimeSpan.FromSeconds(754)));
        Expect.Equal("62:03", NowPlaying.FormatTime(TimeSpan.FromSeconds(3723)));
        Expect.True(playing.IsSameTrack(paused));
        Expect.False(playing.IsSameTrack(playing with { Title = "Z" }));
    }

    [Test]
    public static void PlayersAreSortedIntoSpotifyBrowsersAndOtherApps()
    {
        Expect.Equal(MediaSource.Spotify, MediaSourceClassifier.Classify("Spotify.exe"));
        Expect.Equal(MediaSource.Spotify, MediaSourceClassifier.Classify("SpotifyAB.SpotifyMusic_zpdnekdrzrea0!Spotify"));
        Expect.Equal(MediaSource.Browser, MediaSourceClassifier.Classify("MSEdge", "Microsoft Edge"));
        Expect.Equal(MediaSource.Browser, MediaSourceClassifier.Classify("Chrome.UNQ4JKXZ"));
        Expect.Equal(MediaSource.Browser, MediaSourceClassifier.Classify("308046B0AF4A39CB", "Firefox"));
        Expect.Equal(MediaSource.Browser, MediaSourceClassifier.Classify("TheBrowserCompany.Arc_ttt!Arc"));
        Expect.Equal(MediaSource.Music, MediaSourceClassifier.Classify("Microsoft.ZuneMusic_8wekyb3d8bbwe!Microsoft.ZuneMusic", "Media Player"));
        Expect.Equal(MediaSource.Music, MediaSourceClassifier.Classify("AppleInc.AppleMusicWin_nzyj5cx40ttqa!App", "Apple Music"));
        Expect.Equal(MediaSource.YouTube, MediaSourceClassifier.Classify("Chrome._crx_agimnkijcaahngcdmfeangaknmldooml", "YouTube"));
        Expect.Equal(MediaSource.YouTubeMusic, MediaSourceClassifier.Classify("MSEdge._crx_cinhimbnkkaeohfgghhklpknlkffjgod", "YouTube Music"));
        // A YouTube tab plays in the browser.
        Expect.Equal(MediaSource.Browser, MediaSourceClassifier.Classify("MSEdge", "Microsoft Edge"));
        Expect.Equal(MediaSource.OtherApp, MediaSourceClassifier.Classify("VideoLAN.VLC", "Archive Player"));
        Expect.Equal(MediaSource.OtherApp, MediaSourceClassifier.Classify(""));
    }

    [Test]
    public static void IndicatorsFollowTheMacsThresholds()
    {
        Expect.Equal(LevelGlyph.SpeakerSlash, IndicatorMath.Speaker(IndicatorMath.ShownVolume(0.8, muted: true)));
        Expect.Equal(LevelGlyph.SpeakerWave1, IndicatorMath.Speaker(0.33));
        Expect.Equal(LevelGlyph.SpeakerWave2, IndicatorMath.Speaker(0.34));
        Expect.Equal(LevelGlyph.SpeakerWave3, IndicatorMath.Speaker(0.67));
        Expect.Equal(LevelGlyph.SunMin, IndicatorMath.Sun(0.49));
        Expect.Equal(LevelGlyph.SunMax, IndicatorMath.Sun(0.5));
        Expect.Near(0, IndicatorMath.FillWidth(0, 100));
        Expect.Near(7, IndicatorMath.FillWidth(0.01, 100));
        Expect.Near(50, IndicatorMath.FillWidth(0.5, 100));
        Expect.Near(100, IndicatorMath.FillWidth(2, 100));
        Expect.True(new BatteryStatus(20, false, false).IsLow);
        Expect.False(new BatteryStatus(21, false, false).IsLow);
        Expect.False(new BatteryStatus(5, false, true).IsLow);
    }

    [Test]
    public static void VolumeKeysStepAsWindowsDoes()
    {
        Expect.Near(0.52, VolumeSteps.Next(0.5, up: true), 1e-9);
        Expect.Near(0.48, VolumeSteps.Next(0.5, up: false), 1e-9);
        Expect.Near(0.53, VolumeSteps.Next(0.51, up: true), 1e-9);
        Expect.Near(1, VolumeSteps.Next(0.99, up: true), 1e-9);
        Expect.Near(0, VolumeSteps.Next(0.01, up: false), 1e-9);
        // Float noise from Windows doesn't creep in.
        Expect.Near(0.3, VolumeSteps.Next(0.28000003, up: true), 1e-9);
    }

    [Test]
    public static void SmallBrightnessStepsDontShow()
    {
        var filter = new BrightnessFilter();
        Expect.True(filter.Shows(0.5));
        Expect.False(filter.Shows(0.52));
        // Each reading counts, shown or not: two small steps in a row stay hidden.
        Expect.False(filter.Shows(0.54));
        Expect.True(filter.Shows(0.6));
        Expect.True(filter.Shows(0.575));
        filter.Reset();
        Expect.True(filter.Shows(0.575));
    }

    [Test]
    public static void NewDefaultKindsArePlacedOnceAndRemovedOnesStayRemoved()
    {
        var layout = TabLayout.Default("Home").AdoptNewKinds(WidgetCatalog.All, "More");
        // Media, Calendar and Timer are added by default, as on the Mac; the rest wait in the gallery.
        Expect.SequenceEqual(["media", "calendar", "timer"], layout.Tabs[0].Widgets);
        Expect.True(layout.SeenKinds.Contains("media") && layout.SeenKinds.Contains("timer") && layout.SeenKinds.Contains("notes"));
        var removed = layout.RemoveWidget("media").AdoptNewKinds(WidgetCatalog.All, "More");
        Expect.SequenceEqual(["calendar", "timer"], removed.Tabs[0].Widgets);
        Expect.True(TabLayout.UsedUnits(layout.Tabs[0]) == 6);
    }

    [Test]
    public static void AFullTabSendsTheNextWidgetToAMoreTab()
    {
        var full = new TabLayout([new PanelTab("home", "Home", "house", ["a", "b", "c", "d", "e", "f"])], []);
        var placed = full.Place("media", "More");
        Expect.SequenceEqual(["home", "more-1"], placed.Tabs.Select(t => t.Id));
        Expect.Equal("square.grid.2x2", placed.Tabs[1].Symbol);
        Expect.Equal("More", placed.Tabs[1].Title);
        Expect.True(ReferenceEquals(placed, placed.Place("media", "More")));
        Expect.False(full.TryAddWidget("media", "home", out _));
        Expect.True(placed.TryAddWidget("a", "more-1", out var added));
        // As on the Mac a widget can be in several tabs; removing it from one keeps the other.
        Expect.SequenceEqual(["media", "a"], added.Tabs[1].Widgets);
        Expect.SequenceEqual(["b", "c", "d", "e", "f"], added.RemoveWidget("a", "home").Tabs[0].Widgets);
        Expect.SequenceEqual(["media", "a"], added.RemoveWidget("a", "home").Tabs[1].Widgets);
        Expect.SequenceEqual(["a", "media"], added.MoveWidget("a", "more-1", -1).Tabs[1].Widgets);
        Expect.True(ReferenceEquals(added, added.MoveWidget("a", "more-1", 1)) || added.MoveWidget("a", "more-1", 1).Tabs[1].Widgets.SequenceEqual(["media", "a"]));
        Expect.True(full.Fits("a", "home"));
    }

    [Test]
    public static void ArtworkGlowIsTheLiftedAverage()
    {
        // Two pixels, blue-green-red-alpha: pure blue and pure red average to (127, 0, 127).
        byte[] pixels = [255, 0, 0, 255, 0, 0, 255, 255];
        Expect.Equal(new HexColor(178, 20, 178), ArtworkColor.Average(pixels));
        Expect.Equal(new HexColor(255, 255, 255), ArtworkColor.Average([255, 255, 255, 255]));
        Expect.True(ArtworkColor.Average([]) is null);
    }

    [Test]
    public static void IndicatorColorsFollowTheThemeOrTheChoice()
    {
        var plain = new Theme { Id = "t", Name = "T", Accent = new HexColor(1, 2, 3) };
        Expect.SequenceEqual([new HexColor(255, 255, 255)], ThemeLook.IndicatorColors(plain));
        Expect.SequenceEqual([new HexColor(1, 2, 3)], ThemeLook.IndicatorColors(plain with { IndicatorColor = IndicatorColor.Theme }));
        var neon = plain with { IndicatorColor = IndicatorColor.Theme, Glow = new HexColor(9, 9, 9) };
        Expect.SequenceEqual([new HexColor(9, 9, 9), new HexColor(1, 2, 3)], ThemeLook.IndicatorColors(neon));
        Expect.SequenceEqual([ThemeLook.SystemPink], ThemeLook.IndicatorColors(plain with { IndicatorColor = IndicatorColor.Pink }));
    }
}
