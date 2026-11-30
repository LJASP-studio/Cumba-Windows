using System.Globalization;
using System.Text;

namespace Cumba.Core.Ics;

/// <summary>Reading one VEVENT, and the arithmetic of one occurrence.</summary>
public sealed partial class IcsCalendar
{
    /// <summary>The longest event this reads; a longer one is cut to it.</summary>
    private static readonly TimeSpan MaxLength = TimeSpan.FromDays(366);

    /// <summary>A repeating event and its changed or cancelled instances, or a single event.</summary>
    private sealed class Series
    {
        public IcsEvent? Master { get; set; }
        public List<IcsEvent> Overrides { get; } = [];
    }

    /// <summary>Starts to leave out (EXDATE) or that a changed instance replaces (RECURRENCE-ID).</summary>
    private sealed class Keys
    {
        private readonly HashSet<long> instants = [];
        private readonly HashSet<DateTime> dates = [];
        private readonly HashSet<DateTime> timedDates = [];

        public Keys(IEnumerable<IcsTime> times, TimeZoneInfo local)
        {
            foreach (var time in times)
            {
                if (time.IsDate)
                {
                    dates.Add(time.Wall.Date);
                }
                else
                {
                    instants.Add(time.ToInstant(local).UtcTicks);
                    timedDates.Add(time.Wall.Date);
                }
            }
        }

        /// <summary>A timed start matches by instant (or by a date-only value's day); an all-day one by day.</summary>
        public bool Contains(IcsTime start, TimeZoneInfo local) => start.IsDate
            ? dates.Contains(start.Wall.Date) || timedDates.Contains(start.Wall.Date)
            : instants.Contains(start.ToInstant(local).UtcTicks) || dates.Contains(start.Wall.Date);
    }

    private static IcsEvent? ReadEvent(IcsComponent component, IcsZones zones, int index)
    {
        if (IcsTime.Parse(component.First("DTSTART"), zones) is not { } start)
        {
            return null;
        }
        var uid = component.First("UID")?.Value.Trim();
        var title = Text(component, "SUMMARY");
        var location = Text(component, "LOCATION");
        var notes = Text(component, "DESCRIPTION");
        var links = new[] { "URL", "X-GOOGLE-CONFERENCE", "X-MICROSOFT-SKYPETEAMSMEETINGURL", "X-MICROSOFT-ONLINEMEETINGCONFLINK" }
            .Select(name => component.First(name)?.Value);
        var notesForLinks = notes is { Length: > 20_000 } ? notes[..20_000] : notes;
        return new IcsEvent
        {
            Uid = string.IsNullOrEmpty(uid) ? "cumba-" + index.ToString(CultureInfo.InvariantCulture) : uid,
            Title = Clean(title, 200, keepLines: false) ?? "",
            Location = Clean(location, 120, keepLines: false),
            Notes = Clean(notes, 300, keepLines: true),
            MeetingUrl = MeetingLink.Find(links, [location, notesForLinks]),
            Start = start,
            End = IcsTime.Parse(component.First("DTEND"), zones),
            Duration = component.First("DURATION") is { } duration ? IcsTime.ParseDuration(duration.Value) : null,
            Rule = component.First("RRULE") is { } rule ? RecurrenceRule.Parse(rule.Value, zones) : null,
            ExDates = component.All("EXDATE").SelectMany(p => IcsTime.ParseList(p, zones)).Take(1000).ToList(),
            RDates = component.All("RDATE")
                .Where(p => !string.Equals(p.Parameter("VALUE"), "PERIOD", StringComparison.OrdinalIgnoreCase))
                .SelectMany(p => IcsTime.ParseList(p, zones)).Take(1000).ToList(),
            RecurrenceId = IcsTime.Parse(component.First("RECURRENCE-ID"), zones),
            IsCancelled = string.Equals(component.First("STATUS")?.Value.Trim(), "CANCELLED", StringComparison.OrdinalIgnoreCase),
            Sequence = int.TryParse(component.First("SEQUENCE")?.Value.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var sequence) ? sequence : 0,
        };
    }

    private static string? Text(IcsComponent component, string name) =>
        component.First(name) is { } property ? IcsReader.Unescape(property.Value) : null;

