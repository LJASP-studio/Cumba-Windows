using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Cumba.Core.Localization;

/// <summary>
/// Dates and times as the Mac writes them: in the app's language, but with the person's own
/// regional choices (a 12- or 24-hour clock, the first day of the week), so English in Türkiye
/// shows 14:30 and a week starting on Monday.
/// </summary>
public static partial class RegionalFormats
{
    /// <summary>The language's culture with the region's hour cycle and first weekday.</summary>
    public static CultureInfo Combine(CultureInfo language, CultureInfo region)
    {
        var culture = (CultureInfo)language.Clone();
        var format = culture.DateTimeFormat;
        var user = region.DateTimeFormat;
        format.FirstDayOfWeek = user.FirstDayOfWeek;
        var twentyFour = Uses24Hour(user.ShortTimePattern);
        if (Uses24Hour(format.ShortTimePattern) != twentyFour)
        {
            format.ShortTimePattern = HourCycle(format.ShortTimePattern, twentyFour);
            format.LongTimePattern = HourCycle(format.LongTimePattern, twentyFour);
            if (!twentyFour && (format.AMDesignator.Length == 0 || format.PMDesignator.Length == 0))
            {
                // Some languages (French) have no AM and PM of their own; macOS writes these.
                format.AMDesignator = "AM";
                format.PMDesignator = "PM";
            }
        }
        return CultureInfo.ReadOnly(culture);
    }

    /// <summary>Whether a .NET time pattern writes the hour from 0 to 23.</summary>
    public static bool Uses24Hour(string pattern) => Unquoted(pattern).Contains('H');

    /// <summary>A time pattern moved to the 24-hour clock (no AM/PM) or to the 12-hour clock (with it).</summary>
    public static string HourCycle(string pattern, bool twentyFour)
    {
        var result = new StringBuilder();
        var quoted = false;
        var hasMarker = false;
        foreach (var c in pattern)
        {
            if (c == '\'')
            {
                quoted = !quoted;
                result.Append(c);
                continue;
            }
            if (quoted)
            {
                result.Append(c);
                continue;
            }
            switch (c)
            {
                case 'h' when twentyFour:
                    result.Append('H');
                    break;
                case 'H' when !twentyFour:
                    // "HH:mm" becomes "h:mm", as 12-hour clocks write it.
                    if (result.Length == 0 || result[^1] != 'h')
                    {
                        result.Append('h');
                    }
                    break;
                case 't' when twentyFour:
                    break;
                case 't':
                    hasMarker = true;
                    result.Append(c);
                    break;
                default:
                    result.Append(c);
                    break;
            }
        }
        var text = result.ToString();
        if (twentyFour)
        {
            // A lone "H" reads oddly beside minutes; and the space that held AM/PM goes too.
            text = SingleHour().Replace(text, "HH");
            return text.Trim();
        }
        return hasMarker ? text : text + " tt";
    }

    /// <summary>
    /// A day and month without the year, in the language's order: "Wednesday, December 2",
    /// "2 Aralık Çarşamba", "miércoles, 2 de diciembre"; short, "Wed, Dec 2" or "mié, 2 dic".
    /// </summary>
    public static string DayAndMonth(DateTimeFormatInfo format, bool abbreviated)
    {
        var pattern = Year().Replace(format.LongDatePattern, "").Trim(' ', ',', '.');
        if (abbreviated)
        {
            pattern = pattern.Replace("dddd", "ddd", StringComparison.Ordinal).Replace("MMMM", "MMM", StringComparison.Ordinal);
            pattern = QuotedWord().Replace(pattern, " ");
        }
        return pattern;
    }

    /// <summary>
    /// A day and a short month, as the Mac's day().month(.abbreviated) for a to-do's due date
    /// or a note's day: "Dec 2", "2 Ara", "2 dic", "2 déc.".
    /// </summary>
    public static string DayMonth(DateTimeFormatInfo format) =>
        QuotedWord().Replace(format.MonthDayPattern.Replace("MMMM", "MMM", StringComparison.Ordinal), " ").Trim();

    /// <summary>The one-letter weekday of a calendar's header, as the Mac's veryShortWeekdaySymbols.</summary>
    public static string NarrowDay(string language, DayOfWeek day)
    {
        // CLDR's narrow forms: Spanish writes Wednesday as X so it isn't Tuesday's M.
        var letters = language switch
        {
            "tr" => "PPSÇPCC",
            "es" or "es-419" => "DLMXJVS",
            "fr" => "DLMMJVS",
            _ => "SMTWTFS",
        };
        return letters[(int)day].ToString();
    }

    private static string Unquoted(string pattern) => Quoted().Replace(pattern, "");

    [GeneratedRegex("'[^']*'")]
    private static partial Regex Quoted();

    [GeneratedRegex(@"(?<![H])H(?!H)")]
    private static partial Regex SingleHour();

    /// <summary>The year and what ties it to the rest: ", yyyy", " yyyy", " 'de' yyyy".</summary>
    [GeneratedRegex(@"[\s,]*(?:'[^']*'\s*)?y+(?:\s*'[^']*')?")]
    private static partial Regex Year();

    /// <summary>A quoted word between parts ("d 'de' MMM"), left out of the short form.</summary>
    [GeneratedRegex(@"\s*'[^']*'\s*")]
    private static partial Regex QuotedWord();
}
