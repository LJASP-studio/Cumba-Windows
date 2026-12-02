using System.Text.RegularExpressions;
using Cumba.Core.Localization;

namespace Cumba.Core.Tests;

public static partial class LocalizationTests
{
    private static Localizer Load(string language) => Localizer.Load(TestData.Read("Strings.json"), language);

    [GeneratedRegex(@"\{(\d+)\}")]
    private static partial Regex Placeholder();

    private static IEnumerable<string> Texts((string? Text, IReadOnlyDictionary<string, string>? Plural)? raw)
    {
        if (raw is not { } r)
        {
            return [];
        }
        if (r.Text is { } text)
        {
            return [text];
        }
        return r.Plural?.Values ?? Enumerable.Empty<string>();
    }

    [Test]
    public static void EveryKeyHasAllFiveLanguages()
    {
        var strings = Load("en");
        Expect.True(strings.Keys.Count > 50);
        foreach (var key in strings.Keys)
        {
            foreach (var language in Localizer.Languages)
            {
                Expect.True(strings.Raw(key, language) is not null, $"{key} has no {language}");
            }
        }
    }

    [Test]
    public static void PlaceholdersMatchTheEnglish()
    {
        var strings = Load("en");
        foreach (var key in strings.Keys)
        {
            var english = Texts(strings.Raw(key, "en")).SelectMany(t => Placeholder().Matches(t).Select(m => m.Value)).ToHashSet();
            foreach (var language in Localizer.Languages)
            {
                foreach (var text in Texts(strings.Raw(key, language)))
                {
                    var found = Placeholder().Matches(text).Select(m => m.Value).ToHashSet();
                    Expect.True(found.SetEquals(english), $"{key} ({language}): {text}");
                    // A format string must still format: stray braces would throw.
                    _ = string.Format(text, "a", "b", "c");
                }
            }
        }
    }

    [Test]
    public static void FormattedTextsShowNoPlaceholders()
    {
        // An escaped placeholder ({{0}}) formats to a literal "{0}" on screen.
        var strings = Load("en");
        foreach (var key in strings.Keys)
        {
            foreach (var language in Localizer.Languages)
            {
                foreach (var text in Texts(strings.Raw(key, language)))
                {
                    var shown = string.Format(text, "a", "b", "c");
                    Expect.False(Placeholder().IsMatch(shown), $"{key} ({language}): {shown}");
                }
            }
        }
        Expect.Equal("Bu widget paneldeyken Cumba panonun değiştiğini fark eder ve son 20 kopyanızı",
            Load("tr").Format("win-clipboard-help", 20)[..77]);
    }

    [Test]
    public static void FrenchKeepsItsTypography()
    {
        var strings = Load("fr");
        foreach (var key in strings.Keys)
        {
            foreach (var text in Texts(strings.Raw(key, "fr")))
            {
                Expect.False(Regex.IsMatch(text, @" [:;!?]") || text.Contains('\''), $"{key}: {text}");
            }
        }
    }

    [Test]
    public static void KeysTranslateAndUnknownKeysShowThemselves()
    {
        Expect.Equal("Bu sekme boş.", Load("tr")["This tab is empty."]);
        Expect.Equal("Cet onglet est vide.", Load("fr")["This tab is empty."]);
        Expect.Equal("This tab is empty.", Load("en")["This tab is empty."]);
        Expect.Equal("no such key", Load("tr")["no such key"]);
    }

    [Test]
    public static void FormatsFillPlaceholdersInTheLanguagesOrder()
    {
        Expect.Equal("Sakura Kopyası", Load("tr").Format("%@ Copy", "Sakura"));
        Expect.Equal("Copia de Sakura", Load("es").Format("%@ Copy", "Sakura"));
        Expect.Equal("Copia de Sakura", Load("es-419").Format("%@ Copy", "Sakura"));
    }

    [Test]
    public static void WindowsWordsForSettings()
    {
        Expect.Equal("Paramètres…", Load("fr")["win-settings-menu"]);
        Expect.Equal("Configuración", Load("es")["win-settings-title"]);
        Expect.Equal("Ayarlar", Load("tr")["win-settings-title"]);
    }

    [Test]
    public static void FrenchCountsZeroAsOne()
    {
        Expect.Equal("one", Localizer.PluralCategory("fr", 0));
        Expect.Equal("one", Localizer.PluralCategory("fr", 1));
        Expect.Equal("other", Localizer.PluralCategory("fr", 2));
        Expect.Equal("other", Localizer.PluralCategory("en", 0));
        Expect.Equal("one", Localizer.PluralCategory("tr", 1));
    }

    [Test]
    public static void WindowsDisplayLanguagesMapToTheAppsFive()
    {
        Expect.Equal("tr", Localizer.ResolveLanguage(["tr-TR"]));
        Expect.Equal("es", Localizer.ResolveLanguage(["es-ES"]));
        Expect.Equal("es", Localizer.ResolveLanguage(["es"]));
        Expect.Equal("es-419", Localizer.ResolveLanguage(["es-MX"]));
        Expect.Equal("es-419", Localizer.ResolveLanguage(["es-419"]));
        Expect.Equal("es-419", Localizer.ResolveLanguage(["es-US"]));
        Expect.Equal("fr", Localizer.ResolveLanguage(["fr-CA"]));
        Expect.Equal("tr", Localizer.ResolveLanguage(["de-DE", "tr-TR", "en-US"]));
        Expect.Equal("en", Localizer.ResolveLanguage(["de-DE", "ja-JP"]));
        Expect.Equal("en", Localizer.ResolveLanguage([]));
    }

    [Test]
    public static void AnUnknownLanguageIsEnglish() => Expect.Equal("en", Load("de").Language);
}
