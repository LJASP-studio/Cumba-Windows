using System.Globalization;

namespace Cumba.Core.Timers;

/// <summary>
/// Durations in words in the app's five languages, as the Mac formats them with its unit
/// styles: abbreviated ("2 hr, 15 min") for the battery's time, wide ("2 hours") for Keep
/// Awake's lengths, and minutes alone ("25 min") for Pomodoro's settings. Hours and minutes
/// only; a zero part is left out. A no-break space keeps each number with its unit.
/// </summary>
public static class DurationText
{
    private const string Space = " ";

    /// <summary>"2 hr, 15 min", "45 min", "3 hr"; rounded to the minute.</summary>
    public static string Abbreviated(TimeSpan duration, string language)
    {
        var (hours, minutes) = Split(duration);
        var (hourUnit, minuteUnit, join) = language switch
        {
            "tr" => ("sa", "dk", " "),
            "es" or "es-419" => ("h", "min", " y "),
            "fr" => ("h", "min", " et "),
            _ => ("hr", "min", ", "),
        };
        return Join(hours > 0 ? Unit(hours, hourUnit) : null, minutes > 0 || hours == 0 ? Unit(minutes, minuteUnit) : null, join);
    }

    /// <summary>"30 minutes", "1 hour", "2 hours", "1 hour, 30 minutes".</summary>
    public static string Wide(TimeSpan duration, string language)
    {
        var (hours, minutes) = Split(duration);
        var (hour, hourPlural, minute, minutePlural, join) = language switch
        {
            "tr" => ("saat", "saat", "dakika", "dakika", " "),
            "es" or "es-419" => ("hora", "horas", "minuto", "minutos", " y "),
            "fr" => ("heure", "heures", "minute", "minutes", " et "),
            _ => ("hour", "hours", "minute", "minutes", ", "),
        };
        // French keeps the singular below two; the others only for one.
        bool Singular(long n) => language == "fr" ? n < 2 : n == 1;
        return Join(
            hours > 0 ? Unit(hours, Singular(hours) ? hour : hourPlural) : null,
            minutes > 0 || hours == 0 ? Unit(minutes, Singular(minutes) ? minute : minutePlural) : null,
            join);
    }

    /// <summary>Minutes alone, however many: "25 min", "90 min".</summary>
    public static string Minutes(int minutes, string language) => Unit(minutes, language == "tr" ? "dk" : "min");

    private static (long Hours, long Minutes) Split(TimeSpan duration)
    {
        var total = Math.Max(0, (long)Math.Round(duration.TotalMinutes, MidpointRounding.AwayFromZero));
        return (total / 60, total % 60);
    }

    private static string Unit(long value, string unit) => value.ToString(CultureInfo.InvariantCulture) + Space + unit;

    private static string Join(string? first, string? second, string join) =>
        first is null ? second ?? "" : second is null ? first : first + join + second;
}
