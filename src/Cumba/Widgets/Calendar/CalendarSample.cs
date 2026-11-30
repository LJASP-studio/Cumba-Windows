using System.Globalization;

namespace Cumba.Widgets;

/// <summary>
/// A made-up calendar around today for --fake-calendar, so the widget can be tried in the VM
/// without an address: a call soon (with a meeting link), one that's over, an all-day event
/// tomorrow and a weekly one.
/// </summary>
internal static class CalendarSample
{
    public static string Feed(DateTimeOffset now, TimeZoneInfo local)
    {
        var today = TimeZoneInfo.ConvertTime(now, local).Date;
        string Utc(DateTime wall) => TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(wall, DateTimeKind.Unspecified), local)
            .ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture);
        string Date(DateTime day) => day.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
        var soon = TimeZoneInfo.ConvertTime(now, local).DateTime;
        soon = soon.Date.AddHours(soon.Hour).AddMinutes(soon.Minute >= 30 ? 60 : 30);
        string[] lines =
        [
            "BEGIN:VCALENDAR", "VERSION:2.0", "X-WR-CALNAME:Sample",
            "BEGIN:VEVENT", "UID:sample-call", $"DTSTART:{Utc(soon)}", $"DTEND:{Utc(soon.AddMinutes(30))}",
            "SUMMARY:Design review", "LOCATION:https://teams.microsoft.com/l/meetup-join/sample", "DESCRIPTION:Agenda\\nScreens and copy", "END:VEVENT",
            "BEGIN:VEVENT", "UID:sample-done", $"DTSTART:{Utc(today.AddHours(8))}", $"DTEND:{Utc(today.AddHours(8.5))}",
            "SUMMARY:Morning check-in", "END:VEVENT",
            "BEGIN:VEVENT", "UID:sample-day", $"DTSTART;VALUE=DATE:{Date(today.AddDays(1))}", $"DTEND;VALUE=DATE:{Date(today.AddDays(2))}",
            "SUMMARY:Day off", "END:VEVENT",
            "BEGIN:VEVENT", "UID:sample-weekly", $"DTSTART:{Utc(today.AddDays(-7).AddHours(17))}", $"DTEND:{Utc(today.AddDays(-7).AddHours(18))}",
            "RRULE:FREQ=WEEKLY;COUNT=10", "SUMMARY:Football", "END:VEVENT",
            "END:VCALENDAR",
        ];
        return string.Join("\r\n", lines);
    }
}
