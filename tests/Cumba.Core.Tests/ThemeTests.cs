using Cumba.Core.Themes;

namespace Cumba.Core.Tests;

public static class ThemeTests
{
    private static IReadOnlyList<Theme> BuiltIns() => ThemeJson.ParseList(TestData.Read("BuiltInThemes.json"));

    [Test]
    public static void NineBuiltInThemesInTheMacOrder() =>
        Expect.SequenceEqual(
            ["classic", "glass", "midnight", "neon-tokyo", "sakura", "synthwave", "violet-night", "citrus", "neon-palms"],
            BuiltIns().Select(t => t.Id));

    [Test]
    public static void SevenSolidThemesAndTwoGlassOnes()
    {
        var themes = BuiltIns();
        Expect.Equal(7, themes.Count(t => t.Material == ThemeMaterial.Solid));
        Expect.SequenceEqual(["glass", "midnight"], themes.Where(t => t.IsTranslucent).Select(t => t.Id));
    }

    [Test]
    public static void WritingTheBuiltInsGivesBackTheMacFileByteForByte()
    {
        var file = TestData.Read("BuiltInThemes.json");
        Expect.Equal(file, ThemeJson.WriteList(ThemeJson.ParseList(file)));
    }

    [Test]
    public static void NeonPalmsReadsEveryField()
    {
        var palms = BuiltIns().Single(t => t.Id == "neon-palms");
        Expect.Equal(HexColor.Parse("#0A1440"), palms.Background);
        Expect.Equal(HexColor.Parse("#5C1452"), palms.Gradient);
        Expect.Equal(HexColor.Parse("#FF8A3D"), palms.Glow);
        Expect.Equal(HexColor.Parse("#2FE0C8"), palms.Accent);
        Expect.Equal(Scenery.Palms, palms.Scenery);
        Expect.Equal(IndicatorColor.Theme, palms.IndicatorColor);
        Expect.Equal(24.0, palms.CornerRadius);
    }

    [Test]
    public static void UnknownKeysAreIgnoredAndMissingOnesTakeDefaults()
    {
        var theme = ThemeJson.Parse("""{"id":"x","name":"X","future":42,"accent":"#FF0000"}""");
        Expect.Equal("x", theme.Id);
        Expect.Equal(new HexColor(255, 0, 0), theme.Accent);
        Expect.Equal(ThemeMaterial.Solid, theme.Material);
        Expect.Equal(new ThemeSpring(0.36, 1), theme.Spring);
        Expect.Equal(null, theme.Gradient);
        Expect.True(theme.Shadow);
    }

    [Test]
    public static void InvalidValuesFallBackInsteadOfFailing()
    {
        var theme = ThemeJson.Parse("""
            {"id":"x","name":"X","material":"plasma","accent":"red","cornerRadius":"big",
             "animation":{"response":0.5},"shadow":"yes","scenery":"dunes","fontDesign":"rounded"}
            """);
        Expect.Equal(ThemeMaterial.Solid, theme.Material);
        Expect.Equal(new HexColor(0x3B, 0x82, 0xF6), theme.Accent);
        Expect.Equal(24.0, theme.CornerRadius);
        Expect.Equal(new ThemeSpring(0.36, 1), theme.Spring);
        Expect.True(theme.Shadow);
        Expect.Equal(null, theme.Scenery);
        Expect.Equal(ThemeFontDesign.Rounded, theme.FontDesign);
    }

    [Test]
    public static void ValuesAreClampedToWhatThePanelCanDraw()
    {
        var theme = ThemeJson.Parse("""{"id":"x","name":"X","cornerRadius":400,"animation":{"response":5,"damping":0.2}}""");
        Expect.Equal(60.0, theme.CornerRadius);
        Expect.Equal(1.2, theme.Spring.Response);
        Expect.Equal(0.7, theme.Spring.Damping);
    }

    [Test]
    public static void ABrokenFileIsAFormatErrorNotACrash()
    {
        Expect.Throws<ThemeFormatException>(() => ThemeJson.Parse("{not json"));
        Expect.Throws<ThemeFormatException>(() => ThemeJson.Parse("[1,2]"));
    }

