namespace Cumba.Core.Ics;

/// <summary>The calendar widget's day arithmetic: windows, the month grid and when the view goes stale.</summary>
public static class CalendarDays
{
    /// <summary>Meeting reminder choices in minutes before the start, as on the Mac; 0 is off.</summary>
    public static readonly IReadOnlyList<int> ReminderChoices = [0, 5, 10, 15];

    /// <summary>A day from its midnight to the next, in the viewer's zone.</summary>
    public static (DateTimeOffset From, DateTimeOffset To) Window(DateOnly day, TimeZoneInfo local, int days = 1)
    {
        var start = day.ToDateTime(TimeOnly.MinValue);
        return (IcsTime.InZone(start, local), IcsTime.InZone(start.AddDays(days), local));
    }

    public static DateOnly Today(DateTimeOffset now, TimeZoneInfo local) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, local).DateTime);

    /// <summary>Today's and tomorrow's events that haven't ended yet, as the Mac lists them.</summary>
    public static IReadOnlyList<CalendarOccurrence> Upcoming(IcsCalendar calendar, DateTimeOffset now, TimeZoneInfo local)
    {
        var (from, to) = Window(Today(now, local), local, days: 2);
        return calendar.Occurrences(from, to, local).Where(e => e.End > now || (e.End <= e.Start && e.Start >= now)).ToList();
    }

    /// <summary>
    /// Several calendars' events as one list, as the Mac shows all of its calendars: by start,
    /// all-day ones first on their day, then by title.
    /// </summary>
    public static IReadOnlyList<CalendarOccurrence> Merge(IEnumerable<IEnumerable<CalendarOccurrence>> calendars) =>
        calendars.SelectMany(c => c)
            .OrderBy(e => e.Start)
            .ThenByDescending(e => e.IsAllDay)
            .ThenBy(e => e.Title, StringComparer.CurrentCulture)
            .ToList();

    /// <summary>The events of a window that touch it: started before its end and not ended before its start.</summary>
    public static IEnumerable<CalendarOccurrence> In(IEnumerable<CalendarOccurrence> events, DateTimeOffset from, DateTimeOffset to) =>
        events.Where(e => e.Start < to && (e.End > from || (e.End <= e.Start && e.Start >= from)));

    /// <summary>
    /// When the shown events next look different: an event ends (and dims or leaves), Join
    /// appears, or the day turns. The widget sets one timer for it instead of checking.
    /// </summary>
    public static DateTimeOffset NextChange(IEnumerable<CalendarOccurrence> events, DateTimeOffset now, TimeZoneInfo local)
    {
        var next = Window(Today(now, local), local).To;
        foreach (var e in events)
        {
            foreach (var moment in new[] { e.Start - MeetingLink.JoinLead, e.Start, e.End })
            {
                if (moment > now && moment < next)
                {
                    next = moment;
                }
            }
        }
        return next;
    }

    /// <summary>The next timed event that hasn't started, for the meeting reminder.</summary>
    public static CalendarOccurrence? NextReminder(IEnumerable<CalendarOccurrence> events, DateTimeOffset now) =>
        events.Where(e => !e.IsAllDay && e.Start > now).OrderBy(e => e.Start).FirstOrDefault();

    /// <summary>A month's days in week rows from <paramref name="firstDay"/>, with empty cells before the 1st.</summary>
    public static IReadOnlyList<DateOnly?> MonthCells(int year, int month, DayOfWeek firstDay)
    {
        var first = new DateOnly(year, month, 1);
        var leading = ((int)first.DayOfWeek - (int)firstDay + 7) % 7;
        var cells = new List<DateOnly?>();
        for (var i = 0; i < leading; i++)
        {
            cells.Add(null);
        }
        for (var day = 0; day < DateTime.DaysInMonth(year, month); day++)
        {
            cells.Add(first.AddDays(day));
        }
        return cells;
    }
}
