using System.Globalization;
using System.Text.Json;

namespace Cumba.Core.Localization;

/// <summary>
/// The app's interface text in five languages, from <c>Strings.json</c>. The file is made by
/// <c>tools/sync-from-mac.py</c> from the Mac app's approved strings (keys are the Mac's
/// keys, mostly the English text) plus the approved Windows-only ones. Format strings use
/// .NET placeholders (<c>{0}</c>); plural entries have CLDR categories (<c>one</c>, <c>other</c>).
/// </summary>
public sealed class Localizer
{
    public static readonly IReadOnlyList<string> Languages = ["en", "tr", "es", "es-419", "fr"];

    private readonly Dictionary<string, Dictionary<string, Entry>> table;

    private Localizer(Dictionary<string, Dictionary<string, Entry>> table, string language, CultureInfo? region)
    {
        this.table = table;
        Language = language;
        Culture = region is null ? CultureFor(language) : RegionalFormats.Combine(CultureFor(language), region);
    }

    /// <summary>One of <see cref="Languages"/>.</summary>
    public string Language { get; }

    /// <summary>The culture for numbers and dates in this language, with the region's clock and first weekday when one was given.</summary>
    public CultureInfo Culture { get; }

    public IReadOnlyCollection<string> Keys => table.Keys;

    /// <param name="region">The person's regional format (CultureInfo.CurrentCulture in the app); null keeps the language's own.</param>
    public static Localizer Load(string json, string language, CultureInfo? region = null)
    {
        using var document = JsonDocument.Parse(json);
        var table = new Dictionary<string, Dictionary<string, Entry>>(StringComparer.Ordinal);
        foreach (var key in document.RootElement.GetProperty("strings").EnumerateObject())
        {
            var byLanguage = new Dictionary<string, Entry>(StringComparer.Ordinal);
            foreach (var lang in key.Value.EnumerateObject())
            {
                byLanguage[lang.Name] = lang.Value.ValueKind == JsonValueKind.String
                    ? new Entry(lang.Value.GetString() ?? "", null)
                    : new Entry(null, lang.Value.EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetString() ?? "", StringComparer.Ordinal));
            }
            table[key.Name] = byLanguage;
        }
        return new Localizer(table, Languages.Contains(language) ? language : "en", region);
    }

    /// <summary>The text for a key; the key itself when no language has it.</summary>
    public string this[string key] => Get(key);

    public string Get(string key)
    {
        var entry = Lookup(key);
        return entry?.Text ?? entry?.Plural?.GetValueOrDefault("other") ?? key;
    }

    /// <summary>A format string filled with arguments, numbers in this language's style.</summary>
    public string Format(string key, params object[] args) => string.Format(Culture, Get(key), args);

    /// <summary>A text that depends on a count, in the plural form this language uses for it.</summary>
    public string Plural(string key, long count, params object[] args)
    {
        var entry = Lookup(key);
        string text;
        if (entry?.Plural is { } forms)
        {
            var category = PluralCategory(Language, count);
            text = forms.GetValueOrDefault(category) ?? forms.GetValueOrDefault("other") ?? key;
        }
        else
        {
            text = entry?.Text ?? key;
        }
        return string.Format(Culture, text, [count, .. args]);
    }

    public bool HasKey(string key) => table.ContainsKey(key);

    /// <summary>The raw entry for one language, for tests: text or plural forms.</summary>
    public (string? Text, IReadOnlyDictionary<string, string>? Plural)? Raw(string key, string language) =>
        table.TryGetValue(key, out var byLanguage) && byLanguage.TryGetValue(language, out var entry)
            ? (entry.Text, entry.Plural)
            : null;

    /// <summary>Latin American Spanish falls back to Spain's, everything to English.</summary>
    private Entry? Lookup(string key)
    {
        if (!table.TryGetValue(key, out var byLanguage))
        {
            return null;
        }
        foreach (var lang in FallbackChain(Language))
        {
            if (byLanguage.TryGetValue(lang, out var entry))
            {
                return entry;
            }
        }
        return null;
    }

    private static IEnumerable<string> FallbackChain(string language)
    {
        yield return language;
        if (language == "es-419")
        {
            yield return "es";
        }
        if (language != "en")
        {
            yield return "en";
        }
    }

    /// <summary>
    /// CLDR plural category for whole numbers: French counts 0 and 1 as one, English, Spanish
    /// and Turkish only 1.
    /// </summary>
    public static string PluralCategory(string language, long count) => language switch
    {
        "fr" => count is 0 or 1 ? "one" : "other",
        _ => count == 1 ? "one" : "other",
    };

    /// <summary>
    /// The app's language for the user's Windows display languages, in order of preference:
    /// Spain's Spanish is <c>es</c>, any other Spanish <c>es-419</c>; no match is English.
    /// </summary>
    public static string ResolveLanguage(IEnumerable<string> preferred)
    {
        foreach (var tag in preferred)
        {
            var parts = tag.Split('-', '_');
            var primary = parts[0].ToLowerInvariant();
            switch (primary)
            {
                case "en":
                    return "en";
                case "tr":
                    return "tr";
                case "fr":
                    return "fr";
                case "es":
                    var region = parts.Skip(1).FirstOrDefault(p => p.Length is 2 or 3 && p.All(char.IsLetterOrDigit));
                    return region is null || region.Equals("ES", StringComparison.OrdinalIgnoreCase) ? "es" : "es-419";
            }
        }
        return "en";
    }

    private static CultureInfo CultureFor(string language)
    {
        var name = language switch
        {
            "en" => "en-US",
            "tr" => "tr-TR",
            "es" => "es-ES",
            "es-419" => "es-419",
            "fr" => "fr-FR",
            _ => "en-US",
        };
        try
        {
            return CultureInfo.GetCultureInfo(name);
        }
        catch (CultureNotFoundException)
        {
            return CultureInfo.InvariantCulture;
        }
    }

    private sealed record Entry(string? Text, Dictionary<string, string>? Plural);
}