    [Test]
    public static void ColorsKeepTheirBytesAndAlpha()
    {
        Expect.Equal(new HexColor(0x12, 0x34, 0x56, 0x78), HexColor.Parse("#12345678"));
        Expect.Equal("#12345678", new HexColor(0x12, 0x34, 0x56, 0x78).Hex);
        Expect.Equal("#ABCDEF", HexColor.Parse("abcdef")?.Hex);
        Expect.Equal(null, HexColor.Parse("#12345"));
    }

    [Test]
    public static void ASingleThemeWritesLikeTheMacExport()
    {
        var theme = new Theme { Id = "user-1", Name = "Mine / Yours", Glow = HexColor.Parse("#FF00FF"), Scenery = Scenery.Palms };
        var json = ThemeJson.Write(theme);
        Expect.True(json.StartsWith("{\n  \"accent\" : \"#3B82F6\",\n  \"animation\" : {\n    \"damping\" : 1,\n    \"response\" : 0.36\n  },", StringComparison.Ordinal));
        Expect.True(json.Contains("\"name\" : \"Mine \\/ Yours\"", StringComparison.Ordinal));
        Expect.True(json.Contains("\"scenery\" : \"palms\"", StringComparison.Ordinal));
        Expect.Equal(theme, ThemeJson.Parse(json));
    }

    [Test]
    public static void PalmsAreDrawnInTheTopColorAgainstALighterBottom()
    {
        var palms = BuiltIns().Single(t => t.Id == "neon-palms");
        Expect.Equal((palms.Background, 0.7), ThemeLook.SceneryInk(palms, highContrast: false));
        Expect.Equal(null, ThemeLook.SceneryInk(palms, highContrast: true));
        var flat = palms with { Gradient = null };
        Expect.Equal((flat.Foreground, 0.08), ThemeLook.SceneryInk(flat, highContrast: false));
        var classic = BuiltIns()[0];
        Expect.Equal(null, ThemeLook.SceneryInk(classic, highContrast: false));
    }

    [Test]
    public static void GlassIsSeeThroughUnlessTransparencyIsOff()
    {
        var glass = BuiltIns().Single(t => t.Id == "glass");
        Expect.True(ThemeLook.Fill(glass, reduceTransparency: false).Top.Alpha < 255);
        Expect.Equal((byte)255, ThemeLook.Fill(glass, reduceTransparency: true).Top.Alpha);
        var midnight = BuiltIns().Single(t => t.Id == "midnight");
        Expect.Equal(midnight.Tint.Mix(HexColor.Black, 0.75), ThemeLook.Fill(midnight, reduceTransparency: true).Top);
    }

    [Test]
    public static void SolidFillsRunFromTheBackgroundToTheGradient()
    {
        var sakura = BuiltIns().Single(t => t.Id == "sakura");
        Expect.Equal((sakura.Background, sakura.Gradient!.Value), ThemeLook.Fill(sakura, false));
        var classic = BuiltIns()[0];
        Expect.Equal((classic.Background, classic.Background), ThemeLook.Fill(classic, false));
    }

    [Test]
    public static void ClosingIsCriticallyDampedAndFaster()
    {
        var theme = BuiltIns().Single(t => t.Id == "sakura");
        Expect.Equal(theme.Spring, ThemeLook.SpringFor(theme, opening: true));
        var closing = ThemeLook.SpringFor(theme, opening: false);
        Expect.Equal(1.0, closing.Damping);
        Expect.Near(theme.Spring.Response * 0.85, closing.Response);
    }

    [Test]
    public static void LightAccentsGetDarkInkAndBlueOnesKeepWhite()
    {
        var themes = BuiltIns();
        foreach (var id in new[] { "classic", "glass", "midnight" })
        {
            Expect.False(ThemeLook.AccentNeedsDarkInk(themes.Single(t => t.Id == id).Accent), id);
        }
        foreach (var id in new[] { "neon-tokyo", "citrus", "neon-palms" })
        {
            Expect.True(ThemeLook.AccentNeedsDarkInk(themes.Single(t => t.Id == id).Accent), id);
        }
    }

    [Test]
    public static void LightFillsTakeABlackLabelAndBlueKeepsWhite()
    {
        // Citrus's accent and Neon Palms' turquoise are too light for white; the system blue isn't.
        Expect.True(new HexColor(0xD4, 0xE1, 0x57).NeedsDarkInk);
        Expect.True(new HexColor(0x2F, 0xE0, 0xC8).NeedsDarkInk);
        Expect.False(new HexColor(0x0A, 0x84, 0xFF).NeedsDarkInk);
    }
}