    /// <summary>
    /// Text safe to show: no control characters (line breaks kept in notes), trimmed, cut
    /// to <paramref name="max"/> with an ellipsis like the Mac; null when nothing is left.
    /// </summary>
    public static string? Clean(string? text, int max, bool keepLines)
    {
        if (text is null)
        {
            return null;
        }
        var clean = new StringBuilder(Math.Min(text.Length, max + 1));
        foreach (var c in text.Replace("\r\n", "\n", StringComparison.Ordinal))
        {
            if (c == '\n' && keepLines)
            {
                clean.Append('\n');
            }
            else if (c is '\t' or '\n' or '\r')
            {
                clean.Append(' ');
            }
            else if (!char.IsControl(c) && CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.Format)
            {
                clean.Append(c);
            }
            if (clean.Length > max * 2)
            {
                break;
            }
        }
        var trimmed = clean.ToString().Trim();
        if (trimmed.Length == 0)
        {
            return null;
        }
        return trimmed.Length > max ? trimmed[..(max - 1)].TrimEnd() + "…" : trimmed;
    }

    /// <summary>One occurrence starting at a wall-clock time of the event; null past the calendar's range.</summary>
    private static CalendarOccurrence? Occurrence(IcsEvent e, DateTime wall, TimeZoneInfo local)
    {
        try
        {
            DateTimeOffset start;
            DateTimeOffset end;
            if (e.Start.IsDate)
            {
                start = IcsTime.InZone(wall.Date, local);
                end = IcsTime.InZone(wall.Date.AddDays(AllDayLength(e)), local);
            }
            else
            {
                start = e.Start.At(wall).ToInstant(local);
                end = start + Length(e, local);
            }
            var id = e.Uid + "@" + start.UtcTicks.ToString(CultureInfo.InvariantCulture);
            return new CalendarOccurrence(id, e.Title, start, end, e.Start.IsDate, e.Location, e.Notes, e.MeetingUrl);
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    private static bool Overlaps(CalendarOccurrence o, DateTimeOffset from, DateTimeOffset to) =>
        o.Start < to && (o.End > from || (o.End <= o.Start && o.Start >= from));

    /// <summary>How long one occurrence lasts: DTEND - DTSTART, else DURATION, else a day or nothing.</summary>
    private static TimeSpan Length(IcsEvent e, TimeZoneInfo local)
    {
        if (e.Start.IsDate)
        {
            return TimeSpan.FromDays(AllDayLength(e));
        }
        TimeSpan length;
        if (e.End is { } end)
        {
            length = end.ToInstant(local) - e.Start.ToInstant(local);
        }
        else
        {
            length = e.Duration ?? TimeSpan.Zero;
        }
        return length < TimeSpan.Zero ? TimeSpan.Zero : length > MaxLength ? MaxLength : length;
    }

    /// <summary>Days an all-day event covers, at least one.</summary>
    private static int AllDayLength(IcsEvent e)
    {
        double days = 1;
        if (e.End is { } end)
        {
            days = end.IsDate ? (end.Wall.Date - e.Start.Wall.Date).TotalDays : Math.Ceiling((end.Wall - e.Start.Wall.Date).TotalDays);
        }
        else if (e.Duration is { } duration)
        {
            days = Math.Ceiling(duration.TotalDays);
        }
        return (int)Math.Clamp(days, 1, MaxLength.TotalDays);
    }

    /// <summary>Whether an event can't show in a window from <paramref name="keepFrom"/> on.</summary>
    private static bool EndsBefore(IcsEvent e, DateTimeOffset keepFrom, TimeZoneInfo local)
    {
        try
        {
            if (e.RecurrenceId is { } replaced)
            {
                return replaced.ToInstant(local) < keepFrom && EndOf(e, e.Start.Wall, local) < keepFrom;
            }
            if (e.IsRecurring)
            {
                return e.RDates.Count == 0 && e.Rule?.Count is null && e.Rule?.Until is { } until
                    && until.ToInstant(local) + MaxLength < keepFrom;
            }
            return EndOf(e, e.Start.Wall, local) < keepFrom;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    private static DateTimeOffset EndOf(IcsEvent e, DateTime wall, TimeZoneInfo local) =>
        Occurrence(e, wall, local)?.End ?? DateTimeOffset.MaxValue;
}
