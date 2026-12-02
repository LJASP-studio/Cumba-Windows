using Cumba.Core.Layout;
using Cumba.Core.Notch;
using Cumba.Core.Settings;

namespace Cumba.Core.Tests;

public static class LayoutAndSettingsTests
{
    private static readonly string[] NoKinds = [];

    [Test]
    public static void AMissingOrBrokenLayoutIsTheHomeTab()
    {
        foreach (var json in new string?[] { null, "", "{", "[]", """{"tabs":"x"}""", """{"tabs":[{"id":"a"}]}""" })
        {
            var layout = TabLayout.Parse(json, NoKinds, "Ana Sayfa");
            Expect.Equal(1, layout.Tabs.Count);
            Expect.Equal(new PanelTab("home", "Ana Sayfa", "house", []).Id, layout.Tabs[0].Id);
            Expect.Equal("Ana Sayfa", layout.Tabs[0].Title);
        }
    }

    [Test]
    public static void TheMacSchemaReadsBackAndUnknownKindsAreDropped()
    {
        var json = """
            {"version":1,"tabs":[
              {"id":"home","title":"Home","symbol":"house","widgets":["media","timer","media"]},
              {"id":"home","title":"Twin","symbol":"star","widgets":[]},
              {"id":"tray","title":"Tray","symbol":"tray","widgets":["tray"]}],
             "seenKinds":["tray","media","media"]}
            """;
        var layout = TabLayout.Parse(json, ["media"], "Home");
        Expect.SequenceEqual(["home", "tray"], layout.Tabs.Select(t => t.Id));
        Expect.SequenceEqual(["media"], layout.Tabs[0].Widgets);
        Expect.SequenceEqual(["media", "tray"], layout.SeenKinds);
        var again = TabLayout.Parse(layout.ToJson(), ["media"], "Home");
        Expect.SequenceEqual(layout.Tabs.Select(t => (t.Id, t.Title, t.Symbol)), again.Tabs.Select(t => (t.Id, t.Title, t.Symbol)));
    }

    [Test]
    public static void TabsAreAddedRenamedMovedAndRemovedButTheLastStays()
    {
        var layout = TabLayout.Default("Home");
        (layout, var id) = layout.AddTab("New Tab", () => "tab-1");
        Expect.Equal("star", layout.Tab(id)?.Symbol);
        layout = layout.UpdateTab(id, title: "Music", symbol: "music.note");
        Expect.Equal("Music", layout.Tab(id)?.Title);
        layout = layout.MoveTab(id, 0);
        Expect.SequenceEqual(["tab-1", "home"], layout.Tabs.Select(t => t.Id));
        layout = layout.RemoveTab("tab-1").RemoveTab("home");
        Expect.SequenceEqual(["home"], layout.Tabs.Select(t => t.Id));
    }

    [Test]
    public static void SettingsDefaultsAreTheMacsExceptFullScreen()
    {
        var s = new AppSettings();
        Expect.True(s.OpensOnHover);
        Expect.Equal(0.15, s.OpenDelay);
        Expect.Equal(0.4, s.CloseDelay);
        Expect.True(s.HidesInFullScreen);
        Expect.Equal(TabBarStyle.Compact, s.TabBarStyle);
        Expect.Equal("classic", s.SelectedThemeId);
    }

    [Test]
    public static void SettingsSurviveARoundTripAndBadValuesKeepDefaults()
    {
        var s = new AppSettings
        {
            OpensOnHover = false,
            OpenDelay = 0.3,
            TabBarStyle = TabBarStyle.InPanel,
            OpeningTab = "home",
            SelectedThemeId = "sakura",
            PanelSize = new() { Width = 700, ClosedHeight = 2 },
        };
        Expect.Equal(s, AppSettings.Parse(s.ToJson()) with { PanelSize = s.PanelSize });
        Expect.Equal(s.PanelSize, AppSettings.Parse(s.ToJson()).PanelSize);
        var bad = AppSettings.Parse("""{"openDelay":"soon","closeDelay":9,"tabBarStyle":"floating","panelSize":{"width":"wide"}}""");
        Expect.Equal(0.15, bad.OpenDelay);
        Expect.Equal(2.0, bad.CloseDelay);
        Expect.Equal(TabBarStyle.Compact, bad.TabBarStyle);
        Expect.Equal(640.0, bad.PanelSize.Width);
        Expect.Equal(new AppSettings(), AppSettings.Parse("not json") with { PanelSize = new AppSettings().PanelSize });
    }

    [Test]
    public static void TheOpeningTabWinsThenTheLastTabThenTheFirst()
    {
        string[] tabs = ["home", "music"];
        Expect.Equal("music", new AppSettings { OpeningTab = "music", LastTab = "home" }.TabToOpen(tabs));
        Expect.Equal("home", new AppSettings { LastTab = "home" }.TabToOpen(tabs));
        Expect.Equal("home", new AppSettings { OpeningTab = "gone", LastTab = "gone" }.TabToOpen(tabs));
        Expect.Equal(null, new AppSettings().TabToOpen([]));
    }

    [Test]
    public static void WhileAnAgentWorksThePanelOpensOnItsTab()
    {
        PanelTab[] tabs = [new("home", "Home", "house", ["media"]), new("ai", "Agents", "terminal", ["claude-code"])];
        var settings = new AppSettings { OpeningTab = "home" };
        Expect.Equal("ai", settings.TabToOpen(tabs, agentWorks: true));
        Expect.Equal("home", settings.TabToOpen(tabs, agentWorks: false));
        Expect.Equal("home", settings.WithValue(AppSettings.OpensAgentTabKey, false).TabToOpen(tabs, agentWorks: true));
        Expect.Equal("home", settings.TabToOpen([tabs[0]], agentWorks: true));
    }

    [Test]
    public static void IndicatorsDefaultLikeTheMacAndListsCompareByValue()
    {
        var d = AppSettings.Parse(null);
        Expect.True(d.ShowsVolumeChanges && d.ShowsBrightnessChanges && d.ShowsLowBattery);
        Expect.False(d.ShowsPrivacyIndicators);
        Expect.False(d.HasSeenWelcome);
        var s = d with { DisabledMediaSources = new[] { "otherApp", "browser" }, ShowsLowBattery = false, HasSeenWelcome = true };
        var again = AppSettings.Parse(s.ToJson());
        Expect.SequenceEqual(["browser", "otherApp"], again.DisabledMediaSources);
        Expect.Equal(s with { DisabledMediaSources = new[] { "browser", "otherApp" } }, again);
        var bad = AppSettings.Parse("""{"media.disabledSources":[1,"spotify",null,"spotify"],"showsLowBattery":"no"}""");
        Expect.SequenceEqual(["spotify"], bad.DisabledMediaSources);
        Expect.True(bad.ShowsLowBattery);
    }
}
