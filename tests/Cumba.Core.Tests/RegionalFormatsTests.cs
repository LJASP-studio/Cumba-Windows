using System.Globalization;
using Cumba.Core.Localization;

namespace Cumba.Core.Tests;

public static class RegionalFormatsTests
{
    private static readonly DateTime Afternoon = new(2026, 12, 2, 14, 5, 0);

    [Test]
    public static void EnglishInTurkiyeUsesTheTwentyFourHourClockAndMonday()
    {
        var culture = RegionalFormats.Combine(CultureInfo.GetCultureInfo("en-US"), CultureInfo.GetCultureInfo("tr-TR"));
        Expect.Equal("14:05", Afternoon.ToString("t", culture));
        Expect.Equal(DayOfWeek.Monday, culture.DateTimeFormat.FirstDayOfWeek);
        // Still English words.
        Expect.Equal("Wednesday", culture.DateTimeFormat.GetDayName(DayOfWeek.Wednesday));
    }

    [Test]
    public static void TurkishInTheUnitedStatesUsesTheTwelveHourClockAndSunday()
    {
        var culture = RegionalFormats.Combine(CultureInfo.GetCultureInfo("tr-TR"), CultureInfo.GetCultureInfo("en-US"));
        Expect.True(Afternoon.ToString("t", culture).StartsWith("2:05 ", StringComparison.Ordinal), Afternoon.ToString("t", culture));
        Expect.Equal(DayOfWeek.Sunday, culture.DateTimeFormat.FirstDayOfWeek);
    }

    [Test]
    public static void FrenchOnATwelveHourClockGetsAmAndPm()
    {
        var culture = RegionalFormats.Combine(CultureInfo.GetCultureInfo("fr-FR"), CultureInfo.GetCultureInfo("en-US"));
        Expect.Equal("2:05 PM", Afternoon.ToString("t", culture));
    }

    [Test]
    public static void TheSameRegionChangesNothing()
    {
        var culture = RegionalFormats.Combine(CultureInfo.GetCultureInfo("en-US"), CultureInfo.GetCultureInfo("en-US"));
        Expect.Equal(CultureInfo.GetCultureInfo("en-US").DateTimeFormat.ShortTimePattern, culture.DateTimeFormat.ShortTimePattern);
        Expect.True(culture.IsReadOnly);
    }

    [Test]
    public static void HourCycleKeepsQuotedTextAndMinutes()
    {
        Expect.Equal("HH:mm", RegionalFormats.HourCycle("h:mm tt", twentyFour: true));
        Expect.Equal("HH:mm:ss", RegionalFormats.HourCycle("hh:mm:ss tt", twentyFour: true));
        Expect.Equal("h:mm tt", RegionalFormats.HourCycle("HH:mm", twentyFour: false));
        Expect.Equal("HH'h'mm", RegionalFormats.HourCycle("h'h'mm", twentyFour: true));
        Expect.True(RegionalFormats.Uses24Hour("HH:mm"));
        Expect.False(RegionalFormats.Uses24Hour("h:mm tt 'H'"));
    }

    [Test]
    public static void DayAndMonthFollowTheLanguagesOrderWithoutTheYear()
    {
        string Long(string name) => RegionalFormats.DayAndMonth(CultureInfo.GetCultureInfo(name).DateTimeFormat, abbreviated: false);
        string Short(string name) => RegionalFormats.DayAndMonth(CultureInfo.GetCultureInfo(name).DateTimeFormat, abbreviated: true);
        var day = new DateTime(2026, 12, 2);
        Expect.Equal("Wednesday, December 2", day.ToString(Long("en-US"), CultureInfo.GetCultureInfo("en-US")));
        Expect.Equal("2 Aralık 2026 Çarşamba".Replace(" 2026", ""), day.ToString(Long("tr-TR"), CultureInfo.GetCultureInfo("tr-TR")));
        Expect.Equal("miércoles, 2 de diciembre", day.ToString(Long("es-ES"), CultureInfo.GetCultureInfo("es-ES")));
        Expect.Equal("mercredi 2 décembre", day.ToString(Long("fr-FR"), CultureInfo.GetCultureInfo("fr-FR")));
        Expect.Equal("Wed, Dec 2", day.ToString(Short("en-US"), CultureInfo.GetCultureInfo("en-US")));
        Expect.False(Short("es-ES").Contains("'de'", StringComparison.Ordinal), Short("es-ES"));
        Expect.False(Long("tr-TR").Contains('y'), Long("tr-TR"));
    }

    [Test]
    public static void NarrowDaysAreTheMacsLetters()
    {
        Expect.Equal("X", RegionalFormats.NarrowDay("es", DayOfWeek.Wednesday));
        Expect.Equal("X", RegionalFormats.NarrowDay("es-419", DayOfWeek.Wednesday));
        Expect.Equal("M", RegionalFormats.NarrowDay("es", DayOfWeek.Tuesday));
        Expect.Equal("Ç", RegionalFormats.NarrowDay("tr", DayOfWeek.Wednesday));
        Expect.Equal("S", RegionalFormats.NarrowDay("en", DayOfWeek.Sunday));
        Expect.Equal("D", RegionalFormats.NarrowDay("fr", DayOfWeek.Sunday));
    }

    [Test]
    public static void DueDatesAreADayAndAShortMonth()
    {
        var day = new DateTime(2026, 12, 2);
        string Of(string name) => day.ToString(RegionalFormats.DayMonth(CultureInfo.GetCultureInfo(name).DateTimeFormat), CultureInfo.GetCultureInfo(name));
        Expect.Equal("Dec 2", Of("en-US"));
        Expect.Equal("2 Ara", Of("tr-TR"));
        Expect.True(Of("es-ES").StartsWith("2 dic", StringComparison.Ordinal), Of("es-ES"));
        Expect.True(Of("fr-FR").StartsWith("2 déc", StringComparison.Ordinal), Of("fr-FR"));
    }
}
